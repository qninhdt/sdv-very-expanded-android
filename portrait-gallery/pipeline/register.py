#!/usr/bin/env python3
"""Register a generated raw image into portrait-gallery/data/ and update manifest.json."""

from __future__ import annotations

import argparse
import json
import threading
from pathlib import Path

import numpy as np
from PIL import Image

from catalog import DATA_DIR, sync_all
from cutout import process_cell

_SYNC_LOCK = threading.Lock()


def register_design(
    group: str,
    npc_id: str,
    outfit: str,
    raw_src: Path,
    chroma: str = "auto",
    body_and_face: str = "",
    pose: str = "",
    outfit_notes: str = "",
    prompt: str = "",
    sync: bool = True,
) -> Path:
    npc_dir = DATA_DIR / group / npc_id
    dst = npc_dir / "designs" / f"{outfit}.png"
    dst.parent.mkdir(parents=True, exist_ok=True)
    with Image.open(raw_src) as im:
        rgba = np.array(im.convert("RGBA"))
    tile = process_cell(rgba, tile_size=128, chroma=chroma)
    tile.save(dst, format="PNG")
    _update_char_json(npc_dir, outfit, body_and_face, pose, outfit_notes, prompt)
    if sync:
        with _SYNC_LOCK:
            sync_all()
    return dst


def register_sheet(
    group: str,
    npc_id: str,
    outfit: str,
    raw_src: Path,
    gen_cols: int,
    gen_rows: int,
    chroma: str = "auto",
    outfit_notes: str = "",
    prompt: str = "",
) -> Path:
    npc_dir = DATA_DIR / group / npc_id
    orig_path = npc_dir / "original" / f"{outfit}.png"
    if not orig_path.is_file():
        raise FileNotFoundError(f"Missing original reference sheet: {orig_path}")

    with Image.open(orig_path) as orig_im:
        orig_rgba = orig_im.convert("RGBA")
        ow, oh = orig_rgba.size
        o_cols = max(1, ow // 64)
        o_rows = max(1, oh // 64)
        alpha = orig_rgba.getchannel("A")
        target_slots = []
        for idx in range(o_cols * o_rows):
            x, y = (idx % o_cols) * 64, (idx // o_cols) * 64
            if alpha.crop((x, y, x + 64, y + 64)).getbbox():
                target_slots.append(((idx % o_cols) * 128, (idx // o_cols) * 128))

    with Image.open(raw_src) as raw_im:
        rgb = np.array(raw_im.convert("RGB"))
    rh, rw, _ = rgb.shape
    cw, ch = rw / gen_cols, rh / gen_rows

    out_sheet = Image.new("RGBA", (o_cols * 128, o_rows * 128), (0, 0, 0, 0))
    for i, (tx, ty) in enumerate(target_slots):
        gr, gc = divmod(i, gen_cols)
        if gr >= gen_rows:
            break
        y0, y1 = int(round(gr * ch)), int(round((gr + 1) * ch))
        x0, x1 = int(round(gc * cw)), int(round((gc + 1) * cw))
        tile = process_cell(rgb[y0:y1, x0:x1], tile_size=128, chroma=chroma)
        out_sheet.paste(tile, (tx, ty))

    dst = npc_dir / "output" / f"{outfit}.png"
    dst.parent.mkdir(parents=True, exist_ok=True)
    out_sheet.save(dst, format="PNG")
    # Also ensure cell 0 is saved as designs/<outfit>.png if not already present
    design_dst = npc_dir / "designs" / f"{outfit}.png"
    if not design_dst.is_file():
        out_sheet.crop((0, 0, 128, 128)).save(design_dst, format="PNG")

    _update_char_json(npc_dir, outfit, "", "", outfit_notes, prompt)
    sync_all()
    return dst


def _update_char_json(
    npc_dir: Path,
    outfit: str,
    body_and_face: str,
    pose: str,
    outfit_notes: str,
    prompt: str,
) -> None:
    cfile = npc_dir / "character.json"
    if not cfile.is_file():
        return
    data = json.loads(cfile.read_text(encoding="utf-8"))
    if body_and_face:
        data.setdefault("designSpec", {})["bodyAndFace"] = body_and_face
    if pose:
        data.setdefault("designSpec", {})["pose"] = pose
    o = data.setdefault("outfits", {}).setdefault(outfit, {"label": outfit.replace("_", " ").title()})
    if outfit_notes:
        o["notes"] = outfit_notes
    if prompt:
        o["prompt"] = prompt
    tmp_cfile = cfile.with_suffix(".json.tmp")
    tmp_cfile.write_text(json.dumps(data, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    tmp_cfile.replace(cfile)


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("mode", choices=("design", "sheet"))
    p.add_argument("group")
    p.add_argument("npc_id")
    p.add_argument("outfit")
    p.add_argument("raw_src", type=Path)
    p.add_argument("--cols", type=int, default=1)
    p.add_argument("--rows", type=int, default=1)
    p.add_argument("--chroma", default="auto")
    p.add_argument("--body", default="")
    p.add_argument("--pose", default="")
    p.add_argument("--notes", default="")
    p.add_argument("--prompt", default="")
    args = p.parse_args()

    if args.mode == "design":
        out = register_design(
            args.group, args.npc_id, args.outfit, args.raw_src,
            chroma=args.chroma, body_and_face=args.body, pose=args.pose,
            outfit_notes=args.notes, prompt=args.prompt,
        )
    else:
        out = register_sheet(
            args.group, args.npc_id, args.outfit, args.raw_src,
            gen_cols=args.cols, gen_rows=args.rows, chroma=args.chroma,
            outfit_notes=args.notes, prompt=args.prompt,
        )
    print(f"Registered: {out}")


if __name__ == "__main__":
    main()
