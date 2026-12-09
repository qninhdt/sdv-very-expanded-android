#!/usr/bin/env python3
"""Layer 3 Emote Sprite Extractor & Reusable Portrait Emote Filter Compositor.

- Extracts 16 crisp, chroma-keyed, zero-fringe transparent pixel-art emote sprites
  from the 4x4 generated emote sheet into portrait-gallery/data/_emotes/sprites/.
- Provides EmoteFilter.apply(...) & auto-mapping from layer3_classification.json notes
  so any FACE_PLUS_EMOTE portrait gets clean, zero-drift pixel-art emote overlays
  anchored automatically relative to faceBbox.
"""

from __future__ import annotations

import argparse
import json
from pathlib import Path
from typing import Any

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
EMOTE_DIR = ROOT / "data" / "_emotes"
SPRITES_RAW_DIR = EMOTE_DIR / "sprites_native"
SPRITES_DIR = EMOTE_DIR / "sprites"

# Exact 4x4 layout matching emote_grid_template.png -> (name, target_max_px_on_128_portrait)
EMOTE_GRID_SPEC: list[tuple[str, int]] = [
    # Row 1
    ("anger_vein", 18),
    ("exclamation", 20),
    ("double_exclamation", 20),
    ("shock_lines", 22),
    # Row 2
    ("heart_big", 16),
    ("heart_small", 12),
    ("heart_pair", 18),
    ("sparkles", 22),
    # Row 3
    ("music_double", 20),
    ("music_single", 16),
    ("steam_puff", 20),
    ("sweat_drop", 15),
    # Row 4
    ("annoyance_squiggle", 20),
    ("zzz_sleep", 22),
    ("question_mark", 19),
    ("gloom_lines", 22),
]


def _center_sample_cell(cell_rgb: np.ndarray, gw: int, gh: int) -> np.ndarray:
    """Sample inner 44% core of each logical pixel block -> zero JPEG/edge blur."""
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


def _chroma_key_and_clean(rgb: np.ndarray) -> np.ndarray:
    """Remove #00FF00 neon green background + eliminate any green JPEG fringe -> crisp 1-bit alpha RGBA."""
    r = rgb[..., 0].astype(np.int16)
    g = rgb[..., 1].astype(np.int16)
    b = rgb[..., 2].astype(np.int16)
    max_rb = np.maximum(r, b)

    # Pure green & strong green-fringe pixels -> transparent
    is_green = ((g - max_rb) > 36) & (g > 90)
    alpha = np.where(is_green, 0, 255).astype(np.uint8)

    # Mild green spill on surviving outline pixels -> clamp G down to max(R, B)
    clean_rgb = rgb.copy()
    spill = (alpha == 255) & (g > max_rb + 12)
    clean_rgb[spill, 1] = np.clip(max_rb[spill], 0, 255).astype(np.uint8)

    # Remove isolated 1px speckles (alpha=255 with 0 opaque 4-neighbors)
    h, w = alpha.shape
    for y in range(h):
        for x in range(w):
            if alpha[y, x] == 0:
                continue
            nbrs = 0
            if y > 0 and alpha[y - 1, x] > 0:
                nbrs += 1
            if y + 1 < h and alpha[y + 1, x] > 0:
                nbrs += 1
            if x > 0 and alpha[y, x - 1] > 0:
                nbrs += 1
            if x + 1 < w and alpha[y, x + 1] > 0:
                nbrs += 1
            if nbrs == 0:
                alpha[y, x] = 0

    rgba = np.dstack([clean_rgb, alpha])
    return rgba


def _tight_crop_rgba(rgba: np.ndarray) -> np.ndarray:
    ys, xs = np.where(rgba[..., 3] > 0)
    if len(xs) == 0:
        return rgba
    return rgba[ys.min() : ys.max() + 1, xs.min() : xs.max() + 1]


def _quantize_rgba(rgba: np.ndarray, max_colors: int = 10) -> np.ndarray:
    """Quantize opaque pixels cleanly to <= max_colors crisp pixel-art palette entries."""
    fg = rgba[..., 3] > 0
    if fg.sum() < 4:
        return rgba
    pts = rgba[fg, :3]
    if len(np.unique(pts, axis=0)) <= max_colors:
        return rgba
    strip = Image.fromarray(pts.reshape(1, -1, 3), "RGB")
    pal = strip.quantize(colors=max_colors, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
    q = np.array(strip.quantize(palette=pal, dither=Image.Dither.NONE).convert("RGB")).reshape(-1, 3)
    out = rgba.copy()
    out[fg, :3] = q
    return out


def _resize_pixel_art(rgba: np.ndarray, target_max_px: int) -> np.ndarray:
    h, w, _ = rgba.shape
    m = max(h, w)
    if m <= target_max_px:
        return rgba
    scale = target_max_px / m
    nw = max(4, int(round(w * scale)))
    nh = max(4, int(round(h * scale)))
    # Resize RGB and alpha cleanly with NEAREST to keep crisp 1-bit pixel art edges
    im = Image.fromarray(rgba, "RGBA").resize((nw, nh), Image.Resampling.NEAREST)
    return _tight_crop_rgba(np.array(im))


def extract_emotes(sheet_path: Path, logical_grid: int = 34) -> dict[str, str]:
    """Extract all 16 emotes from the 4x4 generated sheet into native & portrait-ready transparent PNGs."""
    SPRITES_RAW_DIR.mkdir(parents=True, exist_ok=True)
    SPRITES_DIR.mkdir(parents=True, exist_ok=True)

    im = np.array(Image.open(sheet_path).convert("RGB"))
    gh_tot, gw_tot, _ = im.shape
    g, gutter, t_cw = 4, 12, 240
    tot = g * t_cw + (g + 1) * gutter
    sx, sy = gw_tot / tot, gh_tot / tot

    saved: dict[str, str] = {}
    showcase_items: list[tuple[str, np.ndarray]] = []

    for idx, (name, target_max) in enumerate(EMOTE_GRID_SPEC):
        r, c = divmod(idx, g)
        cx0 = int(round((gutter + c * (t_cw + gutter)) * sx)) + 2
        cy0 = int(round((gutter + r * (t_cw + gutter)) * sy)) + 2
        cx1 = int(round((gutter + c * (t_cw + gutter) + t_cw) * sx)) - 2
        cy1 = int(round((gutter + r * (t_cw + gutter) + t_cw) * sy)) - 2
        cell = im[cy0:cy1, cx0:cx1]

        sampled = _center_sample_cell(cell, logical_grid, logical_grid)
        rgba_native = _quantize_rgba(_tight_crop_rgba(_chroma_key_and_clean(sampled)), max_colors=10)
        rgba_sprite = _resize_pixel_art(rgba_native, target_max)

        Image.fromarray(rgba_native, "RGBA").save(SPRITES_RAW_DIR / f"{name}.png")
        dst = SPRITES_DIR / f"{name}.png"
        Image.fromarray(rgba_sprite, "RGBA").save(dst)
        saved[name] = str(dst)
        showcase_items.append((f"{name} ({rgba_sprite.shape[1]}x{rgba_sprite.shape[0]})", rgba_sprite))
        print(f"  [{idx:2d}] {name:20s}: native={rgba_native.shape[1]}x{rgba_native.shape[0]} -> portrait={rgba_sprite.shape[1]}x{rgba_sprite.shape[0]}")

    # Render 5x QA showcase on checkerboard
    cols, rows = 4, 4
    tile = 140
    pad = 12
    board = Image.new("RGB", (cols * tile + (cols + 1) * pad, rows * (tile + 22) + (rows + 1) * pad), (22, 22, 28))
    draw = ImageDraw.Draw(board)
    for idx, (lbl, sp) in enumerate(showcase_items):
        r, c = divmod(idx, cols)
        x = pad + c * (tile + pad)
        y = pad + r * (tile + 22 + pad)
        draw.text((x + 2, y), lbl, fill=(255, 240, 160))
        # Checkerboard tile
        cb = np.zeros((tile, tile, 3), dtype=np.uint8)
        for yy in range(tile):
            for xx in range(tile):
                cb[yy, xx] = (224, 224, 232) if ((xx // 10 + yy // 10) % 2 == 0) else (196, 196, 208)
        cb_im = Image.fromarray(cb, "RGB").convert("RGBA")
        sp_im = Image.fromarray(sp, "RGBA")
        sc = 5
        sp_big = sp_im.resize((sp_im.width * sc, sp_im.height * sc), Image.Resampling.NEAREST)
        ox = (tile - sp_big.width) // 2
        oy = (tile - sp_big.height) // 2
        cb_im.alpha_composite(sp_big, (ox, oy))
        board.paste(cb_im.convert("RGB"), (x, y + 20))

    showcase_path = EMOTE_DIR / "emotes_extracted_showcase.png"
    board.save(showcase_path)
    print(f"Saved extracted showcase -> {showcase_path}")
    return saved


# ---------------------------------------------------------------------------
# Reusable Emote Filter Compositor
# ---------------------------------------------------------------------------

def _anchor_xy(
    bbox: tuple[int, int, int, int],
    sp_w: int,
    sp_h: int,
    anchor: str,
    dx: int = 0,
    dy: int = 0,
) -> tuple[int, int]:
    """Compute crisp integer (x, y) placement relative to faceBbox without covering eyes/mouth."""
    bx, by, bw, bh = bbox
    if anchor == "top_right":
        x = bx + bw + 4
        y = by - sp_h // 2 - 2
    elif anchor == "top_left":
        x = bx - sp_w - 4
        y = by - sp_h // 2 - 2
    elif anchor == "mid_right":
        x = bx + bw + 6
        y = by + bh // 3 - sp_h // 2
    elif anchor == "mid_left":
        x = bx - sp_w - 6
        y = by + bh // 3 - sp_h // 2
    elif anchor == "bottom_right":
        x = bx + bw + 8
        y = by + bh + 4
    elif anchor == "bottom_left":
        x = bx - sp_w - 8
        y = by + bh + 4
    elif anchor == "temple_right":
        x = bx + bw - 2
        y = by - 2
    elif anchor == "temple_left":
        x = bx - sp_w + 2
        y = by - 2
    else:
        x = bx + bw + 4
        y = by - 4

    x = max(2, min(126 - sp_w, x + dx))
    y = max(2, min(126 - sp_h, y + dy))
    return int(x), int(y)


def map_note_to_filter_ops(note: str) -> list[dict[str, Any]]:
    """Map a layer3_classification.json FACE_PLUS_EMOTE note -> list of emote filter overlay ops."""
    n = note.lower()
    if "anger vein" in n:
        return [{"emote": "anger_vein", "anchor": "top_right", "dx": 2, "dy": -4}]
    if "shock lines" in n:
        return [
            {"emote": "shock_lines", "anchor": "top_right", "dx": 4, "dy": -8},
            {"emote": "shock_lines", "anchor": "top_left", "dx": -4, "dy": -8, "flip_x": True},
        ]
    if "exclamation" in n:
        anc = "top_left" if "top-left" in n else "top_right"
        em = "double_exclamation" if "hair spikes" in n else "exclamation"
        return [{"emote": em, "anchor": anc, "dx": 0, "dy": -6}]
    if "annoyance" in n or "annoyed squiggle" in n:
        return [{"emote": "annoyance_squiggle", "anchor": "top_right", "dx": 4, "dy": -6}]
    if "two red hearts" in n:
        return [
            {"emote": "heart_big", "anchor": "top_right", "dx": 4, "dy": -4},
            {"emote": "heart_small", "anchor": "top_left", "dx": -4, "dy": 4},
        ]
    if "small red heart" in n:
        anc = "top_left" if "top-left" in n else "top_right"
        return [{"emote": "heart_small", "anchor": anc, "dx": 0, "dy": -2}]
    if "red heart" in n:
        return [{"emote": "heart_big", "anchor": "top_right", "dx": 4, "dy": -4}]
    if "sparkles" in n:
        return [
            {"emote": "sparkles", "anchor": "top_right", "dx": 4, "dy": -4},
            {"emote": "sparkles", "anchor": "top_left", "dx": -4, "dy": 6, "flip_x": True},
        ]
    if "steam" in n or "mist" in n:
        return [
            {"emote": "steam_puff", "anchor": "top_right", "dx": 4, "dy": -6},
            {"emote": "steam_puff", "anchor": "top_left", "dx": -4, "dy": -4, "flip_x": True},
        ]
    if "blue music" in n:
        return [{"emote": "music_double", "anchor": "bottom_right", "dx": 2, "dy": 4}]
    if "music" in n:
        return [
            {"emote": "music_double", "anchor": "top_right", "dx": 4, "dy": -4},
            {"emote": "music_single", "anchor": "bottom_left", "dx": -2, "dy": 6},
        ]
    if "zzz" in n or "sleep" in n:
        return [{"emote": "zzz_sleep", "anchor": "top_left", "dx": -4, "dy": -8}]
    if "sweat" in n:
        return [{"emote": "sweat_drop", "anchor": "temple_right", "dx": 4, "dy": 2}]
    if "question" in n:
        return [{"emote": "question_mark", "anchor": "top_right", "dx": 4, "dy": -6}]
    if "gloom" in n:
        return [{"emote": "gloom_lines", "anchor": "top_right", "dx": 2, "dy": -2}]
    return []


class EmoteFilter:
    """Apply crisp pixel-art emote overlays onto any 128x128 RGBA portrait frame."""

    def __init__(self, sprites_dir: Path = SPRITES_DIR) -> None:
        self.sprites_dir = sprites_dir
        self._cache: dict[str, Image.Image] = {}

    def get_sprite(self, name: str, flip_x: bool = False) -> Image.Image:
        key = f"{name}:{'fx' if flip_x else 'n'}"
        if key not in self._cache:
            im = Image.open(self.sprites_dir / f"{name}.png").convert("RGBA")
            if flip_x:
                im = im.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            self._cache[key] = im
        return self._cache[key]

    def apply(
        self,
        portrait: Image.Image,
        bbox: tuple[int, int, int, int],
        ops: list[dict[str, Any]],
    ) -> Image.Image:
        out = portrait.convert("RGBA").copy()
        for op in ops:
            sp = self.get_sprite(op["emote"], flip_x=bool(op.get("flip_x", False)))
            x, y = _anchor_xy(bbox, sp.width, sp.height, op.get("anchor", "top_right"), op.get("dx", 0), op.get("dy", 0))
            out.alpha_composite(sp, (x, y))
        return out

    def apply_by_note(self, portrait: Image.Image, bbox: tuple[int, int, int, int], note: str) -> Image.Image:
        return self.apply(portrait, bbox, map_note_to_filter_ops(note))


def run_demo() -> None:
    """Demonstrate the Emote Filter on real generated Layer 3 portraits from our 5 review NPCs."""
    ef = EmoteFilter()
    review_root = ROOT / "qa" / "layer3_review_5npcs"
    demos = [
        ("Abigail s5 + Anger Vein", review_root / "vanilla_abigail_default/frames/005.png", (35, 39, 40, 40), "red anger vein mark top-right"),
        ("Abigail s7 + Shock Lines", review_root / "vanilla_abigail_default/frames/007.png", (35, 39, 40, 40), "shocked gasp + shock lines around head"),
        ("Maru s9 + Exclamation", review_root / "vanilla_maru_default/frames/009.png", (53, 33, 40, 40), "shock exclamation mark top-right"),
        ("Caroline s5 + Mini Heart", review_root / "vanilla_caroline_default/frames/005.png", (49, 27, 40, 40), "small red heart top-left + wink"),
        ("Caroline s8 + Two Hearts", review_root / "vanilla_caroline_default/frames/008.png", (49, 27, 40, 40), "two red hearts left & right + blush"),
        ("Sophia s13 + Sparkles", review_root / "sve_sophia_default/frames/013.png", (44, 29, 40, 40), "sparkles around head + happy smile"),
        ("Roslin s12 + Steam Puff", review_root / "others_roslin_default/frames/012.png", (45, 25, 40, 40), "embarrassed blush + steam/mist clouds"),
        ("Roslin s11 + Music Notes", review_root / "others_roslin_default/frames/011.png", (45, 25, 40, 40), "music notes top-right & bottom-left + singing"),
        ("Maru s5 + Annoyance", review_root / "vanilla_maru_default/frames/005.png", (53, 33, 40, 40), "annoyance squiggles top-right"),
        ("Sophia s9 + Zzz Sleep", review_root / "sve_sophia_default/frames/009.png", (44, 29, 40, 40), "sleeping eyes + Zzz emote top-left"),
        ("Maru s2 + Sweat Drop", review_root / "vanilla_maru_default/frames/002.png", (53, 33, 40, 40), "shock/sweat tick mark top-right"),
        ("Sophia s6 + Gloom Lines", review_root / "sve_sophia_default/frames/006.png", (44, 29, 40, 40), "gloom lines"),
    ]

    bg = np.zeros((128, 128, 3), dtype=np.uint8)
    for y in range(128):
        for x in range(128):
            bg[y, x] = (224, 224, 232) if ((x // 8 + y // 8) % 2 == 0) else (206, 206, 216)

    def to_rgb(im: Image.Image) -> Image.Image:
        arr = np.array(im.convert("RGBA"))
        a = arr[..., 3:4] / 255.0
        comp = (arr[..., :3] * a + bg * (1.0 - a)).astype(np.uint8)
        return Image.fromarray(comp, "RGB")

    cols = 4
    rows = (len(demos) + cols - 1) // cols
    ts, pad = 256, 10
    board = Image.new("RGB", (cols * ts + (cols + 1) * pad, rows * (ts + 20) + (rows + 1) * pad), (20, 20, 26))
    draw = ImageDraw.Draw(board)
    for idx, (lbl, path, bbox, note) in enumerate(demos):
        if not path.is_file():
            continue
        p_im = Image.open(path).convert("RGBA")
        out_im = ef.apply_by_note(p_im, bbox, note)
        r, c = divmod(idx, cols)
        x = pad + c * (ts + pad)
        y = pad + r * (ts + 20 + pad)
        draw.text((x + 2, y), lbl, fill=(255, 240, 160))
        board.paste(to_rgb(out_im).resize((ts, ts), Image.Resampling.NEAREST), (x, y + 18))

    out_path = EMOTE_DIR / "emote_filter_demo_showcase.png"
    board.save(out_path)
    print(f"Saved emote filter demo -> {out_path}")


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    sub = p.add_subparsers(dest="cmd", required=True)
    pe = sub.add_parser("extract")
    pe.add_argument("sheet", type=Path)
    pe.add_argument("--grid-res", type=int, default=34)

    pd = sub.add_parser("demo")

    pa = sub.add_parser("apply")
    pa.add_argument("portrait", type=Path)
    pa.add_argument("out", type=Path)
    pa.add_argument("--bbox", required=True, help="x0,y0,w,h")
    pa.add_argument("--note", default="")
    pa.add_argument("--emote", default="")
    pa.add_argument("--anchor", default="top_right")

    args = p.parse_args()
    if args.cmd == "extract":
        extract_emotes(args.sheet, logical_grid=args.grid_res)
    elif args.cmd == "demo":
        run_demo()
    elif args.cmd == "apply":
        ef = EmoteFilter()
        bbox = tuple(int(v) for v in args.bbox.split(","))
        im = Image.open(args.portrait).convert("RGBA")
        if args.note:
            res = ef.apply_by_note(im, bbox, args.note)
        else:
            res = ef.apply(im, bbox, [{"emote": args.emote, "anchor": args.anchor}])
        args.out.parent.mkdir(parents=True, exist_ok=True)
        res.save(args.out)
        print(f"Saved -> {args.out}")
