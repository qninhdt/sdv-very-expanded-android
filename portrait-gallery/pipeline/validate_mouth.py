#!/usr/bin/env python3
"""Scan all 128x128 designs/*.png for downscale mouth/teeth pixel artifacts (buck-tooth, gap/missing tooth, jagged open mouth)."""

from __future__ import annotations

import argparse
from pathlib import Path
from PIL import Image, ImageDraw

from catalog import DATA_DIR


def is_white_tooth(r: int, g: int, b: int, a: int) -> bool:
    return a == 255 and r >= 225 and g >= 218 and b >= 212 and (max(r, g, b) - min(r, g, b) <= 32)


def is_mouth_dark_or_lip(r: int, g: int, b: int, a: int) -> bool:
    if a < 255:
        return False
    # Lip / open-mouth interior: rosy-red, berry, warm brown-red, or shadowed mouth cavity
    lum = r + g + b
    is_reddish = (r >= g + 22) and (r >= b + 25) and (110 <= r <= 235) and (g <= 155)
    is_dark_cavity = (lum <= 330) and (r >= b)
    return is_reddish or is_dark_cavity


def inspect_mouth(path: Path) -> dict | None:
    im = Image.open(path).convert("RGBA")
    if im.size != (128, 128):
        return None
    px = im.load()

    # Tight mouth search box inside 128x128 portrait (strictly below eyes y=38..56, above neck/jewelry y=74+)
    x0, x1 = 52, 76
    y0, y1 = 58, 73

    tooth_pts: list[tuple[int, int]] = []
    for y in range(y0, y1):
        for x in range(x0, x1):
            r, g, b, a = px[x, y]
            if not is_white_tooth(r, g, b, a):
                continue
            # Require lip/cavity pixels BOTH directly above AND below (or 4+ in 3x3) to exclude cheek/nose specular & pearls
            lip_nbrs = 0
            dark_nbrs = 0
            has_lip_top = is_mouth_dark_or_lip(*px[x, y - 1])
            has_lip_bot = is_mouth_dark_or_lip(*px[x, y + 1])
            for dy in (-1, 0, 1):
                for dx in (-1, 0, 1):
                    if dx == 0 and dy == 0:
                        continue
                    nr, ng, nb, na = px[x + dx, y + dy]
                    if is_mouth_dark_or_lip(nr, ng, nb, na):
                        lip_nbrs += 1
                    if na == 255 and (nr + ng + nb) <= 300 and nr >= nb:
                        dark_nbrs += 1
            if (has_lip_top and has_lip_bot) or (lip_nbrs >= 4 and dark_nbrs >= 1):
                tooth_pts.append((x, y))

    if not tooth_pts:
        return None

    # Keep only the tightest connected cluster (ignore stray non-mouth white pixels)
    xs = [p[0] for p in tooth_pts]
    ys = [p[1] for p in tooth_pts]
    w_span = max(xs) - min(xs) + 1
    h_span = max(ys) - min(ys) + 1
    if w_span > 11 or h_span > 5:
        return None
    n_px = len(tooth_pts)

    # Check horizontal gap (missing tooth: white -> non-white -> white on same row)
    has_gap = False
    by_row: dict[int, list[int]] = {}
    for x, y in tooth_pts:
        by_row.setdefault(y, []).append(x)
    for row_xs in by_row.values():
        row_xs.sort()
        for a_x, b_x in zip(row_xs, row_xs[1:]):
            if b_x - a_x >= 2:
                has_gap = True

    if has_gap:
        issue = "MISSING_TOOTH_GAP"
        severity = 3
    elif n_px <= 2 and h_span >= w_span:
        issue = "BUCK_TOOTH_1_2PX"
        severity = 2
    elif n_px >= 6 and h_span >= 3:
        issue = "LARGE_JAGGED_TEETH"
        severity = 2
    else:
        issue = "OPEN_MOUTH_TEETH"
        severity = 1

    cx = (min(xs) + max(xs)) // 2
    cy = (min(ys) + max(ys)) // 2
    return {
        "path": path,
        "issue": issue,
        "severity": severity,
        "n_px": n_px,
        "span": (w_span, h_span),
        "center": (cx, cy),
    }


def main() -> None:
    p = argparse.ArgumentParser(description="Validate 128x128 portrait mouths for tooth downscale artifacts.")
    p.add_argument("--min-severity", type=int, default=2, help="Minimum severity to report (1=all open mouths, 2=buck/jagged, 3=gaps only)")
    p.add_argument("--out", default="/home/qninh/projects/sdv-very-expanded-android/portrait-gallery/qa/mouth_teeth_audit.png")
    args = p.parse_args()

    flagged = []
    scanned = 0
    for g in ("vanilla", "sve", "rsv", "east_scarp", "others"):
        gdir = DATA_DIR / g
        if not gdir.is_dir():
            continue
        for ndir in sorted(gdir.iterdir()):
            ddir = ndir / "designs"
            if not ddir.is_dir():
                continue
            for img_p in sorted(ddir.glob("*.png")):
                scanned += 1
                res = inspect_mouth(img_p)
                if res and res["severity"] >= args.min_severity:
                    res["tag"] = f"{g}/{ndir.name}:{img_p.stem}"
                    flagged.append(res)

    flagged.sort(key=lambda r: (-r["severity"], -r["n_px"], r["tag"]))
    print(f"Scanned {scanned} portraits -> flagged {len(flagged)} (min_severity={args.min_severity}):")
    for r in flagged[:40]:
        print(f"  [{r['issue']:18s}] {r['tag']:32s} | px={r['n_px']:2d} span={r['span']} at {r['center']}")

    if flagged:
        # Render 4x zoomed face+mouth crops (40x40 -> 160x160) of top 36 flagged portraits
        show = flagged[:36]
        cols = 6
        rows = (len(show) + cols - 1) // cols
        cell, pad, lbl = 160, 8, 28
        sheet = Image.new("RGBA", (cols * (cell + pad) + pad, rows * (cell + lbl + pad) + pad), (16, 20, 22, 255))
        draw = ImageDraw.Draw(sheet)
        for idx, r in enumerate(show):
            c, row = idx % cols, idx // cols
            x = pad + c * (cell + pad)
            y = pad + row * (cell + lbl + pad)
            im = Image.open(r["path"]).convert("RGBA")
            cx, cy = r["center"]
            crop = im.crop((max(0, cx - 20), max(0, cy - 22), min(128, cx + 20), min(128, cy + 18)))
            big = crop.resize((cell, cell), Image.Resampling.NEAREST)
            col_txt = (255, 110, 110, 255) if r["severity"] == 3 else (255, 215, 120, 255)
            short_tag = r["tag"].split("/", 1)[1]
            draw.text((x + 2, y + 1), short_tag[:20], fill=(235, 240, 245, 255))
            draw.text((x + 2, y + 14), f"{r['issue']} ({r['n_px']}px)", fill=col_txt)
            sheet.alpha_composite(big, (x, y + lbl))
        out_p = Path(args.out)
        out_p.parent.mkdir(parents=True, exist_ok=True)
        sheet.convert("RGB").save(out_p)
        print(f"\nSaved 4x zoomed mouth QA sheet: {out_p}")


if __name__ == "__main__":
    main()
