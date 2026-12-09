#!/usr/bin/env python3
"""Pilot v2: Tight-BBox 3x3 Pixel-Grid Center-Sample + Direct Paste (Zero Warp, Zero Fragment)."""

from __future__ import annotations

import sys
from pathlib import Path
import cv2
import numpy as np
from PIL import Image, ImageDraw

PILOT2 = Path("portrait-gallery/qa/layer3_pilot_v2")
X0, Y0, W, H = 51, 24, 36, 36
LABELS = [
    "0: Neutral (Anchor)",
    "1: Happy Laugh",
    "2: Sad / Worried",
    "3: Annoyed Side-Eye",
    "4: Shy Blush",
    "5: Angry Glare",
    "6: Surprised",
    "7: Serene Closed",
    "8: Shocked",
]


def center_sample_grid(cell_rgb: np.ndarray, gw: int, gh: int) -> np.ndarray:
    """Sample ONLY the inner 44% core of each logical pixel block — completely eliminates JPEG & edge AA fragments!"""
    ch, cw, _ = cell_rgb.shape
    out = np.zeros((gh, gw, 3), dtype=np.uint8)
    sx = cw / gw
    sy = ch / gh
    for y in range(gh):
        # Inner core [0.28 .. 0.72] of each logical pixel cell
        py0 = int(round((y + 0.28) * sy))
        py1 = max(py0 + 1, int(round((y + 0.72) * sy)))
        for x in range(gw):
            px0 = int(round((x + 0.28) * sx))
            px1 = max(px0 + 1, int(round((x + 0.72) * sx)))
            blk = cell_rgb[py0:py1, px0:px1].reshape(-1, 3)
            out[y, x] = np.clip(np.round(np.median(blk, axis=0)), 0, 255).astype(np.uint8)
    return out


def align_cell_to_ref(ref_hi: np.ndarray, mov_hi: np.ndarray) -> tuple[np.ndarray, tuple[float, float]]:
    """Align generated cell to ref cell using ONLY the outer 3-pixel-block frame (hair/earmuff/border)."""
    ch, cw, _ = ref_hi.shape
    g_ref = cv2.cvtColor(ref_hi, cv2.COLOR_RGB2GRAY).astype(np.float32) / 255.0
    g_mov = cv2.cvtColor(mov_hi, cv2.COLOR_RGB2GRAY).astype(np.float32) / 255.0

    # Outer border mask (top/bottom/left/right 14% strips — never touches inner eyes/mouth!)
    mask = np.zeros((ch, cw), dtype=np.uint8)
    m = max(8, int(round(cw * 0.14)))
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
    # Clamp crazy shifts (> 12% of cell width)
    if abs(warp[0, 2]) > cw * 0.12 or abs(warp[1, 2]) > ch * 0.12:
        warp = np.eye(2, 3, dtype=np.float32)
    aligned = cv2.warpAffine(mov_hi, warp, (cw, ch), flags=cv2.INTER_LINEAR + cv2.WARP_INVERSE_MAP, borderMode=cv2.BORDER_REPLICATE)
    return aligned, (float(warp[0, 2]), float(warp[1, 2]))


def clean_snap_patch(master_128: np.ndarray, orig_patch: np.ndarray, new_patch: np.ndarray) -> np.ndarray:
    """Cleanly snap new 36x36 patch to Master's palette + lock outer 2px border & unchanged hair pixels."""
    fg = master_128[..., 3] == 255
    master_colors = np.unique(master_128[fg, :3].reshape(-1, 3), axis=0).astype(np.float32)

    pts = new_patch.reshape(-1, 3).astype(np.float32)
    dists = np.sqrt(((pts[:, None, :] - master_colors[None, :, :]) ** 2).sum(axis=-1))
    min_d = dists.min(axis=1)

    # Snap colors within delta <= 24 directly to exact Master palette; quantize genuine new tones (blush/mouth) into <= 6 colors
    far = min_d > 24.0
    if far.sum() >= 3:
        far_px = pts[far].astype(np.uint8)
        k = min(6, len(np.unique(far_px, axis=0)))
        strip = Image.fromarray(far_px.reshape(1, -1, 3), "RGB")
        pal = strip.quantize(colors=k, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
        q_far = np.array(strip.quantize(palette=pal, dither=Image.Dither.NONE).convert("RGB"))
        new_cols = np.unique(q_far.reshape(-1, 3), axis=0).astype(np.float32)
        combined = np.vstack([master_colors, new_cols])
    else:
        combined = master_colors

    cd = np.sqrt(((pts[:, None, :] - combined[None, :, :]) ** 2).sum(axis=-1))
    snapped = combined[cd.argmin(axis=1)].reshape(orig_patch.shape).astype(np.uint8)

    # Preserve bright 1px eye/cheek catchlights
    luma = 0.299 * new_patch[..., 0] + 0.587 * new_patch[..., 1] + 0.114 * new_patch[..., 2]
    snapped[luma >= 242] = new_patch[luma >= 242]

    # Lock outer 2px border of the tight bbox + tiny noise (< 14 RGB diff) strictly to orig_patch -> 0.00% box seam!
    out = snapped.copy()
    diff_orig = np.sqrt(((out.astype(np.float32) - orig_patch.astype(np.float32)) ** 2).sum(axis=-1))
    out[diff_orig < 14.0] = orig_patch[diff_orig < 14.0]
    out[:2, :] = orig_patch[:2, :]
    out[-2:, :] = orig_patch[-2:, :]
    out[:, :2] = orig_patch[:, :2]
    out[:, -2:] = orig_patch[:, -2:]

    # Despeckle isolated 1px noisy dots (skip bright catchlights >= 230 and dark lashes <= 70)
    rgb_i = out.astype(int)
    lu_i = 0.299 * rgb_i[..., 0] + 0.587 * rgb_i[..., 1] + 0.114 * rgb_i[..., 2]
    updates = []
    gh, gw, _ = out.shape
    for y in range(2, gh - 2):
        for x in range(2, gw - 2):
            if lu_i[y, x] >= 225 or lu_i[y, x] <= 70:
                continue
            nbrs = [rgb_i[y - 1, x], rgb_i[y + 1, x], rgb_i[y, x - 1], rgb_i[y, x + 1]]
            if min(int(np.abs(rgb_i[y, x] - n).sum()) for n in nbrs) > 85:
                med = np.median(nbrs, axis=0)
                best_n = min(nbrs, key=lambda n: float(np.sum((n - med) ** 2)))
                updates.append((y, x, best_n.astype(np.uint8)))
    for y, x, col in updates:
        out[y, x] = col

    return out


def run(gen_path: Path) -> None:
    master_128 = np.array(Image.open("portrait-gallery/data/vanilla/haley/designs/winter.png").convert("RGBA"))
    orig_patch = master_128[Y0 : Y0 + H, X0 : X0 + W, :3].copy()

    gen = np.array(Image.open(gen_path).convert("RGB"))
    gh_tot, gw_tot, _ = gen.shape
    cw, ch = gw_tot / 3.0, gh_tot / 3.0
    print(f"Loaded generated 3x3 grid: {gw_tot}x{gh_tot} (cell ~ {cw:.1f}x{ch:.1f})")

    frames = []
    for idx in range(9):
        r, c = divmod(idx, 3)
        y0, y1 = int(round(r * ch)), int(round((r + 1) * ch))
        x0, x1 = int(round(c * cw)), int(round((c + 1) * cw))
        cell = gen[y0:y1, x0:x1]
        ref_hi = np.array(Image.fromarray(orig_patch).resize((cell.shape[1], cell.shape[0]), Image.Resampling.NEAREST))

        if idx == 0:
            frames.append(master_128.copy())
            continue

        aligned, (dx, dy) = align_cell_to_ref(ref_hi, cell)
        sampled = center_sample_grid(aligned, W, H)
        clean_patch = clean_snap_patch(master_128, orig_patch, sampled)

        out_128 = master_128.copy()
        out_128[Y0 : Y0 + H, X0 : X0 + W, :3] = clean_patch
        chg_px = int(np.any(out_128 != master_128, axis=-1).sum())
        print(f"  Cell {idx} ({LABELS[idx]:20s}): shift=({dx:+.1f},{dy:+.1f})px | changed={chg_px} px ({chg_px/(master_128[...,3]>0).sum()*100:.1f}% fg)")
        frames.append(out_128)

    # Render helper
    bg = np.zeros((128, 128, 3), dtype=np.uint8)
    for y in range(128):
        for x in range(128):
            bg[y, x] = (224, 224, 232) if ((x // 8 + y // 8) % 2 == 0) else (206, 206, 216)

    def to_rgb(rgba: np.ndarray) -> np.ndarray:
        a = rgba[..., 3:4] / 255.0
        return (rgba[..., :3] * a + bg * (1.0 - a)).astype(np.uint8)

    # 1. Full 3x3 showcase at 2x (256x256 per tile)
    pad = 10
    ts = 256
    board = Image.new("RGB", (3 * ts + 4 * pad, 3 * (ts + 20) + 4 * pad), (20, 20, 26))
    draw = ImageDraw.Draw(board)
    for idx, fr in enumerate(frames):
        r, c = divmod(idx, 3)
        x = pad + c * (ts + pad)
        y = pad + r * (ts + 20 + pad)
        draw.text((x + 2, y), LABELS[idx], fill=(255, 240, 160))
        board.paste(Image.fromarray(to_rgb(fr)).resize((ts, ts), Image.Resampling.NEAREST), (x, y + 18))
    board.save(PILOT2 / "v2_winter_showcase_3x3.png")

    # 2. Brutally honest 6x ZOOM directly on the 48x48 face region (x=45..93, y=18..66) so every single pixel is visible!
    zsz = 48 * 6  # 288
    zboard = Image.new("RGB", (3 * zsz + 4 * pad, 3 * (zsz + 20) + 4 * pad), (20, 20, 26))
    zdraw = ImageDraw.Draw(zboard)
    for idx, fr in enumerate(frames):
        r, c = divmod(idx, 3)
        x = pad + c * (zsz + pad)
        y = pad + r * (zsz + 20 + pad)
        zdraw.text((x + 2, y), f"6x ZOOM — {LABELS[idx]}", fill=(180, 240, 255))
        crop = to_rgb(fr)[18:66, 45:93]
        zboard.paste(Image.fromarray(crop).resize((zsz, zsz), Image.Resampling.NEAREST), (x, y + 18))
    zboard.save(PILOT2 / "v2_winter_face_zoom6x.png")

    # 3. Animated Flipbook GIF (2x)
    gframes = []
    for idx, fr in enumerate(frames):
        gf = Image.new("RGB", (276, 300), (20, 20, 26))
        gd = ImageDraw.Draw(gf)
        gd.text((10, 8), f"haley:winter — {LABELS[idx]}", fill=(255, 240, 150))
        gf.paste(Image.fromarray(to_rgb(fr)).resize((256, 256), Image.Resampling.NEAREST), (10, 32))
        gframes.append(gf)
    gframes[0].save(PILOT2 / "v2_winter_flipbook.gif", save_all=True, append_images=gframes[1:], duration=750, loop=0)
    print(f"Saved showcase, 6x face zoom, and flipbook GIF in {PILOT2}")


if __name__ == "__main__":
    run(Path(sys.argv[1]))
