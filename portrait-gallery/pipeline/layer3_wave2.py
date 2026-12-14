#!/usr/bin/env python3
"""Production Layer 3 Wave 2 Runner (Stage 2A: SUB_BASE + Stage 2B: FACE_ON_SUB_BASE).

- Stage 2A: Generates all 319 non-matched SUB_BASE slots using hybrid routing:
    * easy / medium -> bh5/gemini-3.1-flash-lite-image (30 cr, #00FF00 green ref -> chroma="green")
    * hard          -> reli/gpt-image-2 (90 cr, transparent ref + background=transparent -> chroma="auto")
- Stage 2B: Generates all 143 FACE_ON_SUB_BASE grid batches (460 slots) on bh5/gemini-3.1-flash-lite-image
  using the generated SUB_BASE (or matched Layer 2) as master + ±10px face-bbox auto-tracking + EmoteFilter.
- Incrementally composites every completed tile directly into data/<group>/<npc>/output/<outfit>.png
  and syncs mirrorOf + manifest.json live for the web gallery.
"""

from __future__ import annotations

import argparse
import base64
import concurrent.futures
import hashlib
import json
import shutil
import subprocess
import threading
import time
from collections import defaultdict
from pathlib import Path
from typing import Any

import cv2
import numpy as np
from PIL import Image

from catalog import DATA_DIR, sync_all
from cutout import process_cell
from layer3_emote_filter import EmoteFilter
from layer3_grid_batch import assemble_grid, build_grid_template, choose_grid_dim, expand_bbox
from layer3_prompt import CLASSIFICATION_JSON, build_grid_prompt, resolve_outfit_bbox
from layer3_run import call_image_edit, sync_mirrored_outputs
from vilao_gen import load_env

FLASH_MODEL = "bh5/gemini-3.1-flash-lite-image"
GPT_MODEL = "reli/gpt-image-2"
EMOTE_FILTER = EmoteFilter()
SHEET_LOCK = threading.Lock()
MANIFEST_LOCK = threading.Lock()


def build_subbase_prompt(d: dict[str, Any], outfit: str, slot_idx: int, is_gpt: bool) -> str:
    """Build clean sensual/pin-up (or elder_warm) SUB_BASE edit prompt from character.json data fields."""
    name = d["name"]
    age = d.get("age", "Adult")
    sp = d["subBaseSet"][str(slot_idx)]
    ocfg = d.get("outfits", {}).get(outfit, {})
    acc_txt = (ocfg.get("accessories", "") + " " + d.get("designSpec", {}).get("bodyAndFace", "")).lower()

    vibe_line = (
        "a warm, dignified, non-sexualized elder portrait variant"
        if age.lower() == "elder"
        else "a sensual, alluring Oho Davi Korean anime pin-up bust portrait variant"
    )
    costume_line = (
        f"- Costume/appearance change: {sp['costumeOverride']}."
        if sp.get("costumeOverride")
        else "- Keep her EXACT current outfit, colors, neckline style, and accessories from the input image 100% consistent (only adapt naturally to the new pose/prop)."
    )
    glasses_line = ""
    if "glass" in acc_txt or d["id"] in ("faye", "maru", "claire", "blair", "flor"):
        if "glasses" not in sp.get("hairAndProp", "").lower() and "glasses" not in sp.get("costumeOverride", "").lower():
            glasses_line = "\n- CRITICAL GLASSES LOCK: If the input character wears glasses (even thin wire/pink oval frames), KEEP HER GLASSES 100% VISIBLE AND INTACT."

    bg_rule = (
        "- Keep the background 100% transparent (clean alpha cutout, zero background objects or drop shadows)."
        if is_gpt
        else "- Keep the background 100% FLAT SOLID PURE #00FF00 NEON GREEN with zero shadows, gradients, or extra background objects."
    )

    return (
        f"Edit the input portrait of {name} (a 128x128 Korean anime pixel art bust portrait in Oho Davi style enlarged 8x) "
        f"into {vibe_line} ({sp['label']}):\n"
        f"- Body pose: {sp['bodyPose']}.\n"
        f"- Hand pose: {sp['handPose']}.\n"
        f"- Hair & prop details: {sp['hairAndProp']}.\n"
        f"{costume_line}\n"
        f"- Facial expression: {sp['expression']}.\n"
        f"- Aesthetic framing: {sp['sensualFraming']}.\n\n"
        f"STRICT PIXEL-ART RULES:\n"
        f"- Keep the EXACT SAME 128x128 native low-resolution Oho Davi Korean anime pixel art style (crisp chunky pixel blocks, warm harmonized colored outlines, zero smooth HD lines, zero anti-aliasing, zero blur).\n"
        f"- Keep {name}'s exact facial identity, hair color, skin shading style, bust framing, and bottom-edge crop 100% faithful to the input image.{glasses_line}\n"
        f"{bg_rule}"
    )


def call_subbase_api(
    master_path: Path,
    prompt: str,
    raw_path: Path,
    model_id: str,
    max_retries: int = 4,
    timeout_s: int = 180,
) -> tuple[bool, float, str]:
    is_gpt = model_id == GPT_MODEL
    ref_path = raw_path.parent / f"{raw_path.stem}_ref.png"
    im = Image.open(master_path).convert("RGBA")
    if is_gpt:
        big = im.resize((1024, 1024), Image.Resampling.NEAREST)
    else:
        bg = Image.new("RGBA", (128, 128), (0, 255, 0, 255))
        bg.alpha_composite(im)
        big = bg.convert("RGB").resize((1024, 1024), Image.Resampling.NEAREST)
    ref_path.parent.mkdir(parents=True, exist_ok=True)
    big.save(ref_path, format="PNG")

    base_url, api_key = load_env()
    cmd = [
        "curl", "-sS", "--max-time", str(timeout_s),
        "-X", "POST", f"{base_url}/images/edits",
        "-H", f"Authorization: Bearer {api_key}",
        "--form-string", f"model={model_id}",
        "--form-string", "size=1024x1024",
        "--form-string", "output_format=png",
        "--form-string", f"prompt={prompt}",
        "-F", f"image=@{ref_path}",
    ]
    if is_gpt:
        cmd.extend(["--form-string", "background=transparent"])

    t0 = time.time()
    last_err = ""
    for attempt in range(1, max_retries + 1):
        try:
            res = subprocess.run(cmd, capture_output=True, text=True, timeout=timeout_s + 20)
        except subprocess.TimeoutExpired:
            last_err = f"timeout {timeout_s}s (attempt {attempt})"
            time.sleep(6 * attempt)
            continue
        if res.returncode != 0:
            last_err = f"curl exit {res.returncode}: {res.stderr[:200]}"
            time.sleep(6 * attempt)
            continue
        try:
            resp = json.loads(res.stdout)
        except json.JSONDecodeError:
            last_err = f"non-json: {res.stdout[:200]}"
            time.sleep(6 * attempt)
            continue
        if "data" not in resp or not resp["data"]:
            last_err = f"api err: {res.stdout[:240]}"
            low = res.stdout.lower()
            if any(k in low for k in ("overload", "rate", "unavailable", "timeout", "502", "503", "504", "429", "busy", "internal")):
                time.sleep(8 * attempt)
                continue
            return False, time.time() - t0, last_err

        item = resp["data"][0]
        if item.get("b64_json"):
            raw_path.write_bytes(base64.b64decode(item["b64_json"]))
            return True, time.time() - t0, "ok (b64)"
        if item.get("url"):
            dl = subprocess.run(
                ["curl", "-sSL", "--max-time", "60", "-A", "Mozilla/5.0", "-o", str(raw_path), item["url"]],
                capture_output=True,
                text=True,
            )
            if dl.returncode == 0 and raw_path.is_file() and raw_path.stat().st_size > 1000:
                return True, time.time() - t0, "ok (url)"
            last_err = f"url dl failed: {dl.stderr[:160]}"
            time.sleep(4 * attempt)
            continue
    return False, time.time() - t0, last_err


def paste_tiles_into_output(
    group: str,
    npc_id: str,
    outfit: str,
    tile_map: dict[int, Image.Image],
    cls_data: dict[str, Any],
) -> None:
    """Thread-safely paste new 128x128 tiles (+ any intra-sheet COPY_EXACT children) into output/<outfit>.png."""
    sid = f"{group}/{npc_id}:{outfit}"
    sdata = cls_data["sheets"].get(sid)
    if not sdata:
        return
    npc_dir = DATA_DIR / group / npc_id
    orig_path = npc_dir / "original" / f"{outfit}.png"
    out_path = npc_dir / "output" / f"{outfit}.png"
    if not orig_path.is_file():
        return

    with SHEET_LOCK:
        with Image.open(orig_path) as oim:
            cols = max(1, oim.width // 64)
            rows = max(1, oim.height // 64)
        if out_path.is_file():
            sheet = Image.open(out_path).convert("RGBA")
            if sheet.size != (cols * 128, rows * 128):
                sheet = Image.new("RGBA", (cols * 128, rows * 128), (0, 0, 0, 0))
        else:
            sheet = Image.new("RGBA", (cols * 128, rows * 128), (0, 0, 0, 0))
            master_p = npc_dir / "designs" / f"{outfit}.png"
            if master_p.is_file():
                mim = Image.open(master_p).convert("RGBA")
                for k_str, sl in sdata["slots"].items():
                    if sl["final_class"] == "BASE_MASTER":
                        idx = int(k_str)
                        sheet.paste(mim, ((idx % cols) * 128, (idx // cols) * 128))

        for idx, im in tile_map.items():
            if 0 <= idx < cols * rows:
                sheet.paste(im.convert("RGBA"), ((idx % cols) * 128, (idx // cols) * 128))

        # Propagate intra-sheet COPY_EXACT children whose parent is in tile_map
        for k_str, sl in sdata["slots"].items():
            if sl["final_class"] == "COPY_EXACT":
                parent = sl.get("parent_slot")
                if parent is not None and int(parent) in tile_map:
                    c_idx = int(k_str)
                    if 0 <= c_idx < cols * rows:
                        sheet.paste(tile_map[int(parent)].convert("RGBA"), ((c_idx % cols) * 128, (c_idx // cols) * 128))

        out_path.parent.mkdir(parents=True, exist_ok=True)
        tmp_path = out_path.with_suffix(".tmp.png")
        sheet.save(tmp_path, format="PNG")
        tmp_path.replace(out_path)


def track_subbase_bbox(master_path: Path, subbase_path: Path, base_bbox: list[int], max_shift: int = 10) -> list[int]:
    """Track slight (±10px) head shift between Master L2 and generated SUB_BASE via NCC template match."""
    x0, y0, w, h = base_bbox
    m_im = np.array(Image.open(master_path).convert("RGB"))
    s_im = np.array(Image.open(subbase_path).convert("RGB"))
    tpl = cv2.cvtColor(m_im[y0 : y0 + h, x0 : x0 + w], cv2.COLOR_RGB2GRAY)
    sx0, sy0 = max(0, x0 - max_shift), max(0, y0 - max_shift)
    sx1, sy1 = min(128, x0 + w + max_shift), min(128, y0 + h + max_shift)
    search = cv2.cvtColor(s_im[sy0:sy1, sx0:sx1], cv2.COLOR_RGB2GRAY)
    if search.shape[0] < h or search.shape[1] < w:
        return list(base_bbox)
    res = cv2.matchTemplate(search, tpl, cv2.TM_CCOEFF_NORMED)
    _, max_val, _, max_loc = cv2.minMaxLoc(res)
    if max_val < 0.35:
        return list(base_bbox)
    nx = sx0 + max_loc[0]
    ny = sy0 + max_loc[1]
    return [int(nx), int(ny), int(w), int(h)]


def seed_approved_samples(out_root: Path) -> int:
    """Seed Wave 2A cache with our 10 already-approved 10/10 SUB_BASE samples (saves 510 cr!)."""
    seeds = [
        ("portrait-gallery/qa/layer3_subbase_test/easy_jodi_s1/result_128.png", "vanilla_jodi_default_s001.png"),
        ("portrait-gallery/qa/layer3_subbase_test/medium_prop_leah_s8/result_128.png", "vanilla_leah_default_s008.png"),
        ("portrait-gallery/qa/layer3_subbase_test/medium_mud_haley_s9/result_128.png", "vanilla_haley_default_s009.png"),
        ("portrait-gallery/qa/layer3_subbase_test/hard_cosplay_sophia_s14/result_128.png", "sve_sophia_default_s014.png"),
        ("portrait-gallery/qa/layer3_subbase_6sample/easy_1_olivia_s1/result_128.png", "sve_olivia_default_s001.png"),
        ("portrait-gallery/qa/layer3_subbase_6sample/easy_2_maru_s4/result_128.png", "vanilla_maru_default_s004.png"),
        ("portrait-gallery/qa/layer3_subbase_6sample/med_1_corine_s7/result_128.png", "rsv_corine_default_s007.png"),
        ("portrait-gallery/qa/layer3_subbase_6sample/med_2_aideen_s3/result_128.png", "east_scarp_aideen_default_s003.png"),
        ("portrait-gallery/qa/layer3_subbase_6sample/hard_1_ysabelle_s8/result_128.png", "rsv_ysabelle_default_s008.png"),
        ("portrait-gallery/qa/layer3_subbase_6sample/hard_2_belinda_s8/result_128.png", "rsv_belinda_default_s008.png"),
    ]
    sb_dir = out_root / "subbases"
    sb_dir.mkdir(parents=True, exist_ok=True)
    n = 0
    for src_s, dst_name in seeds:
        src = Path(src_s)
        dst = sb_dir / dst_name
        if src.is_file() and not dst.is_file():
            shutil.copy2(src, dst)
            n += 1
    return n


def run_stage_2a_one(
    task: tuple[str, str, str, int],
    out_root: Path,
    cls_data: dict[str, Any],
    force: bool = False,
) -> dict[str, Any]:
    group, npc_id, outfit, slot_idx = task
    sid = f"{group}/{npc_id}:{outfit}"
    cfile = DATA_DIR / group / npc_id / "character.json"
    d = json.loads(cfile.read_text(encoding="utf-8"))
    master_p = DATA_DIR / group / npc_id / "designs" / f"{outfit}.png"
    if not master_p.is_file():
        return {"key": f"{sid}#s{slot_idx}", "ok": False, "error": f"missing master {master_p}"}

    sp = d["subBaseSet"][str(slot_idx)]
    model_id = sp["model"]
    is_gpt = model_id == GPT_MODEL

    sb_dir = out_root / "subbases"
    raw_dir = out_root / "subbases_raw"
    sb_dir.mkdir(parents=True, exist_ok=True)
    raw_dir.mkdir(parents=True, exist_ok=True)

    tag = f"{group}_{npc_id}_{outfit}_s{slot_idx:03d}"
    out_128 = sb_dir / f"{tag}.png"
    raw_p = raw_dir / f"{tag}_raw.png"

    if out_128.is_file() and out_128.stat().st_size > 500 and not force:
        ok, elapsed, msg = True, 0.0, "cached"
    else:
        prompt = build_subbase_prompt(d, outfit, slot_idx, is_gpt=is_gpt)
        (raw_dir / f"{tag}_prompt.txt").write_text(prompt, encoding="utf-8")
        ok, elapsed, msg = call_subbase_api(master_p, prompt, raw_p, model_id=model_id)
        if not ok:
            return {"key": f"{sid}#s{slot_idx}", "model": model_id, "ok": False, "error": msg}
        with Image.open(raw_p) as rim:
            rgba = np.array(rim.convert("RGBA"))
        tile_128 = process_cell(rgba, tile_size=128, chroma="auto" if is_gpt else "green")
        tile_128.save(out_128, format="PNG")

    paste_tiles_into_output(group, npc_id, outfit, {slot_idx: Image.open(out_128).convert("RGBA")}, cls_data)
    return {
        "key": f"{sid}#s{slot_idx}",
        "tier": sp["tier"],
        "model": model_id,
        "ok": True,
        "elapsed_s": round(elapsed, 1),
        "msg": msg,
        "out_128": str(out_128),
    }


def run_stage_2b_one(
    task: tuple[str, str, str, int, list[int]],
    out_root: Path,
    cls_data: dict[str, Any],
    pad_px: int = 2,
    gutter: int = 12,
    force: bool = False,
) -> dict[str, Any]:
    group, npc_id, outfit, parent_slot, child_slots = task
    sid = f"{group}/{npc_id}:{outfit}"
    cfile = DATA_DIR / group / npc_id / "character.json"
    d = json.loads(cfile.read_text(encoding="utf-8"))
    master_l2 = DATA_DIR / group / npc_id / "designs" / f"{outfit}.png"
    base_bbox = resolve_outfit_bbox(d, outfit)
    if not base_bbox:
        return {"key": f"{sid}#p{parent_slot}", "ok": False, "error": "missing faceBbox"}

    # Locate parent SUB_BASE image (either generated in Stage 2A or matched Layer 2!)
    sdata = cls_data["sheets"][sid]
    parent_sl = sdata["slots"].get(str(parent_slot), {})
    matched_l2 = parent_sl.get("matched_layer2") or parent_sl.get("layer2_match") or parent_sl.get("matched_outfit")
    if matched_l2:
        parent_img = DATA_DIR / group / npc_id / "designs" / f"{matched_l2}.png"
        parent_bbox = resolve_outfit_bbox(d, matched_l2) or base_bbox
    else:
        parent_img = out_root / "subbases" / f"{group}_{npc_id}_{outfit}_s{parent_slot:03d}.png"
        if not parent_img.is_file():
            return {"key": f"{sid}#p{parent_slot}", "ok": False, "error": f"missing parent subbase {parent_img}"}
        reviewed_bboxes = d["outfits"].get(outfit, {}).get("subBaseFaceBboxes", {})
        reviewed = reviewed_bboxes.get(str(parent_slot))
        if reviewed and hashlib.sha256(parent_img.read_bytes()).hexdigest() == reviewed["sha256"]:
            parent_bbox = reviewed["bbox"]
        else:
            parent_bbox = track_subbase_bbox(master_l2, parent_img, base_bbox, max_shift=10)

    padded_bbox = list(expand_bbox(tuple(parent_bbox), pad_px))
    es_slots = d["expressionSet"]["slots"]
    bdir = out_root / "face_on_subbase" / f"{group}_{npc_id}_{outfit}_p{parent_slot:03d}"
    bdir.mkdir(parents=True, exist_ok=True)

    # Split into chunks of <= 16 slots
    tile_map: dict[int, Image.Image] = {}
    batch_stats = []
    for b_idx, start in enumerate(range(0, len(child_slots), 16), start=1):
        chunk = child_slots[start : start + 16]
        g = choose_grid_dim(len(chunk))
        tag = f"{npc_id}_{outfit}_p{parent_slot}_b{b_idx}"
        tpl_p = bdir / f"{tag}_template.png"
        raw_p = bdir / f"{tag}_raw.png"

        meta = build_grid_template(parent_img, tuple(padded_bbox), len(chunk), tpl_p, grid_dim=g, gutter=gutter, pad_px=0)
        prompt = build_grid_prompt(group, npc_id, outfit, tpl_p, chunk, g, padded_bbox, meta["scale"])
        (bdir / f"{tag}_prompt.txt").write_text(prompt, encoding="utf-8")

        if raw_p.is_file() and raw_p.stat().st_size > 5000 and not force:
            ok, elapsed, msg = True, 0.0, "cached"
        else:
            ok, elapsed, msg = call_image_edit(tpl_p, prompt, raw_p, model_id=FLASH_MODEL)
        if not ok:
            return {"key": f"{sid}#p{parent_slot}", "ok": False, "error": msg}

        slot_labels = [(s, es_slots.get(str(s), {}).get("label", f"Expression s{s}")) for s in chunk]
        qa = assemble_grid(parent_img, tuple(padded_bbox), raw_p, g, slot_labels, bdir, tag, gutter=gutter, pad_px=0)
        if qa.get("unused_black_max", 0.0) > 25.0 and msg != "cached":
            ok2, el2, msg2 = call_image_edit(tpl_p, prompt, raw_p, model_id=FLASH_MODEL)
            if ok2:
                elapsed += el2
                msg = f"{msg2} (retried)"
                qa = assemble_grid(parent_img, tuple(padded_bbox), raw_p, g, slot_labels, bdir, tag, gutter=gutter, pad_px=0)

        for s in chunk:
            fp = bdir / "frames" / f"{s:03d}.png"
            if fp.is_file():
                im = Image.open(fp).convert("RGBA")
                note = sdata["slots"][str(s)].get("note", "")
                if note and any(w in note.lower() for w in ("anger vein", "exclamation", "shock lines", "annoyance", "heart", "sparkle", "steam", "music", "zzz", "sweat")):
                    im = EMOTE_FILTER.apply_by_note(im, tuple(parent_bbox), note)
                tile_map[s] = im
        batch_stats.append({"batch": b_idx, "slots": len(chunk), "elapsed_s": round(elapsed, 1), "unused_black_max": qa.get("unused_black_max", 0.0)})

    paste_tiles_into_output(group, npc_id, outfit, tile_map, cls_data)
    return {
        "key": f"{sid}#p{parent_slot}",
        "ok": True,
        "parent_bbox": parent_bbox,
        "slots_done": len(tile_map),
        "batches": batch_stats,
    }


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("--out-dir", type=Path, default=Path("portrait-gallery/qa/layer3_wave2"))
    p.add_argument("--workers", type=int, default=16)
    p.add_argument("--sync-every", type=int, default=20)
    p.add_argument("--force", action="store_true")
    args = p.parse_args()

    cls_data = json.loads(CLASSIFICATION_JSON.read_text(encoding="utf-8"))
    args.out_dir.mkdir(parents=True, exist_ok=True)
    seeded = seed_approved_samples(args.out_dir)
    print(f"Seeded {seeded} pre-approved 10/10 SUB_BASE samples into {args.out_dir}/subbases", flush=True)

    # Collect Stage 2A (319 SUB_BASE) & Stage 2B (143 FACE_ON_SUB_BASE parent groups)
    tasks_2a: list[tuple[str, str, str, int]] = []
    fsub_groups: dict[tuple[str, str, str, int], list[int]] = defaultdict(list)

    for sid, sdata in sorted(cls_data["sheets"].items()):
        if all(sl["final_class"] == "COPY_EXACT" for sl in sdata["slots"].values()):
            continue
        gp, outfit = sid.split(":", 1)
        group, npc_id = gp.split("/", 1)
        for k_str, sl in sorted(sdata["slots"].items(), key=lambda x: int(x[0])):
            idx = int(k_str)
            fc = sl["final_class"]
            if fc == "SUB_BASE":
                if not (sl.get("matched_layer2") or sl.get("layer2_match") or sl.get("matched_outfit")):
                    tasks_2a.append((group, npc_id, outfit, idx))
            elif fc == "FACE_ON_SUB_BASE":
                parent = sl.get("parent_slot")
                if parent is not None:
                    fsub_groups[(group, npc_id, outfit, int(parent))].append(idx)

    tasks_2b = [(g, n, o, p_slot, sorted(c_slots)) for (g, n, o, p_slot), c_slots in sorted(fsub_groups.items())]

    print(f"=== WAVE 2A: {len(tasks_2a)} SUB_BASE portraits | workers={args.workers} ===", flush=True)
    t0 = time.time()
    res_2a, ok_2a, fail_2a = [], 0, 0
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as ex:
        futs = {ex.submit(run_stage_2a_one, t, args.out_dir, cls_data, args.force): t for t in tasks_2a}
        for i, fut in enumerate(concurrent.futures.as_completed(futs), start=1):
            r = fut.result()
            res_2a.append(r)
            if r.get("ok"):
                ok_2a += 1
            else:
                fail_2a += 1
            st = f"OK ({r.get('msg')})" if r.get("ok") else f"FAIL ({r.get('error')})"
            print(f"[2A {i:3d}/{len(tasks_2a)}] ({time.time()-t0:6.1f}s) {r['key']:42s} -> {st}", flush=True)
            if i % args.sync_every == 0:
                with MANIFEST_LOCK, SHEET_LOCK:
                    mc = sync_mirrored_outputs()
                    sync_all()
                    print(f"  [LIVE WEB SYNC 2A] mirrored={mc} | ok={ok_2a} fail={fail_2a}", flush=True)

    with MANIFEST_LOCK, SHEET_LOCK:
        sync_mirrored_outputs()
        sync_all()

    print(f"\n=== WAVE 2B: {len(tasks_2b)} FACE_ON_SUB_BASE groups | workers={args.workers} ===", flush=True)
    t1 = time.time()
    res_2b, ok_2b, fail_2b = [], 0, 0
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as ex:
        futs = {ex.submit(run_stage_2b_one, t, args.out_dir, cls_data, 2, 12, args.force): t for t in tasks_2b}
        for i, fut in enumerate(concurrent.futures.as_completed(futs), start=1):
            r = fut.result()
            res_2b.append(r)
            if r.get("ok"):
                ok_2b += 1
            else:
                fail_2b += 1
            st = f"OK ({r.get('slots_done')} slots)" if r.get("ok") else f"FAIL ({r.get('error')})"
            print(f"[2B {i:3d}/{len(tasks_2b)}] ({time.time()-t1:6.1f}s) {r['key']:42s} -> {st}", flush=True)
            if i % args.sync_every == 0:
                with MANIFEST_LOCK, SHEET_LOCK:
                    mc = sync_mirrored_outputs()
                    sync_all()
                    print(f"  [LIVE WEB SYNC 2B] mirrored={mc} | ok={ok_2b} fail={fail_2b}", flush=True)

    with MANIFEST_LOCK, SHEET_LOCK:
        mc = sync_mirrored_outputs()
        sync_all()

    summary = {
        "wave_2a": {"total": len(tasks_2a), "ok": ok_2a, "fail": fail_2a, "results": res_2a},
        "wave_2b": {"total": len(tasks_2b), "ok": ok_2b, "fail": fail_2b, "results": res_2b},
        "total_elapsed_s": round(time.time() - t0, 1),
    }
    sp_out = args.out_dir / "wave2_summary.json"
    sp_out.write_text(json.dumps(summary, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"\n=== WAVE 2 COMPLETE in {time.time()-t0:.1f}s | 2A: {ok_2a}/{len(tasks_2a)} | 2B: {ok_2b}/{len(tasks_2b)} | mirrored={mc} ===", flush=True)


if __name__ == "__main__":
    main()
