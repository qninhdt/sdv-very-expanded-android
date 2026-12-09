#!/usr/bin/env python3
"""Export all Layer 3 128x128 portrait sheets into a standalone Content Patcher pack:
    mods-content/[CP] VeryExpanded HD Portraits/

- Zero edits to any upstream mod in mods-content/.
- Incremental asset sync (only copies newer/missing output/*.png files).
- Auto-generates manifest.json (with optional Dependencies so SMAPI loads us LAST)
  and content.json (Priority: Late, full seasonal / weather / festival / beach When rules).
"""

from __future__ import annotations

import json
import shutil
from pathlib import Path
from typing import Any

from catalog import build_roster

ROOT = Path(__file__).resolve().parent.parent
REPO_ROOT = ROOT.parent
MANIFEST_PATH = ROOT / "manifest.json"
PACK_DIR = REPO_ROOT / "mods-content" / "[CP] VeryExpanded HD Portraits"
ASSETS_DIR = PACK_DIR / "assets"

# Special internal Stardew Portraits/<AssetName> overrides where NPC id/name differs from asset name
TARGET_ALIASES: dict[str, list[str]] = {
    "others/rasmodia": ["Wizard"],
    "others/meredith": ["MeredithOBrien"],
    "others/mermaid": ["OldMariner_Default", "Mermaid"],
    "east_scarp/edith_hart": ["EdithHart"],
    "east_scarp/stella_hart": ["StellaHart"],
    "east_scarp/jade": ["JadeMalic"],
    "east_scarp/kennedy": ["KennedyLK"],
    "east_scarp/josephine": ["JosephineK"],
    "east_scarp/kataryna": ["KatarynaLK"],
    "east_scarp/tori": ["ToriLK"],
    "east_scarp/vivienne": ["VivienneLK"],
}

# Special event and appearance assets with names that differ from their source files.
OUTFIT_ASSETS = {
    ("jade", "academia"): ("JadeMalic_Academia",),
    ("jade", "academia_joja"): ("JadeMalic_AcademiaJoja", "JadeMalic_Academia_Joja"),
    ("maddie", "lab"): ("Maddie_Lab", "Maddie_Custom_Ridgeside_AguarLab"),
}

# InternalAssetKey textures bypass Content Patcher's asset loaders.
INTERNAL_APPEARANCES = {
    "nora": ("Bagi.Nora.CP", {
        "Spring Outfit": "spring",
        "Summer Outfit": "summer",
        "Fall Outfit": "fall",
        "Winter Outfit - Outdoors": "winter_coat",
        "Spirit's Eve": "spirits_eve",
        "Egg Festival": "egg_festival",
        "Flower Dance": "flower_dance",
    }),
    "meredith": ("TheFrenchDodo.RodneyOBrien", {
        f"{season.title()} Outfit": season for season in ("spring", "summer", "fall", "winter")
    }),
}

# Standard seasonal / weather / festival outfit key -> Content Patcher When conditions
OUTFIT_WHEN_RULES: dict[str, dict[str, Any]] = {
    "spring": {"Season": "spring"},
    "summer": {"Season": "summer"},
    "fall": {"Season": "fall"},
    "winter": {"Season": "winter"},
    "winter_indoor": {"Season": "winter", "IsOutdoors": "false"},
    "winter_outdoor": {"Season": "winter", "IsOutdoors": "true"},
    "winter_coat": {"Season": "winter", "IsOutdoors": "true"},
    "winter_vest": {"Season": "winter", "IsOutdoors": "false"},
    "rain": {"Weather": "Rain, Storm"},
    "rain_indoor": {"Weather": "Rain, Storm", "IsOutdoors": "false"},
    "rain_outdoor": {"Weather": "Rain, Storm", "IsOutdoors": "true"},
    "eggf": {"DayEvent": "egg festival"},
    "eggfestival": {"DayEvent": "egg festival"},
    "eggfest": {"DayEvent": "egg festival"},
    "egg_festival": {"DayEvent": "egg festival"},
    "spring13": {"DayEvent": "egg festival"},
    "flowerdance": {"DayEvent": "flower dance"},
    "flower_dance": {"DayEvent": "flower dance"},
    "spring24": {"DayEvent": "flower dance"},
    "luau": {"DayEvent": "luau"},
    "jellies": {"DayEvent": "dance of the moonlight jellies"},
    "moonlightjellies": {"DayEvent": "dance of the moonlight jellies"},
    "fair": {"DayEvent": "stardew valley fair"},
    "svfair": {"DayEvent": "stardew valley fair"},
    "spiritseve": {"DayEvent": "spirit's eve"},
    "spirits_eve": {"DayEvent": "spirit's eve"},
    "fall27_1": {"DayEvent": "spirit's eve"},
    "fall27_2": {"DayEvent": "spirit's eve"},
    "winter_icef": {"DayEvent": "festival of ice"},
    "icefestival": {"DayEvent": "festival of ice"},
    "ice_festival": {"DayEvent": "festival of ice"},
    "winter_winterstar": {"DayEvent": "feast of the winter star"},
    "winterstar": {"DayEvent": "feast of the winter star"},
    "winter_star": {"DayEvent": "feast of the winter star"},
    "winter25": {"DayEvent": "feast of the winter star"},
    "wedding": {"DayEvent": "wedding"},
    "aerobics": {"DayOfWeek": "Tuesday", "LocationName": "SeedShop"},
    "theater": {"LocationName": "MovieTheater"},
    "joja": {"LocationName": "JojaMart"},
    "lab": {"LocationName": "Custom_Ridgeside_RSVTheHike, Custom_Ridgeside_MaddieHouse"},
}

# Explicit priority ordering (more specific rules come AFTER broader rules in CP content.json!)
OUTFIT_ORDER = [
    "default",
    "spring", "summer", "fall", "winter",
    "winter_indoor", "winter_outdoor",
    "rain",
    "eggf", "flowerdance", "spring24", "luau", "jellies", "fair",
    "spiritseve", "fall27_1", "winter_icef", "winter_winterstar", "winter25",
    "wedding",
    "beach",
]


def get_targets(group: str, npc_id: str, npc_name: str) -> list[str]:
    key = f"{group}/{npc_id}"
    if key in TARGET_ALIASES:
        return TARGET_ALIASES[key]
    return [npc_name.replace(" ", "")]


def build_pack() -> None:
    manifest = json.loads(MANIFEST_PATH.read_text(encoding="utf-8"))
    originals = {(npc["group"], npc["id"]): npc["originals"] for npc in build_roster()}
    PACK_DIR.mkdir(parents=True, exist_ok=True)
    ASSETS_DIR.mkdir(parents=True, exist_ok=True)

    # 1. Write manifest.json with optional dependencies on all upstream portrait mods -> loads LAST
    pack_manifest = {
        "Name": "[CP] VeryExpanded HD Portraits",
        "Author": "VeryExpanded Team",
        "Description": f"{len(manifest['npcs'])} female NPCs in 128x128 Oho Davi anime pixel art. Requires HDPortraitScale.",
        "Version": "1.0.0",
        "UniqueID": "VeryExpanded.HDPortraits",
        "MinimumApiVersion": "4.0.0",
        "ContentPackFor": {
            "UniqueID": "Pathoschild.ContentPatcher",
        },
        "Dependencies": [
            {"UniqueID": "VeryExpanded.HDPortraitScale", "IsRequired": True},
            {"UniqueID": "Poltergeister.SeasonalCuteCharacters", "IsRequired": False},
            {"UniqueID": "Poltergeister.SeasonalCuteSpritesSVE", "IsRequired": False},
            {"UniqueID": "Poltergeister.SeasonalCuteSpritesES", "IsRequired": False},
            {"UniqueID": "Rafseazz.RSVCP", "IsRequired": False},
            {"UniqueID": "FlashShifter.StardewValleyExpandedCP", "IsRequired": False},
            {"UniqueID": "Lemurkat.EastScarp", "IsRequired": False},
            {"UniqueID": "Lemurkat.EastScarpNPCs", "IsRequired": False},
            {"UniqueID": "Nom0ri.RomRas", "IsRequired": False},
            {"UniqueID": "EastScarp.SwordAndSorcery", "IsRequired": False},
            {"UniqueID": "TheFrenchDodo.RodneyOBrien", "IsRequired": False},
            {"UniqueID": "Bagi.Nora.CP", "IsRequired": False},
        ],
    }
    (PACK_DIR / "manifest.json").write_text(json.dumps(pack_manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    # 2. Sync output/*.png incrementally and build content.json Changes
    changes: list[dict[str, Any]] = []
    copied = 0
    skipped = 0
    total_sheets = 0
    exported_assets = set()

    order_rank = {k: i for i, k in enumerate(OUTFIT_ORDER)}
    appearance_patches = {}
    appearance_data = []

    for npc in manifest["npcs"]:
        g = npc["group"]
        nid = npc["id"]
        nname = npc["name"]
        targets = get_targets(g, nid, nname)
        internal_targets = {}
        if nid in INTERNAL_APPEARANCES:
            mod_id, slots = INTERNAL_APPEARANCES[nid]
            internal_targets = {outfit: f"Portraits/VeryExpanded/{targets[0]}_{outfit}" for outfit in slots.values()}
            appearance_data.append({
                "LogName": f"HD Portrait data {g}/{nid}",
                "Action": "EditData",
                "Target": "Data/Characters",
                "TargetField": [targets[0], "Appearance"],
                "Fields": {
                    slot: {"Portrait": internal_targets[outfit].replace("/", "\\")}
                    for slot, outfit in slots.items()
                },
                "Priority": "Late",
                "When": {"Enabled": "true", "HasMod": mod_id},
            })

        outfits = sorted(npc["outfits"], key=lambda o: (order_rank.get(o["key"], 999), o["key"]))
        for o in outfits:
            if not o.get("output"):
                continue
            okey = o["key"]
            src = ROOT / o["output"]
            if not src.is_file():
                raise FileNotFoundError(src)

            rel_asset = f"assets/{g}/{nid}/{okey}.png"
            dst = PACK_DIR / rel_asset
            dst.parent.mkdir(parents=True, exist_ok=True)
            if not dst.is_file() or src.stat().st_mtime > dst.stat().st_mtime or src.stat().st_size != dst.stat().st_size:
                shutil.copy2(src, dst)
                copied += 1
            else:
                skipped += 1
            total_sheets += 1
            exported_assets.add(rel_asset)

            if okey in internal_targets:
                changes.append({
                    "LogName": f"HD Portrait internal {g}/{nid}:{okey}",
                    "Action": "Load",
                    "Target": internal_targets[okey],
                    "FromFile": rel_asset,
                    "When": {"Enabled": "true"},
                })

            # Outfit mods can point Data/Characters at a separate asset for each appearance.
            original = originals.get((g, nid), {}).get(okey)
            outfit_assets = OUTFIT_ASSETS.get((nid, okey), ())
            if not outfit_assets and original and okey != "default" and (
                nid == "leilani"
                or okey not in OUTFIT_WHEN_RULES
                or any(
                    part.startswith(("[CP] Seasonal Cute Characters", "[CP] RSV Seasonal Outfits",
                                     "[CP] Childhood Sweetheart Caroline"))
                    for part in original.parts
                )
            ):
                outfit_assets = (original.stem,)
            for asset_name in outfit_assets:
                target = f"Portraits/{asset_name}"
                appearance_patches[target.casefold()] = {
                    "LogName": f"HD Portrait appearance {g}/{nid}:{okey}",
                    "Action": "Load",
                    "Target": target,
                    "FromFile": rel_asset,
                    "Priority": "High + 11",
                    "When": {"Enabled": "true"},
                }

            # Map outfit key -> CP Load entry
            if okey in ("beach", "swimsuit"):
                t_list = ", ".join(f"Portraits/{t}_Beach" for t in targets)
                changes.append({
                    "LogName": f"HD Portrait {g}/{nid}:{okey}",
                    "Action": "Load",
                    "Target": t_list,
                    "FromFile": rel_asset,
                    "Priority": "High + 10",
                    "When": {"Enabled": "true"},
                })
                continue

            if okey == "hospital":
                t_list = ", ".join(f"Portraits/{t}_Hospital" for t in targets)
                changes.append({
                    "LogName": f"HD Portrait {g}/{nid}:{okey}",
                    "Action": "Load",
                    "Target": t_list,
                    "FromFile": rel_asset,
                    "Priority": "High + 10",
                    "When": {"Enabled": "true"},
                })
                continue

            if okey in ("glamrock", "armored"):
                t_list = ", ".join(f"Portraits/{t}_{okey.capitalize() if okey == 'glamrock' else okey}" for t in targets)
                changes.append({
                    "LogName": f"HD Portrait {g}/{nid}:{okey}",
                    "Action": "Load",
                    "Target": t_list,
                    "FromFile": rel_asset,
                    "Priority": "High + 10",
                    "When": {"Enabled": "true"},
                })
                continue

            if okey == "default":
                t_list = ", ".join(f"Portraits/{t}" for t in targets)
                if nid == "rasmodia":
                    t_list += ", " + ", ".join(
                        f"Portraits/{name}_{season}"
                        for name in ("Wizard", "Magnus")
                        for season in ("Spring", "Summer", "Fall", "Winter")
                    )
                changes.append({
                    "LogName": f"HD Portrait {g}/{nid}:{okey}",
                    "Action": "Load",
                    "Target": t_list,
                    "FromFile": rel_asset,
                    "Priority": "High + 10",
                    "When": {"Enabled": "true"},
                })
                continue

            # Sword & Sorcery named seasonal portrait targets (e.g., Portraits/spring_Cirrus)
            if nid in ("cirrus", "dandelion", "roslin") and okey in ("spring", "summer", "fall", "winter"):
                if nid == "roslin":
                    t_list = f"Portraits/Roslin, Portraits/HoodDown/{okey}_Roslin, Portraits/HoodUp/{okey}_Roslin"
                else:
                    cap = nid.capitalize()
                    t_list = f"Portraits/{cap}, Portraits/{okey}_{cap}"
                changes.append({
                    "LogName": f"HD Portrait {g}/{nid}:{okey}",
                    "Action": "Load",
                    "Target": t_list,
                    "FromFile": rel_asset,
                    "Priority": "High + 10",
                    "When": {"Enabled": "true", "Season": okey},
                })
                continue

            # Rasmodia flowerdance special target
            if nid == "rasmodia" and okey == "flowerdance":
                changes.append({
                    "LogName": f"HD Portrait {g}/{nid}:{okey}",
                    "Action": "Load",
                    "Target": "Portraits/Rasmodia_FlowerDance, Portraits/Magnus_FlowerDance, Portraits/Wizard_FlowerDance, Portraits/Wizard",
                    "FromFile": rel_asset,
                    "Priority": "High + 10",
                    "When": {"Enabled": "true", "DayEvent": "flower dance"},
                })
                continue

            # Standard seasonal / weather / festival outfits
            if okey in OUTFIT_WHEN_RULES:
                t_list = ", ".join(f"Portraits/{t}" for t in targets)
                when = {"Enabled": "true", **OUTFIT_WHEN_RULES[okey]}
                if okey in ("winter", "winter_indoor", "winter_outdoor"):
                    t_list = ", ".join([f"Portraits/{t}" for t in targets] + [f"Portraits/{t}_Winter" for t in targets])
                changes.append({
                    "LogName": f"HD Portrait {g}/{nid}:{okey}",
                    "Action": "Load",
                    "Target": t_list,
                    "FromFile": rel_asset,
                    "Priority": "High + 10",
                    "When": when,
                })

    loads = changes + list(appearance_patches.values())
    unmapped = exported_assets - {patch["FromFile"] for patch in loads}
    if unmapped:
        raise ValueError(f"HD portrait sheets without a load rule: {', '.join(sorted(unmapped))}")

    for patch in loads:
        # Keep HD load rules separate from upstream 64px loaders and overlays.
        patch["Target"] = ", ".join(
            target if target.startswith("Portraits/VeryExpanded/")
            else target.replace("Portraits/", "Portraits/VeryExpanded/Override/", 1)
            for target in patch["Target"].split(", ")
        )

    content = {
        "Format": "2.8.0",
        "ConfigSchema": {
            "Enabled": {
                "AllowValues": "true, false",
                "Default": True,
            },
        },
        "Changes": loads + appearance_data,
    }
    (PACK_DIR / "content.json").write_text(json.dumps(content, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"Exported [CP] VeryExpanded HD Portraits -> {PACK_DIR}")
    print(f"  Sheets synced: {total_sheets} (copied={copied}, unchanged={skipped})")
    print(f"  CP Load rules: {len(changes)}")


if __name__ == "__main__":
    build_pack()
