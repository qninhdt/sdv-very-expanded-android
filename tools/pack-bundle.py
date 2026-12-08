#!/usr/bin/env python3
"""
Assembles the Single-Source-of-Truth modpack bundle:
  build/staging/Mods/ = mods-content/ + mods-prebuilt/ + build/mods-built/
  - Fails fast if any UniqueID exists in both mods-prebuilt/ and build/mods-built/ (SSOT check!)
  - Runs Mono.Cecil IL patchers (e.g. PatchSwordAndSorcery)
  - Applies declarative config overrides from mods-overrides/
  - Runs static HarmonyVerifier against game-refs/
  - Packs build/bundle/modpack.zip + build/bundle/bundle-manifest.json (with SHA-256 + bundleVersion)
"""
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import time
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
CONTENT_DIR = ROOT / "mods-content"
PREBUILT_DIR = ROOT / "mods-prebuilt"
BUILT_DIR = ROOT / "build" / "mods-built"
OVERRIDES_DIR = ROOT / "mods-overrides"
STAGING_MODS = ROOT / "build" / "staging" / "Mods"
BUNDLE_DIR = ROOT / "build" / "bundle"
GAME_REFS = ROOT / "game-refs"

DOTNET = str(Path.home() / ".dotnet" / "dotnet")
if not os.path.exists(DOTNET):
    DOTNET = "dotnet"


def parse_smapi_json(text: str) -> dict:
    text = text.lstrip("\ufeff")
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
                i = n if end == -1 else end + 1
            else:
                out.append(c)
                i += 1
    cleaned = re.sub(r",\s*([}\]])", r"\1", "".join(out))
    return json.loads(cleaned)


def collect_mod_ids(base_dir: Path) -> dict[str, Path]:
    ids: dict[str, Path] = {}
    if not base_dir.exists():
        return ids
    for mpath in sorted(base_dir.rglob("manifest.json")):
        m = parse_smapi_json(mpath.read_text(encoding="utf-8-sig"))
        uid = m.get("UniqueID", "").strip().lower()
        if uid:
            ids[uid] = mpath.parent
    return ids


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def copy_tree_contents(src: Path, dst: Path):
    if not src.exists():
        return
    for item in sorted(src.iterdir()):
        target = dst / item.name
        if item.is_dir():
            if target.exists():
                copy_tree_contents(item, target)
            else:
                shutil.copytree(item, target)
        else:
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(item, target)


def main():
    smapi_zip = BUNDLE_DIR / "smapi.zip"
    if not smapi_zip.exists():
        sys.exit("ERROR: build/bundle/smapi.zip not found. Run tools/build-smapi.sh first.")
    if not BUILT_DIR.exists() or not any(BUILT_DIR.iterdir()):
        sys.exit("ERROR: build/mods-built/ empty. Run tools/build-mods.sh first.")

    # 1. Strict SSOT check: no UniqueID in both mods-prebuilt/ and build/mods-built/
    prebuilt_ids = collect_mod_ids(PREBUILT_DIR)
    built_ids = collect_mod_ids(BUILT_DIR)
    content_ids = collect_mod_ids(CONTENT_DIR)

    overlap = set(prebuilt_ids) & set(built_ids)
    if overlap:
        sys.exit(
            "SSOT VIOLATION: The following UniqueIDs exist in BOTH mods-prebuilt/ and mods-src/ build:\n"
            + "\n".join(f"  - {u}: {prebuilt_ids[u]} vs {built_ids[u]}" for u in sorted(overlap))
            + "\nDelete the prebuilt copy to keep mods-src/ as the single source of truth."
        )
    print(f"SSOT check OK: {len(content_ids)} content packs, {len(prebuilt_ids)} prebuilt C#, {len(built_ids)} source-built C#.")

    # 2. Stage Mods/
    if STAGING_MODS.exists():
        shutil.rmtree(STAGING_MODS)
    STAGING_MODS.mkdir(parents=True)

    print("Staging mods-content/, mods-prebuilt/, build/mods-built/...")
    copy_tree_contents(CONTENT_DIR, STAGING_MODS)
    copy_tree_contents(PREBUILT_DIR, STAGING_MODS)
    copy_tree_contents(BUILT_DIR, STAGING_MODS)

    # 3. Apply IL patcher to SwordAndSorcerySMAPI.dll
    sns_dlls = list(STAGING_MODS.rglob("SwordAndSorcerySMAPI.dll"))
    if len(sns_dlls) != 1:
        sys.exit(f"ERROR: Expected 1 SwordAndSorcerySMAPI.dll in staging, found {len(sns_dlls)}: {sns_dlls}")
    sns_dll = sns_dlls[0]
    print(f"Running PatchSwordAndSorcery on {sns_dll.relative_to(ROOT)}...")
    subprocess.run(
        [
            DOTNET, "run", "--project",
            str(ROOT / "tools" / "patchers" / "PatchSwordAndSorcery" / "PatchSwordAndSorcery.csproj"),
            "-c", "Release", "--",
            str(sns_dll), str(sns_dll), str(GAME_REFS),
        ],
        check=True,
    )

    # 3b. Apply IL patcher to ItsStardewTime.dll (disable broken PC DayTimeMoneyBox overlay on Android)
    ist_dlls = list(STAGING_MODS.rglob("ItsStardewTime.dll"))
    if len(ist_dlls) != 1:
        sys.exit(f"ERROR: Expected 1 ItsStardewTime.dll in staging, found {len(ist_dlls)}: {ist_dlls}")
    ist_dll = ist_dlls[0]
    print(f"Running PatchItsStardewTime on {ist_dll.relative_to(ROOT)}...")
    subprocess.run(
        [
            DOTNET, "run", "--project",
            str(ROOT / "tools" / "patchers" / "PatchItsStardewTime" / "PatchItsStardewTime.csproj"),
            "-c", "Release", "--",
            str(ist_dll), str(ist_dll), str(GAME_REFS),
        ],
        check=True,
    )

    # 4. Apply declarative config overrides from mods-overrides/<ModDir>/...
    for item in sorted(OVERRIDES_DIR.iterdir()):
        if item.is_dir():
            dest = STAGING_MODS / item.name
            if not dest.exists():
                print(f"  [WARN] Override target {item.name} not found directly under Mods/, creating...")
            copy_tree_contents(item, dest)
            print(f"  [override] applied mods-overrides/{item.name}/")

    # 5. Normalize permissions
    for root, dirs, files in os.walk(STAGING_MODS):
        os.chmod(root, 0o755)
        for d in dirs:
            os.chmod(os.path.join(root, d), 0o755)
        for f in files:
            os.chmod(os.path.join(root, f), 0o644)

    # 6. Run static HarmonyVerifier
    print("Running HarmonyVerifier on staged Mods/...")
    subprocess.run(
        [
            DOTNET, "run", "--project",
            str(ROOT / "tools" / "harmony-verifier" / "HarmonyVerifier.csproj"),
            "-c", "Release", "--",
            str(STAGING_MODS), str(GAME_REFS), str(ROOT / "build" / "game-sdk"),
        ],
        check=True,
    )

    # 6b. Run centralized i18n verifier
    print("Running tools/i18n.py verify...")
    subprocess.run([sys.executable, str(ROOT / "tools" / "i18n.py"), "verify"], check=True)

    # 7. Pack build/bundle/modpack.zip (fast compression; stored uncompressed in APK)
    modpack_zip = BUNDLE_DIR / "modpack.zip"
    print(f"Packing {modpack_zip.relative_to(ROOT)}...")
    file_count = 0
    with zipfile.ZipFile(modpack_zip, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as z:
        for root, dirs, files in os.walk(STAGING_MODS):
            dirs.sort()
            for f in sorted(files):
                full = os.path.join(root, f)
                rel = os.path.relpath(full, STAGING_MODS)
                zi = zipfile.ZipInfo(rel)
                zi.external_attr = (0o100644 << 16)
                with open(full, "rb") as fp:
                    z.writestr(zi, fp.read(), compress_type=zipfile.ZIP_DEFLATED)
                file_count += 1

    # 7b. Pack build/bundle/i18n.zip (centralized SMAPI + mod translations; _launcher.json is embedded in APK Assets)
    i18n_root = ROOT / "i18n"
    i18n_zip = BUNDLE_DIR / "i18n.zip"
    print(f"Packing {i18n_zip.relative_to(ROOT)}...")
    i18n_manifest = json.loads((i18n_root / "manifest.json").read_text(encoding="utf-8"))
    i18n_locales = i18n_manifest.get("locales", ["en"])
    i18n_file_count = 0
    with zipfile.ZipFile(i18n_zip, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as z:
        for loc in sorted(i18n_locales):
            loc_dir = i18n_root / loc
            if not loc_dir.is_dir():
                continue
            for root, dirs, files in os.walk(loc_dir):
                dirs.sort()
                for f in sorted(files):
                    if f == "_launcher.json":
                        continue
                    full = os.path.join(root, f)
                    rel = os.path.relpath(full, i18n_root)
                    zi = zipfile.ZipInfo(rel)
                    zi.external_attr = (0o100644 << 16)
                    with open(full, "rb") as fp:
                        z.writestr(zi, fp.read(), compress_type=zipfile.ZIP_DEFLATED)
                    i18n_file_count += 1

    smapi_sha = sha256_file(smapi_zip)
    modpack_sha = sha256_file(modpack_zip)
    i18n_sha = sha256_file(i18n_zip)
    bundle_id = f"ve-1.0-{smapi_sha[:8]}-{modpack_sha[:8]}-{i18n_sha[:6]}"

    manifest = {
        "bundleId": bundle_id,
        "builtAtUtc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "smapi": {
            "asset": "bundle/smapi.zip",
            "version": "4.5.2.1",
            "sizeBytes": smapi_zip.stat().st_size,
            "sha256": smapi_sha,
        },
        "modpack": {
            "asset": "bundle/modpack.zip",
            "name": "Stardew Valley Very Expanded (Android)",
            "fileCount": file_count,
            "modCount": len(content_ids) + len(prebuilt_ids) + len(built_ids),
            "sizeBytes": modpack_zip.stat().st_size,
            "sha256": modpack_sha,
        },
        "i18n": {
            "asset": "bundle/i18n.zip",
            "locales": i18n_locales,
            "fileCount": i18n_file_count,
            "sizeBytes": i18n_zip.stat().st_size,
            "sha256": i18n_sha,
        },
    }
    manifest_path = BUNDLE_DIR / "bundle-manifest.json"
    manifest_path.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")

    print("\n=== BUNDLE READY ===")
    print(f"  bundleId : {bundle_id}")
    print(f"  smapi.zip: {smapi_zip.stat().st_size / 1024 / 1024:.2f} MB")
    print(f"  modpack  : {modpack_zip.stat().st_size / 1024 / 1024:.2f} MB ({file_count} files, {manifest['modpack']['modCount']} mods)")
    print(f"  i18n.zip : {i18n_zip.stat().st_size / 1024 / 1024:.2f} MB ({i18n_file_count} files, locales={i18n_locales})")


if __name__ == "__main__":
    main()
