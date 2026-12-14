#!/usr/bin/env python3
"""Print a ready-to-run Oho Davi Master Design prompt from character.json."""

from __future__ import annotations

import argparse
import json
from pathlib import Path

DATA_DIR = Path(__file__).resolve().parent.parent / "data"

STYLE_PROMPT = """MANDATORY OHO DAVI PIXEL ART & COLORED LINEWORK (NO BLACK BORDERS, NO 2D RPG STYLE):
- Strictly match Korean bishoujo anime pixel art (Oho Davi 1.6.7), NEVER generic Western or RPG comic lineart:
  * Delicate anime V-line jawline & chin fitting her age, tiny 1-2px anime nose shadow dot (NO heavy nose bridge), dainty soft-tinted parted lips (NO heavy thick lipstick).
  * Large jewel-like luminous anime eyes with crisp upper lashes, vivid iris gradients, and tiny pure-white 1px catchlights, plus subtle 1px white specular sparkles on cheeks/hair/collarbones.
  * CRITICAL — COLORED OUTLINES ONLY, ZERO BLACK BORDERS: Use fine, harmonized colored outlines matching each material (warm peach-brown/terracotta on skin and chin, deep saturated hair-color hues on hair strands, rich cloth-toned edges on outfits — NEVER wrap the character, hair, fingers, or chin in thick or pure-black ink lines!).
  * Clean pixel-art cel shading: crisp 3-to-4 tone flat color clusters, NO blurry airbrush haze, NO stipple noise, NO textured grit."""

ADULT_FRAMING = """STRICT UNDER-BUST PORTRAIT CROP (NO WAIST, NO STOMACH, NO ELBOWS):
- Consistent Stardew dialogue portrait framing cut cleanly RIGHT BELOW THE BUST LINE along the bottom edge:
  * Top ~6-8%: clean transparent margin above top of hair or hat.
  * Head & Face (~44-46% of height): prominent, close expressive anime head and face (NOT tiny/distant, NOT face-only chin zoom).
  * Neck, Shoulders & Upper Bust (~46-48%): bare collarbones, shoulders, and bust extending cleanly to the flat bottom canvas edge (cut right under the bust — NO waist, NO belly button, NO lower torso)."""


def build_master_prompt(
    group: str, npc_id: str, outfit: str = "default", with_refs: bool = True, *, with_style_ref: bool = True
) -> str:
    cfile = DATA_DIR / group / npc_id / "character.json"
    d = json.loads(cfile.read_text(encoding="utf-8"))
    ds = d["designSpec"]
    out = d["outfits"][outfit]
    age = d.get("age", "").lower()
    age_bracket = ds.get("ageBracket", d.get("age", "Adult"))
    mood = ds["sexyArchetype"]
    expression = next(iter(ds.get("expressions", [])), "A natural expression fitting her personality")

    if ds.get("framing"):
        framing = ds["framing"]
        composition = ds["anatomy"]
    elif age == "teen":
        framing = "Frame head and shoulders, with clear transparent margin above the hair or hat."
        composition = "Make a wholesome head-and-shoulders portrait of a teenager in fully covered everyday clothes, with age-appropriate proportions and an ordinary non-suggestive pose."
    elif age == "elder":
        framing = ADULT_FRAMING
        composition = (
            "IMPORTANT AGE & TONE RULE: This character is an ELDERLY grandmother. "
            "Keep her genuinely elderly with gentle laugh lines, her signature hair color and modest cozy attire — "
            "DO NOT make her young or sexualized, yet keep the same soft colored-linework pixel-art aesthetic. "
            "Keep her neck and shoulders covered as specified by the outfit."
        )
    else:
        framing = ADULT_FRAMING
        bust_size = ds.get("bustSize", "Medium-full natural proportions")
        composition = (
            "Render her age accurately (youthful characters look young and fresh; MILFs 30s-40s+ clearly read as gorgeous mature adult women). "
            f"CRITICAL BUST PROPORTION: Draw her with {bust_size} — match this specific silhouette accurately (never inflate small/medium characters into identical giant balloons). "
            "Convey confident 18+ pin-up allure through expression, bare neck/collarbones/shoulders, and daring spritesheet-faithful neckline."
        )

    references = ""
    if with_refs:
        references = f"""REFERENCES
- The final image is {d['name']}'s identity reference. Match her hair, face, complexion, distinguishing features and costume palette and construction. Render the specific pose and framing below instead of copying the source zoom or old pixel texture."""
        if with_style_ref:
            references += "\n- Image 1 is a 2x2 STYLE MOODBOARD of 4 different characters showing ONLY the target rendering style (colored pixel outlines, anime eye shading, cel-shading clusters, under-bust framing). Output ONE SINGLE portrait (NEVER a grid or collage), and follow the exact POSE & GESTURE below — do NOT copy any pose from Image 1, and do NOT include any held props/objects."

    outfit_summary = out.get("outfit") or out.get("notes", "")
    acc_line = f"\n- Accessories: {out['accessories']}" if out.get("accessories") else ""
    hair_line = out.get("hairStyle") or ds["hair"]
    body_pose_line = out.get("bodyPose") or ds["pose"]
    hand_pose_line = f"\n- Arms & Hands: {out['handPose']}" if out.get("handPose") else ""
    expr_line = out.get("expression") or expression

    return f"""Create ONE single 1:1 square dialogue portrait of {d['name']} ({d['mod']}) in authentic Oho Davi 1.6.7 Korean anime pixel-art style. Target 128x128 pixels.

{references}

{STYLE_PROMPT}

{framing}

CHARACTER DESIGN: {d['name']} ({d['mod']})
- Body Pose: {body_pose_line}{hand_pose_line}
- Age and framing: {age_bracket}. {composition}
- Personality feel: {ds['persona']}
- Archetype: {mood}
- Hairstyle: {hair_line}
- Expression: {expr_line}
- Face & Body: {ds['bodyAndFace']}
- Outfit ({out['label']} — spritesheet-faithful colors): {outfit_summary}{acc_line}

Canvas: isolated single portrait on a completely empty transparent alpha=0 background."""


def build_repose_prompt(group: str, npc_id: str, outfit: str = "default") -> str:
    cfile = DATA_DIR / group / npc_id / "character.json"
    d = json.loads(cfile.read_text(encoding="utf-8"))
    ds = d["designSpec"]
    out = d["outfits"][outfit]
    age_bracket = ds.get("ageBracket", d.get("age", "Adult"))
    bust_size = ds.get("bustSize", "Medium-full natural curves")
    expression = next(iter(ds.get("expressions", [])), "A natural alluring expression fitting her personality")

    outfit_summary = out.get("outfit") or out.get("notes", "")
    body_pose_line = out.get("bodyPose") or ds["pose"]
    hand_pose_line = f"\n- Arms & Hands: {out['handPose']}" if out.get("handPose") else ""
    bust_line = out.get("bust") or bust_size
    expr_line = out.get("expression") or expression

    framing = ds.get("framing", "Preserve the 1:1 under-bust dialogue crop.")
    return f"""Edit Image 1 (the existing approved 128x128 Oho Davi Korean anime pixel-art portrait of {d['name']}) to update the pose and silhouette while preserving character identity and art style.

- Preserve the exact face structure, eye color, hair or fur, complexion, outfit, and soft colored-linework pixel-art style. {framing}
- Body Pose: {body_pose_line}{hand_pose_line}
- Bust & Silhouette ({age_bracket}): {bust_line} ({outfit_summary})
- Expression: {expr_line}

Canvas: isolated single portrait on a completely empty transparent alpha=0 background."""


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("group")
    p.add_argument("npc_id")
    p.add_argument("--outfit", default="default")
    args = p.parse_args()
    print(build_master_prompt(args.group, args.npc_id, args.outfit))
