#!/usr/bin/env python3
"""Build global data-only expressionSet in each character.json (68 NPCs / 475 verified slots) + 5-group Markdown review catalog."""

from __future__ import annotations

import json
import re
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA_DIR = ROOT / "data"
CATALOG_MD = ROOT / "qa" / "layer3_expression_catalog.md"

# 100% visually verified origEmotion for all 475 unique (npc_key, slot) pairs from page_01..page_15.png
ORIG_EMOTIONS: dict[str, dict[int, str]] = {
    # === EAST SCARP (12) ===
    "east_scarp/aideen": {1: "happy_smile", 2: "sad_worried", 5: "angry_fierce"},
    "east_scarp/beatrice": {1: "happy_smile", 2: "sad_worried", 3: "angry_fierce"},
    "east_scarp/edith_hart": {1: "happy_smile", 2: "sad_worried", 3: "annoyed_glare", 4: "blush_shy", 5: "angry_fierce", 6: "happy_laugh", 7: "shocked_panic"},
    "east_scarp/jade": {1: "happy_smile", 2: "sad_worried", 3: "surprised_gasp", 4: "blush_shy", 5: "angry_fierce", 6: "sad_crying", 7: "crying_smile"},
    "east_scarp/jessie": {1: "happy_laugh", 2: "sad_worried", 3: "sad_crying", 4: "blush_shy", 5: "angry_fierce"},
    "east_scarp/josephine": {1: "closed_eyes_serene", 2: "closed_eyes_sad", 3: "sad_worried", 4: "blush_shy", 5: "angry_fierce"},
    "east_scarp/juliet": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "angry_fierce"},
    "east_scarp/kataryna": {1: "happy_laugh", 2: "sad_worried", 3: "happy_smile", 4: "blush_shy", 5: "angry_fierce", 6: "angry_fierce"},
    "east_scarp/kennedy": {1: "happy_laugh", 2: "sad_worried", 3: "annoyed_glare", 4: "blush_shy", 5: "angry_fierce"},
    "east_scarp/rosa": {1: "happy_laugh", 2: "sad_worried", 3: "shocked_panic", 4: "closed_eyes_serene", 5: "angry_fierce"},
    "east_scarp/stella_hart": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "sad_pout", 5: "angry_fierce", 6: "annoyed_glare", 7: "blush_shy"},
    "east_scarp/tori": {1: "happy_laugh", 2: "sad_worried", 3: "scared_nervous", 4: "blush_happy", 5: "angry_fierce", 6: "blush_shy"},
    "east_scarp/vivienne": {1: "happy_laugh", 2: "sad_worried", 3: "angry_fierce", 4: "happy_laugh"},
    # === OTHERS (9) ===
    "others/cirrus": {
        1: "happy_laugh", 2: "sad_worried", 3: "happy_smile", 4: "blush_shy", 5: "angry_fierce",
        6: "blush_happy", 8: "singing_joy", 10: "happy_laugh", 11: "sad_pout", 12: "wink_flirty",
        13: "neutral_soft", 14: "happy_laugh", 15: "blush_happy", 16: "skeptical_side_eye",
        17: "happy_laugh", 18: "sad_worried", 19: "closed_eyes_angry", 20: "angry_fierce",
        21: "closed_eyes_angry", 22: "happy_smile", 23: "blush_happy", 24: "blush_happy",
        25: "blush_intense", 26: "singing_joy", 27: "smug_tease", 28: "gloomy_shadow", 29: "gloomy_shadow",
    },
    "others/dandelion": {
        1: "happy_laugh", 2: "sad_worried", 3: "shocked_panic", 4: "blush_shy", 5: "angry_fierce",
        6: "smug_tease", 10: "sad_pout", 11: "closed_eyes_serene", 12: "blush_intense", 13: "happy_laugh",
        14: "happy_smile", 15: "skeptical_side_eye", 16: "scared_nervous", 17: "neutral_soft",
        18: "happy_laugh", 19: "blush_happy",
    },
    "others/julia": {1: "happy_laugh", 2: "sad_worried", 3: "angry_fierce"},
    "others/leilani": {1: "happy_laugh", 2: "sad_worried", 3: "angry_fierce", 4: "blush_shy"},
    "others/meredith": {1: "happy_laugh", 2: "sad_worried", 3: "annoyed_glare", 4: "blush_shy", 5: "angry_fierce", 6: "happy_smile", 7: "wink_flirty"},
    "others/mermaid": {1: "wink_flirty", 2: "sad_worried", 3: "closed_eyes_serene"},
    "others/nora": {1: "happy_laugh", 2: "sad_worried", 5: "happy_smile", 6: "blush_shy"},
    "others/rasmodia": {1: "happy_smile", 2: "sad_worried", 3: "shocked_panic", 4: "blush_shy", 5: "angry_fierce", 7: "closed_eyes_serene", 8: "sad_crying"},
    "others/roslin": {
        1: "happy_smile", 2: "sad_worried", 3: "annoyed_glare", 4: "blush_intense", 5: "angry_fierce",
        6: "happy_laugh", 7: "wink_flirty", 8: "closed_eyes_serene", 9: "skeptical_side_eye",
        10: "surprised_gasp", 11: "happy_laugh", 12: "blush_intense", 13: "sad_worried",
        14: "closed_eyes_sad", 15: "angry_fierce", 16: "smug_tease", 17: "skeptical_side_eye",
        18: "happy_smile", 19: "blush_happy",
    },
    # === RSV (25 with FACE slots; raeriyala has 0) ===
    "rsv/alissa": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_happy", 5: "angry_fierce", 6: "singing_joy", 7: "blush_shy", 12: "happy_laugh"},
    "rsv/althea": {1: "happy_smile", 2: "sad_worried", 3: "skeptical_side_eye", 4: "shocked_panic", 5: "angry_fierce"},
    "rsv/ariah": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "angry_fierce", 6: "sad_crying", 7: "sad_crying"},
    "rsv/belinda": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "sad_crying", 5: "angry_fierce", 6: "smug_tease", 7: "blush_shy"},
    "rsv/blair": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_happy", 5: "angry_fierce", 6: "blush_happy", 7: "sad_pout", 8: "sad_crying", 9: "sad_crying", 10: "crying_smile"},
    "rsv/carmen": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "smug_tease", 5: "angry_fierce", 6: "sad_crying", 7: "crying_smile"},
    "rsv/corine": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "angry_fierce", 6: "sad_crying", 8: "annoyed_glare"},
    "rsv/daia": {1: "happy_laugh", 2: "sad_worried", 3: "shocked_panic", 4: "blush_shy", 5: "angry_fierce", 9: "blush_happy"},
    "rsv/faye": {1: "happy_laugh", 2: "sad_worried", 3: "surprised_gasp", 4: "blush_happy", 5: "angry_fierce", 7: "sleepy_tired"},
    "rsv/flor": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "angry_fierce", 6: "happy_smile", 7: "closed_eyes_serene", 8: "sad_crying", 13: "sad_worried", 14: "blush_intense"},
    "rsv/helen": {1: "happy_smile", 2: "sad_worried", 3: "skeptical_side_eye", 4: "sad_crying", 5: "angry_fierce"},
    "rsv/irene": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "angry_fierce", 6: "surprised_gasp", 7: "smug_tease", 8: "blush_happy"},
    "rsv/kiarra": {1: "happy_laugh", 2: "sad_worried", 3: "shocked_panic", 4: "blush_happy", 5: "angry_fierce"},
    "rsv/lenny": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_happy", 5: "shocked_panic"},
    "rsv/lola": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "sad_crying", 5: "angry_fierce"},
    "rsv/lorraine": {1: "happy_laugh", 2: "sad_worried", 3: "scared_nervous", 4: "sad_crying", 5: "angry_fierce"},
    "rsv/maddie": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "angry_fierce", 6: "sad_pout", 7: "annoyed_glare", 8: "sad_worried", 10: "sad_crying", 11: "crying_smile", 12: "sad_crying"},
    "rsv/maive": {1: "happy_laugh", 2: "sad_worried", 3: "shocked_panic", 4: "sad_pout", 5: "angry_fierce"},
    "rsv/malaya": {1: "happy_laugh", 2: "sad_worried", 3: "shocked_panic", 4: "blush_happy", 5: "angry_fierce", 6: "sad_crying", 7: "crying_smile", 8: "sad_crying"},
    "rsv/naomi": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "sad_crying", 5: "angry_fierce"},
    "rsv/olga": {1: "happy_laugh", 2: "sad_worried", 3: "sad_crying", 4: "happy_smile", 5: "angry_fierce"},
    "rsv/paula": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "angry_fierce", 6: "smug_tease", 7: "sad_pout", 8: "happy_smile", 9: "happy_laugh", 10: "sad_crying", 11: "sad_crying"},
    "rsv/sari": {1: "happy_laugh", 2: "sad_worried", 3: "surprised_gasp", 4: "blush_shy", 5: "angry_fierce"},
    "rsv/shanice": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "angry_fierce"},
    "rsv/ysabelle": {1: "happy_laugh", 2: "sad_worried", 3: "shocked_panic", 4: "blush_happy", 5: "angry_fierce", 6: "annoyed_glare", 7: "sad_crying", 12: "crying_smile", 13: "blush_shy"},
    # === SVE (8) ===
    "sve/alesia": {1: "happy_smile", 2: "sad_worried", 3: "smug_tease", 4: "blush_shy", 5: "angry_fierce"},
    "sve/camilla": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "wink_flirty", 6: "happy_laugh", 7: "smug_tease", 8: "blush_happy"},
    "sve/claire": {1: "happy_smile", 2: "sad_worried", 3: "angry_fierce", 4: "blush_shy", 5: "closed_eyes_serene", 6: "happy_laugh", 7: "blush_happy"},
    "sve/jolyne": {1: "happy_laugh", 2: "sad_worried", 3: "angry_fierce", 4: "blush_shy", 5: "happy_smile"},
    "sve/olivia": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "angry_fierce", 6: "smug_tease", 7: "shocked_panic", 8: "love_heart", 9: "blush_happy"},
    "sve/scarlett": {1: "happy_laugh", 2: "sad_worried", 3: "angry_fierce", 4: "blush_shy", 5: "neutral_soft", 6: "shocked_panic", 7: "sad_pout"},
    "sve/sophia": {
        1: "happy_smile", 2: "sad_worried", 3: "angry_fierce", 4: "blush_shy", 5: "shocked_panic",
        6: "sad_pout", 7: "sad_crying", 8: "happy_laugh", 9: "closed_eyes_serene", 10: "sad_crying",
        11: "crying_smile", 12: "sad_crying", 13: "crying_smile", 14: "happy_smile", 15: "sad_worried",
        16: "angry_fierce", 17: "blush_shy", 18: "shocked_panic", 19: "happy_laugh",
    },
    "sve/susan": {1: "happy_laugh", 2: "sad_worried", 3: "angry_fierce", 4: "blush_shy"},
    # === VANILLA (13) ===
    "vanilla/abigail": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "angry_fierce", 6: "neutral_soft", 7: "shocked_panic", 8: "smug_tease", 9: "wink_flirty"},
    "vanilla/caroline": {1: "happy_smile", 2: "sad_worried", 3: "angry_fierce", 4: "blush_shy", 5: "wink_flirty", 6: "closed_eyes_serene", 7: "love_heart", 8: "blush_happy", 9: "blush_intense", 10: "blush_shy", 11: "neutral_soft"},
    "vanilla/emily": {1: "happy_laugh", 2: "sad_worried", 3: "neutral_soft", 4: "blush_shy", 5: "angry_fierce", 6: "shocked_panic"},
    "vanilla/evelyn": {1: "happy_laugh", 2: "sad_worried", 3: "closed_eyes_sad"},
    "vanilla/haley": {1: "happy_laugh", 2: "sad_worried", 3: "annoyed_glare", 4: "blush_shy", 5: "angry_fierce", 7: "love_heart", 8: "surprised_gasp", 11: "closed_eyes_serene", 12: "shocked_panic", 13: "smug_tease"},
    "vanilla/jodi": {2: "sad_worried", 3: "sad_pout", 4: "angry_fierce"},
    "vanilla/leah": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "angry_fierce", 6: "shocked_panic", 7: "smug_tease"},
    "vanilla/marnie": {1: "happy_smile", 2: "sad_worried", 3: "sad_pout", 4: "shocked_panic"},
    "vanilla/maru": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "shocked_panic", 5: "angry_fierce", 6: "blush_shy", 7: "happy_smile", 8: "neutral_soft", 9: "shocked_panic"},
    "vanilla/pam": {1: "happy_laugh", 2: "sad_worried", 3: "angry_fierce", 4: "annoyed_glare"},
    "vanilla/penny": {1: "happy_laugh", 2: "sad_worried", 3: "skeptical_side_eye", 4: "blush_shy", 5: "angry_fierce", 7: "neutral_soft", 11: "happy_smile", 12: "shocked_panic"},
    "vanilla/robin": {1: "happy_laugh", 2: "sad_worried", 3: "angry_fierce", 4: "happy_laugh", 5: "happy_smile", 6: "blush_shy"},
    "vanilla/sandy": {1: "happy_laugh", 2: "sad_worried", 3: "blush_shy"},
}

ARCHETYPE_MAP: dict[str, str] = {
    # 1. glamorous_teasing
    "vanilla/haley": "glamorous_teasing",
    "rsv/ysabelle": "glamorous_teasing",
    "rsv/faye": "glamorous_teasing",
    "vanilla/sandy": "glamorous_teasing",
    "rsv/irene": "glamorous_teasing",
    # 2. playful_mischievous
    "vanilla/abigail": "playful_mischievous",
    "vanilla/emily": "playful_mischievous",
    "sve/scarlett": "playful_mischievous",
    "rsv/kiarra": "playful_mischievous",
    "east_scarp/kennedy": "playful_mischievous",
    "rsv/corine": "playful_mischievous",
    "others/cirrus": "playful_mischievous",
    "others/roslin": "playful_mischievous",
    # 3. shy_flustered
    "vanilla/penny": "shy_flustered",
    "sve/sophia": "shy_flustered",
    "rsv/flor": "shy_flustered",
    "rsv/alissa": "shy_flustered",
    "rsv/blair": "shy_flustered",
    "rsv/ariah": "shy_flustered",
    "east_scarp/juliet": "shy_flustered",
    "east_scarp/tori": "shy_flustered",
    "others/meredith": "shy_flustered",
    "east_scarp/jade": "shy_flustered",
    # 4. warm_domestic_milf
    "vanilla/caroline": "warm_domestic_milf",
    "vanilla/jodi": "warm_domestic_milf",
    "vanilla/robin": "warm_domestic_milf",
    "vanilla/marnie": "warm_domestic_milf",
    "vanilla/leah": "warm_domestic_milf",
    "sve/susan": "warm_domestic_milf",
    "rsv/olga": "warm_domestic_milf",
    "rsv/shanice": "warm_domestic_milf",
    "rsv/malaya": "warm_domestic_milf",
    "others/leilani": "warm_domestic_milf",
    "east_scarp/jessie": "warm_domestic_milf",
    "east_scarp/aideen": "warm_domestic_milf",
    "others/nora": "warm_domestic_milf",
    # 5. aristocratic_poised_milf
    "sve/olivia": "aristocratic_poised_milf",
    "rsv/althea": "aristocratic_poised_milf",
    "rsv/maive": "aristocratic_poised_milf",
    "rsv/naomi": "aristocratic_poised_milf",
    "east_scarp/josephine": "aristocratic_poised_milf",
    "rsv/lorraine": "aristocratic_poised_milf",
    "sve/claire": "aristocratic_poised_milf",
    "east_scarp/edith_hart": "aristocratic_poised_milf",
    "east_scarp/beatrice": "aristocratic_poised_milf",
    # 6. femme_fatale_mystical
    "sve/camilla": "femme_fatale_mystical",
    "rsv/belinda": "femme_fatale_mystical",
    "others/rasmodia": "femme_fatale_mystical",
    "others/mermaid": "femme_fatale_mystical",
    # 7. cool_tsundere_fierce
    "vanilla/maru": "cool_tsundere_fierce",
    "rsv/maddie": "cool_tsundere_fierce",
    "rsv/paula": "cool_tsundere_fierce",
    "rsv/daia": "cool_tsundere_fierce",
    "sve/alesia": "cool_tsundere_fierce",
    "sve/jolyne": "cool_tsundere_fierce",
    "rsv/helen": "cool_tsundere_fierce",
    "rsv/sari": "cool_tsundere_fierce",
    "east_scarp/kataryna": "cool_tsundere_fierce",
    "east_scarp/rosa": "cool_tsundere_fierce",
    "east_scarp/stella_hart": "cool_tsundere_fierce",
    "others/dandelion": "cool_tsundere_fierce",
    # 8. bombshell_fiery_mature
    "vanilla/pam": "bombshell_fiery_mature",
    "rsv/carmen": "bombshell_fiery_mature",
    # 9. elder_warm (NO SEXY)
    "vanilla/evelyn": "elder_warm",
    "east_scarp/vivienne": "elder_warm",
    "others/julia": "elder_warm",
    "rsv/lenny": "elder_warm",
    "rsv/lola": "elder_warm",
}

ARCHETYPE_TONES: dict[str, str] = {
    "glamorous_teasing": "Glamorous teasing bedroom-eyes, lush glossy parted lips, warm pixel-dithered flush, confident pin-up allure",
    "playful_mischievous": "Bold mischievous sparkle, daring glossy lip-bite or smirk, sweeping dark lashes, playful seductive charm",
    "shy_flustered": "Innocent-sensual watery doe eyes, deep flustered nose-bridge pixel blush, breathless glossy parted lips",
    "warm_domestic_milf": "Warm melting mature gaze, inviting tender glossy lips, soft rosy flush, affectionate sensual warmth",
    "aristocratic_poised_milf": "Poised heavy-lidded mature elegance, knowing sultry smirk, refined glossy lips, composed allure",
    "femme_fatale_mystical": "Hypnotic half-lidded bedroom gaze, velvet dark lashes, dangerous seductive glossy smile, intoxicating poise",
    "cool_tsundere_fierce": "Sharp confident gaze with flustered defensive blush when teased, bold lashes, expressive sultry pout or smirk",
    "bombshell_fiery_mature": "Fiery confident mature bombshell charm, lively expressive brows, bold glossy grin, playful teasing spark",
    "elder_warm": "Warm, dignified, affectionate elderly grandmother charm with gentle laugh lines and kind eyes",
}

# Archetype flavor modifiers applied to base emotion recipes so each of the 8 archetypes reads distinctly!
ARCHETYPE_FLAVOR: dict[str, dict[str, str]] = {
    "glamorous_teasing": {"gaze": "sultry half-lidded", "lips": "plump glossy", "blush": "warm rosy-pink pixel-dithered"},
    "playful_mischievous": {"gaze": "bold sparkling", "lips": "playful glossy", "blush": "lively rosy pixel-dithered"},
    "shy_flustered": {"gaze": "watery shy doe", "lips": "dainty breathless parted", "blush": "deep flustered pink pixel-dithered"},
    "warm_domestic_milf": {"gaze": "tender melting mature", "lips": "soft inviting glossy", "blush": "warm affectionate rosy"},
    "aristocratic_poised_milf": {"gaze": "poised heavy-lidded", "lips": "refined glossy", "blush": "subtle elegant rosy"},
    "femme_fatale_mystical": {"gaze": "hypnotic heavy-lidded", "lips": "seductive dark-glossy", "blush": "faint intoxicating rose"},
    "cool_tsundere_fierce": {"gaze": "sharp piercing", "lips": "taut sultry", "blush": "defensive flustered rosy"},
    "bombshell_fiery_mature": {"gaze": "fiery confident", "lips": "bold glossy", "blush": "warm lively rosy"},
    "elder_warm": {"gaze": "kind gentle", "lips": "warm modest", "blush": "soft natural"},
}


def build_slot_spec(archetype: str, orig_emotion: str, variant_idx: int = 0) -> dict[str, str]:
    """Generate clean, pixel-drawable (brows, eyes, mouth, cheeks) fields with distinct nuance when an emotion repeats."""
    fl = ARCHETYPE_FLAVOR[archetype]
    is_elder = archetype == "elder_warm"

    if is_elder:
        elder_map = {
            "happy_laugh": ("Joyful Warm Laugh", "cheerfully raised gentle brows", "happily crinkled closed smiling eyes", "warm joyful open laugh", "soft cheerful rosy glow"),
            "happy_smile": ("Kind Gentle Smile", "softly relaxed brows", "warm kind eyes with gentle sparkle", "tender closed-mouth smile", "soft natural warmth"),
            "sad_worried": ("Gentle Sadness", "softly upturned worried brows", "sympathetic downcast eyes with soft sheen", "small downturned worried frown", "natural pale tone"),
            "sad_crying": ("Tearful Sorrow", "upturned grieving brows", "glossy teary eyes with 1px tear drops on lower lids", "trembling downturned frown", "faint flushed cheeks"),
            "closed_eyes_sad": ("Quiet Sigh", "gently lowered worried brows", "softly closed tired eyes", "quiet downturned modest mouth", "soft natural tone"),
            "skeptical_side_eye": ("Wry Side-Glance", "one brow slightly raised", "shrewd sideways glancing eyes", "pressed wry modest mouth", "natural tone"),
            "angry_fierce": ("Stern Scowl", "firmly furrowed brows", "sharp stern glaring eyes", "firm stern frown", "slight flushed cheeks"),
            "blush_happy": ("Delighted Blush", "cheerfully raised brows", "happily crinkled smiling eyes", "bright delighted smile", "warm rosy cheek flush"),
            "shocked_panic": ("Startled Gasp", "high surprised brows", "wide startled eyes", "small surprised open gasp", "natural tone"),
        }
        lbl, br, ey, mo, ch = elder_map.get(orig_emotion, elder_map["happy_smile"])
        if variant_idx > 0:
            lbl += f" (Alt {variant_idx + 1})"
        return {"origEmotion": orig_emotion, "label": lbl, "brows": br, "eyes": ey, "mouth": mo, "cheeks": ch}

    # Adult / YoungAdult alluring & expressive recipes (with distinct sub-variants if an NPC has multiple slots of same origEmotion!)
    recipes: dict[str, list[tuple[str, str, str, str, str]]] = {
        "happy_laugh": [
            ("Radiant Flirty Laugh", "playfully raised brows", "happily closed in curved sweeping lash arcs", f"bright joyful open laugh with clean white smile and {fl['lips']} lower lip", f"{fl['blush']} blush on cheeks"),
            ("Bright Playful Giggle", "cheerfully lifted brows", f"crinkled {fl['gaze']} smiling eyes with luminous catchlights", f"wide lively open grin with {fl['lips']} shine", f"{fl['blush']} warm flush"),
            ("Sweeping Joyful Beam", "high delighted brows", "tightly curved joyful closed lashes", f"beaming open laugh showing crisp teeth and {fl['lips']} lips", f"bright {fl['blush']} cheeks"),
        ],
        "happy_smile": [
            ("Warm Alluring Smile", "softly relaxed brows", f"{fl['gaze']} eyes sparkling with luminous 1px catchlights", f"tender curved {fl['lips']} smile slightly parted", f"soft {fl['blush']} glow"),
            ("Sweet Inviting Gaze", "gently arched brows", f"bright affectionate {fl['gaze']} eyes", f"warm curved {fl['lips']} closed-lip smile", f"light {fl['blush']} cheeks"),
        ],
        "sad_worried": [
            ("Vulnerable Pouty Sadness", "softly upturned worried inner brows", f"glossy watery {fl['gaze']} eyes gazing upward with 1px tear sheen", f"dainty downturned pouty {fl['lips']} lips", "faint soft blush"),
            ("Wistful Downcast Gaze", "gently knitted worried brows", "glossy half-lidded eyes looking down with luminous sheen", f"small trembling {fl['lips']} frown", "delicate pale flush"),
        ],
        "sad_pout": [
            ("Sulky Pouty Disappointment", "slightly knitted pouting brows", f"glossy half-lidded eyes glancing away with sulky charm", f"puffed downturned {fl['lips']} pout", f"faint {fl['blush']} tinge"),
            ("Huffy Lowered Pout", "low annoyed-sad brows", "downcast heavy-lidded eyes", f"small sulky pressed {fl['lips']} pout", "soft rosy tinge"),
        ],
        "sad_crying": [
            ("Tearful Vulnerable Cry", "upturned aching inner brows", "glossy brimming half-lidded eyes with bright 1px teardrops rolling down lower lids", f"parted trembling {fl['lips']} frown", f"flushed {fl['blush']} cheeks"),
            ("Sobbing Teary Eyes", "sharply upturned pained brows", "watery wide glistening eyes with 1px tears on cheeks", f"open sobbing {fl['lips']} mouth", f"deep {fl['blush']} tear-flushed cheeks"),
            ("Quiet Teary Glimmer", "softly furrowed sad brows", "half-closed glistening eyes with delicate 1px tear streaks", f"tiny quivering downturned {fl['lips']} lips", "soft flushed cheeks"),
        ],
        "crying_smile": [
            ("Bittersweet Teary Smile", "softly upturned relieved brows", "glistening curved smiling eyes with bright 1px tears on lower lids", f"tender open {fl['lips']} smile", f"warm {fl['blush']} flush"),
            ("Tears of Joy Laugh", "cheerfully raised emotional brows", "happily closed lash arcs with 1px glistening teardrops", f"radiant open {fl['lips']} laugh", f"rosy {fl['blush']} cheeks"),
        ],
        "annoyed_glare": [
            ("Haughty Sassy Side-Eye", "one brow lowered and sharp", f"heavy-lidded unimpressed eyes glancing sideways with crisp lashes", f"petite sultry {fl['lips']} pout in a dismissive smirk", "subtle cool tone"),
            ("Unimpressed Cold Glare", "flat lowered brows", "narrowed half-lidded eyes staring flatly", f"taut flat {fl['lips']} frown", "clean skin tone"),
        ],
        "skeptical_side_eye": [
            ("Cool Skeptical Side-Glance", "one brow subtly arched in doubt", f"sharp {fl['gaze']} eyes glancing sideways with bright catchlights", f"slightly pursed {fl['lips']} side-pout", "subtle cheek highlight"),
            ("Suspicious Narrowed Look", "uneven quizzical brows", "half-lidded sideways gaze", f"small skeptical curved {fl['lips']} mouth", "clean skin tone"),
        ],
        "angry_fierce": [
            ("Feisty Fierce Glare", "sharply V-furrowed brows", "intense narrowed glaring eyes with crisp dark lashes", "tense fiery gritted-teeth grimace", f"flushed {fl['blush']} cheeks"),
            ("Blazing Sharp Scowl", "deeply angled fierce brows", "wide blazing glaring eyes", f"firm angry shouting or tight {fl['lips']} scowl", "heated rosy flush"),
        ],
        "blush_shy": [
            ("Infatuated Sultry Blush", "gently softened brows", f"melting {fl['gaze']} bedroom eyes with luminous glossy catchlights", f"dainty {fl['lips']} parted lips curving in shy yearning", f"rich {fl['blush']} flush across cheeks and nose bridge"),
            ("Flustered Shy Glance", "slightly raised shy brows", f"glossy {fl['gaze']} eyes glancing shyly aside", f"softly parted {fl['lips']} sweet smile", f"warm {fl['blush']} blush across both cheeks"),
        ],
        "blush_intense": [
            ("Overwhelmed Deep Flush", "knitted flustered brows", f"watery melting {fl['gaze']} eyes overwhelmed with heat", f"breathless parted {fl['lips']} lips", f"heavy intense {fl['blush']} flush spanning cheeks and nose bridge"),
            ("Steaming Embarrassed Blush", "high flustered shy brows", "half-lidded swimming glossy eyes", f"tiny stammering parted {fl['lips']} mouth", f"deep glowing {fl['blush']} cheek flush"),
        ],
        "blush_happy": [
            ("Blissful Blushing Smile", "softly raised delighted brows", "happily closed sweeping curved lashes", f"sweet radiant {fl['lips']} smile", f"rich {fl['blush']} flush across cheeks"),
            ("Shy Giggling Flush", "cheerfully arched brows", "crinkled joyous half-closed eyes", f"playful open {fl['lips']} giggle", f"warm {fl['blush']} flush across cheeks and nose"),
            ("Adoring Flushed Beam", "tender lifted brows", "serenely curved smiling closed eyes", f"glowing affectionate {fl['lips']} smile", f"deep rosy {fl['blush']} cheeks"),
        ],
        "love_heart": [
            ("Dreamy Infatuated Gaze", "tenderly relaxed brows", f"melting dreamy {fl['gaze']} eyes brimming with luminous catchlights", f"inviting slightly parted {fl['lips']} smile", f"glowing {fl['blush']} flush across cheeks"),
        ],
        "surprised_gasp": [
            ("Breathless Surprised Gasp", "high delicate arched brows", "wide round bright glossy eyes with crisp catchlights", f"tiny {fl['lips']} parted 'o' lips with 1px gloss highlight", f"light {fl['blush']} blush"),
        ],
        "shocked_panic": [
            ("Flustered Wide-Eyed Shock", "high sharply arched brows", "super wide shocked eyes with tiny pupils and crisp sclera", f"breathless open shocked {fl['lips']} gasp", f"flustered {fl['blush']} blush"),
            ("Startled Breathless Panic", "steeply raised tense brows", "wide glossy startled eyes", "open gasped surprised mouth", "slight flustered blush"),
        ],
        "closed_eyes_serene": [
            ("Blissful Kissable Closed-Eyes", "gently relaxed brows", "long sweeping eyelashes softly closed in serene anticipation", f"plump {fl['lips']} slightly-parted kissable lips curving tenderly", f"warm {fl['blush']} cheek glow"),
        ],
        "closed_eyes_sad": [
            ("Pained Closed-Eyes Sigh", "knitted aching brows", "tightly closed sweeping lashes with faint sheen", f"softly downturned {fl['lips']} sigh", "pale delicate tone"),
        ],
        "closed_eyes_angry": [
            ("Fierce Wincing Grimace", "sharply furrowed brows", "tightly squeezed shut angry eyes", "clenched gritted-teeth grimace", "heated rosy flush"),
            ("Frustrated Tight Scowl", "angled tense brows", "firmly shut irritated eyes", "tense downturned frustrated frown", "flushed cheeks"),
        ],
        "wink_flirty": [
            ("Playful Flirty Wink", "one brow playfully arched", f"one eye crisply winked shut and the other {fl['gaze']} sparkling with catchlights", f"cheeky {fl['lips']} teasing smile", f"warm {fl['blush']} blush"),
        ],
        "smug_tease": [
            ("Sultry Teasing Bedroom-Eyes", "one brow subtly arched in teasing confidence", f"heavy-lidded seductive {fl['gaze']} eyes gazing playfully", f"knowing {fl['lips']} smirk with slightly parted alluring lips", f"warm {fl['blush']} glow"),
        ],
        "gloomy_shadow": [
            ("Brooding Dark Shadow", "low heavy shadowed brows", "dim half-lidded eyes with muted catchlights under forehead shadow", f"quiet flat downturned {fl['lips']} mouth", "cool muted gloomy forehead shadow"),
            ("Deep Melancholy Gloom", "knitted shadowed brows", "hollow downcast eyes under dark upper-face shadow", "tiny tense frown", "cool gloomy shadow across upper face"),
        ],
        "sleepy_tired": [
            ("Drowsy Bedroom Sleepiness", "low relaxed droopy brows", "heavy half-closed drowsy eyes with soft glossy sheen", f"softly parted yawning {fl['lips']} lips", f"warm cozy {fl['blush']} tint"),
        ],
        "singing_joy": [
            ("Passionate Joyful Song", "expressively lifted brows", "happily closed sweeping curved lashes", f"joyful open singing {fl['lips']} mouth", f"glowing {fl['blush']} flush"),
            ("Lively Singing Beam", "cheerfully raised brows", f"bright {fl['gaze']} sparkling eyes", f"wide cheerful singing {fl['lips']} mouth", f"warm {fl['blush']} cheeks"),
        ],
        "scared_nervous": [
            ("Anxious Flustered Worry", "upturned nervous brows", "wide tense glossy eyes glancing sideways", f"small wavy nervous {fl['lips']} mouth", "slight anxious blush"),
        ],
        "neutral_soft": [
            ("Soft Tender Gaze", "gently relaxed brows", f"warm luminous {fl['gaze']} eyes with soft catchlights", f"subtle parted {fl['lips']} gentle smile", f"faint {fl['blush']} glow"),
        ],
    }

    pool = recipes.get(orig_emotion, recipes["happy_smile"])
    lbl, br, ey, mo, ch = pool[variant_idx % len(pool)]
    if variant_idx >= len(pool):
        lbl = f"{lbl} ({variant_idx + 1})"
    return {
        "origEmotion": orig_emotion,
        "label": lbl,
        "brows": br,
        "eyes": ey,
        "mouth": mo,
        "cheeks": ch,
    }


def main() -> None:
    updated = 0
    total_slots = 0
    by_group: dict[str, list[tuple[str, dict]]] = defaultdict(list)

    for npc_key, slot_map in sorted(ORIG_EMOTIONS.items()):
        g, npc_id = npc_key.split("/")
        cfile = DATA_DIR / g / npc_id / "character.json"
        d = json.loads(cfile.read_text(encoding="utf-8"))

        arch = ARCHETYPE_MAP[npc_key]
        # Personalize sensualTone lightly using character's sexyArchetype if present (and keep elder strictly non-sexy)
        base_tone = ARCHETYPE_TONES[arch]
        if arch == "elder_warm":
            tone = base_tone
        else:
            sa = d.get("designSpec", {}).get("sexyArchetype", "").split("—")[0].strip()
            tone = f"{sa} — {base_tone}" if sa and len(sa) <= 48 else base_tone

        seen_emo_count: dict[str, int] = defaultdict(int)
        slots_obj: dict[str, dict[str, str]] = {}
        for s_idx in sorted(slot_map.keys()):
            emo = slot_map[s_idx]
            v_idx = seen_emo_count[emo]
            seen_emo_count[emo] += 1
            slots_obj[str(s_idx)] = build_slot_spec(arch, emo, v_idx)
            total_slots += 1

        d["expressionSet"] = {
            "archetype": arch,
            "sensualTone": tone,
            "slots": slots_obj,
        }
        cfile.write_text(json.dumps(d, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        updated += 1
        by_group[g].append((npc_key, d))

    # Export clean 5-group Markdown review catalog
    lines = [
        "# Layer 3 Global Expression Catalog (68 NPCs / 475 Verified Slots)",
        "",
        "Data-only `expressionSet` written into each NPC's `character.json` (zero duplicated prompt instructions; zero pink-elephant words).",
        "",
    ]
    group_titles = [
        ("vanilla", "1. Vanilla (13 NPCs)"),
        ("sve", "2. Stardew Valley Expanded — SVE (8 NPCs)"),
        ("rsv", "3. Ridgeside Village — RSV (25 NPCs)"),
        ("east_scarp", "4. East Scarp (13 NPCs)"),
        ("others", "5. Others (9 NPCs)"),
    ]
    for g_key, title in group_titles:
        lines.append(f"## {title}")
        lines.append("")
        for npc_key, d in by_group[g_key]:
            es = d["expressionSet"]
            lines.append(f"### {d['name']} (`{npc_key}`) — `{es['archetype']}`")
            lines.append(f"- **Tone:** {es['sensualTone']}")
            lines.append("")
            lines.append("| Slot | Orig Emotion | Label | Brows / Eyes / Mouth / Cheeks |")
            lines.append("|---:|---|---|---|")
            for sk in sorted(es["slots"].keys(), key=int):
                sp = es["slots"][sk]
                desc = f"**Brows:** {sp['brows']}; **Eyes:** {sp['eyes']}; **Mouth:** {sp['mouth']}; **Cheeks:** {sp['cheeks']}"
                lines.append(f"| `{sk}` | `{sp['origEmotion']}` | {sp['label']} | {desc} |")
            lines.append("")

    CATALOG_MD.write_text("\n".join(lines), encoding="utf-8")
    print(f"Updated {updated} character.json files with {total_slots} verified global expression slots.")
    print(f"Exported 5-group Markdown review catalog -> {CATALOG_MD}")


if __name__ == "__main__":
    main()
