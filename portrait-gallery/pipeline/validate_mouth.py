#!/usr/bin/env python3
"""High-precision detector & surgical pixel fixer for 128x128 downscale mouth/tooth artifacts (zero LLM)."""

from __future__ import annotations

import argparse
from collections import deque
from pathlib import Path
from PIL import Image, ImageDraw

from catalog import DATA_DIR


def is_bright_tooth(r: int, g: int, b: int, a: int) -> bool:
    return a == 255 and r >= 220 and g >= 210 and b >= 200 and (max(r, g, b) - min(r, g, b) <= 38)


def is_dark_cavity(r: int, g: int, b: int, a: int) -> bool:
    return a == 255 and (r + g + b) <= 300 and r >= b - 10


def is_lip_tone(r: int, g: int, b: int, a: int) -> bool:
    if a < 255:
        return False
    # Rose, berry, coral, warm dark brown-red, or dark-teal/gothic lipstick
    is_warm_lip = (r >= g + 22) and (r >= b + 24) and (95 <= r <= 238) and (g <= 160)
    is_plum_lip = (r >= 100 and b >= 75 and g <= r - 25 and g <= b - 10)
    is_teal_lip = (g >= 80 and b >= 80 and r <= 80)
    return is_warm_lip or is_plum_lip or is_teal_lip


def is_face_skin(r: int, g: int, b: int, a: int) -> bool:
    """Broad warm skin tone detector covering fair peach, tan, olive, and rich brown skin tones."""
    if a < 255 or is_bright_tooth(r, g, b, a):
        return False
    return r >= 105 and g >= 62 and b >= 42 and r >= g + 12 and r >= b + 18


def find_eye_row(im: Image.Image) -> tuple[int, int] | None:
    """Locate approximate vertical eye center and horizontal midpoint."""
    px = im.load()
    best_y, best_score, best_xs = 44, 0, []
    for y in range(30, 56):
        xs = [
            x for x in range(42, 86)
            if px[x, y][3] == 255 and sum(px[x, y][:3]) < 210
        ]
        if len(xs) >= 6:
            left = [x for x in xs if x < 64]
            right = [x for x in xs if x >= 60]
            if left and right:
                sc = min(len(left), len(right)) * 2 + len(xs)
                if sc > best_score:
                    best_score = sc
                    best_y = y
                    best_xs = xs
    if not best_xs:
        return None
    return (sum(best_xs) // len(best_xs)), best_y


def inspect_mouth_surgical(path: Path) -> dict | None:
    # Never alter Pam's iconic cigarette or spiritseve zombie/costume props
    if path.parent.parent.name == "pam":
        return None
    im = Image.open(path).convert("RGBA")
    if im.size != (128, 128):
        return None
    px = im.load()

    eye = find_eye_row(im)
    if eye:
        mid_x, eye_y = eye
        x0, x1 = max(50, mid_x - 8), min(78, mid_x + 9)
        y0, y1 = max(53, eye_y + 11), min(72, eye_y + 22)
    else:
        x0, x1 = 54, 74
        y0, y1 = 54, 70

    cand_pts: list[tuple[int, int]] = []
    for y in range(y0, y1):
        for x in range(x0, x1):
            r, g, b, a = px[x, y]
            if not is_bright_tooth(r, g, b, a):
                continue
            cav = 0
            lip = 0
            skin = 0
            trans = 0
            for dy in (-1, 0, 1):
                for dx in (-1, 0, 1):
                    if dx == 0 and dy == 0:
                        continue
                    nr, ng, nb, na = px[x + dx, y + dy]
                    if na < 255:
                        trans += 1
                    elif is_dark_cavity(nr, ng, nb, na):
                        cav += 1
                    elif is_lip_tone(nr, ng, nb, na):
                        lip += 1
                    elif is_face_skin(nr, ng, nb, na):
                        skin += 1
            if trans > 0:
                continue
            # Require unmistakable mouth cavity/lip enclosure in 3x3
            if not ((cav >= 1 and (cav + lip) >= 3 and skin <= 3) or (lip >= 4 and skin <= 2)):
                continue

            # CRITICAL FALSE-POSITIVE GUARD: Verify the 13x9 ring around (x,y) is ACTUAL FACE SKIN (above=philtrum, sides=cheeks, below=chin)!
            # Earrings, hair highlights, necklaces, and collars fail this check completely!
            ring_skin = 0
            ring_tot = 0
            top_skin = 0
            bot_skin = 0
            for ry in range(max(0, y - 5), min(128, y + 6)):
                for rx in range(max(0, x - 7), min(128, x + 8)):
                    if abs(rx - x) <= 3 and abs(ry - y) <= 1:
                        continue
                    ring_tot += 1
                    rr, rg, rb, ra = px[rx, ry]
                    if is_face_skin(rr, rg, rb, ra):
                        ring_skin += 1
                        if ry <= y - 2:
                            top_skin += 1
                        if ry >= y + 2:
                            bot_skin += 1
            if ring_tot == 0 or (ring_skin / ring_tot) < 0.62 or top_skin < 16 or bot_skin < 10:
                continue
            cand_pts.append((x, y))

    if not cand_pts:
        return None

    # Keep tight horizontal mouth cluster
    med_y = sorted(p[1] for p in cand_pts)[len(cand_pts) // 2]
    med_x = sorted(p[0] for p in cand_pts)[len(cand_pts) // 2]
    tooth_pts = [(x, y) for (x, y) in cand_pts if abs(y - med_y) <= 2 and abs(x - med_x) <= 6]
    if not tooth_pts:
        return None

    xs = [p[0] for p in tooth_pts]
    ys = [p[1] for p in tooth_pts]
    w_span = max(xs) - min(xs) + 1
    h_span = max(ys) - min(ys) + 1
    n_px = len(tooth_pts)

    # Also detect full open-mouth tooth width on same row(s) by scanning contiguous white pixels inside mouth
    tooth_set = set(tooth_pts)
    q = deque(tooth_pts)
    while q:
        cx, cy = q.popleft()
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            nx, ny = cx + dx, cy + dy
            if x0 - 2 <= nx <= x1 + 2 and y0 - 1 <= ny <= y1 + 1 and (nx, ny) not in tooth_set:
                if is_bright_tooth(*px[nx, ny]):
                    tooth_set.add((nx, ny))
                    q.append((nx, ny))
    all_pts = sorted(tooth_set)
    xs_all = [p[0] for p in all_pts]
    ys_all = [p[1] for p in all_pts]
    w_all = max(xs_all) - min(xs_all) + 1
    h_all = max(ys_all) - min(ys_all) + 1

    # Check horizontal gap (missing tooth: white - nonwhite - white on same row)
    by_row: dict[int, list[int]] = {}
    for x, y in all_pts:
        by_row.setdefault(y, []).append(x)
    gaps: list[tuple[int, int]] = []
    for y, rxs in by_row.items():
        rxs.sort()
        for a_x, b_x in zip(rxs, rxs[1:]):
            if b_x - a_x == 2:
                gaps.append((a_x + 1, y))

    # Detect isolated 1px protruding bottom fang/buck-tooth pixel hanging below the main upper tooth row
    spikes: list[tuple[int, int]] = []
    if len(by_row) >= 2:
        top_y = min(by_row)
        bot_y = max(by_row)
        if len(by_row[top_y]) >= 3 and len(by_row[bot_y]) == 1:
            spikes.append((by_row[bot_y][0], bot_y))

    # Also capture any single-pixel vertical overhangs (top or bottom) on a wider row
    overhangs = list(spikes)
    if len(by_row) >= 2:
        top_y, bot_y = min(by_row), max(by_row)
        if len(by_row[top_y]) == 1 and len(by_row[bot_y]) >= 3:
            overhangs.append((by_row[top_y][0], top_y))

    if gaps:
        kind = "MISSING_TOOTH_GAP"
        sev = 3
        targets = gaps
    elif len(all_pts) == 1 or (w_all <= 2 and len(all_pts) <= 2):
        kind = "BUCK_TOOTH_1_2PX"
        sev = 2
        targets = all_pts
    elif overhangs:
        kind = "PROTRUDING_FANG"
        sev = 2
        targets = sorted(set(overhangs))
    elif h_all >= 2 and w_all <= 4:
        kind = "JAGGED_TOOTH"
        sev = 2
        targets = all_pts
    else:
        kind = "CLEAN_SMILE"
        sev = 1
        targets = []

    cx = (min(xs_all) + max(xs_all)) // 2
    cy = (min(ys_all) + max(ys_all)) // 2
    return {
        "path": path,
        "kind": kind,
        "sev": sev,
        "n_px": len(all_pts),
        "pts": all_pts,
        "targets": targets,
        "spikes": sorted(set(overhangs)),
        "span": (w_all, h_all),
        "center": (cx, cy),
    }


def compute_fixed_image(im: Image.Image, info: dict) -> Image.Image:
    out = im.copy().convert("RGBA")
    px = out.load()
    pts = set(info["pts"])
    targets = info["targets"]

    def _soften(pts_to_soften: list[tuple[int, int]]) -> None:
        for tx, ty in pts_to_soften:
            cand = []
            for dx, dy in ((-1, 0), (1, 0), (0, 1), (0, -1)):
                nx, ny = tx + dx, ty + dy
                if 0 <= nx < 128 and 0 <= ny < 128 and (nx, ny) not in pts:
                    r, g, b, a = px[nx, ny]
                    if is_dark_cavity(r, g, b, a) or is_lip_tone(r, g, b, a):
                        cand.append((r, g, b))
            if cand:
                cand.sort(key=lambda c: sum(c))
                px[tx, ty] = cand[0] + (255,)

    if info["kind"] == "MISSING_TOOTH_GAP":
        nbr_cols = [px[x, y][:3] for (x, y) in pts]
        avg = tuple(sum(c[i] for c in nbr_cols) // len(nbr_cols) for i in range(3))
        for gx, gy in targets:
            px[gx, gy] = avg + (255,)
        if info.get("spikes"):
            _soften(info["spikes"])
    else:
        # Soften ONLY target buck-tooth / protruding spike pixel(s) using adjacent darker mouth/lip tone
        _soften(targets)
    return out


def main() -> None:
    p = argparse.ArgumentParser(description="High-precision mouth/teeth artifact scanner & fixer (zero LLM).")
    p.add_argument("--apply", action="store_true", help="Write surgical fixes to disk")
    p.add_argument("--out", default="/home/qninh/projects/sdv-very-expanded-android/portrait-gallery/qa/mouth_surgical_clean.png")
    args = p.parse_args()

    candidates = []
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
                info = inspect_mouth_surgical(img_p)
                if info and info["sev"] >= 2:
                    info["tag"] = f"{g}/{ndir.name}:{img_p.stem}"
                    candidates.append(info)

    candidates.sort(key=lambda r: (-r["sev"], r["tag"]))
    print(f"Scanned {scanned} portraits -> TRUE facial mouth defects found: {len(candidates)}")
    for r in candidates:
        print(f"  [{r['kind']:18s}] {r['tag']:34s} | px={r['n_px']:2d} targets={len(r['targets'])} span={r['span']} at {r['center']}")

    if args.apply:
        applied = 0
        for r in candidates:
            im = Image.open(r["path"]).convert("RGBA")
            fixed = compute_fixed_image(im, r)
            fixed.save(r["path"])
            applied += 1
        print(f"Applied surgical 1-2px mouth fix to {applied} portraits (0 LLM calls!).")

    if candidates:
        per_page = 24
        for page_i in range(0, len(candidates), per_page):
            chunk = candidates[page_i:page_i + per_page]
            cols = 4
            rows = (len(chunk) + cols - 1) // cols
            cw, ch, pad, lbl = 332, 132, 10, 22
            sh = Image.new("RGBA", (cols * (cw + pad) + pad, rows * (ch + lbl + pad) + pad), (16, 20, 22, 255))
            dr = ImageDraw.Draw(sh)
            for idx, r in enumerate(chunk):
                c, row = idx % cols, idx // cols
                x, y = pad + c * (cw + pad), pad + row * (ch + lbl + pad)
                im = Image.open(r["path"]).convert("RGBA")
                fixed = compute_fixed_image(im, r)
                cx, cy = r["center"]
                box = (max(0, cx - 8), max(0, cy - 8), min(128, cx + 8), min(128, cy + 8))
                z_old = im.crop(box).resize((96, 96), Image.Resampling.NEAREST)
                z_new = fixed.crop(box).resize((96, 96), Image.Resampling.NEAREST)

                col_t = (255, 115, 115, 255) if r["sev"] == 3 else (255, 215, 115, 255)
                dr.text((x + 2, y + 2), f"{r['tag']} ({r['kind'][:10]})", fill=col_t)
                sh.alpha_composite(im, (x, y + lbl))
                sh.alpha_composite(z_old, (x + 132, y + lbl + 16))
                sh.alpha_composite(z_new, (x + 232, y + lbl + 16))
                dr.text((x + 134, y + lbl + 2), "BEFORE 6x", fill=(200, 205, 210, 255))
                dr.text((x + 234, y + lbl + 2), "FIXED 6x", fill=(140, 255, 180, 255))
            out_p = Path(args.out)
            if len(candidates) > per_page:
                out_p = out_p.with_stem(f"{out_p.stem}_p{page_i // per_page + 1}")
            out_p.parent.mkdir(parents=True, exist_ok=True)
            sh.convert("RGB").save(out_p)
            print(f"Saved Before/After 6x surgical preview: {out_p}")


if __name__ == "__main__":
    main()
