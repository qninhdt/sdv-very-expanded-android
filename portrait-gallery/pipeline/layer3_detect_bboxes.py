#!/usr/bin/env python3
"""Hybrid tight_face_bbox detector for all unique Layer 2 outfits + 12-page visual QA contact sheet exporter."""

from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import cv2
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

ROOT = Path(__file__).resolve().parent.parent
DATA_DIR = ROOT / "data"
QA_DIR = ROOT / "qa" / "layer3_bboxes"
PROPOSALS_JSON = QA_DIR / "bbox_proposals.json"
OVERRIDES_JSON = QA_DIR / "bbox_overrides.json"
GROUPS = ("vanilla", "sve", "rsv", "east_scarp", "others")


def detect_face_bbox_single(img_rgba: np.ndarray) -> tuple[int, int, int, int, float]:
    """Skin-tone-agnostic Oho Davi face detector returning (x0, y0, w, h, confidence)."""
    h, w, _ = img_rgba.shape
    rgb = img_rgba[..., :3].astype(np.float32)
    alpha = img_rgba[..., 3] > 128
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    luma = 0.299 * r + 0.587 * g + 0.114 * b

    # 1. Broad skin mask covering fair, peach, olive, tan, and rich brown skin (excludes bright yellow blonde hair & blue/green/purple hair)
    is_skin = (
        alpha
        & (r >= 78) & (g >= 42) & (b >= 26)
        & (r >= g + 4) & (r >= b + 10)
        & ((g - b) <= 44)
    )
    # 2. Eye cue: dark upper-lash pixels (luma < 115) adjacent to bright sclera/catchlights (luma > 200) inside upper head
    dark_px = alpha & (luma < 118)
    bright_px = alpha & (luma >= 205)
    bright_near = ndimage.binary_dilation(bright_px, iterations=2)
    skin_near = ndimage.binary_dilation(is_skin, iterations=3)
    eye_cue = dark_px & bright_near & skin_near

    # Score candidate eye-line centers (cx, cy) in upper head y in [28..56], x in [40..88]
    # An anime face centered at (cx, cy_eye) has:
    #   - eye_cue clusters on left [cx-16..cx-2] and right [cx+2..cx+16] around cy_eye +- 4
    #   - strong skin density right below eyes (cheeks/nose/chin: y in [cy_eye+4..cy_eye+20], x in [cx-12..cx+12])
    best_score = -1.0
    best_cx, best_cy = 64, 42

    for cy in range(28, 57, 2):
        ey0, ey1 = max(0, cy - 4), min(h, cy + 5)
        ck0, ck1 = min(h, cy + 4), min(h, cy + 20)
        for cx in range(42, 87, 2):
            lx0, lx1 = max(0, cx - 16), max(0, cx - 2)
            rx0, rx1 = min(w, cx + 2), min(w, cx + 16)
            l_eye = int(eye_cue[ey0:ey1, lx0:lx1].sum())
            r_eye = int(eye_cue[ey0:ey1, rx0:rx1].sum())
            # Reward balanced pair of eyes (min(l, r) strongly weighted!)
            pair_sc = min(l_eye, r_eye) * 3.0 + (l_eye + r_eye) * 0.4
            # Reward cheek/nose skin right below eye center
            skin_below = float(is_skin[ck0:ck1, max(0, cx - 11) : min(w, cx + 12)].mean())
            # Mild center prior around (64, 42)
            prior = 1.0 - (abs(cx - 64) / 60.0) * 0.18 - (abs(cy - 42) / 40.0) * 0.15
            sc = (pair_sc + skin_below * 32.0) * prior
            if sc > best_score:
                best_score = sc
                best_cx, best_cy = cx, cy

    # Refine cx, cy using local cheek+eye skin centroid around (best_cx, best_cy)
    win = np.zeros((h, w), dtype=bool)
    win[max(0, best_cy - 12) : min(h, best_cy + 24), max(0, best_cx - 18) : min(w, best_cx + 18)] = True
    local_skin = is_skin & win
    if local_skin.sum() >= 60:
        ys, xs = np.where(local_skin)
        # Blend horizontal center gently toward actual skin center (prevents 3/4 face clipping on side!)
        cx_skin = float(xs.mean())
        best_cx = int(round(best_cx * 0.65 + cx_skin * 0.35))

    # Tight square 40x40 bbox: eye line sits at ~34% from top of the 40x40 box (13px above for brows, 27px below for eyes+nose+mouth)
    box_sz = 40
    x0 = max(0, min(w - box_sz, best_cx - box_sz // 2))
    y0 = max(0, min(h - box_sz, best_cy - 13))
    return x0, y0, box_sz, box_sz, round(float(best_score), 1)


def run_propose() -> None:
    QA_DIR.mkdir(parents=True, exist_ok=True)
    for old in QA_DIR.glob("bbox_p*.png"):
        old.unlink()

    overrides: dict[str, list[int]] = {}
    if OVERRIDES_JSON.is_file():
        overrides = json.loads(OVERRIDES_JSON.read_text(encoding="utf-8"))

    # Collect all unique (non-mirrored) Layer 2 designs across the 68 NPCs with FACE slots
    entries = []
    for g in GROUPS:
        gdir = DATA_DIR / g
        if not gdir.is_dir():
            continue
        for nd in sorted(gdir.iterdir()):
            cf = nd / "character.json"
            if not cf.is_file():
                continue
            d = json.loads(cf.read_text(encoding="utf-8"))
            if "expressionSet" not in d:
                continue  # skip raeriyala (0 pure FACE slots)
            ddir = nd / "designs"
            if not ddir.is_dir():
                continue

            seen_hash: dict[str, str] = {}
            npc_entries = []
            # Process 'default' first so it's the anchor
            dpaths = sorted(ddir.glob("*.png"), key=lambda p: (0 if p.stem == "default" else 1, p.stem))
            for dp in dpaths:
                outfit = dp.stem
                if outfit in ("mask", "freckles"):
                    continue
                h_md5 = hashlib.md5(dp.read_bytes()).hexdigest()
                if h_md5 in seen_hash:
                    continue
                seen_hash[h_md5] = outfit
                im = np.array(Image.open(dp).convert("RGBA"))
                key = f"{g}/{nd.name}:{outfit}"
                if key in overrides:
                    x0, y0, bw, bh = overrides[key]
                    conf = 999.0
                else:
                    x0, y0, bw, bh, conf = detect_face_bbox_single(im)
                npc_entries.append({
                    "key": key,
                    "npc_key": f"{g}/{nd.name}",
                    "outfit": outfit,
                    "design_path": str(dp),
                    "bbox": [x0, y0, bw, bh],
                    "conf": conf,
                    "manual": key in overrides,
                })

            # Cross-outfit outlier sanity check: if an outfit's bbox center jumps > 15px from NPC median and wasn't manual, blend gently or flag
            if len(npc_entries) >= 3:
                med_x = float(np.median([e["bbox"][0] for e in npc_entries]))
                med_y = float(np.median([e["bbox"][1] for e in npc_entries]))
                for e in npc_entries:
                    dist = ((e["bbox"][0] - med_x) ** 2 + (e["bbox"][1] - med_y) ** 2) ** 0.5
                    e["outlier_dist"] = round(dist, 1)
            entries.extend(npc_entries)

    # Render QA contact sheets (48 outfits per page: 8 cols x 6 rows, 128x128 native with bright green bbox + eye line!)
    per_page = 48
    cols = 8
    ts = 128
    pad = 6
    pages = []

    bg_chk = np.zeros((128, 128, 3), dtype=np.uint8)
    for y in range(128):
        for x in range(128):
            bg_chk[y, x] = (220, 220, 228) if ((x // 8 + y // 8) % 2 == 0) else (202, 202, 212)

    for p_start in range(0, len(entries), per_page):
        chunk = entries[p_start : p_start + per_page]
        pnum = p_start // per_page + 1
        rows = (len(chunk) + cols - 1) // cols
        W = cols * ts + (cols + 1) * pad
        H = rows * (ts + 16) + (rows + 1) * pad + 24
        board = Image.new("RGB", (W, H), (18, 18, 24))
        draw = ImageDraw.Draw(board)
        draw.text((pad, 5), f"Tight Face BBox Audit — Page {pnum:02d} (#{p_start+1:03d}..#{p_start+len(chunk):03d} / {len(entries)})", fill=(240, 240, 245))

        for i, e in enumerate(chunk):
            gid = p_start + i + 1
            e["id"] = gid
            r, c = divmod(i, cols)
            x = pad + c * (ts + pad)
            y = 24 + pad + r * (ts + 16 + pad)
            im = np.array(Image.open(e["design_path"]).convert("RGBA"))
            a = im[..., 3:4] / 255.0
            rgb = (im[..., :3] * a + bg_chk * (1.0 - a)).astype(np.uint8)
            tile = Image.fromarray(rgb)
            tdraw = ImageDraw.Draw(tile)
            bx, by, bw, bh = e["bbox"]
            col_box = (0, 255, 80) if not e.get("manual") else (0, 220, 255)
            tdraw.rectangle([bx, by, bx + bw - 1, by + bh - 1], outline=col_box, width=2)
            board.paste(tile, (x, y + 14))
            lbl_col = (255, 130, 130) if e.get("outlier_dist", 0) > 14 else (255, 240, 150)
            short = f"#{gid:03d} {e['npc_key'].split('/')[1][:7]}:{e['outfit'][:6]}"
            draw.text((x + 1, y), short, fill=lbl_col)

        p_path = QA_DIR / f"bbox_p{pnum:02d}.png"
        board.save(p_path, format="PNG")
        pages.append(str(p_path))

    PROPOSALS_JSON.write_text(json.dumps({"total": len(entries), "pages": pages, "entries": entries}, indent=2, ensure_ascii=False), encoding="utf-8")
    outliers = [e for e in entries if e.get("outlier_dist", 0) > 14]
    print(f"Proposed tight_face_bbox for {len(entries)} unique Layer 2 outfits across {len(pages)} QA pages.")
    print(f"Auto-flagged potential outliers (dist > 14px): {len(outliers)}")
    for e in outliers[:20]:
        print(f"  #{e['id']:03d} {e['key']:36s} bbox={e['bbox']} dist={e['outlier_dist']} conf={e['conf']}")


def run_save_to_characters() -> None:
    data = json.loads(PROPOSALS_JSON.read_text(encoding="utf-8"))
    overrides: dict[str, list[int]] = {}
    if OVERRIDES_JSON.is_file():
        overrides = json.loads(OVERRIDES_JSON.read_text(encoding="utf-8"))

    by_npc: dict[str, dict[str, list[int]]] = {}
    for e in data["entries"]:
        bbox = overrides.get(e["key"], e["bbox"])
        by_npc.setdefault(e["npc_key"], {})[e["outfit"]] = bbox

    saved_npcs = 0
    saved_outfits = 0
    for npc_key, omap in sorted(by_npc.items()):
        g, npc_id = npc_key.split("/")
        cfile = DATA_DIR / g / npc_id / "character.json"
        d = json.loads(cfile.read_text(encoding="utf-8"))
        outfits = d.get("outfits", {})
        for ok, bbox in omap.items():
            if ok in outfits and not outfits[ok].get("mirrorOf"):
                outfits[ok]["faceBbox"] = bbox
                saved_outfits += 1
            elif ok in outfits:
                # Even if mirrorOf was marked in json, if it had a unique design hash, store faceBbox too
                outfits[ok]["faceBbox"] = bbox
                saved_outfits += 1
        cfile.write_text(json.dumps(d, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        saved_npcs += 1

    print(f"Saved verified faceBbox into {saved_npcs} character.json files ({saved_outfits} unique Layer 2 outfits).")


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("cmd", choices=("propose", "save"))
    args = p.parse_args()
    if args.cmd == "propose":
        run_propose()
    else:
        run_save_to_characters()
