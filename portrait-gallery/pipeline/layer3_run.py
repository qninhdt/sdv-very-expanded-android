#!/usr/bin/env python3
"""Production Layer 3 Wave 1 Runner (bh5/gemini-3.1-flash-lite-image @ 20 credits/call).

- Runs tight-bbox + 12px black gutter + +2px padding grid batches.
- Automatically applies pixel-art EmoteFilter to all FACE_PLUS_EMOTE slots.
- Assembles final 128x128-per-tile sprite sheets directly to:
    portrait-gallery/data/<group>/<npc>/output/<outfit>.png
- Copies mirrored sheets (mirrorOf) and periodically syncs manifest.json so
  progress is immediately visible live in the portrait-gallery web UI.
"""

from __future__ import annotations

import argparse
import base64
import concurrent.futures
import json
import shutil
import subprocess
import threading
import time
from pathlib import Path
from typing import Any

from PIL import Image

from catalog import sync_all
from layer3_emote_filter import EmoteFilter
from layer3_grid_batch import assemble_grid, build_grid_template, expand_bbox
from layer3_prompt import (
    CLASSIFICATION_JSON,
    DATA_DIR,
    GROUPS,
    build_grid_prompt,
    get_sheet_face_batches,
    resolve_outfit_bbox,
)
from vilao_gen import load_env

DEFAULT_MODEL = "bh5/gemini-3.1-flash-lite-image"
MANIFEST_LOCK = threading.Lock()
EMOTE_FILTER = EmoteFilter()


def call_image_edit(
    template_path: Path,
    prompt: str,
    out_raw_path: Path,
    model_id: str = DEFAULT_MODEL,
    max_retries: int = 4,
    timeout_s: int = 180,
) -> tuple[bool, float, str]:
    """Call vilao.ai /images/edits using --form-string (safe for semicolons) and download result."""
    base_url, api_key = load_env()
    cmd = [
        "curl", "-sS", "--max-time", str(timeout_s),
        "-X", "POST", f"{base_url}/images/edits",
        "-H", f"Authorization: Bearer {api_key}",
        "--form-string", f"model={model_id}",
        "--form-string", "size=1024x1024",
        "--form-string", "output_format=png",
        "--form-string", f"prompt={prompt}",
        "-F", f"image=@{template_path}",
    ]

    t0 = time.time()
    last_err = ""
    for attempt in range(1, max_retries + 1):
        try:
            res = subprocess.run(cmd, capture_output=True, text=True, timeout=timeout_s + 20)
        except subprocess.TimeoutExpired:
            last_err = f"timeout after {timeout_s}s (attempt {attempt})"
            time.sleep(6 * attempt)
            continue

        if res.returncode != 0:
            last_err = f"curl exit {res.returncode}: {res.stderr[:220]}"
            time.sleep(6 * attempt)
            continue

        try:
            resp = json.loads(res.stdout)
        except json.JSONDecodeError:
            last_err = f"non-json response: {res.stdout[:240]}"
            time.sleep(6 * attempt)
            continue

        if "data" not in resp or not resp["data"]:
            last_err = f"api error: {res.stdout[:260]}"
            low = res.stdout.lower()
            if any(k in low for k in ("overload", "rate", "unavailable", "timeout", "502", "503", "504", "429", "busy", "internal")):
                time.sleep(8 * attempt)
                continue
            return False, time.time() - t0, last_err

        item = resp["data"][0]
        out_raw_path.parent.mkdir(parents=True, exist_ok=True)
        if item.get("b64_json"):
            out_raw_path.write_bytes(base64.b64decode(item["b64_json"]))
            return True, time.time() - t0, "ok (b64)"
        if item.get("url"):
            dl = subprocess.run(
                ["curl", "-sSL", "--max-time", "60", "-A", "Mozilla/5.0", "-o", str(out_raw_path), item["url"]],
                capture_output=True,
                text=True,
            )
            if dl.returncode == 0 and out_raw_path.is_file() and out_raw_path.stat().st_size > 1000:
                return True, time.time() - t0, "ok (url)"
            last_err = f"url download failed: {dl.stderr[:180]}"
            time.sleep(4 * attempt)
            continue
        last_err = f"missing b64_json/url in item: {str(item)[:180]}"
    return False, time.time() - t0, last_err


def assemble_sheet_png(
    group: str,
    npc_id: str,
    outfit: str,
    base_bbox: list[int],
    frames_dir: Path,
    cls_data: dict[str, Any],
) -> Path | None:
    """Assemble final 128x128-per-tile portrait sheet -> data/<group>/<npc>/output/<outfit>.png."""
    sid = f"{group}/{npc_id}:{outfit}"
    sdata = cls_data["sheets"].get(sid)
    if not sdata:
        return None

    npc_dir = DATA_DIR / group / npc_id
    orig_path = npc_dir / "original" / f"{outfit}.png"
    master_path = npc_dir / "designs" / f"{outfit}.png"
    if not orig_path.is_file() or not master_path.is_file():
        return None

    with Image.open(orig_path) as oim:
        ow, oh = oim.size
    cols = max(1, ow // 64)
    rows = max(1, oh // 64)

    master_im = Image.open(master_path).convert("RGBA")
    tiles: dict[int, Image.Image] = {}

    slots_dict = sdata["slots"]
    # Pass 1: BASE_MASTER, FACE_PURE, FACE_PLUS_EMOTE (+ EmoteFilter), SUB_BASE with matched_layer2
    for k_str, sl in slots_dict.items():
        idx = int(k_str)
        fc = sl["final_class"]
        if fc == "BASE_MASTER":
            tiles[idx] = master_im.copy()
        elif fc == "FACE_PURE":
            fp = frames_dir / f"{idx:03d}.png"
            if fp.is_file():
                tiles[idx] = Image.open(fp).convert("RGBA")
        elif fc == "FACE_PLUS_EMOTE":
            fp = frames_dir / f"{idx:03d}.png"
            if fp.is_file():
                base_fr = Image.open(fp).convert("RGBA")
                note = sl.get("note", "")
                tiles[idx] = EMOTE_FILTER.apply_by_note(base_fr, tuple(base_bbox), note) if note else base_fr
        elif fc == "SUB_BASE":
            matched = sl.get("matched_layer2") or sl.get("layer2_match") or sl.get("matched_outfit")
            if matched:
                mp = npc_dir / "designs" / f"{matched}.png"
                if mp.is_file():
                    tiles[idx] = Image.open(mp).convert("RGBA")

    # Pass 2: intra-sheet COPY_EXACT duplicates
    for k_str, sl in slots_dict.items():
        idx = int(k_str)
        if sl["final_class"] == "COPY_EXACT" and idx not in tiles:
            parent = sl.get("parent_slot")
            if parent is not None and int(parent) in tiles:
                tiles[idx] = tiles[int(parent)].copy()

    sheet = Image.new("RGBA", (cols * 128, rows * 128), (0, 0, 0, 0))
    for idx, tile in tiles.items():
        if 0 <= idx < cols * rows:
            c = idx % cols
            r = idx // cols
            sheet.paste(tile, (c * 128, r * 128))

    out_path = npc_dir / "output" / f"{outfit}.png"
    out_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_path, format="PNG")
    return out_path


def sync_mirrored_outputs() -> int:
    """Copy assembled output/<mirrorOf>.png -> output/<outfit>.png for mirrored outfits."""
    copied = 0
    for g in GROUPS:
        gdir = DATA_DIR / g
        if not gdir.is_dir():
            continue
        for nd in sorted(gdir.iterdir()):
            cf = nd / "character.json"
            if not cf.is_file():
                continue
            d = json.loads(cf.read_text(encoding="utf-8"))
            out_dir = nd / "output"
            for outfit, ocfg in d.get("outfits", {}).items():
                mirror = ocfg.get("mirrorOf")
                if not mirror:
                    continue
                src = out_dir / f"{mirror}.png"
                dst = out_dir / f"{outfit}.png"
                if src.is_file() and (not dst.is_file() or src.stat().st_mtime > dst.stat().st_mtime):
                    out_dir.mkdir(parents=True, exist_ok=True)
                    shutil.copy2(src, dst)
                    copied += 1
    return copied


def run_sheet(
    group: str,
    npc_id: str,
    outfit: str,
    out_root: Path,
    cls_data: dict[str, Any],
    model_id: str = DEFAULT_MODEL,
    pad_px: int = 2,
    gutter: int = 12,
    force: bool = False,
    write_output: bool = True,
) -> dict[str, Any]:
    sid = f"{group}/{npc_id}:{outfit}"
    cfile = DATA_DIR / group / npc_id / "character.json"
    d = json.loads(cfile.read_text(encoding="utf-8"))
    master_path = DATA_DIR / group / npc_id / "designs" / f"{outfit}.png"
    if not master_path.is_file():
        return {"sheet": sid, "ok": False, "error": f"missing master {master_path}"}

    base_bbox = resolve_outfit_bbox(d, outfit)
    if not base_bbox:
        return {"sheet": sid, "ok": False, "error": "missing faceBbox"}

    batches = get_sheet_face_batches(group, npc_id, outfit, cls_data)
    if not batches:
        return {"sheet": sid, "ok": True, "skipped": True, "reason": "no FACE slots"}

    padded_bbox = list(expand_bbox(tuple(base_bbox), pad_px))
    es_slots = d["expressionSet"]["slots"]
    sheet_dir = out_root / f"{group}_{npc_id}_{outfit}"
    sheet_dir.mkdir(parents=True, exist_ok=True)

    batch_results = []
    for b in batches:
        b_idx = b["batch_index"]
        g = b["grid_dim"]
        slots = b["slots"]
        tag = f"{npc_id}_{outfit}" if b["total_batches"] == 1 else f"{npc_id}_{outfit}_b{b_idx}"

        tpl_path = sheet_dir / f"{tag}_template.png"
        raw_path = sheet_dir / f"{tag}_raw.png"
        prompt_path = sheet_dir / f"{tag}_prompt.txt"

        meta = build_grid_template(
            master_path=master_path,
            bbox=tuple(padded_bbox),
            num_expressions=len(slots),
            out_path=tpl_path,
            grid_dim=g,
            gutter=gutter,
            pad_px=0,
        )
        prompt = build_grid_prompt(
            group=group,
            npc_id=npc_id,
            outfit=outfit,
            template_path=tpl_path,
            slots=slots,
            grid_dim=g,
            bbox=padded_bbox,
            scale=meta["scale"],
        )
        prompt_path.write_text(prompt, encoding="utf-8")

        if raw_path.is_file() and raw_path.stat().st_size > 5000 and not force:
            ok, elapsed, msg = True, 0.0, "cached"
        else:
            ok, elapsed, msg = call_image_edit(tpl_path, prompt, raw_path, model_id=model_id)

        if not ok:
            batch_results.append({
                "batch": b_idx,
                "ok": False,
                "elapsed_s": round(elapsed, 1),
                "error": msg,
            })
            continue

        slot_labels = [(s, es_slots[str(s)]["label"]) for s in slots]
        qa = assemble_grid(
            master_path=master_path,
            bbox=tuple(padded_bbox),
            gen_path=raw_path,
            grid_dim=g,
            slot_labels=slot_labels,
            out_dir=sheet_dir,
            prefix=tag,
            gutter=gutter,
            pad_px=0,
        )
        # Auto-retry once if the model hallucinated into unused black cells
        if qa.get("unused_black_max", 0.0) > 25.0 and msg != "cached":
            print(f"  [AUTO-RETRY] {sid} b{b_idx}: unused_black_max={qa['unused_black_max']} > 25 -> regenerating once", flush=True)
            ok2, el2, msg2 = call_image_edit(tpl_path, prompt, raw_path, model_id=model_id)
            if ok2:
                elapsed += el2
                msg = f"{msg2} (retried)"
                qa = assemble_grid(
                    master_path=master_path,
                    bbox=tuple(padded_bbox),
                    gen_path=raw_path,
                    grid_dim=g,
                    slot_labels=slot_labels,
                    out_dir=sheet_dir,
                    prefix=tag,
                    gutter=gutter,
                    pad_px=0,
                )
        batch_results.append({
            "batch": b_idx,
            "grid_dim": g,
            "num_slots": len(slots),
            "ok": True,
            "elapsed_s": round(elapsed, 1),
            "api_msg": msg,
            "qa": qa,
        })

    all_ok = all(r["ok"] for r in batch_results)
    out_sheet_path = None
    if all_ok and write_output:
        out_p = assemble_sheet_png(group, npc_id, outfit, base_bbox, sheet_dir / "frames", cls_data)
        if out_p:
            out_sheet_path = str(out_p)

    return {
        "sheet": sid,
        "ok": all_ok,
        "base_bbox": base_bbox,
        "padded_bbox": padded_bbox,
        "output_sheet": out_sheet_path,
        "batches": batch_results,
    }


def collect_wave1_targets(cls_data: dict[str, Any], groups: tuple[str, ...]) -> list[tuple[str, str, str]]:
    """Collect all unique non-mirrored Wave 1 sheets for the requested mod groups."""
    targets: list[tuple[str, str, str]] = []
    for g in groups:
        gdir = DATA_DIR / g
        if not gdir.is_dir():
            continue
        for nd in sorted(gdir.iterdir()):
            cf = nd / "character.json"
            if not cf.is_file():
                continue
            npc_key = f"{g}/{nd.name}"
            if npc_key == "rsv/raeriyala":
                continue
            for sid, sdata in sorted(cls_data["sheets"].items()):
                if sdata["npc_key"] != npc_key or sdata["outfit"] in ("mask", "freckles"):
                    continue
                if all(sl["final_class"] == "COPY_EXACT" for sl in sdata["slots"].values()):
                    continue
                if get_sheet_face_batches(g, nd.name, sdata["outfit"], cls_data):
                    targets.append((g, nd.name, sdata["outfit"]))
    return targets


def parse_target(t: str) -> tuple[str, str, str]:
    gp, outfit = t.split(":", 1)
    group, npc_id = gp.split("/", 1)
    return group, npc_id, outfit


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("--targets", nargs="+", help="Explicit list of group/npc:outfit")
    p.add_argument("--group", choices=GROUPS, help="Run all Wave 1 sheets for one group")
    p.add_argument("--all", action="store_true", help="Run all 574 Wave 1 sheets across all groups")
    p.add_argument("--out-dir", type=Path, default=Path("portrait-gallery/qa/layer3_wave1"))
    p.add_argument("--model", default=DEFAULT_MODEL)
    p.add_argument("--pad", type=int, default=2)
    p.add_argument("--gutter", type=int, default=12)
    p.add_argument("--workers", type=int, default=8)
    p.add_argument("--sync-every", type=int, default=20, help="Sync manifest.json every N completed sheets")
    p.add_argument("--no-write-output", action="store_true")
    p.add_argument("--force", action="store_true")
    args = p.parse_args()

    cls_data = json.loads(CLASSIFICATION_JSON.read_text(encoding="utf-8"))
    args.out_dir.mkdir(parents=True, exist_ok=True)

    if args.targets:
        parsed = [parse_target(t) for t in args.targets]
    elif args.group:
        parsed = collect_wave1_targets(cls_data, (args.group,))
    elif args.all:
        parsed = collect_wave1_targets(cls_data, GROUPS)
    else:
        raise SystemExit("Provide --targets, --group, or --all")

    print(f"=== LAYER 3 WAVE 1 RUNNER: {len(parsed)} sheets | workers={args.workers} | model={args.model} ===", flush=True)
    results: list[dict[str, Any]] = []
    done_count = 0
    ok_count = 0
    fail_count = 0
    t_start = time.time()

    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as ex:
        futs = {
            ex.submit(
                run_sheet,
                g, n, o, args.out_dir, cls_data,
                args.model, args.pad, args.gutter, args.force, not args.no_write_output,
            ): f"{g}/{n}:{o}"
            for g, n, o in parsed
        }
        for fut in concurrent.futures.as_completed(futs):
            sid = futs[fut]
            try:
                r = fut.result()
            except Exception as exc:
                r = {"sheet": sid, "ok": False, "error": str(exc)}
            results.append(r)
            done_count += 1
            if r.get("ok"):
                ok_count += 1
            else:
                fail_count += 1
            elapsed = time.time() - t_start
            status = "OK" if r.get("ok") else f"FAIL ({r.get('error', 'batch err')})"
            print(f"[{done_count:3d}/{len(parsed)}] ({elapsed:6.1f}s) {sid:36s} -> {status}", flush=True)

            if not args.no_write_output and args.sync_every > 0 and (done_count % args.sync_every == 0):
                with MANIFEST_LOCK:
                    mc = sync_mirrored_outputs()
                    sync_all()
                    print(f"  [LIVE WEB SYNC] mirrored={mc} | manifest.json updated ({ok_count} ok, {fail_count} fail)", flush=True)

    if not args.no_write_output:
        mc = sync_mirrored_outputs()
        sync_all()
        print(f"Final web sync done (mirrored={mc} sheets, manifest.json refreshed).", flush=True)

    summary_path = args.out_dir / "run_summary.json"
    summary_path.write_text(json.dumps({
        "total_sheets": len(parsed),
        "ok": ok_count,
        "fail": fail_count,
        "elapsed_s": round(time.time() - t_start, 1),
        "results": results,
    }, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"Saved summary -> {summary_path} | OK={ok_count} FAIL={fail_count} in {time.time() - t_start:.1f}s", flush=True)


if __name__ == "__main__":
    main()
