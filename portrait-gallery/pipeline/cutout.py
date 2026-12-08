#!/usr/bin/env python3
"""Convert raw generated portrait images into clean 128x128 Oho Davi pixel-art RGBA PNGs."""

from __future__ import annotations

import argparse
from collections import deque
from pathlib import Path

import numpy as np
from PIL import Image


def _is_chroma_green(r: int, g: int, b: int, strict: bool = False) -> bool:
    if strict:
        return g >= 180 and r <= 95 and b <= 95 and (g - max(r, b)) >= 95
    return g >= 115 and (g - max(r, b)) >= 35


def _is_chroma_magenta(r: int, g: int, b: int, strict: bool = False) -> bool:
    if strict:
        return r >= 180 and b >= 180 and g <= 95 and (min(r, b) - g) >= 95
    return r >= 120 and b >= 120 and (min(r, b) - g) >= 40


def _is_chroma_cyan(r: int, g: int, b: int, strict: bool = False) -> bool:
    if strict:
        return g >= 180 and b >= 180 and r <= 90
    return g >= 140 and b >= 140 and (min(g, b) - r) >= 50


def _is_chroma_white(r: int, g: int, b: int, strict: bool = False) -> bool:
    if strict:
        return r >= 245 and g >= 245 and b >= 245
    return r >= 236 and g >= 236 and b >= 236 and (max(r, g, b) - min(r, g, b)) <= 14


def _is_chroma_black(r: int, g: int, b: int, strict: bool = False) -> bool:
    return r <= 24 and g <= 24 and b <= 24


def detect_chroma_mode(arr: np.ndarray) -> str:
    """Detect background color from the four image corners."""
    h, w, _ = arr.shape
    corners = np.array([
        arr[0, 0], arr[0, w - 1], arr[h - 1, 0], arr[h - 1, w - 1],
        arr[2, 2], arr[2, w - 3], arr[h - 3, 2], arr[h - 3, w - 3],
    ], dtype=np.int16)
    med = np.median(corners, axis=0)
    r, g, b = int(med[0]), int(med[1]), int(med[2])
    if g - max(r, b) >= 40 and g >= 120:
        return "green"
    if min(r, b) - g >= 40 and r >= 120 and b >= 120:
        return "magenta"
    if min(g, b) - r >= 40 and g >= 140 and b >= 140:
        return "cyan"
    if r >= 230 and g >= 230 and b >= 230:
        return "white"
    if r <= 24 and g <= 24 and b <= 24:
        return "black"
    return "green"


def _snap_bottom(out_img: Image.Image, tile_size: int) -> Image.Image:
    bbox = out_img.getchannel("A").getbbox()
    if bbox and (tile_size - 16) <= bbox[3] < tile_size:
        shift_y = tile_size - bbox[3]
        if shift_y > 0:
            shifted = Image.new("RGBA", (tile_size, tile_size), (0, 0, 0, 0))
            shifted.paste(out_img, (0, shift_y))
            return shifted
    return out_img


def _clean_pixel_clusters(grid: np.ndarray, tile_size: int) -> np.ndarray:
    """Quantize foreground into clean Oho-style color ramps and remove noisy 1px stipple dots."""
    out = grid.copy()
    fg_mask = out[..., 3] == 255
    if not np.any(fg_mask):
        return out

    # Preserve crisp bright catchlights (1px eye/cheek sparkles) before quantization
    luma_orig = 0.299 * out[..., 0] + 0.587 * out[..., 1] + 0.114 * out[..., 2]
    sparkle_mask = fg_mask & (luma_orig >= 238)

    # Fit 48-color palette strictly on foreground pixels so black alpha=0 background does not steal palette slots
    fg_pixels = out[fg_mask, :3]
    fg_strip = Image.fromarray(fg_pixels.reshape(1, -1, 3), "RGB")
    pal_img = fg_strip.quantize(colors=44, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
    q_arr = np.array(Image.fromarray(out[..., :3], "RGB").quantize(palette=pal_img, dither=Image.Dither.NONE).convert("RGB"))
    out[fg_mask, :3] = q_arr[fg_mask]
    out[sparkle_mask, :3] = grid[sparkle_mask, :3]
    out[~fg_mask] = 0

    # Despeckle isolated noisy 1px dots (skip bright catchlights & dark 1px outlines)
    for _ in range(1):
        rgb_i = out[..., :3].astype(int)
        a_i = out[..., 3]
        luma_i = 0.299 * rgb_i[..., 0] + 0.587 * rgb_i[..., 1] + 0.114 * rgb_i[..., 2]
        updates = []
        for y in range(1, tile_size - 1):
            for x in range(1, tile_size - 1):
                if a_i[y, x] == 0 or luma_i[y, x] >= 225 or luma_i[y, x] <= 60:
                    continue
                op_n = [
                    rgb_i[y + dy, x + dx]
                    for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1))
                    if a_i[y + dy, x + dx] == 255
                ]
                if len(op_n) < 4:
                    continue
                diffs = [int(np.abs(rgb_i[y, x] - n).sum()) for n in op_n]
                if min(diffs) > 70:
                    # Pick the neighbor closest to the median of neighbors (keeps palette clean)
                    med = np.median(op_n, axis=0)
                    best_n = min(op_n, key=lambda n: float(np.sum((n - med) ** 2)))
                    updates.append((y, x, best_n.astype(np.uint8)))
        for y, x, col in updates:
            out[y, x, :3] = col

    return out


def process_rgba_cell(cell_rgba: np.ndarray, tile_size: int = 128) -> Image.Image:
    """Block-sample a native-transparent RGBA cell to crisp tile_size x tile_size preserving colored linework."""
    h, w, _ = cell_rgba.shape
    grid = np.zeros((tile_size, tile_size, 4), dtype=np.uint8)

    for ty in range(tile_size):
        y0 = int(round(ty * h / tile_size))
        y1 = max(y0 + 1, int(round((ty + 1) * h / tile_size)))
        for tx in range(tile_size):
            x0 = int(round(tx * w / tile_size))
            x1 = max(x0 + 1, int(round((tx + 1) * w / tile_size)))
            blk = cell_rgba[y0:y1, x0:x1]
            # Interior opaque pixels have alpha >= 236; 165..235 often carries black anti-alias darkening
            op_core = blk[..., 3] >= 236
            op_lo = blk[..., 3] >= 175
            if op_lo.mean() < 0.48:
                continue
            if op_core.mean() >= 0.15:
                rgb = blk[op_core, :3]
            else:
                # Gently un-darken semi-transparent edge pixels assuming black matte bleed
                alpha_f = np.maximum(blk[op_lo, 3:4].astype(np.float32) / 255.0, 0.72)
                rgb = np.clip(blk[op_lo, :3].astype(np.float32) / alpha_f, 0, 255)
            luma = 0.299 * rgb[:, 0] + 0.587 * rgb[:, 1] + 0.114 * rgb[:, 2]
            bright = luma >= 238
            if 0.20 <= bright.mean() <= 0.65 and (luma.max() - luma.min()) > 45:
                chosen = np.median(rgb[bright], axis=0)
            elif op_lo.mean() >= 0.92 and len(luma) >= 9:
                # Preserve thin *interior* colored strokes relative to local fill without darkening outer edges
                p80 = float(np.percentile(luma, 80))
                p15 = float(np.percentile(luma, 15))
                stroke = luma < (p80 - 34.0)
                if 0.18 <= stroke.mean() <= 0.45 and (p80 - p15) > 38.0:
                    chosen = np.median(rgb[stroke], axis=0)
                else:
                    chosen = np.median(rgb, axis=0)
            else:
                chosen = np.median(rgb, axis=0)
            grid[ty, tx, :3] = np.clip(np.round(chosen), 0, 255).astype(np.uint8)
            grid[ty, tx, 3] = 255

    grid = _clean_pixel_clusters(grid, tile_size)
    return _snap_bottom(Image.fromarray(grid, "RGBA"), tile_size)


def process_cell(cell_rgb: np.ndarray, tile_size: int = 128, chroma: str = "auto") -> Image.Image:
    """Sample a single square cell onto a tile_size x tile_size grid and remove chroma background."""
    if cell_rgb.shape[2] == 4:
        a = cell_rgb[..., 3]
        corners = [int(a[0, 0]), int(a[0, -1]), int(a[-1, 0]), int(a[-1, -1])]
        if min(corners) < 128 and np.any(a < 128):
            return process_rgba_cell(cell_rgb, tile_size=tile_size)
        cell_rgb = cell_rgb[..., :3]

    h, w, _ = cell_rgb.shape
    if chroma == "auto":
        chroma = detect_chroma_mode(cell_rgb)

    grid_rgb = np.zeros((tile_size, tile_size, 3), dtype=np.uint8)
    for ty in range(tile_size):
        y0 = int(round(ty * h / tile_size))
        y1 = max(y0 + 1, int(round((ty + 1) * h / tile_size)))
        for tx in range(tile_size):
            x0 = int(round(tx * w / tile_size))
            x1 = max(x0 + 1, int(round((tx + 1) * w / tile_size)))
            blk = cell_rgb[y0:y1, x0:x1].reshape(-1, 3)
            luma = 0.299 * blk[:, 0] + 0.587 * blk[:, 1] + 0.114 * blk[:, 2]
            bright = luma >= 238
            if 0.20 <= bright.mean() <= 0.65 and (luma.max() - luma.min()) > 45:
                chosen = np.median(blk[bright], axis=0)
            else:
                chosen = np.median(blk, axis=0)
            grid_rgb[ty, tx] = np.clip(np.round(chosen), 0, 255).astype(np.uint8)

    if chroma == "green":
        bg_fn = _is_chroma_green
    elif chroma == "magenta":
        bg_fn = _is_chroma_magenta
    elif chroma == "cyan":
        bg_fn = _is_chroma_cyan
    elif chroma == "black":
        bg_fn = _is_chroma_black
    else:
        bg_fn = _is_chroma_white

    bg_mask = np.zeros((tile_size, tile_size), dtype=bool)
    q: deque[tuple[int, int]] = deque()

    for x in range(tile_size):
        for y in (0, tile_size - 1):
            r, g, b = int(grid_rgb[y, x, 0]), int(grid_rgb[y, x, 1]), int(grid_rgb[y, x, 2])
            if bg_fn(r, g, b, False) and not bg_mask[y, x]:
                bg_mask[y, x] = True
                q.append((y, x))
    for y in range(tile_size):
        for x in (0, tile_size - 1):
            r, g, b = int(grid_rgb[y, x, 0]), int(grid_rgb[y, x, 1]), int(grid_rgb[y, x, 2])
            if bg_fn(r, g, b, False) and not bg_mask[y, x]:
                bg_mask[y, x] = True
                q.append((y, x))

    while q:
        cy, cx = q.popleft()
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            ny, nx = cy + dy, cx + dx
            if 0 <= ny < tile_size and 0 <= nx < tile_size and not bg_mask[ny, nx]:
                r, g, b = int(grid_rgb[ny, nx, 0]), int(grid_rgb[ny, nx, 1]), int(grid_rgb[ny, nx, 2])
                if bg_fn(r, g, b, False):
                    bg_mask[ny, nx] = True
                    q.append((ny, nx))

    if chroma in ("green", "magenta", "cyan"):
        for y in range(tile_size):
            for x in range(tile_size):
                if bg_mask[y, x]:
                    continue
                r, g, b = int(grid_rgb[y, x, 0]), int(grid_rgb[y, x, 1]), int(grid_rgb[y, x, 2])
                if bg_fn(r, g, b, True):
                    iq: deque[tuple[int, int]] = deque([(y, x)])
                    island = [(y, x)]
                    visited = {(y, x)}
                    while iq:
                        cy, cx = iq.popleft()
                        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
                            ny, nx = cy + dy, cx + dx
                            if 0 <= ny < tile_size and 0 <= nx < tile_size and (ny, nx) not in visited and not bg_mask[ny, nx]:
                                nr, ng, nb = int(grid_rgb[ny, nx, 0]), int(grid_rgb[ny, nx, 1]), int(grid_rgb[ny, nx, 2])
                                if bg_fn(nr, ng, nb, False):
                                    visited.add((ny, nx))
                                    iq.append((ny, nx))
                                    island.append((ny, nx))
                    for iy, ix in island:
                        bg_mask[iy, ix] = True

    if chroma in ("green", "magenta", "cyan"):
        fringe = []
        for y in range(tile_size):
            for x in range(tile_size):
                if bg_mask[y, x]:
                    continue
                if any(0 <= y + dy < tile_size and 0 <= x + dx < tile_size and bg_mask[y + dy, x + dx]
                       for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1))):
                    r, g, b = int(grid_rgb[y, x, 0]), int(grid_rgb[y, x, 1]), int(grid_rgb[y, x, 2])
                    if chroma == "green" and g > max(r, b) + 18 and g > 95:
                        fringe.append((y, x))
                    elif chroma == "magenta" and min(r, b) > g + 18 and r > 95 and b > 95:
                        fringe.append((y, x))
                    elif chroma == "cyan" and min(g, b) > r + 18 and g > 95 and b > 95:
                        fringe.append((y, x))
        for y, x in fringe:
            bg_mask[y, x] = True

    rgba = np.zeros((tile_size, tile_size, 4), dtype=np.uint8)
    rgba[..., :3] = grid_rgb
    rgba[..., 3] = np.where(bg_mask, 0, 255)
    rgba = _clean_pixel_clusters(rgba, tile_size)
    return _snap_bottom(Image.fromarray(rgba, "RGBA"), tile_size)


def convert_image(
    src: Path,
    dst: Path,
    cols: int = 1,
    rows: int = 1,
    tile_size: int = 128,
    chroma: str = "auto",
    blank_slots: set[int] | None = None,
) -> None:
    blank_slots = blank_slots or set()
    with Image.open(src) as im:
        rgba = np.array(im.convert("RGBA"))
    h, w, _ = rgba.shape
    cell_w = w / cols
    cell_h = h / rows

    out = Image.new("RGBA", (cols * tile_size, rows * tile_size), (0, 0, 0, 0))
    for r_idx in range(rows):
        for c_idx in range(cols):
            slot = r_idx * cols + c_idx
            if slot in blank_slots:
                continue
            y0, y1 = int(round(r_idx * cell_h)), int(round((r_idx + 1) * cell_h))
            x0, x1 = int(round(c_idx * cell_w)), int(round((c_idx + 1) * cell_w))
            tile = process_cell(rgba[y0:y1, x0:x1], tile_size=tile_size, chroma=chroma)
            out.paste(tile, (c_idx * tile_size, r_idx * tile_size))

    dst.parent.mkdir(parents=True, exist_ok=True)
    out.save(dst, format="PNG")


def main() -> None:
    parser = argparse.ArgumentParser(description="Cut out chroma background and downsample to crisp 128x128 pixel art PNG.")
    parser.add_argument("src", type=Path)
    parser.add_argument("dst", type=Path)
    parser.add_argument("--cols", type=int, default=1)
    parser.add_argument("--rows", type=int, default=1)
    parser.add_argument("--tile-size", type=int, default=128)
    parser.add_argument("--chroma", choices=("auto", "green", "magenta", "cyan", "white", "black"), default="auto")
    parser.add_argument("--blank", type=str, default="", help="Comma-separated zero-based blank slot indices")
    args = parser.parse_args()
    blanks = {int(x) for x in args.blank.split(",") if x.strip()}
    convert_image(args.src, args.dst, cols=args.cols, rows=args.rows, tile_size=args.tile_size, chroma=args.chroma, blank_slots=blanks)
    print(f"Saved {args.dst} ({args.cols * args.tile_size}x{args.rows * args.tile_size})")


if __name__ == "__main__":
    main()
