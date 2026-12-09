#!/usr/bin/env python3
"""Assemble & showcase Haley default's 10 new alluring expressions from 3x3 + 2x2 tight 40x40 pixel-grid edits."""

from __future__ import annotations

import sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw

from pilot_v2_tight_paste import align_cell_to_ref, center_sample_grid, clean_snap_patch

OUT = Path("portrait-gallery/qa/layer3_haley_new")
X0, Y0, W, H = 50, 26, 40, 40


def extract_grid_cells(gen_path: Path, n_cols: int, n_rows: int, orig_patch: np.ndarray, master_128: np.ndarray, wanted: list[tuple[int, str]]) -> list[tuple[str, np.ndarray]]:
    gen = np.array(Image.open(gen_path).convert("RGB"))
    gh_tot, gw_tot, _ = gen.shape
    cw, ch = gw_tot / n_cols, gh_tot / n_rows
    out_list = []
    for idx, label in wanted:
        r, c = divmod(idx, n_cols)
        y0, y1 = int(round(r * ch)), int(round((r + 1) * ch))
        x0, x1 = int(round(c * cw)), int(round((c + 1) * cw))
        cell = gen[y0:y1, x0:x1]
        ref_hi = np.array(Image.fromarray(orig_patch).resize((cell.shape[1], cell.shape[0]), Image.Resampling.NEAREST))
        aligned, (dx, dy) = align_cell_to_ref(ref_hi, cell)
        sampled = center_sample_grid(aligned, W, H)
        clean_patch = clean_snap_patch(master_128, orig_patch, sampled)

        fr = master_128.copy()
        fr[Y0 : Y0 + H, X0 : X0 + W, :3] = clean_patch
        chg = int(np.any(fr != master_128, axis=-1).sum())
        pct = chg / max(1, int((master_128[..., 3] > 0).sum())) * 100.0
        print(f"  {label:28s}: shift=({dx:+.1f},{dy:+.1f})px | changed={chg:3d}px ({pct:.1f}% fg)")
        out_list.append((label, fr))
    return out_list


def run(gen3x3_path: Path, gen2x2_path: Path) -> None:
    master_128 = np.array(Image.open("portrait-gallery/data/vanilla/haley/designs/default.png").convert("RGBA"))
    orig_patch = master_128[Y0 : Y0 + H, X0 : X0 + W, :3].copy()

    frames: list[tuple[str, np.ndarray]] = [("s0: Neutral (Master)", master_128.copy())]
    frames.extend(
        extract_grid_cells(
            gen3x3_path, 3, 3, orig_patch, master_128,
            [
                (1, "s1: Radiant Flirty Laugh"),
                (2, "s2: Vulnerable Pouty Sad"),
                (3, "s3: Haughty Sassy Side-Eye"),
                (4, "s4: Infatuated Sultry Blush"),
                (5, "s5: Feisty Fierce Glare"),
                (6, "s7: Warm Alluring Gaze"),
                (7, "s8: Breathless Surprised"),
                (8, "s11: Blissful Kissable"),
            ],
        )
    )
    frames.extend(
        extract_grid_cells(
            gen2x2_path, 2, 2, orig_patch, master_128,
            [
                (1, "s12: Flustered Shock"),
                (2, "s13: Sultry Bedroom-Eyes"),
            ],
        )
    )

    bg = np.zeros((128, 128, 3), dtype=np.uint8)
    for y in range(128):
        for x in range(128):
            bg[y, x] = (224, 224, 232) if ((x // 8 + y // 8) % 2 == 0) else (206, 206, 216)

    def to_rgb(rgba: np.ndarray) -> np.ndarray:
        a = rgba[..., 3:4] / 255.0
        return (rgba[..., :3] * a + bg * (1.0 - a)).astype(np.uint8)

    # 1. Full 4x3 showcase (11 portraits at crisp 2x = 256x256)
    cols = 4
    rows = 3
    pad = 10
    ts = 256
    board = Image.new("RGB", (cols * ts + (cols + 1) * pad, rows * (ts + 20) + (rows + 1) * pad), (20, 20, 26))
    draw = ImageDraw.Draw(board)
    for idx, (lbl, fr) in enumerate(frames):
        r, c = divmod(idx, cols)
        x = pad + c * (ts + pad)
        y = pad + r * (ts + 20 + pad)
        draw.text((x + 2, y), lbl, fill=(255, 240, 160))
        board.paste(Image.fromarray(to_rgb(fr)).resize((ts, ts), Image.Resampling.NEAREST), (x, y + 18))
    board.save(OUT / "haley_default_10expr_showcase.png")

    # 2. 6x ZOOM directly on the 52x52 face area (x=44..96, y=20..72) -> 312x312 per tile
    zsz = 52 * 5  # 260
    zboard = Image.new("RGB", (cols * zsz + (cols + 1) * pad, rows * (zsz + 20) + (rows + 1) * pad), (20, 20, 26))
    zdraw = ImageDraw.Draw(zboard)
    for idx, (lbl, fr) in enumerate(frames):
        r, c = divmod(idx, cols)
        x = pad + c * (zsz + pad)
        y = pad + r * (zsz + 20 + pad)
        zdraw.text((x + 2, y), f"5x — {lbl}", fill=(180, 240, 255))
        crop = to_rgb(fr)[20:72, 44:96]
        zboard.paste(Image.fromarray(crop).resize((zsz, zsz), Image.Resampling.NEAREST), (x, y + 18))
    zboard.save(OUT / "haley_default_10expr_zoom5x.png")

    # 3. Animated Flipbook GIF (all 11 frames)
    gframes = []
    for lbl, fr in frames:
        gf = Image.new("RGB", (276, 300), (20, 20, 26))
        gd = ImageDraw.Draw(gf)
        gd.text((10, 8), f"haley:default — {lbl}", fill=(255, 240, 150))
        gf.paste(Image.fromarray(to_rgb(fr)).resize((256, 256), Image.Resampling.NEAREST), (10, 32))
        gframes.append(gf)
    gframes[0].save(OUT / "haley_default_10expr_flipbook.gif", save_all=True, append_images=gframes[1:], duration=800, loop=0)
    print(f"Saved showcase, 5x zoom, and flipbook GIF in {OUT}")


if __name__ == "__main__":
    run(Path(sys.argv[1]), Path(sys.argv[2]))
