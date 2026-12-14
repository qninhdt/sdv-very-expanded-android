#!/usr/bin/env python3
"""Centralized Layer 3 Prompt Builder & Validator (Single Source of Truth — zero prompt boilerplate in JSON)."""

from __future__ import annotations

import argparse
import json
from pathlib import Path
from typing import Any

from catalog import GROUPS
from layer3_grid_batch import choose_grid_dim

ROOT = Path(__file__).resolve().parent.parent
DATA_DIR = ROOT / "data"
CLASSIFICATION_JSON = DATA_DIR / "layer3_classification.json"

BANNED_PINK_ELEPHANT = (
    "no emote",
    "no symbol",
    "no floating",
    "no anger",
    "no heart",
    "no music",
    "without emote",
    "without symbol",
)


def _cell_coord_name(idx: int, g: int) -> str:
    r, c = divmod(idx, g)
    return f"Row {r + 1}, Col {c + 1} (Cell {idx})"


def resolve_outfit_bbox(d: dict[str, Any], outfit: str) -> list[int] | None:
    outfits = d.get("outfits", {})
    ocfg = outfits.get(outfit, {})
    if "faceBbox" in ocfg:
        return ocfg["faceBbox"]
    mirror = ocfg.get("mirrorOf")
    if mirror and mirror in outfits and "faceBbox" in outfits[mirror]:
        return outfits[mirror]["faceBbox"]
    if "default" in outfits and "faceBbox" in outfits["default"]:
        return outfits["default"]["faceBbox"]
    return None


def get_sheet_face_batches(group: str, npc_id: str, outfit: str, cls_data: dict[str, Any] | None = None) -> list[dict[str, Any]]:
    """Return 1 or 2 grid batches (<=16 slots each) for Wave 1 (FACE_PURE + FACE_PLUS_EMOTE) of a sheet."""
    if cls_data is None:
        cls_data = json.loads(CLASSIFICATION_JSON.read_text(encoding="utf-8"))
    sid = f"{group}/{npc_id}:{outfit}"
    sdata = cls_data["sheets"].get(sid)
    if not sdata:
        return []
    face_slots = sorted(
        int(k)
        for k, sl in sdata["slots"].items()
        if sl["final_class"] in ("FACE_PURE", "FACE_PLUS_EMOTE")
    )
    if not face_slots:
        return []

    # Split into batches of at most 16 (4x4); for <= 16 slots this is always 1 single batch!
    batches: list[dict[str, Any]] = []
    for b_idx, start in enumerate(range(0, len(face_slots), 16), start=1):
        chunk = face_slots[start : start + 16]
        g = choose_grid_dim(len(chunk))
        batches.append({
            "batch_index": b_idx,
            "total_batches": (len(face_slots) + 15) // 16,
            "grid_dim": g,
            "slots": chunk,
            "black_cells": g * g - len(chunk),
        })
    return batches


def build_grid_prompt(
    group: str,
    npc_id: str,
    outfit: str,
    template_path: Path,
    slots: list[int],
    grid_dim: int,
    bbox: list[int],
    scale: int,
) -> str:
    """Build the clean, pink-elephant-free pixel-grid edit prompt from data-only character.json fields."""
    cfile = DATA_DIR / group / npc_id / "character.json"
    d = json.loads(cfile.read_text(encoding="utf-8"))
    es = d["expressionSet"]
    name = d["name"]
    bw, bh = bbox[2], bbox[3]
    n_active = len(slots)
    n_black = grid_dim * grid_dim - n_active

    black_note = ""
    black_rule = ""
    if n_black > 0:
        black_coords = ", ".join(_cell_coord_name(i, grid_dim) for i in range(n_active, grid_dim * grid_dim))
        black_note = f"; Cells 0..{n_active - 1} contain {name}'s face and the remaining {n_black} unused cell(s) are SOLID PURE BLACK `#000000`"
        black_rule = f"\n- Keep all unused black cells ({black_coords}) 100% SOLID PURE BLACK `#000000` completely empty."

    cell_lines = []
    # Standard fallback expressions for FACE_ON_SUB_BASE slots not present in primary expressionSet
    fallback_cycle = [
        ("Warm Alluring Smile", "relaxed softly arched brows", "bright affectionate sparkling eyes", "warm inviting upturned smile", "soft rosy cheek blush"),
        ("Vulnerable Pouty Sadness", "gently furrowed upturned inner brows", "glistening downcast tender eyes", "delicate pouting downturned lips", "pale rosy tint"),
        ("Feisty Fierce Glare", "sharply angled furrowed brows", "intense fiery narrowed eyes", "sharp downturned angry pout with tight scowling lips", "flushed cheeks"),
        ("Infatuated Sultry Blush", "softly raised bashful brows", "glistening half-lidded bedroom eyes", "slightly parted shy smiling lips", "rich pixel-dithered rosy blush across cheeks and nose"),
        ("Flustered Wide-Eyed Shock", "high arched startled brows", "wide round sparkling eyes", "small surprised open O-mouth", "bright flustered blush"),
        ("Radiant Flirty Laugh", "happy lifted curved brows", "joyful smiling closed-arc eyes", "open cheerful laughing smile", "warm rosy laughing blush"),
    ]
    for c_idx, s_idx in enumerate(slots):
        sp = es["slots"].get(str(s_idx))
        if sp is None:
            if d.get("sourceModId"):
                raise ValueError(f"Missing expression metadata for {group}/{npc_id}:{outfit} slot {s_idx}")
            lbl, br, ey, mo, ch = fallback_cycle[s_idx % len(fallback_cycle)]
            sp = {"label": lbl, "brows": br, "eyes": ey, "mouth": mo, "cheeks": ch}
        coord = _cell_coord_name(c_idx, grid_dim)
        if direction := sp.get("sourceDirection"):
            cell_lines.append(f"  - {coord} (source slot {s_idx}) — {direction}")
            continue
        cell_lines.append(
            f"  - {coord} — {sp['label']}: {sp['brows']}; {sp['eyes']}; {sp['mouth']}; {sp['cheeks']}."
        )
    cells_block = "\n".join(cell_lines)

    ocfg = d.get("outfits", {}).get(outfit, {})
    acc_txt = (ocfg.get("accessories", "") + " " + d.get("designSpec", {}).get("bodyAndFace", "")).lower()
    glasses_rule = ""
    if "glass" in acc_txt or "spectacle" in acc_txt or npc_id in ("faye", "maru", "harvey", "claire", "blair", "flor"):
        glasses_rule = "\n- CRITICAL GLASSES LOCK: If the input face wears glasses (even thin delicate pink/gold/wire oval frames), KEEP THE ENTIRE GLASSES FRAME, NOSE BRIDGE, AND LENSES 100% VISIBLE AND INTACT ON EVERY SINGLE ACTIVE CELL — NEVER erase or omit her glasses!"

    return f"""Edit the input image (a 1:1 {grid_dim}x{grid_dim} grid of {bw}x{bh} native pixel-art tight face crops of {name} separated by solid pure black #000000 gutters, each logical pixel rendered as a crisp {scale}x{scale} square block{black_note}).

STRICT PIXEL-GRID LOCK RULES:
- Treat every active cell STRICTLY as native low-resolution {bw}x{bh} Korean anime pixel art (Oho Davi style) enlarged {scale}x. Every eyelash, iris pixel, catchlight, pixel-dithered blush, and lip MUST sit cleanly on the EXACT SAME chunky square pixel grid as the input (crisp blocky pixel art, zero smooth HD lines, zero blurry airbrushing, zero text).
- Keep EVERY solid pure black #000000 grid gutter between cells and around the outer edge 100% untouched. Keep EVERY hair strand, bang lock, glasses frame, hat/earmuff edge, jawline, hand/finger edge, nose dot position, iris palette, harmonized colored linework, and skin tone palette 100% IDENTICAL to the input so every cell pastes directly back into the 128x128 sprite seamlessly.{glasses_rule}{black_rule}
- Character expression vibe: {es['sensualTone']}.

EXPRESSION EDITS (update ONLY eyes, eyebrows, mouth, and cheek blush/tears in each active cell):
{cells_block}"""


def validate_all() -> None:
    cls_data = json.loads(CLASSIFICATION_JSON.read_text(encoding="utf-8"))
    errors: list[str] = []
    checked_npcs = 0
    checked_sheets = 0
    checked_prompts = 0
    total_batches = 0
    grid_dist = {2: 0, 3: 0, 4: 0}

    for g in GROUPS:
        gdir = DATA_DIR / g
        if not gdir.is_dir():
            continue
        for nd in sorted(gdir.iterdir()):
            cf = nd / "character.json"
            if not cf.is_file():
                continue
            npc_key = f"{g}/{nd.name}"
            d = json.loads(cf.read_text(encoding="utf-8"))
            if npc_key == "rsv/raeriyala":
                continue
            checked_npcs += 1

            # 1. Verify NO prompt boilerplate leaked into character.json
            raw_txt = cf.read_text(encoding="utf-8").lower()
            for leaked in ("strict pixel-grid lock", "korean anime pixel art (oho davi", "zero blurry airbrushing"):
                if leaked in raw_txt:
                    errors.append(f"{npc_key}: leaked prompt boilerplate in character.json ({leaked})")

            es = d.get("expressionSet")
            if not es or not es.get("slots"):
                errors.append(f"{npc_key}: missing expressionSet")
                continue

            # 2. Check every non-mirrored sheet in classification
            for sid, sdata in cls_data["sheets"].items():
                if sdata["npc_key"] != npc_key or sdata["outfit"] in ("mask", "freckles"):
                    continue
                # Skip mirrored sheets
                if all(sl["final_class"] == "COPY_EXACT" for sl in sdata["slots"].values()):
                    continue
                outfit = sdata["outfit"]
                batches = get_sheet_face_batches(g, nd.name, outfit, cls_data)
                if not batches:
                    continue
                checked_sheets += 1
                bbox = resolve_outfit_bbox(d, outfit)
                if not bbox or len(bbox) != 4:
                    errors.append(f"{sid}: missing faceBbox")
                    continue
                x0, y0, bw, bh = bbox
                if not (0 <= x0 and 0 <= y0 and x0 + bw <= 128 and y0 + bh <= 128 and 32 <= bw <= 48 and 32 <= bh <= 48):
                    errors.append(f"{sid}: invalid faceBbox {bbox}")

                for b in batches:
                    total_batches += 1
                    grid_dist[b["grid_dim"]] += 1
                    for s_idx in b["slots"]:
                        if str(s_idx) not in es["slots"]:
                            errors.append(f"{sid}: missing slot {s_idx} in expressionSet")
                    if all(str(s) in es["slots"] for s in b["slots"]):
                        prompt = build_grid_prompt(g, nd.name, outfit, Path("tpl.png"), b["slots"], b["grid_dim"], bbox, max(4, round(1024 / b["grid_dim"] / bw)))
                        checked_prompts += 1
                        plow = prompt.lower()
                        for bad in BANNED_PINK_ELEPHANT:
                            if bad in plow:
                                errors.append(f"{sid}: banned pink-elephant phrase '{bad}' in prompt")

    print("=== LAYER 3 PROMPT & SCHEMA VALIDATION ===")
    print(f"NPCs validated:          {checked_npcs} / 68")
    print(f"Unique sheets validated: {checked_sheets}")
    print(f"Total grid batches:      {total_batches} (2x2={grid_dist[2]}, 3x3={grid_dist[3]}, 4x4={grid_dist[4]})")
    print(f"Prompts generated & QA:  {checked_prompts}")
    print(f"Errors found:            {len(errors)}")
    for e in errors[:20]:
        print("  [ERR]", e)
    if errors:
        raise SystemExit(1)
    print("ALL CHECKS PASSED 100%!")


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--validate-all", action="store_true")
    p.add_argument("--print-prompt", nargs=3, metavar=("GROUP", "NPC", "OUTFIT"))
    args = p.parse_args()
    if args.validate_all:
        validate_all()
    elif args.print_prompt:
        g, n, o = args.print_prompt
        d = json.loads((DATA_DIR / g / n / "character.json").read_text(encoding="utf-8"))
        bbox = resolve_outfit_bbox(d, o)
        batches = get_sheet_face_batches(g, n, o)
        for b in batches:
            print(f"--- Batch {b['batch_index']}/{b['total_batches']} ({b['grid_dim']}x{b['grid_dim']}) ---")
            print(build_grid_prompt(g, n, o, Path(f"{n}_{o}_b{b['batch_index']}.png"), b["slots"], b["grid_dim"], bbox, max(4, round(1024 / b["grid_dim"] / bbox[2]))))
