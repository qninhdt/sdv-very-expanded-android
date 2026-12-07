#!/usr/bin/env python3
"""
Unpack 'Stardew Valley Very Expanded.zip' into clean Single-Source-of-Truth directories:
  - mods-content/  : pure content packs (no EntryDll)
  - mods-prebuilt/ : prebuilt C# mods (EntryDll) not yet promoted to mods-src/
Skips PC SMAPI, disabled PC-only mods, and source-built mods (e.g. SpaceCore).
Normalizes all file/dir permissions to 0644/0755.
"""
import json
import os
import re
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DEFAULT_PACK = Path.home() / "Downloads" / "Stardew Valley Very Expanded.zip"
RAW_DIR = ROOT / "build" / "raw-extract"
CONTENT_DIR = ROOT / "mods-content"
PREBUILT_DIR = ROOT / "mods-prebuilt"
POLICY_PATH = ROOT / "mods-overrides" / "pack-policy.json"
LOCK_PATH = ROOT / "mods-manifest.lock.json"


def parse_smapi_json(text: str) -> dict:
    # Strip UTF-8 BOM
    text = text.lstrip("\ufeff")
    # Remove /* ... */ block comments and // line comments outside strings
    out = []
    i, n = 0, len(text)
    in_str = False
    while i < n:
        c = text[i]
        if in_str:
            out.append(c)
            if c == "\\" and i + 1 < n:
                out.append(text[i + 1])
                i += 2
                continue
            if c == '"':
                in_str = False
            i += 1
        else:
            if c == '"':
                in_str = True
                out.append(c)
                i += 1
            elif c == "/" and i + 1 < n and text[i + 1] == "*":
                end = text.find("*/", i + 2)
                i = n if end == -1 else end + 2
            elif c == "/" and i + 1 < n and text[i + 1] == "/":
                end = text.find("\n", i + 2)
                i = n if end == -1 else end
            else:
                out.append(c)
                i += 1
    cleaned = "".join(out)
    # Remove trailing commas before } or ]
    cleaned = re.sub(r",\s*([}\]])", r"\1", cleaned)
    return json.loads(cleaned)


def normalize_perms(path: Path):
    for root, dirs, files in os.walk(path):
        os.chmod(root, 0o755)
        for d in dirs:
            os.chmod(os.path.join(root, d), 0o755)
        for f in files:
            os.chmod(os.path.join(root, f), 0o644)


def extract_archive(archive_path: Path, dest: Path):
    dest.mkdir(parents=True, exist_ok=True)
    name = archive_path.name.lower()
    if name.endswith(".zip"):
        with zipfile.ZipFile(archive_path) as z:
            z.extractall(dest)
    elif name.endswith(".rar"):
        subprocess.run(["unrar", "x", "-o+", "-idq", str(archive_path), str(dest) + "/"], check=True)
    elif name.endswith(".7z"):
        subprocess.run(["7z", "x", "-y", f"-o{dest}", str(archive_path)], check=True, stdout=subprocess.DEVNULL)
    else:
        raise ValueError(f"Unsupported archive: {archive_path}")


def safe_folder_name(rel_parts: list[str]) -> str:
    # Keep last folder name, or Parent/Child if nested mod pack (e.g. Sword & Sorcery/[CP] Sword & Sorcery)
    # Strip junk wrapper dirs like 'Mods' or archive root
    parts = [p for p in rel_parts if p.lower() not in ("mods",)]
    if not parts:
        return "unnamed"
    if len(parts) >= 2:
        return str(Path(parts[-2]) / parts[-1])
    return parts[-1]


def main():
    pack_zip = Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_PACK
    if not pack_zip.exists():
        sys.exit(f"ERROR: Modpack zip not found: {pack_zip}")

    policy = json.loads(POLICY_PATH.read_text(encoding="utf-8"))
    disabled_ids = {k.lower(): v for k, v in policy["disabledByUniqueId"].items()}
    source_ids = {k.lower(): v for k, v in policy["sourceBuiltByUniqueId"].items()}

    if RAW_DIR.exists():
        shutil.rmtree(RAW_DIR)
    RAW_DIR.mkdir(parents=True)

    archives_tmp = RAW_DIR / "_archives"
    extracted_root = RAW_DIR / "_mods"
    archives_tmp.mkdir()
    extracted_root.mkdir()

    print(f"Extracting outer archive: {pack_zip.name}...")
    with zipfile.ZipFile(pack_zip) as outer:
        for info in outer.infolist():
            if info.is_dir():
                continue
            fname = os.path.basename(info.filename)
            if not fname:
                continue
            if "smapi 4." in fname.lower() or fname.lower().startswith("smapi "):
                print(f"  [skip PC SMAPI] {fname}")
                continue
            out_arc = archives_tmp / fname
            with outer.open(info) as src, open(out_arc, "wb") as dst:
                shutil.copyfileobj(src, dst)

    archive_files = sorted(archives_tmp.iterdir())
    print(f"Extracting {len(archive_files)} mod archives...")
    for idx, arc in enumerate(archive_files):
        slot = extracted_root / f"{idx:03d}_{arc.stem}"
        extract_archive(arc, slot)

    normalize_perms(extracted_root)

    # Clean destination SSOT dirs
    for d in (CONTENT_DIR, PREBUILT_DIR):
        if d.exists():
            shutil.rmtree(d)
        d.mkdir(parents=True)

    # Find all manifest.json files
    manifests = sorted(extracted_root.rglob("manifest.json"))
    # Ignore __MACOSX or .git or nested inside another mod? Usually manifests aren't nested, check anyway.
    valid_manifests = [m for m in manifests if "__MACOSX" not in m.parts]
    print(f"Found {len(valid_manifests)} manifest.json entries.")

    seen_ids: dict[str, dict] = {}
    lock_entries = []
    skipped_disabled = []
    skipped_source = []
    used_dests: set[Path] = set()

    for mpath in valid_manifests:
        mod_dir = mpath.parent
        rel_from_slot = mod_dir.relative_to(extracted_root).parts[1:]  # drop 000_<archive>
        archive_label = mod_dir.relative_to(extracted_root).parts[0][4:]
        try:
            manifest = parse_smapi_json(mpath.read_text(encoding="utf-8-sig"))
        except Exception as e:
            print(f"  [WARN] Failed to parse {mpath}: {e}")
            continue

        uid = manifest.get("UniqueID", "").strip()
        uid_low = uid.lower()
        name = manifest.get("Name", mod_dir.name)
        version = str(manifest.get("Version", ""))
        entry_dll = manifest.get("EntryDll")
        content_pack_for = manifest.get("ContentPackFor")

        if uid_low in disabled_ids:
            skipped_disabled.append({"UniqueID": uid, "Name": name, "Reason": disabled_ids[uid_low]})
            continue
        if uid_low in source_ids:
            skipped_source.append({"UniqueID": uid, "Name": name, "Source": source_ids[uid_low]})
            continue

        # Also catch ESBarberShop or disabled folders by name if UniqueID differs
        if mod_dir.name == "ESBarberShop":
            skipped_disabled.append({"UniqueID": uid, "Name": name, "Reason": "PC-only ESBarberShop"})
            continue

        is_csharp = bool(entry_dll)
        target_root = PREBUILT_DIR if is_csharp else CONTENT_DIR
        rel_dest = safe_folder_name(list(rel_from_slot)) if rel_from_slot else mod_dir.name
        dest = target_root / rel_dest

        # Handle duplicate UniqueID (keep latest / warn)
        if uid_low in seen_ids:
            print(f"  [WARN] Duplicate UniqueID {uid}: keeping {seen_ids[uid_low]['path']}, skipping {archive_label}/{rel_dest}")
            continue

        if dest in used_dests or dest.exists():
            dest = target_root / f"{mod_dir.name}_{uid.replace('.', '_')}"
        used_dests.add(dest)

        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copytree(mod_dir, dest)

        entry = {
            "UniqueID": uid,
            "Name": name,
            "Version": version,
            "Type": "prebuilt-csharp" if is_csharp else "content-pack",
            "EntryDll": entry_dll,
            "ContentPackFor": content_pack_for.get("UniqueID") if isinstance(content_pack_for, dict) else content_pack_for,
            "Path": str(dest.relative_to(ROOT)),
            "Archive": archive_label,
        }
        seen_ids[uid_low] = entry
        lock_entries.append(entry)

    # Check if any disabled folder got copied as a subfolder of a parent mod (e.g. ESBarberShop inside East Scarp)
    # Since we copy only individual manifest dirs, nested subfolders of a manifest dir shouldn't happen unless parent also had manifest.json.
    # Verify no disabled UniqueID exists anywhere inside CONTENT_DIR or PREBUILT_DIR
    for root_dir in (CONTENT_DIR, PREBUILT_DIR):
        for mpath in list(root_dir.rglob("manifest.json")):
            if not mpath.exists():
                continue
            try:
                m = parse_smapi_json(mpath.read_text(encoding="utf-8-sig"))
                u = m.get("UniqueID", "").strip().lower()
                if u in disabled_ids or u in source_ids or mpath.parent.name == "ESBarberShop":
                    print(f"  [prune nested] {mpath.parent.relative_to(ROOT)} ({u})")
                    shutil.rmtree(mpath.parent)
            except Exception:
                pass

    lock_data = {
        "sourcePack": pack_zip.name,
        "summary": {
            "contentPacks": sum(1 for e in lock_entries if e["Type"] == "content-pack"),
            "prebuiltCSharp": sum(1 for e in lock_entries if e["Type"] == "prebuilt-csharp"),
            "sourceBuilt": len(skipped_source),
            "disabled": len(skipped_disabled),
        },
        "sourceBuilt": skipped_source,
        "disabled": skipped_disabled,
        "mods": sorted(lock_entries, key=lambda x: (x["Type"], x["UniqueID"].lower())),
    }
    LOCK_PATH.write_text(json.dumps(lock_data, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    # Clean up raw extract temp
    shutil.rmtree(RAW_DIR)

    print("\n=== UNPACK COMPLETE ===")
    print(json.dumps(lock_data["summary"], indent=2))
    print("\nDisabled mods skipped:")
    for d in skipped_disabled:
        print(f"  - {d['UniqueID']} ({d['Name']}): {d['Reason']}")
    print("\nSource-built mods (built from mods-src/):")
    for s in skipped_source:
        print(f"  - {s['UniqueID']} -> {s['Source']}")


if __name__ == "__main__":
    main()
