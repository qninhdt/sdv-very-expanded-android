#!/usr/bin/env python3
"""Production-ready Tight-BBox Adaptive Grid (2x2 / 3x3 / 4x4) builder & pixel-locked assembler.
- Cell 0 is Expression #1 (no wasted neutral anchor cell).
- Active cells 0..N-1 are pre-filled with the crisp nearest-upscaled tight face crop (with optional +pad_px safety margin).
- Solid pure black #000000 gutters (default 12px) separate all cells and frame the grid to prevent cross-cell bleeding.
- Unused cells (N .. G*G-1) are filled with solid pure black #000000 to prevent hallucination.
"""

from __future__ import annotations

import argparse
import json
from pathlib import Path
import cv2
import numpy as np
from PIL import Image, ImageDraw


def choose_grid_dim(num_expressions: int) -> int:
    if num_expressions <= 4:
        return 2
    if num_expressions <= 9:
        return 3
    if num_expressions <= 16:
        return 4
    raise ValueError(f"Max 16 expressions per 4x4 grid (got {num_expressions}); split into multiple batches.")


def expand_bbox(bbox: tuple[int, int, int, int], pad_px: int = 2) -> tuple[int, int, int, int]:
    """Expand face bbox symmetrically by pad_px on every side (clamped to [0..128]) to buffer the 2px border-lock."""
    x0, y0, w, h = bbox
    if pad_px <= 0:
        return (x0, y0, w, h)
    nx0 = max(0, x0 - pad_px)
    ny0 = max(0, y0 - pad_px)
    nx1 = min(128, x0 + w + pad_px)
    ny1 = min(128, y0 + h + pad_px)
    return (nx0, ny0, nx1 - nx0, ny1 - ny0)


def compute_grid_geometry(w: int, h: int, grid_dim: int, gutter: int = 12) -> tuple[int, int, int, int, int]:
    """Return (scale, cell_w, cell_h, canvas_w, canvas_h) for the given logical bbox and grid_dim."""
    target_cell = 1024.0 / grid_dim
    scale = max(4, int(round(target_cell / max(w, h))))
    cw, ch = w * scale, h * scale
    tot_w = cw * grid_dim + gutter * (grid_dim + 1)
    tot_h = ch * grid_dim + gutter * (grid_dim + 1)
    return scale, cw, ch, tot_w, tot_h


def build_grid_template(
    master_path: Path,
    bbox: tuple[int, int, int, int],  # (x0, y0, w, h) — pass already-padded bbox or set pad_px
    num_expressions: int,
    out_path: Path,
    grid_dim: int | None = None,
    gutter: int = 12,
    pad_px: int = 0,
) -> dict:
    x0, y0, w, h = expand_bbox(bbox, pad_px)
    g = grid_dim or choose_grid_dim(num_expressions)
    if num_expressions > g * g:
        raise ValueError(f"{num_expressions} expressions cannot fit in {g}x{g}")

    scale, cw, ch, tot_w, tot_h = compute_grid_geometry(w, h, g, gutter)

    im = Image.open(master_path).convert("RGBA")
    patch_rgba = im.crop((x0, y0, x0 + w, y0 + h))
    bg = Image.new("RGBA", (w, h), (0, 255, 0, 255))
    bg.alpha_composite(patch_rgba)
    cell = bg.convert("RGB").resize((cw, ch), Image.Resampling.NEAREST)

    # Solid black #000000 canvas + 12px gutters -> unused slots & dividers stay pure black!
    canvas = Image.new("RGB", (tot_w, tot_h), (0, 0, 0))
    for idx in range(num_expressions):
        r, c = divmod(idx, g)
        px = gutter + c * (cw + gutter)
        py = gutter + r * (ch + gutter)
        canvas.paste(cell, (px, py))

    out_path.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(out_path, format="PNG")
    meta = {
        "master_path": str(master_path),
        "bbox": [x0, y0, w, h],
        "pad_px": pad_px,
        "gutter": gutter,
        "grid_dim": g,
        "scale": scale,
        "cell_size": [cw, ch],
        "canvas_size": [tot_w, tot_h],
        "active_cells": num_expressions,
        "black_unused_cells": g * g - num_expressions,
        "template_path": str(out_path),
    }
    return meta


def center_sample_grid(cell_rgb: np.ndarray, gw: int, gh: int) -> np.ndarray:
    """Sample strictly the inner 44% core of each logical pixel block -> zero JPEG/edge blur fragments."""
    ch, cw, _ = cell_rgb.shape
    out = np.zeros((gh, gw, 3), dtype=np.uint8)
    sx, sy = cw / gw, ch / gh
    for y in range(gh):
        py0 = int(round((y + 0.28) * sy))
        py1 = max(py0 + 1, int(round((y + 0.72) * sy)))
        for x in range(gw):
            px0 = int(round((x + 0.28) * sx))
            px1 = max(px0 + 1, int(round((x + 0.72) * sx)))
            blk = cell_rgb[py0:py1, px0:px1].reshape(-1, 3)
            out[y, x] = np.clip(np.round(np.median(blk, axis=0)), 0, 255).astype(np.uint8)
    return out


def align_cell_to_ref(ref_hi: np.ndarray, mov_hi: np.ndarray) -> tuple[np.ndarray, tuple[float, float]]:
    """Sub-pixel translation alignment using ONLY the outer 14% perimeter frame of the tight face box."""
    ch, cw, _ = ref_hi.shape
    g_ref = cv2.cvtColor(ref_hi, cv2.COLOR_RGB2GRAY).astype(np.float32) / 255.0
    g_mov = cv2.cvtColor(mov_hi, cv2.COLOR_RGB2GRAY).astype(np.float32) / 255.0

    mask = np.zeros((ch, cw), dtype=np.uint8)
    m = max(6, int(round(min(cw, ch) * 0.14)))
    mask[:m, :] = 255
    mask[-m:, :] = 255
    mask[:, :m] = 255
    mask[:, -m:] = 255

    warp = np.eye(2, 3, dtype=np.float32)
    crit = (cv2.TERM_CRITERIA_EPS | cv2.TERM_CRITERIA_COUNT, 80, 1e-5)
    try:
        _, warp = cv2.findTransformECC(g_ref, g_mov, warp, cv2.MOTION_TRANSLATION, crit, inputMask=mask, gaussFiltSize=3)
    except cv2.error:
        pass
    if abs(warp[0, 2]) > cw * 0.12 or abs(warp[1, 2]) > ch * 0.12:
        warp = np.eye(2, 3, dtype=np.float32)
    aligned = cv2.warpAffine(mov_hi, warp, (cw, ch), flags=cv2.INTER_LINEAR + cv2.WARP_INVERSE_MAP, borderMode=cv2.BORDER_REPLICATE)
    return aligned, (float(warp[0, 2]), float(warp[1, 2]))


def clean_snap_patch(master_128: np.ndarray, orig_patch: np.ndarray, orig_alpha: np.ndarray, new_patch: np.ndarray) -> np.ndarray:
    """Snap to Master's clean palette + lock outer 2px border & unchanged pixels -> 0.00% seam & 0 fragments."""
    fg = master_128[..., 3] == 255
    master_colors = np.unique(master_128[fg, :3].reshape(-1, 3), axis=0).astype(np.float32)
    # Neutral warm-ivory teeth/sclera ramp so white teeth & eye whites never snap to green/blue/purple clothes/eyes
    neutral_ivory = np.array(
        [[255.0, 253.0, 250.0], [244.0, 238.0, 236.0], [228.0, 218.0, 218.0]],
        dtype=np.float32,
    )
    base_palette = np.vstack([master_colors, neutral_ivory])

    pts = new_patch.reshape(-1, 3).astype(np.float32)
    dists = np.sqrt(((pts[:, None, :] - base_palette[None, :, :]) ** 2).sum(axis=-1))
    min_d = dists.min(axis=1)

    far = min_d > 24.0
    # Prevent pure-black gutter bleed & #00FF00 chroma-green bleed from entering the sprite palette
    master_luma = 0.299 * master_colors[:, 0] + 0.587 * master_colors[:, 1] + 0.114 * master_colors[:, 2]
    if float(master_luma.min()) >= 25.0:
        pts_luma = 0.299 * pts[:, 0] + 0.587 * pts[:, 1] + 0.114 * pts[:, 2]
        far = far & (pts_luma >= 25.0)
    m_neon = ((master_colors[:, 1] - np.maximum(master_colors[:, 0], master_colors[:, 2])) > 60.0) & (master_colors[:, 1] > 130.0)
    if not m_neon.any():
        p_neon = ((pts[:, 1] - np.maximum(pts[:, 0], pts[:, 2])) > 55.0) & (pts[:, 1] > 125.0)
        far = far & (~p_neon)

    if far.sum() >= 3:
        far_px = pts[far].astype(np.uint8)
        k = min(6, len(np.unique(far_px, axis=0)))
        strip = Image.fromarray(far_px.reshape(1, -1, 3), "RGB")
        pal = strip.quantize(colors=k, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
        q_far = np.array(strip.quantize(palette=pal, dither=Image.Dither.NONE).convert("RGB"))
        new_cols = np.unique(q_far.reshape(-1, 3), axis=0).astype(np.float32)
        combined = np.vstack([base_palette, new_cols])
    else:
        combined = base_palette

    cd = np.sqrt(((pts[:, None, :] - combined[None, :, :]) ** 2).sum(axis=-1))
    snapped = combined[cd.argmin(axis=1)].reshape(orig_patch.shape).astype(np.uint8)

    # Preserve crisp 1px bright catchlights
    luma = 0.299 * new_patch[..., 0] + 0.587 * new_patch[..., 1] + 0.114 * new_patch[..., 2]
    snapped[luma >= 242] = new_patch[luma >= 242]

    out = snapped.copy()
    diff_orig = np.sqrt(((out.astype(np.float32) - orig_patch.astype(np.float32)) ** 2).sum(axis=-1))
    out[diff_orig < 14.0] = orig_patch[diff_orig < 14.0]
    # Lock outer 2px border & any transparent pixels
    out[:2, :] = orig_patch[:2, :]
    out[-2:, :] = orig_patch[-2:, :]
    out[:, :2] = orig_patch[:, :2]
    out[:, -2:] = orig_patch[:, -2:]
    out[orig_alpha < 128] = orig_patch[orig_alpha < 128]

    # Despeckle isolated 1px noisy dots
    rgb_i = out.astype(int)
    lu_i = 0.299 * rgb_i[..., 0] + 0.587 * rgb_i[..., 1] + 0.114 * rgb_i[..., 2]
    gh, gw, _ = out.shape
    updates = []
    for y in range(2, gh - 2):
        for x in range(2, gw - 2):
            if orig_alpha[y, x] < 128 or lu_i[y, x] >= 225 or lu_i[y, x] <= 65:
                continue
            nbrs = [rgb_i[y - 1, x], rgb_i[y + 1, x], rgb_i[y, x - 1], rgb_i[y, x + 1]]
            if min(int(np.abs(rgb_i[y, x] - n).sum()) for n in nbrs) > 85:
                med = np.median(nbrs, axis=0)
                best_n = min(nbrs, key=lambda n: float(np.sum((n - med) ** 2)))
                updates.append((y, x, best_n.astype(np.uint8)))
    for y, x, col in updates:
        out[y, x] = col
    return out


def assemble_grid(
    master_path: Path,
    bbox: tuple[int, int, int, int],
    gen_path: Path,
    grid_dim: int,
    slot_labels: list[tuple[int, str]],  # [(slot_idx, label), ...] for cells 0..N-1
    out_dir: Path,
    prefix: str,
    gutter: int = 12,
    pad_px: int = 0,
) -> dict:
    x0, y0, w, h = expand_bbox(bbox, pad_px)
    master_128 = np.array(Image.open(master_path).convert("RGBA"))
    orig_patch = master_128[y0 : y0 + h, x0 : x0 + w, :3].copy()
    orig_alpha = master_128[y0 : y0 + h, x0 : x0 + w, 3].copy()

    gen = np.array(Image.open(gen_path).convert("RGB"))
    gh_tot, gw_tot, _ = gen.shape
    _, t_cw, t_ch, tot_w, tot_h = compute_grid_geometry(w, h, grid_dim, gutter)
    sx, sy = gw_tot / tot_w, gh_tot / tot_h
    print(f"Loaded {grid_dim}x{grid_dim} grid: {gw_tot}x{gh_tot} (gutter={gutter}px, bbox={[x0, y0, w, h]})")

    def slice_cell(r: int, c: int) -> np.ndarray:
        cx0 = int(round((gutter + c * (t_cw + gutter)) * sx))
        cy0 = int(round((gutter + r * (t_ch + gutter)) * sy))
        cx1 = int(round((gutter + c * (t_cw + gutter) + t_cw) * sx))
        cy1 = int(round((gutter + r * (t_ch + gutter) + t_ch) * sy))
        # Auto-detect & skip any black #000000 gutter rows/cols that drifted into the nominal slice
        # (prevents horizontal/vertical black gutter lines from appearing inside aligned cells like Emily's forehead!)
        pad_s = max(12, int(round(gutter * max(sx, sy) * 2.5)))
        sy0, sy1 = max(0, cy0 - pad_s), min(gh_tot, cy1 + pad_s)
        sx0, sx1 = max(0, cx0 - pad_s), min(gw_tot, cx1 + pad_s)
        # Nominal center of this cell in search window
        mid_y = (cy0 + cy1) // 2
        mid_x = (cx0 + cx1) // 2
        # Scan outward from nominal center along vertical/horizontal strips to find the true black gutter edges
        strip_x0, strip_x1 = max(0, cx0 + (cx1 - cx0) // 4), min(gw_tot, cx1 - (cx1 - cx0) // 4)
        strip_y0, strip_y1 = max(0, cy0 + (cy1 - cy0) // 4), min(gh_tot, cy1 - (cy1 - cy0) // 4)
        row_br = gen[sy0:sy1, strip_x0:strip_x1].mean(axis=(1, 2))
        col_br = gen[strip_y0:strip_y1, sx0:sx1].mean(axis=(0, 2))
        # Only re-center if the nominal center itself is non-black (active cell)
        if gen[max(0, mid_y - 10):min(gh_tot, mid_y + 10), max(0, mid_x - 10):min(gw_tot, mid_x + 10)].mean() > 25.0:
            my_rel = mid_y - sy0
            mx_rel = mid_x - sx0
            top = my_rel
            while top > 0 and row_br[top] > 18.0:
                top -= 1
            bot = my_rel
            while bot < len(row_br) - 1 and row_br[bot] > 18.0:
                bot += 1
            lft = mx_rel
            while lft > 0 and col_br[lft] > 18.0:
                lft -= 1
            rgt = mx_rel
            while rgt < len(col_br) - 1 and col_br[rgt] > 18.0:
                rgt += 1
            ny0 = sy0 + top + (1 if row_br[top] <= 18.0 else 0)
            ny1 = sy0 + bot
            nx0 = sx0 + lft + (1 if col_br[lft] <= 18.0 else 0)
            nx1 = sx0 + rgt
            # Use detected bounds if reasonable size (within 70%..130% of nominal cell size)
            nom_h, nom_w = cy1 - cy0, cx1 - cx0
            if int(nom_h * 0.70) <= (ny1 - ny0) <= int(nom_h * 1.30) and int(nom_w * 0.70) <= (nx1 - nx0) <= int(nom_w * 1.30):
                cy0, cy1, cx0, cx1 = ny0, ny1, nx0, nx1
        return gen[cy0:cy1, cx0:cx1]

    # Verify unused black cells stayed dark (diagnostic!)
    unused_start = len(slot_labels)
    max_black_mean = 0.0
    if unused_start < grid_dim * grid_dim:
        for u_idx in range(unused_start, grid_dim * grid_dim):
            ur, uc = divmod(u_idx, grid_dim)
            ucell = slice_cell(ur, uc)
            max_black_mean = max(max_black_mean, float(ucell.mean()))
        print(f"  Unused black cells ({grid_dim*grid_dim - unused_start} cells) max mean brightness: {max_black_mean:.1f}/255")

    frames: list[tuple[str, np.ndarray]] = [("s0: Neutral (Master)", master_128.copy())]
    frames_dir = out_dir / "frames"
    frames_dir.mkdir(parents=True, exist_ok=True)
    Image.fromarray(master_128, "RGBA").save(frames_dir / "000.png")

    slot_stats = []
    for cell_idx, (slot_idx, lbl) in enumerate(slot_labels, start=0):
        r, c = divmod(cell_idx, grid_dim)
        cell = slice_cell(r, c)
        ref_hi = np.array(Image.fromarray(orig_patch).resize((cell.shape[1], cell.shape[0]), Image.Resampling.NEAREST))

        aligned, (dx, dy) = align_cell_to_ref(ref_hi, cell)
        sampled = center_sample_grid(aligned, w, h)
        clean_patch = clean_snap_patch(master_128, orig_patch, orig_alpha, sampled)

        fr = master_128.copy()
        fr[y0 : y0 + h, x0 : x0 + w, :3] = clean_patch
        chg = int(np.any(fr != master_128, axis=-1).sum())
        pct = chg / max(1, int((master_128[..., 3] > 0).sum())) * 100.0
        print(f"  Cell {cell_idx:2d} -> s{slot_idx:2d} ({lbl:26s}): shift=({dx:+.1f},{dy:+.1f})px | changed={chg:3d}px ({pct:.1f}% fg)")
        Image.fromarray(fr, "RGBA").save(frames_dir / f"{slot_idx:03d}.png")
        frames.append((f"s{slot_idx}: {lbl}", fr))
        slot_stats.append({
            "slot": slot_idx,
            "label": lbl,
            "shift": [round(dx, 2), round(dy, 2)],
            "changed_px": chg,
            "changed_pct": round(pct, 2),
        })

    bg = np.zeros((128, 128, 3), dtype=np.uint8)
    for y in range(128):
        for x in range(128):
            bg[y, x] = (224, 224, 232) if ((x // 8 + y // 8) % 2 == 0) else (206, 206, 216)

    def to_rgb(rgba: np.ndarray) -> np.ndarray:
        a = rgba[..., 3:4] / 255.0
        return (rgba[..., :3] * a + bg * (1.0 - a)).astype(np.uint8)

    # 1. Full showcase
    cols = min(4, len(frames))
    rows = (len(frames) + cols - 1) // cols
    pad, ts = 10, 256
    board = Image.new("RGB", (cols * ts + (cols + 1) * pad, rows * (ts + 20) + (rows + 1) * pad), (20, 20, 26))
    draw = ImageDraw.Draw(board)
    for idx, (lbl, fr) in enumerate(frames):
        r, c = divmod(idx, cols)
        x = pad + c * (ts + pad)
        y = pad + r * (ts + 20 + pad)
        draw.text((x + 2, y), lbl, fill=(255, 240, 160))
        board.paste(Image.fromarray(to_rgb(fr)).resize((ts, ts), Image.Resampling.NEAREST), (x, y + 18))
    board.save(out_dir / f"{prefix}_showcase.png")

    # 2. 5x Zoom around face bbox (+6px margin)
    zx0, zy0 = max(0, x0 - 6), max(0, y0 - 6)
    zx1, zy1 = min(128, x0 + w + 6), min(128, y0 + h + 6)
    zw, zh = (zx1 - zx0) * 5, (zy1 - zy0) * 5
    zboard = Image.new("RGB", (cols * zw + (cols + 1) * pad, rows * (zh + 20) + (rows + 1) * pad), (20, 20, 26))
    zdraw = ImageDraw.Draw(zboard)
    for idx, (lbl, fr) in enumerate(frames):
        r, c = divmod(idx, cols)
        x = pad + c * (zw + pad)
        y = pad + r * (zh + 20 + pad)
        zdraw.text((x + 2, y), f"5x — {lbl}", fill=(180, 240, 255))
        crop = to_rgb(fr)[zy0:zy1, zx0:zx1]
        zboard.paste(Image.fromarray(crop).resize((zw, zh), Image.Resampling.NEAREST), (x, y + 18))
    zboard.save(out_dir / f"{prefix}_zoom5x.png")

    # 3. Animated Flipbook GIF
    gframes = []
    for lbl, fr in frames:
        gf = Image.new("RGB", (276, 300), (20, 20, 26))
        gd = ImageDraw.Draw(gf)
        gd.text((10, 8), f"{prefix} — {lbl}", fill=(255, 240, 150))
        gf.paste(Image.fromarray(to_rgb(fr)).resize((256, 256), Image.Resampling.NEAREST), (10, 32))
        gframes.append(gf)
    gframes[0].save(out_dir / f"{prefix}_flipbook.gif", save_all=True, append_images=gframes[1:], duration=800, loop=0)
    print(f"Saved {prefix}_showcase.png, {prefix}_zoom5x.png, {prefix}_flipbook.gif in {out_dir}")
    return {
        "prefix": prefix,
        "bbox_used": [x0, y0, w, h],
        "gutter": gutter,
        "unused_black_max": round(max_black_mean, 2),
        "all_alive": all(s["changed_px"] >= 8 for s in slot_stats),
        "slots": slot_stats,
        "showcase": str(out_dir / f"{prefix}_showcase.png"),
        "zoom5x": str(out_dir / f"{prefix}_zoom5x.png"),
        "flipbook": str(out_dir / f"{prefix}_flipbook.gif"),
    }


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    sub = p.add_subparsers(dest="cmd", required=True)
    pb = sub.add_parser("build")
    pb.add_argument("master", type=Path)
    pb.add_argument("out", type=Path)
    pb.add_argument("--bbox", required=True, help="x0,y0,w,h")
    pb.add_argument("--n", type=int, required=True)
    pb.add_argument("--grid", type=int, default=0)
    pb.add_argument("--gutter", type=int, default=12)
    pb.add_argument("--pad", type=int, default=2)

    pa = sub.add_parser("assemble")
    pa.add_argument("master", type=Path)
    pa.add_argument("gen", type=Path)
    pa.add_argument("out_dir", type=Path)
    pa.add_argument("--bbox", required=True)
    pa.add_argument("--grid", type=int, required=True)
    pa.add_argument("--prefix", required=True)
    pa.add_argument("--slots-json", required=True, help='JSON list of [slot_idx, "Label"]')
    pa.add_argument("--gutter", type=int, default=12)
    pa.add_argument("--pad", type=int, default=2)

    args = p.parse_args()
    bbox = tuple(int(v) for v in args.bbox.split(","))
    if args.cmd == "build":
        meta = build_grid_template(args.master, bbox, args.n, args.out, args.grid or None, gutter=args.gutter, pad_px=args.pad)
        print(json.dumps(meta, indent=2))
    else:
        slots = json.loads(args.slots_json)
        res = assemble_grid(args.master, bbox, args.gen, args.grid, [(int(s), str(l)) for s, l in slots], args.out_dir, args.prefix, gutter=args.gutter, pad_px=args.pad)
        print(json.dumps(res, indent=2))
