#!/usr/bin/env python3
"""Test 6 diverse SUB_BASE samples: 2 Easy (flash-lite), 2 Medium (flash-lite), 2 Hard (gpt-image-2)."""

from __future__ import annotations

import base64
import concurrent.futures
import json
import subprocess
import time
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

from catalog import DATA_DIR
from cutout import process_cell
from vilao_gen import load_env

FLASH_MODEL = "bh5/gemini-3.1-flash-lite-image"
GPT_MODEL = "reli/gpt-image-2"
OUT_DIR = Path("portrait-gallery/qa/layer3_subbase_6sample")

CASES = [
    # 2 EASY -> flash-lite (30 cr)
    (
        "EASY_1", FLASH_MODEL, "sve", "olivia", "default", 1,
        "alluring MILF teasing giggle: head tilted coyly, delicate slender fingers raised gracefully near her cheek and glossy parted lips, shoulders angled to softly accentuate her collarbone and deep neckline, warm bedroom-eyes giggle, keeping her exact hairstyle, face, and wine-red outfit 100% identical",
    ),
    (
        "EASY_2", FLASH_MODEL, "vanilla", "maru", "default", 4,
        "sweet alluring clasped-hands pose: both hands clasped gently together in front of her chest, arms pressing softly inward to accentuate her bust curves, tilted head with warm blushing infatuated smile, keeping her exact brown bob hair, glasses frame 100% intact, and purple off-shoulder top identical",
    ),
    # 2 MEDIUM -> flash-lite (30 cr)
    (
        "MED_1", FLASH_MODEL, "rsv", "corine", "default", 7,
        "fierce alluring warrior pin-up: sleek steel katana blade resting confidently across her shoulder held by one hand, torso angled boldly to highlight her curves and collarbone, confident sultry half-lidded smirk, keeping her exact face, hair, and outfit 100% identical",
    ),
    (
        "MED_2", FLASH_MODEL, "east_scarp", "aideen", "default", 3,
        "coquettish alluring pose holding a pretty open decorative folding fan gracefully near her chin and collarbone, peeking playfully over the top edge of the fan with flirty sparkling eyes and soft rosy blush, keeping her exact red hair, face, and outfit 100% identical",
    ),
    # 2 HARD -> gpt-image-2 (90 cr)
    (
        "HARD_1", GPT_MODEL, "rsv", "ysabelle", "default", 8,
        "alluring summer pin-up variant: her long silky hair completely let down and cascading loosely over her bare shoulders, wearing a fitted low-cut pastel-pink tank swimsuit top that accentuates her plush cleavage and collarbone, warm flirty gaze with soft rosy blush, keeping Ysabelle's exact face identity and Oho Davi Korean anime pixel art style",
    ),
    (
        "HARD_2", GPT_MODEL, "rsv", "belinda", "default", 8,
        "seductive demoness form variant: glowing crimson-red skin tone across her face, neck, shoulders and cleavage, sleek dark curved demon horns emerging from her hair, hypnotic glowing golden-amber eyes and mischievous sultry fang smirk, keeping Belinda's exact hairstyle, face structure, bust proportions, and outfit identical in Oho Davi Korean anime pixel art style",
    ),
]


def prep_ref(master_path: Path, dst_path: Path, transparent: bool) -> Path:
    im = Image.open(master_path).convert("RGBA")
    if transparent:
        big = im.resize((1024, 1024), Image.Resampling.NEAREST)
    else:
        bg = Image.new("RGBA", (128, 128), (0, 255, 0, 255))
        bg.alpha_composite(im)
        big = bg.convert("RGB").resize((1024, 1024), Image.Resampling.NEAREST)
    dst_path.parent.mkdir(parents=True, exist_ok=True)
    big.save(dst_path, format="PNG")
    return dst_path


def extract_orig_slot(orig_sheet: Path, slot_idx: int, dst_path: Path) -> Path:
    im = Image.open(orig_sheet).convert("RGBA")
    cols = max(1, im.width // 64)
    c, r = slot_idx % cols, slot_idx // cols
    tile = im.crop((c * 64, r * 64, (c + 1) * 64, (r + 1) * 64))
    bg = Image.new("RGBA", (64, 64), (210, 210, 220, 255))
    bg.alpha_composite(tile)
    big = bg.convert("RGB").resize((512, 512), Image.Resampling.NEAREST)
    dst_path.parent.mkdir(parents=True, exist_ok=True)
    big.save(dst_path, format="PNG")
    return dst_path


def run_case(case: tuple[str, str, str, str, str, int, str]) -> dict:
    tier, model_id, g, npc, outfit, slot_idx, desc = case
    is_gpt = model_id == GPT_MODEL
    master_p = DATA_DIR / g / npc / "designs" / f"{outfit}.png"
    orig_p = DATA_DIR / g / npc / "original" / f"{outfit}.png"
    cdir = OUT_DIR / f"{tier.lower()}_{npc}_s{slot_idx}"
    cdir.mkdir(parents=True, exist_ok=True)

    ref_p = prep_ref(master_p, cdir / "ref_master.png", transparent=is_gpt)
    orig_ref = extract_orig_slot(orig_p, slot_idx, cdir / "ref_orig_slot.png")

    bg_rule = (
        "- Keep the background 100% transparent (clean alpha cutout, zero background objects or drop shadows)."
        if is_gpt
        else "- Keep the background 100% FLAT SOLID PURE #00FF00 NEON GREEN with zero shadows, gradients, or extra background objects."
    )
    prompt = (
        f"Edit the input portrait (128x128 Korean anime pixel art bust portrait in Oho Davi style enlarged 8x) "
        f"into a sensual, alluring pin-up variant: {desc}.\n\n"
        f"STRICT PIXEL-ART RULES:\n"
        f"- Keep the EXACT SAME 128x128 native low-resolution Oho Davi Korean anime pixel art style (crisp chunky pixel blocks, warm harmonized colored outlines, zero smooth HD lines, zero anti-aliasing, zero blur).\n"
        f"- Keep the character's exact identity, face proportions, skin shading style, bust framing, and bottom-edge crop 100% faithful to the input image.\n"
        f"{bg_rule}"
    )

    base_url, api_key = load_env()
    cmd = [
        "curl", "-sS", "--max-time", "210",
        "-X", "POST", f"{base_url}/images/edits",
        "-H", f"Authorization: Bearer {api_key}",
        "--form-string", f"model={model_id}",
        "--form-string", "size=1024x1024",
        "--form-string", "output_format=png",
        "--form-string", f"prompt={prompt}",
        "-F", f"image=@{ref_p}",
    ]
    if is_gpt:
        cmd.extend(["--form-string", "background=transparent"])

    t0 = time.time()
    raw_p = cdir / "raw.png"
    out_128 = cdir / "result_128.png"
    if out_128.is_file() and out_128.stat().st_size > 500:
        return {
            "tier": tier,
            "model": "gpt-2 (90cr)" if is_gpt else "flash-lite (30cr)",
            "npc": npc,
            "slot": slot_idx,
            "ok": True,
            "elapsed_s": 0.0,
            "master": str(master_p),
            "orig_ref": str(orig_ref),
            "result_128": str(out_128),
        }
    last_err = ""
    for attempt in range(1, 3):
        try:
            res = subprocess.run(cmd, capture_output=True, text=True, timeout=90)
        except subprocess.TimeoutExpired:
            last_err = f"timeout (attempt {attempt})"
            continue
        if res.returncode != 0:
            last_err = res.stderr[:200]
            continue
        resp = json.loads(res.stdout)
        if "data" not in resp or not resp["data"]:
            last_err = res.stdout[:240]
            time.sleep(5)
            continue
        item = resp["data"][0]
        if item.get("b64_json"):
            raw_p.write_bytes(base64.b64decode(item["b64_json"]))
        elif item.get("url"):
            subprocess.run(["curl", "-sSL", "--max-time", "60", "-A", "Mozilla/5.0", "-o", str(raw_p), item["url"]], check=True)
        with Image.open(raw_p) as rim:
            rgba = np.array(rim.convert("RGBA"))
        tile_128 = process_cell(rgba, tile_size=128, chroma="auto" if is_gpt else "green")
        tile_128.save(out_128, format="PNG")
        return {
            "tier": tier,
            "model": "gpt-2 (90cr)" if is_gpt else "flash-lite (30cr)",
            "npc": npc,
            "slot": slot_idx,
            "ok": True,
            "elapsed_s": round(time.time() - t0, 1),
            "master": str(master_p),
            "orig_ref": str(orig_ref),
            "result_128": str(out_128),
        }
    return {"tier": tier, "model": model_id, "npc": npc, "slot": slot_idx, "ok": False, "error": last_err}


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    results = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=6) as ex:
        futs = [ex.submit(run_case, c) for c in CASES]
        for fut in concurrent.futures.as_completed(futs):
            r = fut.result()
            results.append(r)
            print(f"[{r['tier']}] {r['npc']} ({r['model']}) -> ok={r['ok']} ({r.get('elapsed_s', 0)}s) {r.get('error', '')}", flush=True)

    order = {c[0]: i for i, c in enumerate(CASES)}
    results.sort(key=lambda r: order[r["tier"]])

    bg = np.zeros((128, 128, 3), dtype=np.uint8)
    for y in range(128):
        for x in range(128):
            bg[y, x] = (224, 224, 232) if ((x // 8 + y // 8) % 2 == 0) else (206, 206, 216)

    def comp_256(p: Path) -> Image.Image:
        arr = np.array(Image.open(p).convert("RGBA"))
        if arr.shape[0] != 128:
            return Image.open(p).convert("RGB").resize((256, 256), Image.Resampling.NEAREST)
        a = arr[..., 3:4] / 255.0
        rgb = (arr[..., :3] * a + bg * (1.0 - a)).astype(np.uint8)
        return Image.fromarray(rgb, "RGB").resize((256, 256), Image.Resampling.NEAREST)

    pad, ts = 12, 256
    rows = len(results)
    board = Image.new("RGB", (3 * ts + 4 * pad, rows * (ts + 24) + (rows + 1) * pad), (20, 20, 26))
    draw = ImageDraw.Draw(board)
    for idx, r in enumerate(results):
        if not r.get("ok"):
            continue
        y = pad + idx * (ts + 24 + pad)
        draw.text((pad, y), f"{r['tier']} — {r['npc']} Master (L2)", fill=(200, 220, 255))
        draw.text((pad * 2 + ts, y), f"Original Ref (s{r['slot']})", fill=(255, 220, 160))
        draw.text((pad * 3 + ts * 2, y), f"{r['model']} ({r['elapsed_s']}s)", fill=(160, 255, 190))
        board.paste(comp_256(Path(r["master"])), (pad, y + 20))
        board.paste(comp_256(Path(r["orig_ref"])), (pad * 2 + ts, y + 20))
        board.paste(comp_256(Path(r["result_128"])), (pad * 3 + ts * 2, y + 20))

    board_path = OUT_DIR / "subbase_6samples_compare.png"
    board.save(board_path)
    print(f"Saved comparison -> {board_path}")


if __name__ == "__main__":
    main()
