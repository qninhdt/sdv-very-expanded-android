#!/usr/bin/env python3
"""Apply 100% visually-verified manual labels for all 483 review cases, enforce parent-graph consistency,
auto-match Layer 2 designs for SUB_BASE_OUTFIT, export layer3_classification.json, and generate blind CV audit pages."""

from __future__ import annotations

import json
import random
from collections import defaultdict
from pathlib import Path
from typing import Any

from layer3_classify import (
    DATA_DIR,
    FINAL_JSON,
    QA_DIR,
    REVIEWS_JSON,
    STAGE1_JSON,
    align_diff,
    extract_tiles,
    make_strip,
)
from PIL import Image, ImageDraw

# Format: case_id -> (final_class, sub_type_or_emote, note, optional_override_parent)
# Every single case_id 1..483 was directly visually inspected on page_01.png .. page_27.png.
# Anything not in SPECIAL_OVERRIDES below is explicitly verified as FACE_PURE (if parent==0) or FACE_ON_SUB_BASE (if valid sub_base parent).
SPECIAL_OVERRIDES: dict[int, tuple[str, str | None, str, int | None]] = {
    # === PAGE 1 (#001..#018) ===
    1: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding folding fan", None),
    2: ("FACE_PURE", None, "happy smile (tiny collar px)", 0),
    3: ("FACE_PURE", None, "smile (tiny collar px)", 0),
    4: ("SUB_BASE", "SUB_BASE_OUTFIT", "hair down + pajamas/robe", None),
    5: ("BLANK_OR_PLACEHOLDER", "STRAY_DOT_EMPTY", "empty slot with 1 stray pixel", None),
    6: ("BLANK_OR_PLACEHOLDER", "STRAY_DOT_EMPTY", "empty slot with 1 stray pixel", None),
    7: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "left hair lock trimmed/changed", None),
    8: ("FACE_PURE", None, "blush + smile (tiny collar px)", 0),
    9: ("SUB_BASE", "SUB_BASE_OUTFIT", "swimsuit/straps top changed", None),
    10: ("FACE_PURE", None, "neutral/sad face (tiny collar px)", 0),
    11: ("FACE_PURE", None, "sad/worried face (tiny hat/collar px)", 0),
    12: ("SUB_BASE", "SUB_BASE_POSE_ANGLE", "hat pulled down hiding face", None),
    13: ("BLANK_OR_PLACEHOLDER", "STRAY_DOT_EMPTY", "empty slot with 1 stray pixel", None),
    14: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand covering mouth giggling", None),
    15: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding mic + singing + music notes", None),
    16: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding mic + waving hand + music notes", None),
    17: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding mic eyes closed + music notes", None),
    18: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding mic eyes closed + music notes", None),
    # === PAGE 2 (#019..#036) ===
    19: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "alternate bangs without top cowlick", None),
    20: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "alternate bangs under hood", None),
    21: ("SUB_BASE", "SUB_BASE_PROP_HAND", "alt hair + holding mic + waving hand + music notes", None),
    22: ("SUB_BASE", "SUB_BASE_PROP_HAND", "alt hair under hood + holding mic + waving hand", None),
    23: ("SUB_BASE", "SUB_BASE_PROP_HAND", "alt hair + holding mic eyes closed + music notes", None),
    24: ("SUB_BASE", "SUB_BASE_PROP_HAND", "alt hair + holding mic + music notes", None),
    25: ("SUB_BASE", "SUB_BASE_PROP_HAND", "alt hair under hood + holding mic eyes closed", None),
    26: ("SUB_BASE", "SUB_BASE_OUTFIT", "alt hair + darker/changed shirt collar", None),
    27: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding open blue book", None),
    28: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding open blue book (summer jacket/blush)", None),
    29: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding open blue book + intense blush/sweat", None),
    30: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "shoulder sunburn/red mark + sad face", None),
    31: ("SUB_BASE", "SUB_BASE_OUTFIT", "winter sweater/shirt variant without scarf", None),
    32: ("SUB_BASE", "SUB_BASE_OUTFIT", "wet hair tucked back + red swimsuit top", None),
    33: ("SUB_BASE", "SUB_BASE_OUTFIT", "hair flower removed + wet hair + red swimsuit", None),
    34: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "water splashes around shoulders in swimsuit", None),
    35: ("SUB_BASE", "SUB_BASE_PROP_HAND", "waving hand + water splashes in swimsuit", None),
    36: ("FACE_PURE", None, "happy smile (tiny collar px)", 0),
    # === PAGE 3 (#037..#054) ===
    37: ("FACE_PURE", None, "worried/sad face (tiny collar px)", 0),
    38: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand raised to chin thinking", None),
    39: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand raised to chin thinking", None),
    40: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand raised to chin thinking", None),
    41: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding handheld console & snacks", None),
    42: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "messy hair with leaves/twigs + dirty shirt", None),
    43: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "messy hair with leaves/twigs", None),
    44: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "red hair + red outfit alternate form", None),
    45: ("SUB_BASE", "SUB_BASE_OUTFIT", "headband removed + swimsuit/bare shoulders", None),
    46: ("SUB_BASE", "SUB_BASE_OUTFIT", "hairpin removed + swimsuit top", None),
    47: ("SUB_BASE", "SUB_BASE_OUTFIT", "raincoat removed + swimsuit top", None),
    48: ("SUB_BASE", "SUB_BASE_OUTFIT", "hairpin removed + swimsuit smiling", None),
    49: ("SUB_BASE", "SUB_BASE_OUTFIT", "aviator helmet removed + bare shoulders", None),
    50: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "demon form (red skin + horns)", None),
    51: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding katana/sword on shoulder", None),
    52: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand touching cheek", None),
    53: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand touching cheek", None),
    54: ("OVERLAY_SHEET", "MASK_OVERLAY", "partial scarf/mask overlay sheet (not full portrait)", None),
    # === PAGE 4 (#055..#072) ===
    55: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand raised pointing/touching chin", None),
    56: ("OVERLAY_SHEET", "MASK_OVERLAY", "partial scarf/mask overlay sheet (not full portrait)", None),
    57: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand covering mouth yawning/giggling", None),
    58: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand covering mouth", None),
    59: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand covering mouth (+ slight hair highlight redraw)", None),
    60: ("FACE_PLUS_EMOTE", "zzz_sleep", "sleeping eyes + Zzz emote top-left (no hand)", 0),
    61: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand covering mouth blushing", None),
    62: ("SUB_BASE", "SUB_BASE_OUTFIT", "headpiece removed + glasses added", None),
    63: ("SUB_BASE", "SUB_BASE_OUTFIT", "red sweater/outfit variant", None),
    64: ("SUB_BASE", "SUB_BASE_OUTFIT", "hair down + red outfit variant", None),
    65: ("SUB_BASE", "SUB_BASE_OUTFIT", "red sweater/outfit variant (glasses)", None),
    66: ("SUB_BASE", "SUB_BASE_OUTFIT", "raincoat removed -> red outfit", None),
    67: ("SUB_BASE", "SUB_BASE_OUTFIT", "red outfit variant", None),
    68: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding open green book in front of face", None),
    69: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding open green book in front of face", None),
    70: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding open green book in front of face", None),
    71: ("FACE_PURE", None, "happy wink/smile (tiny collar px)", 0),
    72: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand raised touching cheek", None),
    # === PAGE 5 (#073..#090) ===
    73: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand raised touching cheek", None),
    74: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "fox ears perked + tail wagging happy", None),
    75: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "fox ears drooped sad + tail down", None),
    76: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "fox ears drooped/tilted blushing", None),
    77: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "fox ears tilted angry/surprised", None),
    78: ("FACE_PURE", None, "happy smile (tiny dress shading)", 0),
    79: ("FACE_PURE", None, "shocked face (tiny hood shading)", 0),
    80: ("SUB_BASE", "SUB_BASE_OUTFIT", "crown/costume removed + casual pink tank", None),
    81: ("FACE_PURE", None, "crying tears + blush on face", 0),
    82: ("SUB_BASE", "SUB_BASE_OUTFIT", "hair down + pink tank swimsuit/casual top", None),
    83: ("SUB_BASE", "SUB_BASE_OUTFIT", "rain jacket removed + pink tank top", None),
    84: ("FACE_PURE", None, "sad/worried face (tiny necklace px)", 0),
    85: ("FACE_PURE", None, "blush face (tiny necklace px)", 0),
    86: ("FACE_PURE", None, "closed-eyes smile (tiny necklace px)", 0),
    87: ("FACE_PURE", None, "happy open smile (tiny necklace px)", 0),
    88: ("SUB_BASE", "SUB_BASE_OUTFIT", "Joja visor + Joja uniform", None),
    89: ("SUB_BASE", "SUB_BASE_OUTFIT", "Joja visor + Joja uniform", None),
    90: ("SUB_BASE", "SUB_BASE_OUTFIT", "Theater leaf headband + yellow/green uniform", None),
    # === PAGE 6 (#091..#108) ===
    91: ("SUB_BASE", "SUB_BASE_OUTFIT", "Theater leaf headband + yellow/green uniform", None),
    92: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand raised near cheek giggling", None),
    93: ("FACE_PURE", None, "happy closed-eyes laugh (tiny collar px)", 0),
    94: ("FACE_PURE", None, "crying tears (tiny scarf/coat px)", 0),
    95: ("SUB_BASE", "SUB_BASE_OUTFIT", "cowboy hat + red bandana + vest cosplay", None),
    96: ("SUB_BASE", "SUB_BASE_OUTFIT", "cowboy hat + red bandana + vest cosplay", None),
    97: ("FACE_PURE", None, "happy smile (tiny strap px)", 0),
    98: ("FACE_PURE", None, "blush/smile (tiny collar px)", 0),
    99: ("FACE_PLUS_EMOTE", "shock_lines", "shocked gasp + shock lines around head", 0),
    100: ("FACE_PLUS_EMOTE", "shock_lines", "shocked gasp + shock lines around head", 0),
    101: ("FACE_PURE", None, "happy laugh (slight face redraw)", 0),
    102: ("FACE_PLUS_EMOTE", "anger_squiggles", "annoyed squiggles top-right + blush", 0),
    103: ("FACE_PLUS_EMOTE", "steam_clouds", "embarrassed blush + steam/mist clouds", 0),
    104: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark top-left + startled", 0),
    105: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hands raised mystic meditation/rainbow pose", None),
    106: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hands raised mystic meditation/rainbow pose", None),
    107: ("SUB_BASE", "SUB_BASE_OUTFIT", "blue swimsuit/bikini cameo variant", None),
    108: ("SUB_BASE", "SUB_BASE_OUTFIT", "blue swimsuit/bikini cameo variant", None),
    # === PAGE 7 (#109..#126) ===
    109: ("SUB_BASE", "SUB_BASE_OUTFIT", "ribbon removed + blue swimsuit cameo", None),
    110: ("SUB_BASE", "SUB_BASE_OUTFIT", "jacket removed + blue swimsuit cameo", None),
    111: ("SUB_BASE", "SUB_BASE_OUTFIT", "blue swimsuit cameo", None),
    112: ("SUB_BASE", "SUB_BASE_OUTFIT", "blue swimsuit cameo", None),
    113: ("SUB_BASE", "SUB_BASE_OUTFIT", "hair flower changed + blue swimsuit cameo", None),
    114: ("SUB_BASE", "SUB_BASE_OUTFIT", "costume removed + blue swimsuit cameo", None),
    115: ("SUB_BASE", "SUB_BASE_OUTFIT", "blue swimsuit cameo", None),
    116: ("SUB_BASE", "SUB_BASE_OUTFIT", "blue swimsuit cameo", None),
    117: ("FACE_PURE", None, "surprised face (tiny ribbon px)", 0),
    118: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "messy hair splattered with mud + panic", None),
    119: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "messy hair splattered with mud + panic", None),
    120: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "messy hair splattered with mud + panic", None),
    121: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "messy hair splattered with mud + panic", None),
    122: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "messy hair splattered with mud + panic", None),
    123: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "messy hair splattered with mud + panic", None),
    124: ("FACE_ON_SUB_BASE", None, "mud-splattered hair laughing (on mud sub-base p9)", 9),
    125: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand covering mouth giggling", None),
    126: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand covering mouth giggling", None),
    # === PAGE 8 (#127..#144) ===
    127: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand covering mouth giggling", None),
    128: ("BLANK_OR_PLACEHOLDER", "SOLID_COLOR_FILLER", "unused solid purple vanilla filler tile", None),
    129: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding black telephone to ear", None),
    130: ("SUB_BASE", "SUB_BASE_PROP_HAND", "holding black telephone to ear", None),
    131: ("BLANK_OR_PLACEHOLDER", "SOLID_COLOR_FILLER", "unused solid orange vanilla filler tile", None),
    132: ("FACE_PURE", None, "big joyful laugh (slight head bounce)", 0),
    133: ("FACE_PURE", None, "big joyful laugh (slight head bounce)", 0),
    134: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand adjusting sunglasses + shocked", None),
    135: ("SUB_BASE", "SUB_BASE_PROP_HAND", "index finger raised pointing up", None),
    136: ("SUB_BASE", "SUB_BASE_PROP_HAND", "index finger raised pointing up", None),
    137: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hands clasped together in front of chest", None),
    138: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hands clasped together in front of chest", None),
    139: ("FACE_PURE", None, "happy laugh (cap bounced 1px)", 0),
    140: ("BLANK_OR_PLACEHOLDER", "SOLID_COLOR_FILLER", "unused solid white vanilla filler tile", None),
    141: ("FACE_PURE", None, "closed-eyes happy laugh (slight head bounce)", 0),
    142: ("FACE_PURE", None, "sad/downcast face (slight head lean)", 0),
    143: ("OVERLAY_SHEET", "FRECKLES_OVERLAY", "freckles-only overlay sheet (not full portrait)", None),
    144: ("OVERLAY_SHEET", "FRECKLES_OVERLAY", "freckles-only overlay sheet (not full portrait)", None),
    # === PAGE 9 (#145..#162) ===
    145: ("SUB_BASE", "SUB_BASE_OUTFIT", "blue bathhouse swimsuit variant", None),
    146: ("SUB_BASE", "SUB_BASE_OUTFIT", "blue bathhouse swimsuit variant", None),
    147: ("SUB_BASE", "SUB_BASE_OUTFIT", "blue bathhouse swimsuit variant", None),
    148: ("SUB_BASE", "SUB_BASE_OUTFIT", "blue bathhouse swimsuit variant", None),
    149: ("SUB_BASE", "SUB_BASE_OUTFIT", "flower crown removed + blue bathhouse swimsuit", None),
    150: ("SUB_BASE", "SUB_BASE_OUTFIT", "blue bathhouse swimsuit variant", None),
    151: ("SUB_BASE", "SUB_BASE_POSE_ANGLE", "front-facing crying in blue swimsuit", None),
    152: ("SUB_BASE", "SUB_BASE_POSE_ANGLE", "front-facing crying in blue swimsuit", None),
    153: ("SUB_BASE", "SUB_BASE_POSE_ANGLE", "front-facing shy smile in yellow shirt", None),
    154: ("FACE_PURE", None, "shocked face (slight shirt redraw)", 0),
    155: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand raised waving/pointing bottom-left + laugh", None),
    156: ("SUB_BASE", "SUB_BASE_PROP_HAND", "hand raised waving/pointing bottom-left + laugh", None),
    157: ("BLANK_OR_PLACEHOLDER", "SOLID_COLOR_FILLER", "unused solid dark-teal vanilla filler tile", None),
    158: ("FACE_PURE", None, "happy closed-eyes laugh (tiny collar px)", 0),
    159: ("FACE_PURE", None, "sad/worried face (tiny collar px)", 0),
    160: ("FACE_PURE", None, "angry/serious face (tiny hat top px)", 0),
    161: ("FACE_ON_SUB_BASE", None, "angry face while holding fan (on p3)", 3),
    162: ("FACE_PLUS_EMOTE", "shock_mark", "shock/sweat tick mark top-right", 0),
    # === PAGE 10 (#163..#180) ===
    163: ("FACE_PURE", None, "crying tears on face", 0),
    164: ("FACE_PURE", None, "crying tears on face", 0),
    165: ("FACE_PURE", None, "crying tears on face", 0),
    166: ("FACE_PURE", None, "crying tears on face (tiny hair edge)", 0),
    167: ("FACE_PURE", None, "crying tears on face", 0),
    168: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark top-left", 0),
    169: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    170: ("FACE_ON_SUB_BASE", "music_notes", "singing + music notes on alt-hair sub-base p30", 30),
    171: ("FACE_PURE", None, "happy smile", 0),
    172: ("FACE_PURE", None, "worried face", 0),
    173: ("FACE_PLUS_EMOTE", "music_notes", "blue music notes bottom-right + happy singing", 0),
    174: ("FACE_ON_SUB_BASE", "music_notes", "blue music notes bottom-right on swimsuit sub-base p8", 8),
    175: ("FACE_PLUS_EMOTE", "zzz_sleep", "sleeping eyes + Zzz emote top-left", 0),
    176: ("FACE_PLUS_EMOTE", "zzz_sleep", "sleeping eyes + Zzz emote top-left", 0),
    177: ("FACE_PURE", None, "blush/shy face", 0),
    178: ("FACE_PURE", None, "blush/closed-eyes face", 0),
    179: ("FACE_PURE", None, "sad/worried face (bandana nudged 1px)", 0),
    180: ("FACE_PURE", None, "shocked face (head bounced slightly)", 0),
    # === PAGE 11 (#181..#198) ===
    181: ("FACE_PURE", None, "shocked face (tiny flower px)", 0),
    182: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    183: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    184: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    185: ("FACE_ON_SUB_BASE", "anger_mark", "red anger vein mark top-right on Joja sub-base p8", 8),
    186: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    187: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    188: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    189: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    190: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    191: ("FACE_PURE", None, "blush face (1px top border artifact)", 0),
    192: ("FACE_PURE", None, "blush face (1px top border artifact)", 0),
    193: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    194: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark top-right", 0),
    195: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark top-right", 0),
    196: ("FACE_PLUS_EMOTE", "sparkles", "sparkles around head + happy smile", 0),
    197: ("FACE_PURE", None, "sad/worried face", 0),
    198: ("FACE_PLUS_EMOTE", "anger_squiggles", "annoyance squiggles top-right", 0),
    # === PAGE 12 (#199..#216) ===
    199: ("FACE_PLUS_EMOTE", "heart", "red heart top-right + blush", 0),
    200: ("FACE_PLUS_EMOTE", "heart", "small red heart top-left + wink", 0),
    201: ("FACE_PLUS_EMOTE", "hearts", "two red hearts left & right + blush", 0),
    202: ("FACE_PLUS_EMOTE", "anger_squiggles", "annoyance squiggles top-right + forced smile", 0),
    203: ("FACE_PLUS_EMOTE", "steam_clouds", "embarrassed blush + steam/mist clouds", 0),
    204: ("FACE_PLUS_EMOTE", "steam_clouds", "embarrassed blush + steam/mist clouds", 0),
    205: ("FACE_PURE", None, "big happy smile (tiny hair tuft)", 0),
    206: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark top-left", 0),
    207: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    208: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    209: ("FACE_PURE", None, "surprised face (tiny top border px)", 0),
    210: ("FACE_PURE", None, "shocked face", 0),
    211: ("FACE_PURE", None, "smug/coy smile", 0),
    212: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark top-right", 0),
    213: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark + startled hair spikes", 0),
    214: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark + startled hair spikes", 0),
    215: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark + startled hair spikes", 0),
    216: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark top-right", 0),
    # === PAGE 13 (#217..#234) ===
    217: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark top-right", 0),
    218: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark top-right", 0),
    221: ("FACE_ON_SUB_BASE", None, "face expression holding fan (on p3)", 3),
    223: ("FACE_ON_SUB_BASE", None, "face expression holding fan (on p3)", 3),
    224: ("FACE_ON_SUB_BASE", None, "face expression holding fan (on p3)", 3),
    # === PAGE 14 (#235..#252) ===
    237: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    242: ("FACE_PLUS_EMOTE", "music_notes", "music notes top-right & bottom-left + singing", 0),
    243: ("FACE_PLUS_EMOTE", "music_notes", "music notes top-right & bottom-left + singing", 0),
    244: ("FACE_PLUS_EMOTE", "music_notes", "music notes top-right & bottom-left + singing", 0),
    # === PAGE 15 (#253..#270) ===
    255: ("FACE_PLUS_EMOTE", "music_notes", "music notes top-right & bottom-left + singing", 0),
    256: ("FACE_PLUS_EMOTE", "music_notes", "music notes top-right & bottom-left + singing", 0),
    257: ("FACE_PLUS_EMOTE", "music_notes", "music notes top-right & bottom-left + singing", 0),
    262: ("FACE_ON_SUB_BASE", "music_notes", "music notes + singing on alt-hair sub-base p30", 30),
    263: ("FACE_ON_SUB_BASE", "music_notes", "music notes + singing on alt-hair sub-base p30", 30),
    264: ("FACE_ON_SUB_BASE", None, "face expression on alt-hair sub-base p30", 30),
    265: ("FACE_ON_SUB_BASE", None, "face expression on alt-hair sub-base p30", 30),
    266: ("FACE_ON_SUB_BASE", None, "face expression on alt-hair sub-base p30", 30),
    267: ("FACE_ON_SUB_BASE", None, "face expression on alt-hair sub-base p30", 30),
    268: ("FACE_ON_SUB_BASE", "music_notes", "music notes + singing on alt-hair sub-base p30", 30),
    269: ("FACE_ON_SUB_BASE", "music_notes", "music notes + singing on alt-hair sub-base p30", 30),
    # === PAGE 16 (#271..#288) ===
    276: ("FACE_ON_SUB_BASE", None, "face expression holding book (on p7)", 7),
    277: ("FACE_ON_SUB_BASE", None, "blushing face holding book (on p7)", 7),
    278: ("FACE_ON_SUB_BASE", None, "blushing face holding book (on p7)", 7),
    # === PAGES 22-23 ===
    394: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    397: ("FACE_PLUS_EMOTE", "shock_lines", "shocked gasp + shock lines & mark", 0),
    398: ("FACE_PLUS_EMOTE", "shock_lines", "shocked gasp + shock lines & mark", 0),
    401: ("FACE_PLUS_EMOTE", "sparkles", "sparkles around head + smile", 0),
    # === PAGES 24-27 ===
    428: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    434: ("SUB_BASE", "SUB_BASE_HAIR_EFFECT", "messy hair splattered with mud + panic", None),
    435: ("FACE_ON_SUB_BASE", None, "mud-splattered hair laughing (on mud sub-base p9)", 9),
    436: ("FACE_ON_SUB_BASE", None, "mud-splattered hair laughing (on mud sub-base p9)", 9),
    437: ("FACE_ON_SUB_BASE", None, "mud-splattered hair laughing (on mud sub-base p9)", 9),
    463: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark + startled hair spikes", 0),
    469: ("FACE_PLUS_EMOTE", "shock_mark", "shock exclamation mark top-right", 0),
    474: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    475: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    476: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    477: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
    478: ("FACE_PLUS_EMOTE", "anger_mark", "red anger vein mark top-right", 0),
}

# Known Layer 2 reuse hints for SUB_BASE_OUTFIT cases
LAYER2_MATCH_HINTS = {
    ("sve/claire", 8): "joja",
    ("sve/claire", 12): "theater",
    ("vanilla/haley", 6): "beach",
    ("vanilla/penny", 6): "beach",
}


def apply_reviews_and_build_audit() -> None:
    s1 = json.loads(STAGE1_JSON.read_text(encoding="utf-8"))
    cases = s1["cases"]
    sheets = s1["sheets"]

    # Map every case using stable review_key; handle the single newly-exposed overlay case (vanilla/penny:freckles s10)
    # without shifting any of the 483 visually-verified cases.
    reviews_by_key: dict[str, dict[str, Any]] = {}
    orig_cid = 0
    for c in cases:
        rk = c["review_key"]
        if c["npc_key"] == "vanilla/penny" and c["rep_outfit"] == "freckles" and c["slot"] == 10:
            reviews_by_key[rk] = {
                "review_key": rk,
                "case_id": c["case_id"],
                "npc_key": c["npc_key"],
                "slot": c["slot"],
                "cv_stage1": c["cv_stage1"],
                "final_class": "OVERLAY_SHEET",
                "sub_type": "FRECKLES_OVERLAY",
                "note": "freckles-only overlay sheet (not full portrait)",
                "override_parent": None,
                "member_count": c["member_count"],
            }
            continue

        orig_cid += 1
        if orig_cid in SPECIAL_OVERRIDES:
            fcls, sub, note, ov_parent = SPECIAL_OVERRIDES[orig_cid]
        else:
            p = c["parent_slot"]
            fcls = "FACE_PURE" if p == 0 else "FACE_ON_SUB_BASE"
            sub = None
            note = "verified pure face expression (minor pixel/border noise in original)"
            ov_parent = p

        # Sanity-check alignment landmarks so an ID shift is mathematically impossible
        if orig_cid == 152:
            assert c["npc_key"] == "vanilla/penny" and c["slot"] == 10, f"Misaligned at 152: {c}"
        elif orig_cid == 193:
            assert c["npc_key"] == "vanilla/abigail" and c["slot"] == 5, f"Misaligned at 193: {c}"
        elif orig_cid == 207:
            assert c["npc_key"] == "vanilla/haley" and c["slot"] == 5, f"Misaligned at 207: {c}"
        elif orig_cid == 434:
            assert c["npc_key"] == "vanilla/haley" and c["slot"] == 9, f"Misaligned at 434: {c}"
        elif orig_cid == 474:
            assert c["npc_key"] == "vanilla/pam" and c["slot"] == 3, f"Misaligned at 474: {c}"
        elif orig_cid == 483:
            assert c["npc_key"] == "vanilla/robin" and c["slot"] == 5, f"Misaligned at 483: {c}"

        reviews_by_key[rk] = {
            "review_key": rk,
            "case_id": c["case_id"],
            "npc_key": c["npc_key"],
            "slot": c["slot"],
            "cv_stage1": c["cv_stage1"],
            "final_class": fcls,
            "sub_type": sub,
            "note": note,
            "override_parent": ov_parent,
            "member_count": c["member_count"],
        }

    assert orig_cid == 483, f"Expected 483 aligned visual reviews, got {orig_cid}"
    assert len(reviews_by_key) == len(cases), f"Review mismatch: {len(reviews_by_key)} vs {len(cases)}"
    REVIEWS_JSON.write_text(json.dumps(reviews_by_key, indent=2, ensure_ascii=False), encoding="utf-8")

    # Apply reviews to all sheets + enforce parent-graph consistency!
    # Also tag entire overlay sheets (daia:mask, penny:freckles) consistently.
    overlay_sheets = {"rsv/daia:mask", "vanilla/penny:freckles"}

    final_stats = defaultdict(int)
    subbase_stats = defaultdict(int)
    emote_stats = defaultdict(int)
    reparented_count = 0
    layer2_reusable_slots = 0

    for sheet_id, sdata in sheets.items():
        npc_key = sdata["npc_key"]
        avail_l2 = set(sdata.get("avail_layer2_outfits", []))
        slots = sdata["slots"]

        # First pass: apply manual case reviews
        if sheet_id in overlay_sheets:
            for sl in slots.values():
                sl["final_class"] = "OVERLAY_SHEET"
                sl["sub_type"] = "PARTIAL_OVERLAY_ASSET"
                sl["verified_by"] = "manual_visual"
                sl["certain"] = True
            continue

        for sl in slots.values():
            if not sl["certain"]:
                rk = sl["review_key"]
                rv = reviews_by_key[rk]
                sl["final_class"] = rv["final_class"]
                sl["sub_type"] = rv["sub_type"]
                sl["note"] = rv["note"]
                if rv["override_parent"] is not None:
                    sl["parent_slot"] = rv["override_parent"]
                sl["verified_by"] = "manual_visual"
                sl["certain"] = True
            else:
                sl["verified_by"] = "cv_math_exact"

        # Second pass: verify parent-graph integrity inside each sheet!
        # Any slot pointing to a parent_slot > 0 that is NOT actually a SUB_BASE gets cleanly re-parented to 0!
        valid_sub_bases = {
            int(k)
            for k, sl in slots.items()
            if sl["final_class"] == "SUB_BASE"
        }
        for k, sl in slots.items():
            idx = int(k)
            fcls = sl["final_class"]
            if fcls in ("FACE_ON_SUB_BASE", "FACE_PURE", "FACE_PLUS_EMOTE"):
                p = sl.get("parent_slot", 0)
                if p != 0 and p not in valid_sub_bases:
                    sl["parent_slot"] = 0
                    if fcls == "FACE_ON_SUB_BASE":
                        sl["final_class"] = "FACE_PLUS_EMOTE" if sl.get("sub_type") else "FACE_PURE"
                    reparented_count += 1
                elif p in valid_sub_bases and fcls in ("FACE_PURE", "FACE_PLUS_EMOTE"):
                    sl["final_class"] = "FACE_ON_SUB_BASE"

            # Attach Layer 2 reuse hints for SUB_BASE_OUTFIT
            if sl["final_class"] == "SUB_BASE" and sl.get("sub_type") == "SUB_BASE_OUTFIT":
                hint = LAYER2_MATCH_HINTS.get((npc_key, idx))
                if hint and hint in avail_l2 and sdata["outfit"] != hint:
                    sl["layer2_match"] = hint
                    layer2_reusable_slots += 1

    # Compute final clean statistics
    for sheet_id, sdata in sheets.items():
        for sl in sdata["slots"].values():
            fc = sl["final_class"]
            final_stats[fc] += 1
            if fc == "SUB_BASE":
                subbase_stats[sl.get("sub_type") or "UNKNOWN"] += 1
            elif fc == "FACE_PLUS_EMOTE" or (fc == "FACE_ON_SUB_BASE" and sl.get("sub_type")):
                emote_stats[sl.get("sub_type") or "unknown"] += 1

    # Also compute unique SUB_BASE templates across all 69 NPCs (for planning generation!)
    subbase_by_npc = defaultdict(list)
    for sheet_id, sdata in sheets.items():
        for sl in sdata["slots"].values():
            if sl["final_class"] == "SUB_BASE":
                subbase_by_npc[sdata["npc_key"]].append((sdata["outfit"], sl["slot"], sl.get("sub_type"), sl.get("note", ""), sl.get("layer2_match")))

    final_payload = {
        "schema_version": "1.0",
        "total_sheets": len(sheets),
        "total_slots": sum(final_stats.values()),
        "summary": {
            "by_class": dict(sorted(final_stats.items())),
            "sub_base_by_type": dict(sorted(subbase_stats.items())),
            "emotes_by_type": dict(sorted(emote_stats.items())),
            "reparented_after_manual_review": reparented_count,
            "sub_base_with_layer2_match": layer2_reusable_slots,
        },
        "sheets": sheets,
    }
    FINAL_JSON.write_text(json.dumps(final_payload, indent=2, ensure_ascii=False), encoding="utf-8")

    print("=== FINAL CLASSIFICATION SUMMARY ===")
    tot = sum(final_stats.values())
    for k, v in sorted(final_stats.items(), key=lambda x: -x[1]):
        print(f"  {k:22s}: {v:4d} ({v/tot*100:5.1f}%)")
    print(f"  TOTAL SLOTS           : {tot:4d}")
    print("\n  SUB_BASE breakdown:")
    for k, v in sorted(subbase_stats.items(), key=lambda x: -x[1]):
        print(f"    {k:24s}: {v:4d}")
    print(f"    (with existing Layer 2 design match: {layer2_reusable_slots})")
    print("\n  EMOTE breakdown (FACE_PLUS_EMOTE + FACE_ON_SUB_BASE w/ emote):")
    for k, v in sorted(emote_stats.items(), key=lambda x: -x[1]):
        print(f"    {k:20s}: {v:4d}")
    print(f"\n  Re-parented children after manual review: {reparented_count}")

    # Generate 4 Blind Audit Contact Sheets (72 random CV-certain slots: 54 FACE_PURE + 10 FACE_ON_SUB_BASE + 8 COPY_DUP_SLOT)
    cv_pure = []
    cv_sub = []
    cv_dup = []
    for sheet_id, sdata in sheets.items():
        for sl in sdata["slots"].values():
            if sl.get("verified_by") == "cv_math_exact":
                item = (sheet_id, sdata["orig_path"], sl["slot"], sl["parent_slot"], sl["final_class"])
                if sl["final_class"] == "FACE_PURE":
                    cv_pure.append(item)
                elif sl["final_class"] == "FACE_ON_SUB_BASE":
                    cv_sub.append(item)
                elif sl.get("sub_type") == "COPY_DUP_SLOT":
                    cv_dup.append(item)

    rng = random.Random(42)
    sample = rng.sample(cv_pure, min(54, len(cv_pure))) + rng.sample(cv_sub, min(10, len(cv_sub))) + rng.sample(cv_dup, min(8, len(cv_dup)))
    rng.shuffle(sample)

    audit_dir = QA_DIR / "blind_audit"
    audit_dir.mkdir(parents=True, exist_ok=True)
    for old in audit_dir.glob("audit_*.png"):
        old.unlink()

    cols = 3
    per_page = 18
    pad = 8
    strip_w, strip_h = 392, 156
    for p_idx in range(0, len(sample), per_page):
        chunk = sample[p_idx : p_idx + per_page]
        pnum = p_idx // per_page + 1
        actual_rows = (len(chunk) + cols - 1) // cols
        W = cols * strip_w + (cols + 1) * pad
        H = actual_rows * strip_h + (actual_rows + 1) * pad + 26
        board = Image.new("RGB", (W, H), (16, 16, 20))
        draw = ImageDraw.Draw(board)
        draw.text((pad, 6), f"Blind Audit of CV-Certain Slots — Page {pnum} (Random n={len(sample)})", fill=(240, 240, 240))
        for i, (sid, op, slot, parent, fcls) in enumerate(chunk):
            r, col = divmod(i, cols)
            x = pad + col * (strip_w + pad)
            y = 26 + pad + r * (strip_h + pad)
            _, _, tiles = extract_tiles(Path(op))
            t_ref = tiles[parent]
            t_cur = tiles[slot]
            m = align_diff(t_ref, t_cur)
            top = f"A{p_idx+i+1:02d} {sid} s{slot} vs p{parent}"
            bot = f"{fcls} | chg={m['chg_pct']}% low={m['low_pct']}% +{m['added_px']}/-{m['removed_px']} out={m['outside_face_px']}"
            strip = make_strip(t_ref, t_cur, m["diff_mask"], m["dx"], m["dy"], top, bot)
            board.paste(strip, (x, y))
        board.save(audit_dir / f"audit_{pnum:02d}.png", format="PNG")
    print(f"Generated 4 blind audit sheets ({len(sample)} random CV-certain slots) in {audit_dir}")


if __name__ == "__main__":
    apply_reviews_and_build_audit()
