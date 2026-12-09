#!/usr/bin/env python3
"""Test 4 representative SUB_BASE cases (Easy / Medium / Hard) on bh5/gemini-3.1-flash-lite-image."""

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

MODEL_ID = "bh5/gemini-3.1-flash-lite-image"
OUT_DIR = Path("portrait-gallery/qa/layer3_subbase_test")

CASES = [
    ("EASY", "vanilla", "jodi", "default", 1, "hand covering mouth giggling (one hand raised gently in front of lower mouth, cheerful warm smiling eyes, keeping her exact hairstyle, face, and outfit 100% identical)"),
    ("MEDIUM_PROP", "vanilla", "leah", "default", 8, "holding a classic black telephone receiver up to her ear with one hand, warm amused expression, keeping her exact braided red hair, face, and outfit 100% identical"),
    ("MEDIUM_MUD", "vanilla", "haley", "default", 9, "messy disheveled blonde hair splattered with brown mud clumps and mud smudges on cheek and outfit, panicked flustered expression, keeping her exact face and outfit base"),
    ("HARD_COSPLAY", "sve", "sophia", "default", 14, "wearing a brown cowboy hat, red neck bandana, and brown western vest over her shirt (cosplay variant), playful confident smile, keeping Sophia's exact pink curly hair, face, and Oho Davi pixel art style"),
]


def prep_master_green(master_path: Path, dst_path: Path) -> Path:
    """Upscale 128x128 Master 8x onto solid #00FF00 chroma-key green so flash-lite preserves exact pixel art."""
    im = Image.open(master_path).convert("RGBA")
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


def run_case(case: tuple[str, str, str, str, int, str]) -> dict:
    tier, g, npc, outfit, slot_idx, desc = case
    master_p = DATA_DIR / g / npc / "designs" / f"{outfit}.png"
    orig_p = DATA_DIR / g / npc / "original" / f"{outfit}.png"
    cdir = OUT_DIR / f"{tier.lower()}_{npc}_s{slot_idx}"
    cdir.mkdir(parents=True, exist_ok=True)

    master_ref = prep_master_green(master_p, cdir / "ref_master.png")
    orig_ref = extract_orig_slot(orig_p, slot_idx, cdir / "ref_orig_slot.png")

    prompt = (
        f"Edit the input image (a 128x128 Korean anime pixel art bust portrait in Oho Davi style enlarged 8x on a flat solid #00FF00 neon green background) "
        f"to create a portrait variant: {desc}.\n\n"
        f"STRICT PIXEL-ART RULES:\n"
        f"- Keep the EXACT SAME 128x128 native low-resolution Oho Davi Korean anime pixel art style (crisp chunky pixel blocks, warm harmonized colored outlines, zero smooth HD lines, zero anti-aliasing, zero blur).\n"
        f"- Keep the character's exact identity, face style, skin tone, hair color, bust framing, and bottom-edge crop 100% faithful to the input image.\n"
        f"- Keep the background 100% FLAT SOLID PURE #00FF00 NEON GREEN with zero shadows, gradients, or extra background objects."
    )

    base_url, api_key = load_env()
    cmd = [
        "curl", "-sS", "--max-time", "180",
        "-X", "POST", f"{base_url}/images/edits",
        "-H", f"Authorization: Bearer {api_key}",
        "--form-string", f"model={MODEL_ID}",
        "--form-string", "size=1024x1024",
        "--form-string", "output_format=png",
        "--form-string", f"prompt={prompt}",
        "-F", f"image=@{master_ref}",
    ]
    t0 = time.time()
    res = subprocess.run(cmd, capture_output=True, text=True, timeout=200)
    raw_p = cdir / "raw.png"
    out_128 = cdir / "result_128.png"
    if res.returncode != 0:
        return {"tier": tier, "npc": npc, "ok": False, "error": res.stderr[:200]}
    resp = json.loads(res.stdout)
    if "data" not in resp or not resp["data"]:
        return {"tier": tier, "npc": npc, "ok": False, "error": res.stdout[:240]}
    item = resp["data"][0]
    if item.get("b64_json"):
        raw_p.write_bytes(base64.b64decode(item["b64_json"]))
    elif item.get("url"):
        subprocess.run(["curl", "-sSL", "--max-time", "60", "-A", "Mozilla/5.0", "-o", str(raw_p), item["url"]], check=True)

    with Image.open(raw_p) as rim:
        rgba = np.array(rim.convert("RGBA"))
    tile_128 = process_cell(rgba, tile_size=128, chroma="green")
    tile_128.save(out_128, format="PNG")
    return {
        "tier": tier,
        "npc": npc,
        "slot": slot_idx,
        "ok": True,
        "elapsed_s": round(time.time() - t0, 1),
        "master": str(master_p),
        "orig_ref": str(orig_ref),
        "result_128": str(out_128),
    }


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    results = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as ex:
        futs = [ex.submit(run_case, c) for c in CASES]
        for fut in concurrent.futures.as_completed(futs):
            r = fut.result()
            results.append(r)
            print(f"[{r['tier']}] {r['npc']} -> ok={r['ok']} ({r.get('elapsed_s', 0)}s) {r.get('error', '')}", flush=True)

    # Sort back to CASES order
    order = {c[0]: i for i, c in enumerate(CASES)}
    results.sort(key=lambda r: order[r["tier"]])

    # Build 3-column comparison board: [Master Layer 2] | [Original Slot Ref] | [Generated 128x128 SUB_BASE]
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
        draw.text((pad * 3 + ts * 2, y), f"Flash-Lite 30cr SUB_BASE ({r['elapsed_s']}s)", fill=(160, 255, 190))
        board.paste(comp_256(Path(r["master"])), (pad, y + 20))
        board.paste(comp_256(Path(r["orig_ref"])), (pad * 2 + ts, y + 20))
        board.paste(comp_256(Path(r["result_128"])), (pad * 3 + ts * 2, y + 20))

    board_path = OUT_DIR / "subbase_4cases_compare.png"
    board.save(board_path)
    print(f"Saved comparison -> {board_path}")


if __name__ == "__main__":
    main()
