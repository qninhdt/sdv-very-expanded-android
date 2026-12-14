#!/usr/bin/env python3
"""Build standardized portrait-gallery/data/ directory tree and manifest.json."""

from __future__ import annotations

import json
import re
import shutil
from pathlib import Path
from typing import Any

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
REPO_ROOT = ROOT.parent
MODS_ROOT = REPO_ROOT / "mods-content"
DATA_DIR = ROOT / "data"
OHO_DIR = REPO_ROOT / "game-refs" / "portrait-study" / "oho"
VANILLA_DIR = REPO_ROOT / "game-refs" / "portrait-study" / "vanilla"
OLD_128_DIR = ROOT / "assets" / "portraits-128"
GROUPS = ("vanilla", "sve", "rsv", "east_scarp", "others", "sunberry")


def slugify_outfit(stem: str, prefixes: list[str]) -> str:
    s = stem
    for p in prefixes:
        if s.lower() == p.lower():
            return "default"
        if s.lower().startswith(p.lower() + "_"):
            s = s[len(p) + 1:]
            break
        if s.lower().startswith(p.lower() + "-"):
            s = s[len(p) + 1:]
            break
    # Normalize prefixes like fall_Cirrus, spring_Dandelion
    for p in prefixes:
        if s.lower().endswith("_" + p.lower()):
            s = s[: -(len(p) + 1)]
            break
    s = re.sub(r"[^a-zA-Z0-9]+", "_", s).strip("_").lower()
    return s or "default"


def is_overlay_or_ignored(filename: str) -> bool:
    low = filename.lower()
    ignore_tokens = (
        "_overlay", "overlay_", "_acc_", "mustache", "_older", "_pendant",
        "contacts/", "makeup/", "hair/", "scar_overlay", "horns", "fake",
        "original.png", "natural2", "regrowth", "zombie", "wethair",
        "afro", "winterl", "freckles", "_mask",
    )
    return any(tok in low for tok in ignore_tokens)


def inspect_sheet(path: Path) -> dict[str, Any]:
    with Image.open(path) as im:
        rgba = im.convert("RGBA")
        w, h = rgba.size
        tile = 128 if (w >= 256 and w % 128 == 0 and h % 128 == 0 and (w // 128) <= 2) else 64
        # Original sheets are always 64px tiles (or 128px if single 128x128 tile? No, check multiples of 64)
        # Keep explicit helper for original (64) vs output (128)
    return {"width": w, "height": h}


def inspect_slots(path: Path, tile_size: int) -> dict[str, Any]:
    with Image.open(path) as im:
        rgba = im.convert("RGBA")
        w, h = rgba.size
        cols = max(1, w // tile_size)
        rows = max(1, h // tile_size)
        alpha = rgba.getchannel("A")
        frames = []
        for idx in range(cols * rows):
            x = (idx % cols) * tile_size
            y = (idx // cols) * tile_size
            if alpha.crop((x, y, x + tile_size, y + tile_size)).getbbox():
                frames.append(idx)
        return {
            "width": w,
            "height": h,
            "columns": cols,
            "rows": rows,
            "tileSize": tile_size,
            "frames": frames,
        }


def collect_dir_sheets(directory: Path, prefixes: list[str]) -> dict[str, Path]:
    out: dict[str, Path] = {}
    if not directory.is_dir():
        return out
    for p in sorted(directory.rglob("*.png")):
        rel = p.relative_to(directory).as_posix()
        if is_overlay_or_ignored(rel):
            continue
        key = slugify_outfit(p.stem, prefixes)
        if key not in out:
            out[key] = p
    return out


def build_roster() -> list[dict[str, Any]]:
    roster: list[dict[str, Any]] = []

    # 1. SVE
    sve_base = MODS_ROOT / "Stardew Valley Expanded/[CP] Stardew Valley Expanded/assets/CharacterFiles/Portraits"
    sve_scc = MODS_ROOT / "[CP] Seasonal Cute Characters SVE/assets/Portraits"
    sve_specs = [
        ("sophia", "Sophia", "YoungAdult", True, ["Sophia"]),
        ("olivia", "Olivia", "Adult", True, ["Olivia"]),
        ("claire", "Claire", "Adult", True, ["Claire"]),
        ("camilla", "Camilla", "Adult", False, ["Camilla"]),
        ("susan", "Susan", "Adult", False, ["Susan"]),
        ("scarlett", "Scarlett", "YoungAdult", True, ["Scarlett"]),
        ("alesia", "Alesia", "Adult", False, ["Alesia"]),
        ("jolyne", "Jolyne", "Adult", False, ["Jolyne"]),
    ]
    for npc_id, name, age, rom, prefixes in sve_specs:
        originals: dict[str, Path] = {}
        bdir = sve_base / name
        if (bdir / f"{name}.png").is_file():
            originals["default"] = bdir / f"{name}.png"
        for k, p in collect_dir_sheets(bdir, prefixes).items():
            originals.setdefault(k, p)
        for k, p in collect_dir_sheets(sve_scc / name, prefixes).items():
            originals[k] = p  # Seasonal pack overrides same-key base seasonal if present
        roster.append({
            "id": npc_id, "name": name, "group": "sve", "mod": "Stardew Valley Expanded",
            "age": age, "romanceable": rom, "hasOho": False, "originals": originals, "oho": {},
        })

    # 2. East Scarp
    es_base = MODS_ROOT / "East Scarp REMASTERED/East Scarp NPCs/assets/Portraits"
    es_scc = MODS_ROOT / "[CP] Seasonal Cute Characters East Scarp/assets/Portraits"
    es_specs = [
        ("aideen", "Aideen", "Adult", True, "Aideen", "Aideen", ["Aideen"]),
        ("beatrice", "Beatrice", "Adult", False, "Beatrice", None, ["Beatrice"]),
        ("edith_hart", "Edith Hart", "Adult", False, "EdithHart", None, ["EdithHart", "Edith"]),
        ("jade", "Jade", "Adult", True, "Jade", None, ["JadeMalic", "Jade"]),
        ("jessie", "Jessie", "Adult", False, "Jessie", "Jessie", ["Jessie"]),
        ("josephine", "Josephine", "Adult", False, "JosephineK", "JosephineK", ["JosephineK", "Josephine"]),
        ("juliet", "Juliet", "Adult", False, "Juliet", "Juliet", ["Juliet", "JulesNatural"]),
        ("kataryna", "Kataryna", "Adult", False, "KatarynaLK", "KatarynaLK", ["KatarynaLK", "Kataryna"]),
        ("kennedy", "Kennedy", "Teen", False, "KennedyLK", None, ["KennedyLK", "Kennedy"]),
        ("rosa", "Rosa", "Adult", False, "Rosa", "Rosa", ["Rosa"]),
        ("stella_hart", "Stella Hart", "Adult", False, "StellaHart", None, ["StellaHart", "Stella"]),
        ("tori", "Tori", "Adult", True, "ToriLK", "ToriLK", ["ToriLK", "Tori"]),
        ("vivienne", "Vivienne", "Elder", False, "VivienneLK", "VivienneLK", ["VivienneLK", "Vivienne"]),
    ]
    for npc_id, name, age, rom, bfolder, sfolder, prefixes in es_specs:
        originals: dict[str, Path] = {}
        bdir = es_base / bfolder
        for k, p in collect_dir_sheets(bdir, prefixes).items():
            # Map base file like Juliet_base or JadeMalic -> default
            if k in ("base", "jademalic", "portrait"):
                k = "default"
            originals.setdefault(k, p)
        if sfolder:
            for k, p in collect_dir_sheets(es_scc / sfolder, prefixes).items():
                originals[k] = p
        roster.append({
            "id": npc_id, "name": name, "group": "east_scarp", "mod": "East Scarp",
            "age": age, "romanceable": rom, "hasOho": False, "originals": originals, "oho": {},
        })

    # 3. Ridgeside Village
    rsv_base = MODS_ROOT / "Ridgeside Village/[CP] Ridgeside Village/Assets/Portraits"
    rsv_scc = MODS_ROOT / "[CP] RSV Seasonal Outfits/Assets/Portraits"
    rsv_specs = [
        ("alissa", "Alissa", "YoungAdult", True),
        ("althea", "Althea", "Adult", False),
        ("ariah", "Ariah", "YoungAdult", False),
        ("belinda", "Belinda", "Adult", False),
        ("blair", "Blair", "YoungAdult", True),
        ("carmen", "Carmen", "Adult", False),
        ("corine", "Corine", "Adult", True),
        ("daia", "Daia", "Adult", False),
        ("faye", "Faye", "Adult", True),
        ("flor", "Flor", "Adult", True),
        ("helen", "Helen", "Adult", False),
        ("irene", "Irene", "Adult", True),
        ("kiarra", "Kiarra", "Adult", True),
        ("lenny", "Lenny", "Elder", False),
        ("lola", "Lola", "Elder", False),
        ("lorraine", "Lorraine", "Adult", False),
        ("maddie", "Maddie", "Adult", True),
        ("maive", "Maive", "Elder", False),
        ("malaya", "Malaya", "Adult", False),
        ("naomi", "Naomi", "Adult", False),
        ("olga", "Olga", "Adult", False),
        ("paula", "Paula", "Adult", True),
        ("raeriyala", "Raeriyala", "Adult", False),
        ("sari", "Sari", "Adult", False),
        ("shanice", "Shanice", "Adult", False),
        ("ysabelle", "Ysabelle", "Adult", True),
    ]
    for npc_id, name, age, rom in rsv_specs:
        originals: dict[str, Path] = {}
        for p in sorted(rsv_base.glob(f"{name}*.png")):
            if is_overlay_or_ignored(p.name):
                continue
            k = slugify_outfit(p.stem, [name])
            originals[k] = p
        for k, p in collect_dir_sheets(rsv_scc / name, [name]).items():
            originals[k] = p
        roster.append({
            "id": npc_id, "name": name, "group": "rsv", "mod": "Ridgeside Village",
            "age": age, "romanceable": rom, "hasOho": False, "originals": originals, "oho": {},
        })

    # 4. Others (Sword & Sorcery, Leilani, Nora, Rodney O'Brien, Mermaid)
    ss_base = MODS_ROOT / "Sword & Sorcery/[CP] Sword & Sorcery/Assets/Portraits/Default"
    other_specs = [
        ("cirrus", "Cirrus", "Sword & Sorcery", "Adult", True, ss_base / "Cirrus", ["Cirrus"]),
        ("dandelion", "Dandelion", "Sword & Sorcery", "Adult", False, ss_base / "Dandelion", ["Dandelion"]),
        ("roslin", "Roslin", "Sword & Sorcery", "Adult", False, ss_base / "Roslin" / "HoodDown", ["Roslin"]),
        ("leilani", "Leilani", "NPC Leilani", "Adult", False, MODS_ROOT / "[NPC] Leilani/assets/Portraits/Airyn", ["leilani", "Leilani"]),
        ("julia", "Julia", "Downhill Project", "Elder", False, MODS_ROOT / "Downhill Project/[NPC] Downhill Characters/Assets/Arts/Portraits/Julia", ["Julia"]),
        ("nora", "Nora", "Nora the Herpetologist", "Adult", True, MODS_ROOT / "[NPC] Nora the Herpetologist v.2.9.2 ESR/[CP] The Herpetologist/assets/Portraits", ["nora", "Nora"]),
        ("meredith", "Meredith O'Brien", "Rodney O'Brien", "Adult", False, MODS_ROOT / "[CP] Rodney O'Brien/Assets/Portraits/MeredithOBrien/Vanilla", ["MeredithOBrien"]),
        ("mermaid", "Mermaid", "Stardew Valley Expanded", "Adult", False, MODS_ROOT / "Stardew Valley Expanded/[CP] Stardew Valley Expanded/assets/CharacterFiles/Portraits/Mermaid", ["Mermaid"]),
    ]
    for npc_id, name, mod_name, age, rom, folder, prefixes in other_specs:
        originals = collect_dir_sheets(folder, prefixes)
        # Ensure a 'default' key if spring/armored/etc exists without default
        if "default" not in originals and originals:
            first_key = "spring" if "spring" in originals else sorted(originals.keys())[0]
            originals = {"default": originals[first_key], **originals}
        roster.append({
            "id": npc_id, "name": name, "group": "others", "mod": mod_name,
            "age": age, "romanceable": rom, "hasOho": False, "originals": originals, "oho": {},
        })

    ras_dir = MODS_ROOT / "[CP] Romanceable Rasmodia/assets/Portraits/Original"
    if ras_dir.is_dir():
        ras_originals = {}
        for key, fname in (("default", "Witch_SVE.png"), ("beach", "Witch_Beach.png"), ("flowerdance", "Witch_FlowerDance.png")):
            fp = ras_dir / fname
            if fp.is_file():
                ras_originals[key] = fp
        if ras_originals:
            roster.append({
                "id": "rasmodia", "name": "Rasmodia", "group": "others", "mod": "Romanceable Rasmodia",
                "age": "Adult", "romanceable": True, "hasOho": False, "originals": ras_originals, "oho": {},
            })

    # 5. Vanilla (with Oho Davi reference + SCC seasonal outfits)
    scc_vanilla = MODS_ROOT / "[CP] Seasonal Cute Characters/assets/Portraits"
    vanilla_specs = [
        ("abigail", "Abigail", "YoungAdult", True),
        ("caroline", "Caroline", "Adult", True),
        ("emily", "Emily", "Adult", True),
        ("evelyn", "Evelyn", "Elder", False),
        ("haley", "Haley", "Adult", True),
        ("jodi", "Jodi", "Adult", False),
        ("leah", "Leah", "Adult", True),
        ("marnie", "Marnie", "Adult", False),
        ("maru", "Maru", "Adult", True),
        ("pam", "Pam", "Adult", False),
        ("penny", "Penny", "Adult", True),
        ("robin", "Robin", "Adult", False),
        ("sandy", "Sandy", "Adult", False),
    ]
    for npc_id, name, age, rom in vanilla_specs:
        originals: dict[str, Path] = {}
        oho_map: dict[str, Path] = {}
        if (VANILLA_DIR / f"{name}.png").is_file():
            originals["default"] = VANILLA_DIR / f"{name}.png"
        for p in sorted(VANILLA_DIR.glob(f"{name}_*.png")):
            k = slugify_outfit(p.stem, [name])
            originals[k] = p
        for k, p in collect_dir_sheets(scc_vanilla / name, [name]).items():
            originals[k] = p
        if npc_id == "caroline":
            csc_dir = MODS_ROOT / "[CP] Childhood Sweetheart Caroline/assets/Portraits"
            if csc_dir.is_dir():
                for k, p in collect_dir_sheets(csc_dir, ["Caroline"]).items():
                    if k == "unused":
                        continue
                    originals[k] = p
                if "spring" in originals:
                    originals["default"] = originals["spring"]
        if (OHO_DIR / f"{name}.png").is_file():
            oho_map["default"] = OHO_DIR / f"{name}.png"
        for p in sorted(OHO_DIR.glob(f"{name}_*.png")):
            k = slugify_outfit(p.stem, [name])
            oho_map[k] = p
        roster.append({
            "id": npc_id, "name": name, "group": "vanilla", "mod": "Stardew Valley (Oho Ref)",
            "age": age, "romanceable": rom, "hasOho": True, "originals": originals, "oho": oho_map,
        })

    for group in ("sunberry", "east_scarp"):
        for path in sorted((DATA_DIR / group).glob("*/character.json")):
            spec = json.loads(path.read_text(encoding="utf-8"))
            if "sourceModId" not in spec:
                continue
            originals = {key: REPO_ROOT / outfit["sourceSheet"] for key, outfit in spec["outfits"].items()}
            roster.append({
                "id": spec["id"], "name": spec["name"], "group": group, "mod": spec["mod"],
                "age": spec["age"], "romanceable": spec["romanceable"], "hasOho": False,
                "originals": originals, "oho": {}, "sourceModId": spec["sourceModId"],
            })

    return roster


def sort_outfits(keys: list[str]) -> list[str]:
    priority = [
        "default", "spring", "summer", "fall", "winter", "winter_indoor", "winter_outdoor",
        "beach", "rain", "flower_dance", "spirits_eve", "spring24", "spring13",
        "fall27_1", "fall27_2", "eggf", "egg_festival", "eggfestival", "luau", "jellies",
        "moonlightjellies", "fair", "svfair", "winter_icef", "ice_festival",
        "winter_winterstar", "winter_star", "winterstar", "aerobics", "joja", "theater",
        "cosplay", "hospital", "glamrock", "armored", "academia", "academia_joja",
    ]
    rank = {k: i for i, k in enumerate(priority)}
    return sorted(keys, key=lambda k: (rank.get(k, 999), k))


def sync_all() -> dict[str, Any]:
    DATA_DIR.mkdir(parents=True, exist_ok=True)
    roster = build_roster()
    manifest_npcs = []

    for entry in roster:
        npc_dir = DATA_DIR / entry["group"] / entry["id"]
        orig_dir = npc_dir / "original"
        oho_dir = npc_dir / "oho"
        designs_dir = npc_dir / "designs"
        output_dir = npc_dir / "output"
        for d in (orig_dir, designs_dir, output_dir):
            d.mkdir(parents=True, exist_ok=True)
        if entry["oho"]:
            oho_dir.mkdir(parents=True, exist_ok=True)

        # Copy originals & oho refs cleanly
        for k, src in entry["originals"].items():
            dst = orig_dir / f"{k}.png"
            if not dst.exists() or ("sourceModId" in entry and src.stat().st_mtime_ns != dst.stat().st_mtime_ns):
                shutil.copy2(src, dst)
        for k, src in entry["oho"].items():
            dst = oho_dir / f"{k}.png"
            if not dst.exists():
                shutil.copy2(src, dst)

        # Migrate existing good 128x128 default sheets from assets/portraits-128/ if present
        old_128 = OLD_128_DIR / f"{entry['id']}.png"
        if old_128.is_file() and not (output_dir / "default.png").exists():
            shutil.copy2(old_128, output_dir / "default.png")
            # Extract cell 0 into designs/default.png
            with Image.open(old_128) as im:
                cell0 = im.convert("RGBA").crop((0, 0, 128, 128))
                cell0.save(designs_dir / "default.png", format="PNG")

        # Build or preserve character.json
        char_json_path = npc_dir / "character.json"
        if char_json_path.is_file():
            char_data = json.loads(char_json_path.read_text(encoding="utf-8"))
        else:
            char_data = {
                "id": entry["id"],
                "name": entry["name"],
                "group": entry["group"],
                "mod": entry["mod"],
                "age": entry["age"],
                "romanceable": entry["romanceable"],
                "hasOhoRef": entry["hasOho"],
                "designSpec": {
                    "style": "Oho Davi anime pixel art, 128x128 per cell, 18+ alluring pin-up proportions, clean 0/255 alpha",
                    "bodyAndFace": "Pending detailed redesign brief",
                    "pose": "Natural varied 3/4 or tilted bust pose",
                    "expressions": [],
                },
                "outfits": {},
            }

        outfit_keys = sort_outfits(list(entry["originals"].keys()))
        outfits_manifest = []
        for k in outfit_keys:
            orig_file = orig_dir / f"{k}.png"
            oho_file = oho_dir / f"{k}.png" if (oho_dir / f"{k}.png").is_file() else None
            design_file = designs_dir / f"{k}.png" if (designs_dir / f"{k}.png").is_file() else None
            out_file = output_dir / f"{k}.png" if (output_dir / f"{k}.png").is_file() else None

            orig_meta = inspect_slots(orig_file, 64)
            oho_meta = inspect_slots(oho_file, 64) if oho_file else None
            out_meta = inspect_slots(out_file, 128) if out_file else None

            if k not in char_data["outfits"]:
                char_data["outfits"][k] = {
                    "label": k.replace("_", " ").title(),
                    "outfit": "",
                    "accessories": "",
                    "hairStyle": "",
                    "bust": "",
                    "bodyPose": "",
                    "handPose": "",
                    "expression": "",
                }

            status = "done" if out_file else ("design_only" if design_file else "pending")
            rel_base = f"data/{entry['group']}/{entry['id']}"
            outfits_manifest.append({
                "key": k,
                "label": char_data["outfits"][k]["label"] if "sourceModId" in entry else k.replace("_", " ").title(),
                "status": status,
                "original": f"{rel_base}/original/{k}.png",
                "originalMeta": orig_meta,
                "oho": f"{rel_base}/oho/{k}.png" if oho_file else None,
                "ohoMeta": oho_meta,
                "design": f"{rel_base}/designs/{k}.png" if design_file else None,
                "output": f"{rel_base}/output/{k}.png" if out_file else None,
                "outputMeta": out_meta,
            })

        char_json_path.write_text(json.dumps(char_data, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

        done_count = sum(1 for o in outfits_manifest if o["status"] == "done")
        design_count = sum(1 for o in outfits_manifest if o["status"] in ("done", "design_only"))
        manifest_npcs.append({
            "id": entry["id"],
            "name": entry["name"],
            "group": entry["group"],
            "mod": entry["mod"],
            "age": entry["age"],
            "romanceable": entry["romanceable"],
            "hasOhoRef": entry["hasOho"],
            "specPath": f"data/{entry['group']}/{entry['id']}/character.json",
            "doneOutfits": done_count,
            "designedOutfits": design_count,
            "totalOutfits": len(outfits_manifest),
            "outfits": outfits_manifest,
        })

    groups_meta = [
        {"id": "sve", "label": "Stardew Valley Expanded", "order": 1},
        {"id": "east_scarp", "label": "East Scarp", "order": 2},
        {"id": "sunberry", "label": "Sunberry Village", "order": 6},
        {"id": "rsv", "label": "Ridgeside Village", "order": 3},
        {"id": "others", "label": "Mod mở rộng khác", "order": 4},
        {"id": "vanilla", "label": "Bản gốc (Oho Ref → 128+)", "order": 5},
    ]

    manifest = {
        "groups": groups_meta,
        "npcs": manifest_npcs,
    }
    (ROOT / "manifest.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    return manifest


if __name__ == "__main__":
    m = sync_all()
    total_npcs = len(m["npcs"])
    total_outfits = sum(n["totalOutfits"] for n in m["npcs"])
    done_outfits = sum(n["doneOutfits"] for n in m["npcs"])
    print(f"Manifest built: {total_npcs} female NPCs, {total_outfits} outfits ({done_outfits} done)")
    for g in m["groups"]:
        gn = [n for n in m["npcs"] if n["group"] == g["id"]]
        go = sum(n["totalOutfits"] for n in gn)
        gd = sum(n["doneOutfits"] for n in gn)
        print(f"  {g['id']:12s}: {len(gn):2d} NPCs, {gd:3d}/{go:3d} outfits done")
