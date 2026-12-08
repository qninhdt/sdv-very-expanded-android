# Oho Davi 18+ Anime Pixel-Art Style Guide & Prompt Template

## 1. Visual Diagnosis: Why Previous Attempts Looked Like Generic 2D RPG Art
- **What went wrong before:** Heavy black outlines, sculpted Western noses, thick realistic glossy lips, wide jawlines, and the same stiff 3/4 bust pose with inflated breasts across every character.
- **What defines authentic Oho Davi (1.6.7) pixel art:**
  1. **Korean anime/manhwa bishoujo face:** Delicate V-line chin, soft cheeks, **tiny 1–2 px nose shadow dot** (no heavy Western nose bridge), **dainty soft-tinted lips**, and **large luminous anime eyes** (saturated gradient irises, crisp dark upper lash, soft lower lid glow, bright 1 px catchlights).
  2. **Harmonized colored linework:** Outlines match material hues (deep plum/burgundy/indigo for hair, warm peach-brown for skin, deep cloth tones) rather than harsh uniform black.
  3. **Silky layered hair & 1 px sparkle accents:** Broad dynamic hair masses with curved ribbon highlights, fine wispy stray locks, and subtle 1 px white specular dots on cheeks, hair, and collarbones.
  4. **Individualized poses & framing:** Varied camera angles (front tilt, 3/4 look-back, chin-down upward gaze, hand gestures near cheek/collar/lips/hair) so no two NPCs look cloned.
  5. **18+ Sensual Upgrade (without AI slop):** Keep the clean Oho Davi pixel clusters (24–45 colors, zero muddy noise or random clutter), while upgrading body curves, bust contours, exposed collarbones/shoulders, seductive eye expressions, and daring yet spritesheet-faithful necklines/swimwear/outfits.

## 2. Master Prompt Template (1:1 Design Portrait -> 128x128 RGBA)
When invoking `image-generator`, ALWAYS attach 2 authentic Oho Davi references (e.g., `data/_style_refs/oho/haley.png` / `leah.png` / `abigail.png` / `sandy.png`) as **Style & Linework Reference** (NEVER attach the blocky 64x64 non-anime original as a shape trace):

```text
Generate ONE single 1:1 bust portrait of {NAME} in authentic Oho Davi Korean anime pixel-art style, upgraded to 18+ alluring pin-up appeal.

CRITICAL STYLE MANDATE (match the attached Oho Davi reference portraits, NOT generic Western 2D RPG art):
- Face: Delicate anime V-line jawline, soft warm-blushed cheeks with tiny 1px white highlight dots, minimal 2px anime nose dot (NO heavy sculpted nose bridge), dainty parted lips (NO thick heavy lipstick), and large luminous jewel-like anime eyes with gradient irises and crisp catchlights.
- Linework & Shading: Harmonized colored pixel outlines (warm brown on skin, deep tinted hues on hair/clothes — NOT harsh thick black lines everywhere). Clean, crisp 128x128 logical pixel-art clusters with silky 3-4 tone cel shading, NO blurry gradients, NO messy extra trinkets or AI slop.

Character-Specific Design:
- Hair: {HAIR_STYLE_AND_COLOR}
- Pose & Gesture: {UNIQUE_POSE_AND_FRAMING}
- Eyes & Expression: {SEDUCTIVE_EXPRESSION_AND_EYES}
- Body & Proportions: {TAILORED_ANATOMY_AND_BUST}
- Outfit ({OUTFIT_NAME} — spritesheet-faithful colors): {UPGRADED_SEXY_OUTFIT}

Background & Framing:
- Head, neck, shoulders, and upper bust cleanly framed in 1:1 with breathing room around hair/top.
- Solid flat `#00FF00` (or `#FF00FF` for green-themed characters) chroma-key background ONLY — zero borders, zero text, zero checkerboard.
```

## 3. Expression Sheet Generation (From Approved 128x128 Master)
Once the user approves the 128×128 Master Design per character/season, generate the expression sheet (`3:2` for 5–6 slots, `4:3` for 7–12 slots, or split batches for 14–20 slots) anchored strictly to `designs/<season>.png` so pose, hair, and outfit stay 100% locked while expressions and hand gestures match each slot index in `original/<season>.png`.
