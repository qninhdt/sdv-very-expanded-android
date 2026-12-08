#!/usr/bin/env python3
"""Layer 2 pipeline: Generate 128x128 Outfit Master Designs (designs/<outfit>.png) from Layer 1 Master + original tile0."""

from __future__ import annotations

import argparse
import concurrent.futures
import hashlib
import json
import shutil
import tempfile
from pathlib import Path

from PIL import Image

from catalog import DATA_DIR, sync_all
from register import register_design
from sheet_gen import call_vilao_edit
from vilao_gen import DEFAULT_MODEL

TIER1_KEYS = {"spring", "summer", "fall", "winter", "winter_indoor", "winter_outdoor", "beach"}
TIER2_KEYS = {
    "flowerdance", "spiritseve", "rain", "luau", "wedding",
    "eggf", "fair", "jellies", "winter_icef", "winter_winterstar",
}

OUTFIT_HINTS = {
    "spring": "Spring outfit — light fresh seasonal attire with flattering neckline",
    "summer": "Summer outfit — breezy sun-kissed bare-shoulder / low-cut summer attire",
    "fall": "Fall outfit — cozy stylish autumn layers with flattering open neckline",
    "winter": "Winter outdoor outfit — warm stylish winter coat/scarf/earmuffs worn open or fitted over a flattering sweater",
    "winter_indoor": "Winter indoor outfit — cozy fitted indoor knit sweater/cardigan with alluring neckline",
    "winter_outdoor": "Winter outdoor outfit — warm stylish winter coat/scarf/earmuffs worn open or fitted over a flattering sweater",
    "beach": "Beach swimwear — daring bikini or plunging swimsuit showcasing bare shoulders and lush curves",
    "flowerdance": "Flower Dance festival — romantic white/floral festival dress with flower crown/ribbon accents",
    "spiritseve": "Spirit's Eve Halloween costume — dramatic, alluring themed costume faithful to Image 2",
    "luau": "Luau tropical beach party — festive floral/island attire with tropical flower hair accent",
    "wedding": "Wedding bridal gown — glamorous off-shoulder white lace bridal dress and veil with flowers",
    "rain": "Rainy day outfit — stylish rain jacket/hood worn slightly open over flattering inner top",
    "eggf": "Egg Festival — cute festive spring blouse/dress with ribbon or floral accessories",
    "fair": "Stardew Valley Fair — chic autumn festival outfit",
    "jellies": "Dance of the Moonlight Jellies — glamorous evening attire for the moonlit beach",
    "aerobics": "Aerobics workout attire — sporty fitted athletic tank/top",
    "winter_icef": "Festival of Ice — cozy festive winter earmuffs/scarf and fitted knitwear",
    "winter_winterstar": "Feast of the Winter Star — festive holiday coat/beret/dress",
}


def tile0_hash(orig_path: Path) -> str:
    with Image.open(orig_path) as im:
        t0 = im.convert("RGBA").crop((0, 0, 64, 64))
        return hashlib.md5(t0.tobytes()).hexdigest()


def build_layer2_prompt(d: dict, outfit_key: str) -> str:
    ds = d["designSpec"]
    out = d["outfits"][outfit_key]
    label = out.get("label", outfit_key)
    age = d.get("age", "").lower()
    age_bracket = ds.get("ageBracket", d.get("age", "Adult"))
    bust_size = ds.get("bustSize", "Medium-full natural curves")
    notes = out.get("notes", "").strip()
    custom_pose = out.get("pose", "").strip()
    is_creative = bool(out.get("creativeNew"))
    hint = OUTFIT_HINTS.get(outfit_key, f"{label} outfit")

    if age == "elder":
        tone_block = (
            "IMPORTANT ELDERLY TONE RULE: Keep her genuinely elderly, warm, and modest in cozy covered attire — "
            "DO NOT make her young or sexualized, while preserving the exact soft colored-linework pixel-art aesthetic."
        )
        outfit_desc = notes or f"Modest cozy {label} attire matching her age and seasonal context."
    else:
        tone_block = (
            f"ADULT PROPORTIONS & ALLURE ({age_bracket}): Keep her exact {bust_size} silhouette with confident 18+ pin-up allure, "
            "flattering bare neck/collarbones/shoulders where appropriate for the season, and spritesheet-faithful colors."
        )
        outfit_desc = notes or f"{hint}, upgraded into alluring 18+ pin-up fashion while staying 100% recognizable."

    pose_block = (
        f"MANDATORY NEW POSE & EXPRESSION (zero held props; follow this exact camera angle and posture — do NOT stiffly copy Image 1's hand pose): {custom_pose}"
        if custom_pose
        else f"POSE & EXPRESSION (zero held props): Choose a fresh, natural, alluring portrait pose & expression fitting the {label} mood — do NOT stiffly copy Image 1's hand pose."
    )

    if is_creative:
        outfit_section = f"""BRAND-NEW CREATIVE SEASONAL/FESTIVAL OUTFIT (NO IMAGE 2 — design directly from the specification below):
- Outfit ({label}): {outfit_desc}
- {pose_block}"""
    else:
        outfit_section = f"""OUTFIT & SEASONAL VARIATION (IMAGE 2):
- Image 2 shows the exact spritesheet outfit colors, seasonal hairstyle variation, headwear/flowers/earmuffs/glasses/jewelry, and garment construction for {d['name']}'s {label} outfit.
- NEVER copy Image 2's old blocky/childish art style or different face — ONLY transfer the outfit design, colors, and seasonal accessories onto Image 1's exact character!
- Outfit ({label}): {outfit_desc}
- {pose_block}"""

    return f"""Create ONE single 1:1 square dialogue portrait of {d['name']} ({d['mod']}) in her {label} outfit, preserving Image 1's exact character identity and art style 100%.

CRITICAL IDENTITY & STYLE LOCK (IMAGE 1):
- Image 1 is the APPROVED Layer 1 Master Portrait of {d['name']}.
- Keep the EXACT SAME person from Image 1: identical mature/young face structure, identical eye color/shape, identical hair color, identical complexion, identical under-bust portrait crop (cut cleanly right below the bust line along the bottom edge), and exact soft colored-linework Oho Davi Korean anime pixel-art rendering style (ZERO black ink borders, crisp 3-4 tone cel shading, 1px white catchlights/sparkles).
- {tone_block}

{outfit_section}

Background:
- Pure transparent alpha=0 empty background (zero borders, zero frame boxes, zero text, zero scenery)."""


def plan_npc_outfits(
    group: str,
    npc_id: str,
    *,
    tier: str = "all",
    outfits_filter: set[str] | None = None,
    force: bool = False,
) -> tuple[list[tuple[str, str, str]], list[tuple[str, str, str, str]]]:
    """Return (to_generate: [(g, npc, key)], to_mirror: [(g, npc, key, src_key)])."""
    npc_dir = DATA_DIR / group / npc_id
    cfile = npc_dir / "character.json"
    d = json.loads(cfile.read_text(encoding="utf-8"))

    # Build hash map starting with default + any already-existing designs
    seen_hashes: dict[str, str] = {}
    all_keys = list(d.get("outfits", {}).keys())
    ordered = sorted(all_keys, key=lambda k: (0 if k == "default" else 1, k))

    to_gen: list[tuple[str, str, str]] = []
    to_mirror: list[tuple[str, str, str, str]] = []

    for k in ordered:
        orig_p = npc_dir / "original" / f"{k}.png"
        if not orig_p.is_file():
            continue
        h = tile0_hash(orig_p)
        design_p = npc_dir / "designs" / f"{k}.png"

        if k == "default":
            seen_hashes.setdefault(h, k)
            continue

        # Tier / explicit filter
        if outfits_filter is not None and k not in outfits_filter:
            if design_p.is_file():
                seen_hashes.setdefault(h, k)
            continue
        if tier == "1" and k not in TIER1_KEYS:
            if design_p.is_file():
                seen_hashes.setdefault(h, k)
            continue
        if tier == "2" and k not in TIER2_KEYS:
            if design_p.is_file():
                seen_hashes.setdefault(h, k)
            continue
        if tier == "3" and (k in TIER1_KEYS or k in TIER2_KEYS):
            if design_p.is_file():
                seen_hashes.setdefault(h, k)
            continue

        if design_p.is_file() and not force:
            seen_hashes.setdefault(h, k)
            continue

        out_cfg = d["outfits"].get(k, {})
        if out_cfg.get("mirrorOf"):
            to_mirror.append((group, npc_id, k, out_cfg["mirrorOf"]))
            continue

        if out_cfg.get("creativeNew") or out_cfg.get("notes", "").startswith("CREATIVE NEW OUTFIT:"):
            to_gen.append((group, npc_id, k))
            continue

        if h in seen_hashes:
            to_mirror.append((group, npc_id, k, seen_hashes[h]))
        else:
            seen_hashes[h] = k
            to_gen.append((group, npc_id, k))

    return to_gen, to_mirror


def generate_outfit_master(
    group: str,
    npc_id: str,
    outfit_key: str,
    model_id: str = DEFAULT_MODEL,
) -> tuple[str, bool, str]:
    npc_dir = DATA_DIR / group / npc_id
    cfile = npc_dir / "character.json"
    master_default = npc_dir / "designs" / "default.png"
    orig_p = npc_dir / "original" / f"{outfit_key}.png"

    if not master_default.is_file():
        return f"{group}/{npc_id}:{outfit_key}", False, "missing Layer 1 designs/default.png"
    if not orig_p.is_file():
        return f"{group}/{npc_id}:{outfit_key}", False, f"missing {orig_p}"

    d = json.loads(cfile.read_text(encoding="utf-8"))
    out_cfg = d["outfits"][outfit_key]
    is_creative = bool(out_cfg.get("creativeNew")) or out_cfg.get("notes", "").startswith("CREATIVE NEW OUTFIT:")
    ref_override = out_cfg.get("refSource")
    ref_img_path = Path(ref_override) if ref_override and Path(ref_override).is_file() else orig_p
    prompt = build_layer2_prompt(d, outfit_key)
    if is_creative:
        prompt = prompt.replace(
            "OUTFIT & SEASONAL VARIATION (IMAGE 2):",
            "BRAND-NEW CREATIVE SEASONAL/FESTIVAL OUTFIT (NO IMAGE 2 — follow the detailed outfit description below 100%):"
        )

    with tempfile.TemporaryDirectory() as td:
        tdir = Path(td)
        ref1 = tdir / "layer1_256.png"
        Image.open(master_default).convert("RGBA").resize((256, 256), Image.Resampling.NEAREST).save(ref1)
        refs = [ref1]
        if not is_creative:
            ref2 = tdir / f"orig_{outfit_key}_256.png"
            Image.open(ref_img_path).convert("RGBA").crop((0, 0, 64, 64)).resize((256, 256), Image.Resampling.NEAREST).save(ref2)
            refs.append(ref2)
        try:
            raw_bytes = call_vilao_edit(refs, prompt, model_id)
            raw_p = tdir / f"raw_{outfit_key}.png"
            raw_p.write_bytes(raw_bytes)
            register_design(group, npc_id, outfit_key, raw_p, chroma="auto", sync=False)
            return f"{group}/{npc_id}:{outfit_key}", True, "OK"
        except Exception as exc:
            return f"{group}/{npc_id}:{outfit_key}", False, str(exc)[:220]


def resolve_targets(targets: list[str]) -> list[tuple[str, str]]:
    if not targets or targets == ["all"]:
        groups = ["vanilla", "sve", "rsv", "east_scarp", "others"]
    else:
        groups = targets
    res: list[tuple[str, str]] = []
    for t in groups:
        if "/" in t:
            g, n = t.split("/", 1)
            res.append((g, n))
        else:
            gdir = DATA_DIR / t
            if gdir.is_dir():
                for d in sorted(gdir.iterdir()):
                    if d.is_dir() and (d / "character.json").is_file():
                        res.append((t, d.name))
    return res


def main() -> None:
    p = argparse.ArgumentParser(description="Layer 2: Generate Outfit Master Designs (designs/<outfit>.png).")
    p.add_argument("targets", nargs="*", default=["all"], help="group/npc_id, group name, or 'all'")
    p.add_argument("--tier", choices=("1", "2", "3", "all"), default="all")
    p.add_argument("--outfits", default="", help="Comma-separated outfit keys (e.g. beach,summer,wedding)")
    p.add_argument("--workers", type=int, default=6)
    p.add_argument("--force", action="store_true")
    p.add_argument("--dry-run", action="store_true", help="Print plan and request count without calling API")
    p.add_argument("--model", default=DEFAULT_MODEL)
    args = p.parse_args()

    outfits_filter = {s.strip() for s in args.outfits.split(",") if s.strip()} if args.outfits else None
    npcs = resolve_targets(args.targets)

    all_gen: list[tuple[str, str, str]] = []
    all_mirror: list[tuple[str, str, str, str]] = []
    for g, n in npcs:
        tg, tm = plan_npc_outfits(g, n, tier=args.tier, outfits_filter=outfits_filter, force=args.force)
        all_gen.extend(tg)
        all_mirror.extend(tm)

    print(f"Layer 2 Plan: {len(all_gen)} API requests + {len(all_mirror)} FREE duplicate mirrors (tier={args.tier}, model={args.model})")
    if args.dry_run:
        for g, n, k in all_gen:
            print(f"  [REQ]    {g}/{n}:{k}")
        for g, n, k, src in all_mirror:
            print(f"  [MIRROR] {g}/{n}:{k} <- {src}")
        return

    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as ex:
        futs = [ex.submit(generate_outfit_master, g, n, k, args.model) for g, n, k in all_gen]
        for fut in concurrent.futures.as_completed(futs):
            tag, ok, msg = fut.result()
            print(f"[{'OK' if ok else 'ERR'}] {tag}: {msg}")

    # Apply free duplicate mirrors after unique masters finish
    mirrored = 0
    for g, n, k, src_k in all_mirror:
        src_p = DATA_DIR / g / n / "designs" / f"{src_k}.png"
        dst_p = DATA_DIR / g / n / "designs" / f"{k}.png"
        if src_p.is_file():
            shutil.copy2(src_p, dst_p)
            mirrored += 1
    if mirrored:
        print(f"Mirrored {mirrored} duplicate outfits (0 API calls).")

    sync_all()
    print("Done Layer 2 batch & refreshed manifest.json")


if __name__ == "__main__":
    main()
