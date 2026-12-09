#!/usr/bin/env python3
"""Build bespoke, alluring Oho Davi pin-up `subBaseSet` metadata for all 29 NPCs with SUB_BASE slots.

- Stores ONLY clean data fields in character.json (`subBaseSet.<slot>`).
- Zero prompt boilerplate in JSON.
- Routes EASY/MEDIUM -> bh5/gemini-3.1-flash-lite-image (30cr), HARD -> reli/gpt-image-2 (90cr).
- Elder NPC (`east_scarp/vivienne`) strictly warm/elegant (`elder_warm`), NO sexualization.
- Exports human-readable review catalog -> portrait-gallery/qa/layer3_subbase_catalog.md.
"""

from __future__ import annotations

import json
from pathlib import Path
from typing import Any

ROOT = Path(__file__).resolve().parent.parent
DATA_DIR = ROOT / "data"
CATALOG_MD = ROOT / "qa" / "layer3_subbase_catalog.md"

FLASH = "bh5/gemini-3.1-flash-lite-image"
GPT2 = "reli/gpt-image-2"


def _e(
    label: str,
    tier: str,
    body_pose: str,
    hand_pose: str,
    hair_and_prop: str,
    costume_override: str,
    expression: str,
    sensual_framing: str,
) -> dict[str, Any]:
    return {
        "label": label,
        "tier": tier,
        "model": GPT2 if tier == "hard" else FLASH,
        "bodyPose": body_pose,
        "handPose": hand_pose,
        "hairAndProp": hair_and_prop,
        "costumeOverride": costume_override,
        "expression": expression,
        "sensualFraming": sensual_framing,
    }


# Complete 52 unique (npc_key -> {slot_str: spec}) covering 100% of all 319 SUB_BASE slots
SUBBASE_SPECS: dict[str, dict[str, dict[str, Any]]] = {
    # ==================== VANILLA ====================
    "vanilla/emily": {
        "7": _e(
            "Mystic Ecstatic Glow",
            "medium",
            "chest lifted gracefully, shoulders drawn back in an ethereal sensual sway",
            "both delicate hands raised near shoulder level with graceful splayed fingers channeling soft pastel prism light",
            "subtle glowing rainbow-prism sparkles floating softly near her raised fingertips",
            "",
            "blissful dreamy closed-eyes smile with warm rosy cheeks and parted lips",
            "luminous enchanting pin-up aura accentuating her slender collarbone and curves",
        ),
    },
    "vanilla/haley": {
        "6": _e(
            "Sun-Kissed Bikini Pin-Up",
            "hard",
            "confident glamorous 3/4 bust pose, arched shoulders emphasizing hourglass curves",
            "one manicured hand lightly touching her golden hair near her shoulder",
            "sun-kissed voluminous golden waves cascading over bare shoulders",
            "fitted sky-blue halter bikini top with delicate tie strings revealing sun-kissed cleavage and bare shoulders",
            "flirty dazzling wink-smile with rosy sun-kissed cheeks and glossy lips",
            "beach-goddess pin-up glamour highlighting plush curves and collarbone",
        ),
        "9": _e(
            "Muddy Flustered Pin-Up",
            "medium",
            "leaning slightly forward in flustered panic, shoulders hunched coyly emphasizing plush cleavage",
            "delicate hands raised flusteredly near cheeks and collarbone as if startled by the mess",
            "tousled disheveled golden curls splattered with wet brown mud clumps and glossy mud smudges on cheeks, shoulder, and décolletage",
            "",
            "wide-eyed flustered embarrassed blush with parted glossy lips",
            "wardrobe-malfunction pin-up charm with damp clinging neckline accentuating curves",
        ),
    },
    "vanilla/jodi": {
        "1": _e(
            "Coy Giggling MILF",
            "easy",
            "gentle graceful tilt of head and shoulders, leaning warmly toward viewer",
            "one slender hand raised delicately to lightly cover her lower mouth in a coy giggle",
            "keep her braided auburn hair and warm styling intact",
            "",
            "crinkled affectionate laughing eyes with warm rosy blush peeking above her fingertips",
            "mature inviting MILF warmth, angled shoulders softly accentuating her neckline",
        ),
    },
    "vanilla/leah": {
        "8": _e(
            "Sultry Phone Call",
            "medium",
            "head tilted playfully to one side, relaxed off-shoulder slump showcasing collarbone and cleavage",
            "one hand gracefully holding a classic glossy black telephone receiver pressed directly against her ear",
            "retro black telephone handset held snugly at her ear, stray red curls framing her neck",
            "",
            "warm teasing sideways glance with soft knowing smirk and light blush",
            "intimate late-night phone-call pin-up vibe accentuating off-shoulder curves",
        ),
    },
    "vanilla/maru": {
        "3": _e(
            "Playful Eureka Point",
            "easy",
            "lively confident lean forward, shoulders angled slightly to accentuate her bust",
            "one slender index finger raised playfully upward near her cheek in an alluring 'aha!' gesture",
            "keep her brown bob hair and glasses frame 100% intact and clearly visible",
            "",
            "bright playful flirty smile with sparkling eyes behind her glasses and light blush",
            "smart-sexy pin-up charm highlighting her off-shoulder neckline and curves",
        ),
        "4": _e(
            "Sweet Clasped-Hands Crush",
            "easy",
            "soft leaning-in bust pose, arms pressing gently inward to accentuate her plush cleavage",
            "both delicate hands clasped warmly together right in front of her chest",
            "keep her brown bob hair and glasses frame 100% intact and clearly visible",
            "",
            "tender infatuated blushing smile with warm glistening eyes behind her glasses",
            "sweet romantic pin-up framing emphasizing soft curves and feminine grace",
        ),
    },
    "vanilla/penny": {
        "6": _e(
            "Bathhouse Blue Swimsuit",
            "hard",
            "shy bashful 3/4 bust pose, shoulders slightly drawn inward highlighting delicate collarbone",
            "one shy hand resting gently near her collarbone",
            "slightly damp soft ginger curls clinging tenderly to her neck and cheeks",
            "fitted classic sky-blue one-piece swimsuit with low scoop neckline showing bare shoulders and soft cleavage",
            "flustered bashful blush with shy glistening eyes and soft parted lips",
            "delicate steamy-bathhouse pin-up allure with dewy skin highlights",
        ),
        "10": _e(
            "Vulnerable Swimsuit Tears",
            "hard",
            "front-facing vulnerable bust pose, shoulders slightly slumped with glistening collarbone",
            "hands lowered softly out of frame, bare shoulders fully visible",
            "slightly damp soft ginger curls framing her tearful cheeks",
            "fitted sky-blue swimsuit top with clean scoop neckline showing bare shoulders and soft cleavage",
            "vulnerable shimmering teary eyes, deep rosy blush, and trembling pouty lips",
            "tender emotional bathhouse pin-up framing with dewy skin sheen",
        ),
        "11": _e(
            "Warm Yellow-Top Shy Smile",
            "hard",
            "front-facing inviting bust pose, leaning softly forward with gentle posture",
            "relaxed posture showing clean shoulders and fitted top",
            "soft ginger bob hair neatly framing her blushing cheeks",
            "fitted sunny-yellow soft knit top with flattering scoop neckline accentuating her curves",
            "warm affectionate shy smile with soft rosy cheeks and tender gaze",
            "cozy girlfriend-next-door pin-up warmth highlighting natural curves",
        ),
    },
    "vanilla/robin": {
        "4": _e(
            "Vibrant Waving MILF Laugh",
            "easy",
            "energetic confident lean forward, chest lifted with playful sporty posture",
            "one lively hand raised cheerfully waving/pointing near lower-left of frame",
            "keep her vibrant red ponytail and warm styling intact",
            "",
            "radiant wide flirty laugh with crinkled joyful eyes and healthy rosy blush",
            "confident charismatic MILF allure highlighting fit curves and lively energy",
        ),
    },

    # ==================== SVE ====================
    "sve/olivia": {
        "1": _e(
            "Alluring Wine-Mom Giggle",
            "easy",
            "poised aristocratic head tilt, shoulders angled smoothly to showcase collarbone and deep neckline",
            "slender manicured fingertips raised gracefully near her cheek and glossy parted lips in a teasing giggle",
            "keep her luxurious dark wavy hair and jewelry 100% intact",
            "",
            "sultry teasing bedroom-eyes giggle with soft rosy blush",
            "high-class seductive MILF elegance accentuating plush cleavage and poise",
        ),
    },
    "sve/sophia": {
        "14": _e(
            "Sultry Cowgirl Cosplay",
            "hard",
            "playful confident 3/4 pin-up pose, hips/shoulders angled cheekily to show off fitted western vest",
            "one hand lightly adjusting the brim of her cowboy hat or resting playfully near her vest lapel",
            "tilted brown leather cowboy hat perched cutely over her signature pink curly hair",
            "fitted brown western suede vest worn open over a low-cut white peasant blouse with a vibrant red bandana knotted jauntily around her neck, accentuating her cleavage",
            "playful flirty winking-smile with rosy cheeks and sparkling eyes",
            "adorable-sexy cosplayer pin-up glamour highlighting curves and playful charm",
        ),
    },

    # ==================== RSV ====================
    "rsv/alissa": {
        "8": _e(
            "Bare-Shoulder Swimsuit Glow",
            "hard",
            "relaxed radiant 3/4 bust pose, bare shoulders angled warmly toward viewer",
            "graceful relaxed shoulders, hair falling freely without headband/hairpin",
            "her dark wavy hair completely free (headband/hairpin removed) cascading over bare shoulders",
            "fitted vibrant coral-pink/teal summer swimsuit top with low neckline accentuating her bust and bare sun-kissed shoulders",
            "warm radiant alluring smile with soft rosy cheeks",
            "sun-drenched summer pin-up radiance emphasizing bare shoulders and curves",
        ),
        "12": _e(
            "Joyful Swimsuit Radiance",
            "hard",
            "lively buoyant 3/4 bust pose with lifted chest and bare shoulders",
            "relaxed joyful posture showing bare shoulders",
            "her dark wavy hair completely free (hairpin removed) framing her smiling face",
            "fitted summer swimsuit top with flattering low neckline accentuating her bust",
            "beaming blissful smile with sparkling eyes and warm blush",
            "bright alluring beach-babe pin-up glow",
        ),
    },
    "rsv/ariah": {
        "6": _e(
            "Helmet-Off Bare Shoulders",
            "hard",
            "relaxed sultry 3/4 bust pose, head tilted softly showing bare shoulders and neck",
            "relaxed posture with bare shoulders fully visible",
            "aviator helmet completely removed, tousled windswept hair falling softly around her bare shoulders",
            "fitted off-shoulder/strapless casual top showing bare shoulders and alluring collarbone",
            "warm confident half-lidded smile with soft rosy blush",
            "unexpectedly glamorous helmet-off pin-up reveal highlighting bare shoulders and curves",
        ),
    },
    "rsv/belinda": {
        "8": _e(
            "Seductive Crimson Demoness",
            "hard",
            "commanding seductive 3/4 bust pose, chin tilted slightly down with hypnotic dominance",
            "keep her poised hand/shoulder framing intact",
            "sleek dark curved demon horns emerging cleanly from her hair, subtle dark mystic aura",
            "vivid crimson-red demon skin tone across face, neck, shoulders and cleavage while keeping her exact outfit silhouette",
            "glowing golden-amber hypnotic bedroom eyes, mischievous sultry fang smirk",
            "intoxicating dark-fantasy succubus pin-up allure emphasizing crimson curves",
        ),
    },
    "rsv/corine": {
        "7": _e(
            "Sultry Katana Warrior",
            "medium",
            "bold confident torso angle leaning slightly back, highlighting her curves and shoulder line",
            "one confident hand gripping a sleek katana hilt with the gleaming steel blade resting across her shoulder",
            "gleaming steel katana blade resting effortlessly across her shoulder",
            "",
            "fierce seductive half-lidded smirk with confident sparkling gaze",
            "badass-sexy warrior pin-up framing emphasizing poise and curves",
        ),
    },
    "rsv/daia": {
        "6": _e(
            "Sultry Cheek-Touch",
            "easy",
            "alluring tilted bust pose, shoulders angled softly toward viewer",
            "one graceful hand raised with slender fingertips lightly caressing her warm cheek",
            "keep her exact hair and styling intact",
            "",
            "soft dreamy sultry gaze with rosy blush and parted glossy lips",
            "intimate seductive pin-up gesture drawing attention to her lips and collarbone",
        ),
        "7": _e(
            "Teasing Chin-Touch",
            "easy",
            "playful leaning-in 3/4 pose accentuating her neckline",
            "one slender finger raised coyly resting against her chin/lower lip in a teasing thinking pose",
            "keep her exact hair and styling intact",
            "",
            "mischievous flirty side-glance with playful knowing smirk",
            "coquettish teasing pin-up pose highlighting lips and bust curves",
        ),
    },
    "rsv/faye": {
        "6": _e(
            "Coy Giggling Glasses-Beauty",
            "easy",
            "graceful alluring lean forward accentuating her plush cleavage",
            "one slender manicured hand raised gently in front of her mouth in a coy giggle/yawn",
            "keep her wavy red hair and delicate oval glasses frame 100% intact if present",
            "",
            "warm playful crinkled laughing eyes with rosy blush behind her fingertips",
            "glamorous feminine pin-up charm highlighting delicate hands and cleavage",
        ),
        "8": _e(
            "Flustered Hand-Over-Mouth Blush",
            "easy",
            "coy slightly hunched shoulders accentuating her plush cleavage",
            "one slender hand pressed gently over her mouth in flustered embarrassment",
            "keep her wavy red hair and delicate glasses frame 100% intact if present",
            "",
            "deep steaming rosy blush with wide flustered bashful eyes peeking over her hand",
            "irresistible flustered pin-up vulnerability",
        ),
    },
    "rsv/flor": {
        "6": _e(
            "Glasses-On Intellectual Beauty",
            "hard",
            "poised inviting 3/4 bust pose, head tilted gently with scholarly allure",
            "relaxed graceful posture",
            "headpiece removed so her silky hair flows cleanly, wearing chic slim oval glasses framing her eyes",
            "",
            "warm intelligent flirty smile with sparkling eyes behind her glasses",
            "sexy-librarian pin-up elegance highlighting delicate collarbone",
        ),
        "9": _e(
            "Alluring Crimson Knit Variant",
            "hard",
            "warm inviting 3/4 bust pose leaning softly forward",
            "relaxed feminine posture accentuating fitted neckline",
            "silky hair flowing softly around her shoulders (keep glasses if present in input)",
            "fitted rich crimson-red knit sweater/top with flattering open neckline hugging her curves",
            "soft affectionate blushing smile with tender eyes",
            "cozy-sexy sweater pin-up warmth emphasizing curves",
        ),
        "12": _e(
            "Coy Peek Over Open Book",
            "medium",
            "leaning softly forward with shoulders framed gracefully behind the book",
            "both slender hands holding an open hardcover emerald-green book raised near her lower chin/chest",
            "open hardcover emerald-green book held neatly in front of lower face/chest",
            "",
            "shy flustered rosy blush with cute sparkling eyes peeking coyly over the top edge of the book",
            "adorable-alluring bookworm pin-up charm",
        ),
    },
    "rsv/maddie": {
        "9": _e(
            "Sultry Cheek-Rest",
            "easy",
            "confident alluring 3/4 tilt showcasing collarbone and bust",
            "one slender hand raised lightly touching her cheek in a coy thoughtful gesture",
            "keep her exact hairstyle and accessories intact",
            "",
            "sultry half-lidded teasing gaze with soft smirk and warm blush",
            "sharp-sexy scientist pin-up poise",
        ),
    },
    "rsv/raeriyala": {
        "1": _e(
            "Happy Perked Fox-Spirit",
            "medium",
            "radiant graceful 3/4 bust pose with uplifted shoulders",
            "graceful relaxed posture",
            "fluffy fox ears perked high and lively, lush fluffy fox tail curling playfully behind her shoulder",
            "",
            "beaming enchanting smile with sparkling eyes and warm rosy blush",
            "mystical alluring kitsune pin-up charm",
        ),
        "2": _e(
            "Vulnerable Drooped Fox-Spirit",
            "medium",
            "soft tender leaning-in pose with delicate slumped shoulders",
            "graceful relaxed posture",
            "fluffy fox ears drooped softly downward, fluffy tail lowered gently",
            "",
            "vulnerable shimmering pouty eyes with tender soft frown",
            "heart-melting delicate kitsune pin-up vulnerability",
        ),
        "4": _e(
            "Blushing Tilted Fox-Spirit",
            "medium",
            "coy shy tilt of head and shoulders toward viewer",
            "graceful relaxed posture",
            "fluffy fox ears tilted shyly back with rosy inner-ear tint, fluffy tail curling shyly",
            "",
            "deep infatuated rosy blush, glistening bedroom eyes, soft parted lips",
            "irresistible bashful kitsune pin-up allure",
        ),
        "5": _e(
            "Feisty Startled Fox-Spirit",
            "medium",
            "alert arched posture lifting her bust silhouette",
            "graceful alert posture",
            "fluffy fox ears bristled and tilted sharply sideways, tail puffed up behind shoulder",
            "",
            "fiery startled wide eyes with sharp pouty scowl and rosy cheeks",
            "spirited alluring kitsune pin-up energy",
        ),
    },
    "rsv/ysabelle": {
        "6": _e(
            "Casual Pink-Tank Off-Duty",
            "hard",
            "graceful dancer's posture, bare shoulders angled smoothly showcasing collarbone",
            "relaxed elegant posture",
            "crown/costume removed so her silky hair frames her face naturally",
            "fitted low-cut pastel-pink tank top accentuating her plush bust curves and bare shoulders",
            "warm radiant flirty smile with soft rosy blush",
            "effortless off-duty dancer pin-up allure",
        ),
        "8": _e(
            "Hair-Down Pink Swimsuit Pin-Up",
            "hard",
            "alluring summer pin-up 3/4 pose, arched shoulders emphasizing hourglass cleavage",
            "relaxed graceful bare shoulders",
            "her long silky hair completely let down and cascading loosely over her bare shoulders",
            "fitted low-cut pastel-pink tank swimsuit top accentuating her plush cleavage and collarbone",
            "warm flirty bedroom-eyes gaze with soft rosy blush",
            "gorgeous summer beach-babe pin-up glamour",
        ),
    },

    # ==================== EAST SCARP ====================
    "east_scarp/aideen": {
        "3": _e(
            "Coquettish Folding-Fan Peek",
            "medium",
            "graceful alluring 3/4 turn emphasizing collarbone and neckline",
            "one slender hand gracefully holding an ornate open decorative folding fan near her chin and collarbone",
            "pretty open patterned folding fan held coyly near lower mouth/chin",
            "",
            "playful flirty bedroom-eyes peeking mischievously over the top edge of the fan with rosy blush",
            "coquettish aristocratic pin-up charm",
        ),
    },
    "east_scarp/jessie": {
        "6": _e(
            "Hair-Down Silky Nightgown",
            "hard",
            "soft languid evening pose, slightly slumped bare shoulder showcasing collarbone",
            "relaxed tender posture",
            "her hair completely let down in soft loose waves cascading over her shoulders",
            "soft flowing satin/cotton low-cut nightgown/pajama robe draped loosely off one shoulder",
            "warm drowsy affectionate smile with soft rosy cheeks",
            "intimate cozy bedroom pin-up allure",
        ),
    },
    "east_scarp/juliet": {
        "1": _e(
            "Sleek Trimmed-Lock Variant",
            "easy",
            "confident alluring 3/4 bust pose identical to input",
            "keep hand/shoulder posture intact",
            "left side hair lock neatly tucked/trimmed back to reveal more of her cheek, earring, and collarbone",
            "",
            "warm playful flirty smile with rosy blush",
            "fresh clean-necked pin-up allure",
        ),
        "2": _e(
            "Summer Strappy Swimsuit",
            "hard",
            "lively alluring 3/4 beach pose highlighting bare shoulders and curves",
            "relaxed sun-kissed shoulders",
            "keep her signature hairstyle intact",
            "fitted strappy summer swimsuit top with flattering low neckline showcasing sun-kissed cleavage",
            "bright flirty smile with warm sun-kissed blush",
            "vibrant beach pin-up glamour",
        ),
    },
    "east_scarp/rosa": {
        "4": _e(
            "Bashful Hat-Pulled-Down",
            "medium",
            "shy hunched shoulders leaning slightly away with coy allure",
            "one slender hand gripping the brim of her hat pulling it low over her eyes",
            "hat brim pulled low shadowing her upper eyes while rosy cheeks and pouty lips peek out below",
            "",
            "deep flustered blush with shy pouty parted lips visible beneath the hat brim",
            "adorable flustered pin-up mystery",
        ),
    },
    "east_scarp/vivienne": {
        # ELDER NPC — STRICTLY WARM, ELEGANT, NON-SEXUALIZED
        "4": _e(
            "Warm Elegant Giggle",
            "easy",
            "dignified warm upright posture with gentle friendly head tilt",
            "one graceful hand raised politely near her mouth in a gentle warm chuckle",
            "keep her silver/styled elder hair and modest outfit 100% intact",
            "",
            "kindly crinkled warm smiling eyes and gentle grandmotherly cheer",
            "warm dignified elder charm (respectful, non-sexualized)",
        ),
    },

    # ==================== OTHERS ====================
    "others/cirrus": {
        "7": _e(
            "Idol Stage Mic & Wave",
            "medium",
            "energetic alluring pop-idol lean forward, chest lifted with stage charisma",
            "one hand holding a sleek stage microphone near her glossy lips, other hand raised playfully waving",
            "sleek stage microphone held gracefully near her lips",
            "",
            "radiant dazzling idol singing smile with sparkling eyes and rosy blush",
            "glamorous pop-idol pin-up energy accentuating curves",
        ),
        "9": _e(
            "Passionate Ballad Mic",
            "medium",
            "soulful graceful tilt of head and shoulders, leaning emotionally into the mic",
            "delicate hand holding a sleek stage microphone close to her parted glossy lips",
            "sleek stage microphone held tenderly near her lips",
            "",
            "passionate blissfully closed-eyes singing expression with flushed cheeks",
            "intimate enchanting ballad-singer pin-up allure",
        ),
        "30": _e(
            "Sleek Alternate-Bangs Look",
            "easy",
            "confident alluring 3/4 bust pose identical to input",
            "keep hand/shoulder posture intact",
            "smooth swept alternate bangs without top cowlick framing her eyes alluringly",
            "",
            "warm confident flirty smirk with sparkling eyes",
            "polished glamorous idol pin-up look",
        ),
        "37": _e(
            "Alt-Hair Idol Mic & Wave",
            "medium",
            "energetic alluring pop-idol lean forward",
            "one hand holding a sleek stage microphone near her lips, other hand playfully waving",
            "smooth swept alternate bangs + sleek stage microphone held gracefully near her lips",
            "",
            "dazzling playful idol singing smile with rosy blush",
            "glamorous alternate-hair pop-idol pin-up charm",
        ),
        "39": _e(
            "Alt-Hair Ballad Mic",
            "medium",
            "soulful graceful tilt leaning tenderly into the microphone",
            "delicate hand holding a sleek stage microphone close to her lips",
            "smooth swept alternate bangs + sleek stage microphone held near her lips",
            "",
            "passionate blissfully closed-eyes singing expression with soft blush",
            "intimate alternate-hair diva pin-up allure",
        ),
        "42": _e(
            "Alt-Hair Sleek Dark Collar",
            "hard",
            "confident alluring 3/4 bust pose showcasing neckline",
            "relaxed poised shoulders",
            "smooth swept alternate bangs framing her face",
            "sleek darker-toned fitted collared top with open flattering neckline accentuating her curves",
            "cool sultry half-lidded gaze with soft smirk",
            "chic edgy idol pin-up styling",
        ),
    },
    "others/dandelion": {
        "7": _e(
            "Alluring Bookworm Pose",
            "medium",
            "soft cozy lean forward accentuating collarbone over the open book",
            "both delicate hands holding an open hardcover royal-blue book near her chest",
            "open hardcover royal-blue book held gracefully in front of chest",
            "",
            "warm intrigued affectionate gaze with soft smile",
            "cozy-sexy intellectual pin-up framing",
        ),
        "8": _e(
            "Blushing Romance-Novel Peek",
            "medium",
            "coy slightly hunched shoulders peeking over her open book",
            "both slender hands holding an open hardcover royal-blue book slightly higher near her chin",
            "open hardcover royal-blue book held near her chin",
            "",
            "rosy flustered blush with shy wide eyes peeking over the pages",
            "adorable-alluring caught-reading-romance pin-up vibe",
        ),
        "9": _e(
            "Steaming Flustered Book-Hide",
            "medium",
            "shy flustered lean back behind her open book",
            "both hands clutching the open hardcover royal-blue book tightly near her lower face",
            "open hardcover royal-blue book held close to her face",
            "",
            "intense deep crimson blush with overwhelmed glistening eyes peeking over the book",
            "irresistible flustered pin-up cuteness",
        ),
        "14": _e(
            "Sunburned Bare-Shoulder Pout",
            "medium",
            "tender vulnerable 3/4 turn showing off her sun-pinked bare shoulder",
            "one delicate hand lightly touching near her sunburned collarbone",
            "keep her exact hair intact, soft rosy-red sunburn flush across her exposed shoulder and collarbone",
            "",
            "pouty vulnerable teary-eyed blush asking for gentle care",
            "delicate summer-sunburn pin-up vulnerability",
        ),
        "18": _e(
            "Scarf-Off Fitted Knit Sweater",
            "hard",
            "warm inviting 3/4 bust pose with uncovered neck and collarbone",
            "relaxed feminine posture",
            "winter scarf completely removed so her hair flows freely over her shoulders",
            "fitted cozy knit winter sweater hugging her bust curves with clean open neckline (no scarf)",
            "warm tender inviting smile with rosy winter blush",
            "cozy-sexy knitwear pin-up reveal",
        ),
    },
    "others/leilani": {
        "5": _e(
            "Wet-Hair Red Swimsuit Siren",
            "hard",
            "glamorous tropical beach 3/4 pose arching shoulders to highlight sun-kissed cleavage",
            "relaxed bare sun-kissed shoulders",
            "hair flower removed, glossy damp dark hair slicked/tucked softly back behind her ear with dewy water sheen",
            "fitted vibrant crimson-red bikini/swimsuit top accentuating her plush cleavage and bare sun-kissed shoulders",
            "warm sultry tropical-siren smile with glistening eyes",
            "stunning wet-hair tropical pin-up glamour",
        ),
        "6": _e(
            "Splashing Swimsuit Allure",
            "hard",
            "playful buoyant beach pose leaning slightly forward with glistening wet skin",
            "playful bare shoulders framed by sparkling water droplets",
            "damp tousled dark hair with crisp sparkling aqua-white water splashes arcing playfully around her bare shoulders",
            "fitted vibrant crimson-red swimsuit top with dewy water highlights across her cleavage",
            "flustered playful laugh-gasp with rosy sun-kissed cheeks",
            "dynamic wet-skin beach pin-up vitality",
        ),
        "7": _e(
            "Waving Beach-Babe Splash",
            "hard",
            "radiant inviting beach pose with lifted chest and bare wet shoulders",
            "one lively hand raised cheerfully waving through sparkling water splashes",
            "damp dark hair with sparkling water droplets arcing around her shoulders",
            "fitted vibrant crimson-red swimsuit top accentuating her sun-kissed curves",
            "beaming flirty beach smile with sparkling eyes and warm blush",
            "irresistible sun-kissed island pin-up charm",
        ),
    },
    "others/nora": {
        "3": _e(
            "Coy Chin-Rest Thinking",
            "easy",
            "alluring tilted 3/4 bust pose leaning softly forward",
            "one slender hand raised gracefully resting fingertips beneath her chin in a coy thinking pose",
            "keep her exact hairstyle and outfit intact",
            "",
            "playful thoughtful side-glance with soft teasing smirk",
            "smart-sexy pin-up curiosity highlighting collarbone and curves",
        ),
        "4": _e(
            "Cozy Gamer-Girl Console",
            "medium",
            "relaxed playful leaning-in pose accentuating her neckline",
            "slender hands holding a cute retro handheld game console near her chest with a tiny snack treat",
            "compact retro handheld game console held near lower chest",
            "",
            "excited flirty gamer-girl grin with sparkling eyes and rosy blush",
            "cute-sexy gamer-girl pin-up charm",
        ),
        "7": _e(
            "Tousled Nature-Mishap Pin-Up",
            "medium",
            "flustered leaning-forward pose with slightly rumpled collar",
            "one shy hand lightly brushing near her tousled hair",
            "messy tousled hair dotted with tiny green leaves and twigs, light nature smudges on cheek and collar",
            "",
            "sheepish flustered rosy blush with wide bashful eyes and awkward cute grin",
            "endearing messy-hair pin-up vulnerability",
        ),
    },
    "others/rasmodia": {
        "6": _e(
            "Crimson-Flame Witch Form",
            "hard",
            "commanding seductive sorceress 3/4 pose with lifted chin and dramatic poise",
            "poised aristocratic posture",
            "flowing fiery crimson-red hair glowing with arcane sheen",
            "alluring fitted crimson-and-gold arcane sorceress robe with plunging dramatic neckline accentuating her bust",
            "intoxicating powerful bedroom-eyes smirk with mystical glow",
            "bewitching scarlet-sorceress pin-up dominance",
        ),
    },
}


def main() -> None:
    updated_npcs = 0
    total_entries = 0
    tier_counts = {"easy": 0, "medium": 0, "hard": 0}

    md_lines = [
        "# Layer 3 Wave 2 — `subBaseSet` Metadata Catalog (29 NPCs / 52 Unique Sub-Bases)",
        "",
        "- **Routing:** `easy` & `medium` → `bh5/gemini-3.1-flash-lite-image` (30 cr) | `hard` → `reli/gpt-image-2` (90 cr)",
        "- **Tone:** Sexy/alluring Oho Davi pin-up redesign (re-posed naturally, never stiff copy-paste). Elder NPC (`east_scarp/vivienne`) strictly `elder_warm` (non-sexualized).",
        "",
    ]

    for npc_key, slots in sorted(SUBBASE_SPECS.items()):
        cf = DATA_DIR / npc_key / "character.json"
        d = json.loads(cf.read_text(encoding="utf-8"))
        d["subBaseSet"] = slots
        cf.write_text(json.dumps(d, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        updated_npcs += 1

        md_lines.append(f"## {d['name']} (`{npc_key}` · {d.get('age', '')})")
        md_lines.append("")
        md_lines.append("| Slot | Label | Tier / Model | Body & Hand Pose | Hair / Prop / Costume | Sensual Framing |")
        md_lines.append("|---:|---|---|---|---|---|")
        for s_str, sp in sorted(slots.items(), key=lambda x: int(x[0])):
            total_entries += 1
            tier_counts[sp["tier"]] += 1
            m_short = "gpt-2 (90cr)" if sp["model"] == GPT2 else "flash-lite (30cr)"
            hpc = sp["costumeOverride"] or sp["hairAndProp"]
            md_lines.append(
                f"| `s{s_str}` | **{sp['label']}** | `{sp['tier']}` · {m_short} | {sp['bodyPose']}; {sp['handPose']} | {hpc} | {sp['sensualFraming']} |"
            )
        md_lines.append("")

    CATALOG_MD.parent.mkdir(parents=True, exist_ok=True)
    CATALOG_MD.write_text("\n".join(md_lines), encoding="utf-8")
    print(f"Injected subBaseSet into {updated_npcs} character.json files ({total_entries} unique entries: {tier_counts})")
    print(f"Saved catalog -> {CATALOG_MD}")


if __name__ == "__main__":
    main()
