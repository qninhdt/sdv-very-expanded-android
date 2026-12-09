#!/usr/bin/env python3
"""Zero-credit post-processor: removes any #00FF00 chroma-green bleed pixels from output/*.png sheets."""

from __future__ import annotations

from pathlib import Path
import numpy as np
from PIL import Image

DATA_DIR = Path("portrait-gallery/data")


def clean_sheet(out_p: Path, master_p: Path) -> int:
    m_arr = np.array(Image.open(master_p).convert("RGBA"))
    m_fg = m_arr[m_arr[..., 3] > 0, :3].astype(np.int16)
    if len(m_fg) == 0:
        return 0
    m_neon = ((m_fg[:, 1] - np.maximum(m_fg[:, 0], m_fg[:, 2])) > 60) & (m_fg[:, 1] > 130)
    if m_neon.any():
        return 0  # Character genuinely uses bright neon green

    arr = np.array(Image.open(out_p).convert("RGBA"))
    h, w, _ = arr.shape
    total_cnt = 0
    for _pass in range(5):
        r = arr[..., 0].astype(np.int16)
        g = arr[..., 1].astype(np.int16)
        b = arr[..., 2].astype(np.int16)
        neon = (arr[..., 3] > 0) & ((g - np.maximum(r, b)) > 55) & (g > 125)
        cnt = int(neon.sum())
        if cnt == 0:
            break
        total_cnt += cnt
        out = arr.copy()
        ys, xs = np.where(neon)
        for y, x in zip(ys, xs):
            touches_bg = False
            valid_nbrs = []
            for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)):
                ny, nx = y + dy, x + dx
                if 0 <= ny < h and 0 <= nx < w:
                    if arr[ny, nx, 3] == 0:
                        if abs(dy) + abs(dx) == 1:
                            touches_bg = True
                    elif not neon[ny, nx]:
                        valid_nbrs.append(arr[ny, nx, :3])
            if touches_bg:
                out[y, x] = (0, 0, 0, 0)
            elif valid_nbrs:
                out[y, x, :3] = np.clip(np.round(np.median(valid_nbrs, axis=0)), 0, 255).astype(np.uint8)
            else:
                my, mx = y % 128, x % 128
                out[y, x] = m_arr[my, mx]
        arr = out

    if total_cnt == 0:
        return 0
    Image.fromarray(arr, "RGBA").save(out_p, format="PNG")
    return total_cnt


def main() -> None:
    cleaned_sheets = 0
    cleaned_px = 0
    for out_p in sorted(DATA_DIR.glob("*/*/output/*.png")):
        master_p = out_p.parent.parent / "designs" / out_p.name
        if not master_p.is_file():
            continue
        n = clean_sheet(out_p, master_p)
        if n > 0:
            cleaned_sheets += 1
            cleaned_px += n
    print(f"Cleaned {cleaned_px} neon-green bleed pixels across {cleaned_sheets} sheets (0 credits!).")


if __name__ == "__main__":
    main()
