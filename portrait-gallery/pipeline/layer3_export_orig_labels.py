#!/usr/bin/env python3
"""Export crisp [Tile 0 | Tile k] contact sheets for all 475 unique (NPC, FACE_slot) pairs for visual emotion labeling."""

from __future__ import annotations

import json
from collections import defaultdict
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
DATA_DIR = ROOT / "data"
OUT_DIR = ROOT / "qa" / "layer3_orig_emotions"
INDEX_JSON = OUT_DIR / "orig_slots_index.json"


def load_tile(sheet_path: Path, slot_idx: int) -> Image.Image:
    with Image.open(sheet_path) as im:
        rgba = im.convert("RGBA")
        cols = max(1, rgba.width // 64)
        r, c = divmod(slot_idx, cols)
        return rgba.crop((c * 64, r * 64, (c + 1) * 64, (r + 1) * 64))


def render_pair(t0: Image.Image, tk: Image.Image, label: str) -> Image.Image:
    # 2x nearest = 128x128 each -> 260x148 strip
    sz = 128
    canvas = Image.new("RGB", (sz * 2 + 4, sz + 20), (26, 26, 32))
    draw = ImageDraw.Draw(canvas)
    bg = Image.new("RGBA", (64, 64), (212, 212, 220, 255))

    def comp(t: Image.Image) -> Image.Image:
        c = bg.copy()
        c.alpha_composite(t)
        return c.convert("RGB").resize((sz, sz), Image.Resampling.NEAREST)

    canvas.paste(comp(t0), (0, 20))
    canvas.paste(comp(tk), (sz + 4, 20))
    draw.text((4, 4), label, fill=(255, 240, 150))
    return canvas


def main() -> None:
    d = json.loads((DATA_DIR / "layer3_classification.json").read_text(encoding="utf-8"))

    # Collect unique (npc_key, slot_idx) across all sheets, preferring 'default' sheet as visual representative
    uniq: dict[tuple[str, int], dict] = {}
    for sid, sd in d["sheets"].items():
        if sd["outfit"] in ("mask", "freckles"):
            continue
        npc = sd["npc_key"]
        for k, sl in sd["slots"].items():
            if sl["final_class"] not in ("FACE_PURE", "FACE_PLUS_EMOTE"):
                continue
            s_idx = int(k)
            key = (npc, s_idx)
            cand = {
                "npc_key": npc,
                "group": npc.split("/")[0],
                "npc_id": npc.split("/")[1],
                "slot": s_idx,
                "rep_outfit": sd["outfit"],
                "orig_path": sd["orig_path"],
                "final_class": sl["final_class"],
                "emote": sl.get("sub_type") if sl["final_class"] == "FACE_PLUS_EMOTE" else None,
            }
            if key not in uniq or sd["outfit"] == "default":
                uniq[key] = cand

    items = sorted(uniq.values(), key=lambda x: (x["group"], x["npc_id"], x["slot"]))
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    for old in OUT_DIR.glob("page_*.png"):
        old.unlink()

    # Pack 32 pairs per page (4 cols x 8 rows) -> ~15 compact crisp pages!
    per_page = 32
    cols = 4
    sw, sh = 260, 148
    pad = 8
    pages = []

    for idx_start in range(0, len(items), per_page):
        chunk = items[idx_start : idx_start + per_page]
        pnum = idx_start // per_page + 1
        rows = (len(chunk) + cols - 1) // cols
        W = cols * sw + (cols + 1) * pad
        H = rows * sh + (rows + 1) * pad + 24
        board = Image.new("RGB", (W, H), (16, 16, 20))
        draw = ImageDraw.Draw(board)
        draw.text(
            (pad, 5),
            f"Original Emotion Labeling — Page {pnum:02d} (#{idx_start+1:03d}..#{idx_start+len(chunk):03d} / {len(items)})",
            fill=(235, 235, 245),
        )
        for i, it in enumerate(chunk):
            gid = idx_start + i + 1
            it["id"] = gid
            r, c = divmod(i, cols)
            x = pad + c * (sw + pad)
            y = 24 + pad + r * (sh + pad)
            t0 = load_tile(Path(it["orig_path"]), 0)
            tk = load_tile(Path(it["orig_path"]), it["slot"])
            em = f" [{it['emote']}]" if it["emote"] else ""
            lbl = f"#{gid:03d} {it['npc_id']} s{it['slot']}{em}"
            board.paste(render_pair(t0, tk, lbl), (x, y))
        p_path = OUT_DIR / f"page_{pnum:02d}.png"
        board.save(p_path, format="PNG")
        pages.append(str(p_path))

    INDEX_JSON.write_text(json.dumps({"total": len(items), "pages": pages, "items": items}, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"Exported {len(items)} unique (NPC, FACE_slot) pairs across {len(pages)} contact sheets in {OUT_DIR}")


if __name__ == "__main__":
    main()
