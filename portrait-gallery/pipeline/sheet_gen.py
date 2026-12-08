#!/usr/bin/env python3
"""Generate 128x128/tile expression sheets from approved Master Designs using 2x2 batching (or 1-tile regen)."""

from __future__ import annotations

import argparse
import base64
import concurrent.futures
import json
import shutil
import subprocess
import tempfile
import time
import urllib.request
from pathlib import Path

from PIL import Image

from assemble import assemble
from catalog import DATA_DIR, sync_all
from cutout import convert_image
from vilao_gen import DEFAULT_MODEL, load_env

QUAD_NAMES = ("TOP-LEFT", "TOP-RIGHT", "BOTTOM-LEFT", "BOTTOM-RIGHT")
QUAD_BOXES_512 = (
    (0, 0, 512, 512),
    (512, 0, 1024, 512),
    (0, 512, 512, 1024),
    (512, 512, 1024, 1024),
)


def extract_source_tiles(source: Path) -> tuple[int, int, dict[int, Image.Image]]:
    with Image.open(source) as img:
        orig = img.convert("RGBA")
    if orig.width % 64 or orig.height % 64:
        raise ValueError(f"{source}: dimensions {orig.size} must be multiples of 64")
    cols, rows = orig.width // 64, orig.height // 64
    alpha = orig.getchannel("A")
    tiles: dict[int, Image.Image] = {}
    for idx in range(cols * rows):
        x, y = (idx % cols) * 64, (idx // cols) * 64
        if alpha.crop((x, y, x + 64, y + 64)).getbbox():
            tiles[idx] = orig.crop((x, y, x + 64, y + 64))
    return cols, rows, tiles


def build_ref_grid_2x2(tile_list: list[Image.Image], dst: Path) -> None:
    """Build a 512x512 white-background 2x2 expression reference sheet from up to 4 64x64 source tiles."""
    board = Image.new("RGB", (512, 512), (255, 255, 255))
    coords = ((0, 0), (256, 0), (0, 256), (256, 256))
    for tile, (x, y) in zip(tile_list, coords):
        up = tile.resize((256, 256), Image.Resampling.NEAREST)
        board.paste(up, (x, y), up)
    board.save(dst, format="PNG")


def build_batch_prompt(npc_name: str, count: int) -> str:
    used = ", ".join(QUAD_NAMES[:count])
    unused_note = ""
    if count < 4:
        unused = ", ".join(QUAD_NAMES[count:])
        unused_note = f"\n- Leave the unused quadrant(s) ({unused}) completely empty transparent alpha=0."
    return f"""Create a 2x2 expression sprite-sheet grid (1024x1024 total, divided into 4 equal 512x512 quadrants: TOP-LEFT, TOP-RIGHT, BOTTOM-LEFT, BOTTOM-RIGHT) for {npc_name}.

CRITICAL IDENTITY & STYLE LOCK (IMAGE 1):
- Image 1 is the APPROVED Master Portrait of {npc_name}.
- EVERY active quadrant ({used}) MUST depict the EXACT SAME character from Image 1: identical adult/mature age, identical face shape, identical hair color and hairstyle, identical outfit, identical bust silhouette, identical soft colored-linework Oho Davi Korean anime pixel-art rendering style (ZERO black ink borders, crisp cel-shading clusters, 1px white highlights), and identical under-bust crop sitting cleanly on the bottom edge of its 512x512 quadrant.
- Keep her shoulders, torso, and outfit consistent with Image 1 across all quadrants so the portrait never jumps or changes character between expressions.

EXPRESSION TRANSFER ONLY (IMAGE 2):
- Image 2 is a 2x2 reference grid showing ONLY the target facial expressions for each corresponding quadrant ({used}).
- For each quadrant, match the exact emotion and facial cues from the matching quadrant of Image 2 (eyes open/closed/winking/half-lidded, eyebrow angle, smile/frown/pout/surprise/kiss lips, blush, tears, sweat drop, floating heart or anger mark, or subtle hand reaction if shown in Image 2).
- NEVER copy Image 2's old art style, hair style, outfit, or age — ONLY transfer the facial expression onto Image 1's exact character!{unused_note}

LAYOUT & BACKGROUND RULES:
- Strictly aligned 2x2 grid: each character stays cleanly inside its own 512x512 quadrant with zero overlap across the center lines.
- ZERO dividing lines, ZERO frame boxes, ZERO borders, ZERO text or numbers.
- Pure transparent alpha=0 empty background everywhere behind the portraits."""


def build_single_prompt(npc_name: str) -> str:
    return f"""Edit Image 1 (the APPROVED Master Portrait of {npc_name}) to match the facial expression shown in Image 2.

CRITICAL IDENTITY & STYLE LOCK (IMAGE 1):
- Keep the EXACT SAME character from Image 1: identical age, face shape, hair color/style, outfit, bust silhouette, under-bust framing, and exact soft colored-linework Oho Davi Korean anime pixel-art style (ZERO black ink borders, crisp cel shading, 1px white highlights).

EXPRESSION TRANSFER ONLY (IMAGE 2):
- Change ONLY the facial expression (eyes, eyebrows, mouth, blush, tears, sweat drop, floating heart/mark, or subtle hand/head reaction) to match Image 2.
- NEVER copy Image 2's old art style, hair, outfit, or age.

Background:
- Pure transparent alpha=0 empty background (zero borders, zero frame boxes, zero text, zero scenery)."""


def call_vilao_edit(refs: list[Path], prompt: str, model_id: str) -> bytes:
    base_url, api_key = load_env()
    cmd = [
        "curl", "-sS", "--max-time", "90", "-X", "POST", f"{base_url}/images/edits",
        "-H", f"Authorization: Bearer {api_key}",
        "-F", f"model={model_id}",
        "-F", "size=1024x1024",
        "-F", "background=transparent",
        "-F", "output_format=png",
        "-F", f"prompt={prompt}",
    ]
    for r in refs:
        cmd.extend(["-F", f"image=@{r}"])

    last_err = ""
    for attempt in range(1, 5):
        try:
            res = subprocess.run(cmd, capture_output=True, text=True, timeout=100)
        except subprocess.TimeoutExpired:
            last_err = f"attempt {attempt}: curl timeout (100s)"
            time.sleep(5 * attempt)
            continue
        if res.returncode != 0:
            last_err = f"curl failed: {res.stderr[:200]}"
            time.sleep(6 * attempt)
            continue
        try:
            resp = json.loads(res.stdout)
            if resp.get("data"):
                item = resp["data"][0]
                if item.get("b64_json"):
                    return base64.b64decode(item["b64_json"])
                if item.get("url"):
                    with urllib.request.urlopen(item["url"], timeout=120) as u:
                        return u.read()
            last_err = f"bad response: {res.stdout[:260]}"
            if any(k in res.stdout.lower() for k in ("service_unavailable", "overloaded", "rate", "timeout")):
                time.sleep(8 * attempt)
                continue
            break
        except Exception as exc:
            last_err = f"parse error: {res.stdout[:240]} ({exc})"
            time.sleep(6 * attempt)
    raise RuntimeError(last_err)


def generate_sheet(
    group: str,
    npc_id: str,
    outfit: str = "default",
    *,
    mode: str = "batch2x2",
    slots_filter: set[int] | None = None,
    force: bool = False,
    model_id: str = DEFAULT_MODEL,
) -> tuple[str, bool, str]:
    npc_dir = DATA_DIR / group / npc_id
    cfile = npc_dir / "character.json"
    source = npc_dir / "original" / f"{outfit}.png"
    design = npc_dir / "designs" / f"{outfit}.png"
    frames_dir = npc_dir / "frames" / outfit
    out_sheet = npc_dir / "output" / f"{outfit}.png"

    if not source.is_file():
        return f"{group}/{npc_id}:{outfit}", False, f"missing original {source}"
    if not design.is_file():
        return f"{group}/{npc_id}:{outfit}", False, f"missing master design {design}"
    if out_sheet.is_file() and not force and not slots_filter:
        return f"{group}/{npc_id}:{outfit}", True, "already exists (skipped)"

    d = json.loads(cfile.read_text(encoding="utf-8"))
    npc_name = d["name"]
    _, _, src_tiles = extract_source_tiles(source)
    all_indices = sorted(src_tiles.keys())

    frames_dir.mkdir(parents=True, exist_ok=True)
    # Slot 000 always comes directly from approved Master Design
    if 0 in all_indices:
        shutil.copy2(design, frames_dir / "000.png")

    # Determine which non-zero slots need generation
    target_indices = [i for i in all_indices if i != 0]
    if slots_filter is not None:
        target_indices = [i for i in target_indices if i in slots_filter]
    elif not force:
        target_indices = [i for i in target_indices if not (frames_dir / f"{i:03}.png").is_file()]

    with tempfile.TemporaryDirectory() as td:
        tdir = Path(td)
        # Upscale 128x128 master design 2x nearest -> 256x256 for crisp ref
        master_ref = tdir / "master_256.png"
        with Image.open(design) as dm:
            dm.convert("RGBA").resize((256, 256), Image.Resampling.NEAREST).save(master_ref, format="PNG")

        if mode == "single":
            batches = [[i] for i in target_indices]
        else:
            batches = [target_indices[k : k + 4] for k in range(0, len(target_indices), 4)]

        for b_idx, batch in enumerate(batches):
            if len(batch) == 1:
                slot = batch[0]
                ref_tile = tdir / f"ref_{slot:03}.png"
                src_tiles[slot].resize((256, 256), Image.Resampling.NEAREST).save(ref_tile, format="PNG")
                raw_bytes = call_vilao_edit([master_ref, ref_tile], build_single_prompt(npc_name), model_id)
                raw_path = tdir / f"raw_{slot:03}.png"
                raw_path.write_bytes(raw_bytes)
                convert_image(raw_path, frames_dir / f"{slot:03}.png", cols=1, rows=1, tile_size=128, chroma="auto")
            else:
                ref_grid = tdir / f"ref_grid_{b_idx}.png"
                build_ref_grid_2x2([src_tiles[s] for s in batch], ref_grid)
                raw_bytes = call_vilao_edit([master_ref, ref_grid], build_batch_prompt(npc_name, len(batch)), model_id)
                raw_grid = tdir / f"raw_grid_{b_idx}.png"
                raw_grid.write_bytes(raw_bytes)
                with Image.open(raw_grid) as gimg:
                    gimg = gimg.convert("RGBA")
                    if gimg.size != (1024, 1024):
                        gimg = gimg.resize((1024, 1024), Image.Resampling.LANCZOS)
                    for q_i, slot in enumerate(batch):
                        q_path = tdir / f"quad_{slot:03}.png"
                        gimg.crop(QUAD_BOXES_512[q_i]).save(q_path, format="PNG")
                        convert_image(q_path, frames_dir / f"{slot:03}.png", cols=1, rows=1, tile_size=128, chroma="auto")

    # Assemble final 128x128/tile output sheet
    out_sheet.parent.mkdir(parents=True, exist_ok=True)
    if out_sheet.exists():
        out_sheet.unlink()
    assemble(source, frames_dir, out_sheet, tile_size=128)
    return f"{group}/{npc_id}:{outfit}", True, f"{len(all_indices)} frames -> {out_sheet.name}"


def main() -> None:
    p = argparse.ArgumentParser(description="Generate 128x128/tile portrait expression sheets.")
    p.add_argument("targets", nargs="+", help="group/npc_id or group name (e.g. vanilla/haley or vanilla)")
    p.add_argument("--outfit", default="default")
    p.add_argument("--mode", choices=("batch2x2", "single"), default="batch2x2")
    p.add_argument("--slots", default="", help="Comma-separated slot indices to regenerate (e.g. 004,007)")
    p.add_argument("--workers", type=int, default=3)
    p.add_argument("--force", action="store_true")
    p.add_argument("--model", default=DEFAULT_MODEL)
    args = p.parse_args()

    slots_filter = {int(s.strip()) for s in args.slots.split(",") if s.strip()} if args.slots else None

    queue: list[tuple[str, str]] = []
    for t in args.targets:
        if "/" in t:
            g, n = t.split("/", 1)
            queue.append((g, n))
        else:
            gdir = DATA_DIR / t
            for d in sorted(gdir.iterdir()):
                if d.is_dir() and (d / "character.json").is_file():
                    queue.append((t, d.name))

    print(f"Sheet Queue ({len(queue)} NPCs, outfit={args.outfit}, mode={args.mode}, workers={args.workers}): {[f'{g}/{n}' for g, n in queue]}")
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as ex:
        futs = [
            ex.submit(
                generate_sheet, g, n, args.outfit,
                mode=args.mode, slots_filter=slots_filter, force=args.force, model_id=args.model,
            )
            for g, n in queue
        ]
        for fut in concurrent.futures.as_completed(futs):
            tag, ok, msg = fut.result()
            print(f"[{'OK' if ok else 'ERR'}] {tag}: {msg}")

    sync_all()
    print("Done sheet batch & refreshed manifest.json")


if __name__ == "__main__":
    main()
