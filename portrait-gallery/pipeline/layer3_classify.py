#!/usr/bin/env python3
"""Layer 3 Portrait Slot Classifier (Stage 1: Alignment-Aware CV + Contact Sheets; Stage 2: Manual Review Apply)."""

from __future__ import annotations

import argparse
import hashlib
import json
from collections import defaultdict
from pathlib import Path
from typing import Any

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent.parent
DATA_DIR = ROOT / "data"
QA_DIR = ROOT / "qa" / "layer3_classify"
STAGE1_JSON = DATA_DIR / "layer3_stage1_raw.json"
REVIEWS_JSON = DATA_DIR / "layer3_manual_reviews.json"
FINAL_JSON = DATA_DIR / "layer3_classification.json"
GROUPS = ("vanilla", "sve", "rsv", "east_scarp", "others")

# Face interior bounding box on 64x64 SDV portrait tile (generous for eyes/brows/nose/mouth/cheeks)
FACE_Y0, FACE_Y1 = 12, 47
FACE_X0, FACE_X1 = 12, 52
LOWER_BODY_Y = 46


def raw_vis_diff(t_ref: np.ndarray, t_cur: np.ndarray) -> np.ndarray:
    a_ref = t_ref[..., 3] > 0
    a_cur = t_cur[..., 3] > 0
    return (a_ref != a_cur) | (a_ref & a_cur & np.any(t_ref[..., :3] != t_cur[..., :3], axis=-1))


def shift_tile(tile: np.ndarray, dx: int, dy: int) -> np.ndarray:
    if dx == 0 and dy == 0:
        return tile
    out = np.zeros_like(tile)
    sy0, sy1 = max(0, dy), min(64, 64 + dy)
    sx0, sx1 = max(0, dx), min(64, 64 + dx)
    out[sy0:sy1, sx0:sx1] = tile[sy0 - dy : sy1 - dy, sx0 - dx : sx1 - dx]
    return out


def align_diff(t_ref: np.ndarray, t_cur: np.ndarray) -> dict[str, Any]:
    """Find best integer shift (dx, dy) in [-2..2] minimizing visible pixel diff."""
    a_cur = t_cur[..., 3] > 0
    vd0 = raw_vis_diff(t_ref, t_cur)
    s0 = int(vd0[2:62, 2:62].sum())
    best = (s0, 0, 0, t_ref, vd0)
    if s0 >= 120:
        for dy in range(-2, 3):
            for dx in range(-2, 3):
                if dx == 0 and dy == 0:
                    continue
                sh = shift_tile(t_ref, dx, dy)
                vd = raw_vis_diff(sh, t_cur)
                sc = int(vd[2:62, 2:62].sum())
                if sc < best[0]:
                    best = (sc, dx, dy, sh, vd)

    _, dx, dy, sh, vd = best
    vd = vd.copy()
    if dy > 0:
        vd[:dy, :] = False
    elif dy < 0:
        vd[dy:, :] = False
    if dx > 0:
        vd[:, :dx] = False
    elif dx < 0:
        vd[:, dx:] = False

    a_ref = sh[..., 3] > 0
    union = a_ref | a_cur
    uc = max(1, int(union[2:62, 2:62].sum()))

    added = a_cur & (~a_ref)
    removed = a_ref & (~a_cur)
    if dy > 0:
        added[:dy, :] = False
        removed[:dy, :] = False
    elif dy < 0:
        added[dy:, :] = False
        removed[dy:, :] = False
    if dx > 0:
        added[:, :dx] = False
        removed[:, :dx] = False
    elif dx < 0:
        added[:, dx:] = False
        removed[:, dx:] = False

    face_mask = np.zeros((64, 64), dtype=bool)
    face_mask[FACE_Y0:FACE_Y1, FACE_X0:FACE_X1] = True

    low_union = max(1, int(union[LOWER_BODY_Y:, :].sum()))
    low_px = int(vd[LOWER_BODY_Y:, :].sum())
    low_pct = round(low_px / low_union * 100.0, 2)
    chg_pct = round(int(vd.sum()) / uc * 100.0, 2)
    adiff_pct = round((int(added.sum()) + int(removed.sum())) / uc * 100.0, 2)
    outside_face_px = int((vd & (~face_mask)).sum())
    top_hair_px = int(vd[:FACE_Y0, :].sum())

    # Bounding box of added outside-silhouette pixels (useful for emote icons)
    added_bbox = None
    if added.any():
        ys, xs = np.where(added)
        added_bbox = [int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max())]

    # Coarse spatial signature for safe cross-outfit deduplication (4x4 grid of diff density)
    grid_sig = []
    for gy in range(4):
        for gx in range(4):
            cell = vd[gy * 16 : (gy + 1) * 16, gx * 16 : (gx + 1) * 16]
            c = int(cell.sum())
            grid_sig.append(0 if c < 4 else (1 if c < 25 else 2))

    return {
        "dx": dx,
        "dy": dy,
        "total_diff_px": int(vd.sum()),
        "chg_pct": chg_pct,
        "low_px": low_px,
        "low_pct": low_pct,
        "adiff_pct": adiff_pct,
        "added_px": int(added.sum()),
        "removed_px": int(removed.sum()),
        "outside_face_px": outside_face_px,
        "top_hair_px": top_hair_px,
        "added_bbox": added_bbox,
        "grid_sig": grid_sig,
        "diff_mask": vd,
        "aligned_ref": sh,
    }


def extract_tiles(path: Path) -> tuple[int, int, dict[int, np.ndarray]]:
    with Image.open(path) as im:
        rgba = np.array(im.convert("RGBA"))
    h, w, _ = rgba.shape
    cols, rows = w // 64, h // 64
    tiles: dict[int, np.ndarray] = {}
    for idx in range(cols * rows):
        r, c = divmod(idx, cols)
        t = rgba[r * 64 : (r + 1) * 64, c * 64 : (c + 1) * 64]
        if np.any(t[..., 3] > 0):
            tiles[idx] = t
    return cols, rows, tiles


def coarse_region_bucket(m: dict[str, Any]) -> str:
    low_has = "L" if m["low_pct"] >= 1.5 else "l"
    add_has = "A" if m["added_px"] >= 8 else "a"
    rem_has = "R" if m["removed_px"] >= 8 else "r"
    top_has = "T" if m["top_hair_px"] >= 8 else "t"
    big = "B" if m["chg_pct"] >= 20.0 else ("M" if m["chg_pct"] >= 10.0 else "S")
    return f"{low_has}{add_has}{rem_has}{top_has}_{big}"


def make_strip(t_ref: np.ndarray, t_cur: np.ndarray, diff_mask: np.ndarray, dx: int, dy: int, label_top: str, label_bot: str) -> Image.Image:
    """Render a crisp 3-column comparison strip: [Parent 2x] | [Target 2x] | [Diff Heatmap 2x] = 384x156."""
    scale = 2
    sz = 64 * scale  # 128
    header_h = 28
    w_tot = sz * 3 + 8
    h_tot = sz + header_h

    canvas = Image.new("RGB", (w_tot, h_tot), (28, 28, 34))
    draw = ImageDraw.Draw(canvas)

    # Checkerboard background for transparent tiles
    bg = np.zeros((64, 64, 3), dtype=np.uint8)
    for y in range(64):
        for x in range(64):
            bg[y, x] = (210, 210, 218) if ((x // 4 + y // 4) % 2 == 0) else (188, 188, 198)

    def comp(tile: np.ndarray) -> Image.Image:
        a = tile[..., 3:4].astype(np.float32) / 255.0
        rgb = tile[..., :3].astype(np.float32) * a + bg.astype(np.float32) * (1.0 - a)
        return Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8)).resize((sz, sz), Image.Resampling.NEAREST)

    sh_ref = shift_tile(t_ref, dx, dy)
    im_ref = comp(sh_ref)
    im_cur = comp(t_cur)

    # Diff heatmap: grayscale target + bright red for changed interior, bright cyan for added alpha, yellow for removed alpha
    a_ref = sh_ref[..., 3] > 0
    a_cur = t_cur[..., 3] > 0
    gray = (0.299 * t_cur[..., 0] + 0.587 * t_cur[..., 1] + 0.114 * t_cur[..., 2]).astype(np.float32)
    hm = np.where(a_cur[..., None], np.stack([gray * 0.55] * 3, axis=-1), np.full((64, 64, 3), 40.0))
    # Changed interior RGB = bright red
    interior_diff = diff_mask & a_ref & a_cur
    added_a = diff_mask & a_cur & (~a_ref)
    removed_a = diff_mask & a_ref & (~a_cur)
    hm[interior_diff] = (255, 50, 50)
    hm[added_a] = (0, 240, 255)
    hm[removed_a] = (255, 220, 0)
    # Subtle face-box guide outline
    hm[FACE_Y0, FACE_X0:FACE_X1] = np.clip(hm[FACE_Y0, FACE_X0:FACE_X1] * 0.5 + np.array([0, 120, 0]), 0, 255)
    hm[FACE_Y1, FACE_X0:FACE_X1] = np.clip(hm[FACE_Y1, FACE_X0:FACE_X1] * 0.5 + np.array([0, 120, 0]), 0, 255)
    im_hm = Image.fromarray(hm.astype(np.uint8)).resize((sz, sz), Image.Resampling.NEAREST)

    canvas.paste(im_ref, (0, header_h))
    canvas.paste(im_cur, (sz + 4, header_h))
    canvas.paste(im_hm, (sz * 2 + 8, header_h))

    draw.text((4, 2), label_top, fill=(255, 245, 160))
    draw.text((4, 14), label_bot, fill=(185, 225, 255))
    return canvas


def build_contact_sheets(cases: list[dict[str, Any]], out_dir: Path, per_page: int = 18) -> list[str]:
    out_dir.mkdir(parents=True, exist_ok=True)
    for old in out_dir.glob("page_*.png"):
        old.unlink()

    cols = 3
    rows = (per_page + cols - 1) // cols
    pad = 8
    strip_w, strip_h = 392, 156
    page_paths: list[str] = []

    for p_idx in range(0, len(cases), per_page):
        chunk = cases[p_idx : p_idx + per_page]
        page_num = p_idx // per_page + 1
        actual_rows = (len(chunk) + cols - 1) // cols
        W = cols * strip_w + (cols + 1) * pad
        H = actual_rows * strip_h + (actual_rows + 1) * pad + 26
        board = Image.new("RGB", (W, H), (16, 16, 20))
        draw = ImageDraw.Draw(board)
        draw.text(
            (pad, 6),
            f"Layer 3 Manual Review — Page {page_num} (Cases {chunk[0]['case_id']}..{chunk[-1]['case_id']})  [RED=RGB diff | CYAN=added alpha | YELLOW=removed alpha]",
            fill=(240, 240, 240),
        )
        for i, c in enumerate(chunk):
            r, col = divmod(i, cols)
            x = pad + col * (strip_w + pad)
            y = 26 + pad + r * (strip_h + pad)
            _, _, tiles = extract_tiles(Path(c["rep_orig_path"]))
            t_ref = tiles[c["parent_slot"]]
            t_cur = tiles[c["slot"]]
            m = align_diff(t_ref, t_cur)
            top = f"#{c['case_id']:03d} {c['npc_key']} ({c['rep_outfit']}) s{c['slot']} vs p{c['parent_slot']} [x{c['member_count']}]"
            bot = f"{c['cv_stage1']} | chg={m['chg_pct']}% low={m['low_pct']}% +{m['added_px']}/-{m['removed_px']} out={m['outside_face_px']}"
            strip = make_strip(t_ref, t_cur, m["diff_mask"], m["dx"], m["dy"], top, bot)
            board.paste(strip, (x, y))

        p_path = out_dir / f"page_{page_num:02d}.png"
        board.save(p_path, format="PNG")
        page_paths.append(str(p_path))

    return page_paths


def run_stage1() -> None:
    all_sheets: dict[str, Any] = {}
    stats = defaultdict(int)
    review_groups: dict[tuple, list[dict[str, Any]]] = defaultdict(list)

    for g in GROUPS:
        gdir = DATA_DIR / g
        if not gdir.is_dir():
            continue
        for npc_dir in sorted(gdir.iterdir()):
            if not npc_dir.is_dir() or not (npc_dir / "character.json").is_file():
                continue
            npc_key = f"{g}/{npc_dir.name}"
            odir = npc_dir / "original"
            ddir = npc_dir / "designs"
            if not odir.is_dir():
                continue

            avail_outfits = sorted([p.stem for p in ddir.glob("*.png")]) if ddir.is_dir() else []
            seen_sheet_pair: dict[tuple[str, str], str] = {}

            for op in sorted(odir.glob("*.png")):
                outfit = op.stem
                dp = ddir / op.name
                dh = hashlib.md5(dp.read_bytes()).hexdigest() if dp.is_file() else outfit
                oh = hashlib.md5(op.read_bytes()).hexdigest()
                cols, rows, tiles = extract_tiles(op)
                sheet_id = f"{npc_key}:{outfit}"
                sheet_len = len(tiles)

                if (dh, oh) in seen_sheet_pair:
                    mirror_of = seen_sheet_pair[(dh, oh)]
                    slots_out = {}
                    for idx in sorted(tiles.keys()):
                        slots_out[str(idx)] = {
                            "slot": idx,
                            "cv_stage1": "COPY_MIRROR_SHEET",
                            "final_class": "COPY_EXACT",
                            "sub_type": "COPY_MIRROR_SHEET",
                            "mirror_of_outfit": mirror_of,
                            "parent_slot": idx,
                            "certain": True,
                        }
                        stats["COPY_MIRROR_SHEET"] += 1
                    all_sheets[sheet_id] = {
                        "npc_key": npc_key,
                        "outfit": outfit,
                        "orig_path": str(op),
                        "cols": cols,
                        "rows": rows,
                        "slot_count": sheet_len,
                        "avail_layer2_outfits": avail_outfits,
                        "slots": slots_out,
                    }
                    continue

                seen_sheet_pair[(dh, oh)] = outfit
                if 0 not in tiles:
                    continue

                slots_out: dict[str, Any] = {
                    "0": {
                        "slot": 0,
                        "cv_stage1": "BASE_MASTER",
                        "final_class": "BASE_MASTER",
                        "sub_type": None,
                        "parent_slot": 0,
                        "certain": True,
                    }
                }
                stats["BASE_MASTER"] += 1

                sub_bases = [0]
                tile_hashes: dict[int, str] = {0: hashlib.md5(tiles[0].tobytes()).hexdigest()}

                for idx in sorted(tiles.keys()):
                    if idx == 0:
                        continue
                    tk = tiles[idx]
                    th = hashlib.md5(tk.tobytes()).hexdigest()

                    # Exact byte duplicate of any earlier slot
                    dup_parent = None
                    for prev_i, prev_h in tile_hashes.items():
                        if prev_h == th:
                            dup_parent = prev_i
                            break
                    if dup_parent is not None:
                        slots_out[str(idx)] = {
                            "slot": idx,
                            "cv_stage1": "COPY_DUP_SLOT",
                            "final_class": "COPY_EXACT",
                            "sub_type": "COPY_DUP_SLOT",
                            "parent_slot": dup_parent,
                            "shift": [0, 0],
                            "certain": True,
                        }
                        stats["COPY_DUP_SLOT"] += 1
                        continue
                    tile_hashes[idx] = th

                    # Compare against tile 0 and all sub-bases
                    best_parent = 0
                    best_m = align_diff(tiles[0], tk)
                    if best_m["total_diff_px"] > 0:
                        for sb in sub_bases[1:]:
                            ms = align_diff(tiles[sb], tk)
                            if ms["total_diff_px"] < best_m["total_diff_px"]:
                                best_m = ms
                                best_parent = sb

                    # Strict alignment-aware exact duplicate (0px diff after shift — never swallow 1-2px mouth smiles!)
                    if best_m["total_diff_px"] == 0:
                        slots_out[str(idx)] = {
                            "slot": idx,
                            "cv_stage1": "COPY_DUP_SLOT",
                            "final_class": "COPY_EXACT",
                            "sub_type": "COPY_DUP_SLOT",
                            "parent_slot": best_parent,
                            "shift": [best_m["dx"], best_m["dy"]],
                            "certain": True,
                        }
                        stats["COPY_DUP_SLOT"] += 1
                        continue

                    m = best_m
                    metrics = {
                        "total_diff_px": m["total_diff_px"],
                        "chg_pct": m["chg_pct"],
                        "low_px": m["low_px"],
                        "low_pct": m["low_pct"],
                        "adiff_pct": m["adiff_pct"],
                        "added_px": m["added_px"],
                        "removed_px": m["removed_px"],
                        "outside_face_px": m["outside_face_px"],
                        "top_hair_px": m["top_hair_px"],
                        "added_bbox": m["added_bbox"],
                    }

                    # Ultra-strict mathematical certainty for FACE_PURE / FACE_ON_SUB_BASE
                    if (
                        m["low_pct"] == 0.0
                        and m["added_px"] <= 3
                        and m["removed_px"] <= 3
                        and m["outside_face_px"] <= 8
                        and m["chg_pct"] < 14.0
                    ):
                        cls = "FACE_PURE" if best_parent == 0 else "FACE_ON_SUB_BASE"
                        slots_out[str(idx)] = {
                            "slot": idx,
                            "cv_stage1": f"CERTAIN_{cls}",
                            "final_class": cls,
                            "sub_type": None,
                            "parent_slot": best_parent,
                            "shift": [m["dx"], m["dy"]],
                            "metrics": metrics,
                            "certain": True,
                        }
                        stats[f"CERTAIN_{cls}"] += 1
                        continue

                    # Determine candidate stage1 bucket
                    is_subbase_cand = (
                        m["low_pct"] >= 3.5
                        or m["adiff_pct"] >= 6.0
                        or m["chg_pct"] >= 22.0
                        or (m["removed_px"] >= 12 and m["outside_face_px"] >= 25)
                    )
                    is_emote_cand = (
                        not is_subbase_cand
                        and m["low_pct"] < 0.5
                        and m["removed_px"] <= 5
                        and 4 <= m["added_px"] <= 140
                        and m["chg_pct"] < 18.0
                    )
                    if is_subbase_cand:
                        stage1 = "CAND_SUB_BASE"
                        sub_bases.append(idx)
                    elif is_emote_cand:
                        stage1 = "CAND_EMOTE"
                    else:
                        stage1 = "BORDERLINE"

                    stats[stage1] += 1
                    bucket = coarse_region_bucket(m)
                    group_key = (npc_key, sheet_len, idx, best_parent, stage1, bucket)
                    entry = {
                        "slot": idx,
                        "cv_stage1": stage1,
                        "final_class": None,
                        "sub_type": None,
                        "parent_slot": best_parent,
                        "shift": [m["dx"], m["dy"]],
                        "metrics": metrics,
                        "certain": False,
                        "review_key": "|".join(map(str, group_key)),
                    }
                    slots_out[str(idx)] = entry
                    review_groups[group_key].append({
                        "sheet_id": sheet_id,
                        "npc_key": npc_key,
                        "outfit": outfit,
                        "orig_path": str(op),
                        "slot": idx,
                        "parent_slot": best_parent,
                        "cv_stage1": stage1,
                        "avail_layer2_outfits": avail_outfits,
                        "metrics": metrics,
                    })

                all_sheets[sheet_id] = {
                    "npc_key": npc_key,
                    "outfit": outfit,
                    "orig_path": str(op),
                    "cols": cols,
                    "rows": rows,
                    "slot_count": sheet_len,
                    "avail_layer2_outfits": avail_outfits,
                    "slots": slots_out,
                }

    # Sort review cases cleanly: SUB_BASE first, then EMOTE, then BORDERLINE, sorted by npc/slot
    order_rank = {"CAND_SUB_BASE": 0, "CAND_EMOTE": 1, "BORDERLINE": 2}
    cases: list[dict[str, Any]] = []
    sorted_keys = sorted(review_groups.keys(), key=lambda k: (order_rank.get(k[4], 9), k[0], k[2], k[1]))
    for cid, gk in enumerate(sorted_keys, start=1):
        members = review_groups[gk]
        # Prefer 'default' outfit as visual representative if present
        rep = next((m for m in members if m["outfit"] == "default"), members[0])
        cases.append({
            "case_id": cid,
            "review_key": "|".join(map(str, gk)),
            "npc_key": rep["npc_key"],
            "slot": rep["slot"],
            "parent_slot": rep["parent_slot"],
            "cv_stage1": rep["cv_stage1"],
            "rep_outfit": rep["outfit"],
            "rep_orig_path": rep["orig_path"],
            "member_count": len(members),
            "members": [(m["sheet_id"], m["slot"]) for m in members],
            "avail_layer2_outfits": rep["avail_layer2_outfits"],
            "metrics": rep["metrics"],
        })

    # Attach case_id back onto slots
    rk_to_cid = {c["review_key"]: c["case_id"] for c in cases}
    for sdata in all_sheets.values():
        for sl in sdata["slots"].values():
            if not sl["certain"]:
                sl["case_id"] = rk_to_cid[sl["review_key"]]

    pages = build_contact_sheets(cases, QA_DIR, per_page=18)

    payload = {
        "stats": dict(stats),
        "total_sheets": len(all_sheets),
        "total_slots": sum(stats.values()),
        "unique_review_cases": len(cases),
        "contact_sheet_pages": pages,
        "cases": cases,
        "sheets": all_sheets,
    }
    STAGE1_JSON.write_text(json.dumps(payload, indent=2, ensure_ascii=False), encoding="utf-8")

    print("=== STAGE 1 COMPLETE ===")
    tot = sum(stats.values())
    for k, v in sorted(stats.items()):
        print(f"  {k:26s}: {v:4d} ({v/tot*100:5.1f}%)")
    print(f"Total slots: {tot}")
    print(f"Unique review cases (safe diff-signature deduped): {len(cases)}")
    by_s1 = defaultdict(int)
    for c in cases:
        by_s1[c["cv_stage1"]] += 1
    print(f"  Breakdown of unique review cases: {dict(by_s1)}")
    print(f"Generated {len(pages)} contact sheet PNGs in {QA_DIR}")


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("cmd", choices=("stage1",))
    args = p.parse_args()
    if args.cmd == "stage1":
        run_stage1()


if __name__ == "__main__":
    main()
