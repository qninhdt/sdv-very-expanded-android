#!/usr/bin/env python3
"""Stage mod files as APK assets, emit compact binary layout & i18n packs, and record physical files."""
import hashlib
import json
import re
import struct
import subprocess
import sys
import zipfile
from pathlib import Path, PurePosixPath

from i18n import parse_smapi_json
from svve_content import managed, write_json


STREAMED_EXTENSIONS = {".fnt", ".json", ".ogg", ".png", ".tbin", ".tmx", ".wav", ".xnb"}


def _write_7bit_str(buf: bytearray, text: str) -> None:
    raw = text.encode("utf-8")
    n = len(raw)
    while n >= 0x80:
        buf.append((n & 0x7F) | 0x80)
        n >>= 7
    buf.append(n)
    buf.extend(raw)


def write_content_layout_bin(destination: Path, layout_id: str, placements: dict, index_files: dict) -> None:
    """Emit SVCL v1 compact binary layout (zero-JSON warm boot inventory)."""
    buf = bytearray()
    buf.extend(b"SVCL")
    buf.extend(struct.pack("<H", 1))
    id_bytes = layout_id.encode("utf-8")
    buf.extend(struct.pack("<H", len(id_bytes)))
    buf.extend(id_bytes)
    buf.extend(struct.pack("<i", len(placements)))

    for path, entry in placements.items():
        flags = 1 if entry["streamed"] else 0
        path_bytes = path.encode("utf-8")
        asset_bytes = entry["name"].encode("utf-8")
        idx_info = index_files.get(path)
        size = idx_info["size"] if idx_info is not None else -1
        sha_bytes = bytes.fromhex(idx_info["sha256"]) if idx_info is not None else b""

        buf.append(flags)
        buf.extend(struct.pack("<H", len(path_bytes)))
        buf.extend(path_bytes)
        buf.extend(struct.pack("<H", len(asset_bytes)))
        buf.extend(asset_bytes)
        buf.extend(struct.pack("<q", size))
        buf.append(len(sha_bytes))
        buf.extend(sha_bytes)

    out_path = destination / "content-layout.bin"
    out_path.write_bytes(buf)
    print(f"Binary layout: {out_path.name} ({len(buf) / 1024:.1f} KiB, {len(placements):,} entries).")


def write_binary_i18n_packs(i18n_zip: Path, destination: Path) -> None:
    """Emit STORED SVI8 v1 per-locale binary i18n packs (i18n-<locale>.bin) for zero-JNI lazy loading."""
    locale_mods: dict[str, dict[str, dict[str, str]]] = {}
    with zipfile.ZipFile(i18n_zip) as archive:
        entries = sorted((e for e in archive.infolist() if not e.is_dir() and e.filename.endswith(".json")), key=lambda e: e.filename)
        for entry in entries:
            parts = PurePosixPath(entry.filename).parts
            if len(parts) < 2 or len(parts) > 4:
                continue
            locale = parts[0].lower().strip()
            if not locale:
                continue
            if len(parts) == 2 and parts[1] == "_smapi.json":
                target_id = "_smapi"
            elif len(parts) == 3 and parts[1] == "mods":
                target_id = PurePosixPath(parts[2]).stem
            elif len(parts) == 4 and parts[1] == "mods":
                target_id = parts[2]
            else:
                continue

            raw = parse_smapi_json(archive.read(entry).decode("utf-8-sig"))
            if not isinstance(raw, dict):
                continue
            mod_dict = locale_mods.setdefault(locale, {}).setdefault(target_id, {})
            for k, v in raw.items():
                if v is not None:
                    mod_dict[str(k)] = str(v)

    en_mods = locale_mods.get("en", {})
    en_key_sets = {tid.lower(): {k.lower() for k in d.keys()} for tid, d in en_mods.items()}

    for locale, mods in sorted(locale_mods.items()):
        sorted_tids = sorted(mods.keys(), key=str.lower)
        block_payloads: list[tuple[str, bytes, int]] = []
        all_cover_default = True

        for tid in sorted_tids:
            kv = mods[tid]
            b = bytearray()
            b.extend(struct.pack("<i", len(kv)))
            for k in sorted(kv.keys()):
                _write_7bit_str(b, k)
                _write_7bit_str(b, kv[k])

            en_keys = en_key_sets.get(tid.lower())
            if locale == "en" or not en_keys:
                covers = 1
            else:
                loc_keys = {k.lower() for k in kv.keys()}
                covers = 1 if en_keys.issubset(loc_keys) else 0
            if not covers:
                all_cover_default = False
            block_payloads.append((tid, bytes(b), covers))

        # Two-pass TOC size calculation so offsets are absolute from byte 0 of the .bin file
        dummy_toc = bytearray()
        for tid, _, _ in block_payloads:
            _write_7bit_str(dummy_toc, tid)
            dummy_toc.extend(b"\x00" * 9)
        header_len = len(dummy_toc)
        data_start = 15 + header_len

        toc = bytearray()
        cur_offset = data_start
        for tid, payload, covers in block_payloads:
            _write_7bit_str(toc, tid)
            toc.extend(struct.pack("<iiB", cur_offset, len(payload), covers))
            cur_offset += len(payload)
        assert len(toc) == header_len

        pack_flags = 1 if (locale == "en" or all_cover_default) else 0
        out = bytearray()
        out.extend(b"SVI8")
        out.extend(struct.pack("<HBii", 1, pack_flags, header_len, len(block_payloads)))
        out.extend(toc)
        for _, payload, _ in block_payloads:
            out.extend(payload)

        out_path = destination / f"i18n-{locale}.bin"
        out_path.write_bytes(out)
        covered_cnt = sum(1 for _, _, c in block_payloads if c == 1)
        print(f"Binary i18n: {out_path.name} ({len(out) / 1024:.1f} KiB, {len(block_payloads)} mods, coversDefault100={covered_cnt}/{len(block_payloads)}).")


def stage(bundle, destination, version, minimum_app_code):
    if version < 1 or minimum_app_code < 1:
        raise ValueError("Content version and minimum app code must be positive.")
    index = {"version": version, "minimumAppCode": minimum_app_code, "files": {}}
    placements = {}
    unique_assets = set()
    seen = set()
    physical_count = physical_bytes = streamed_count = streamed_bytes = 0
    for folder, package in (("Mods", "modpack.zip"), ("i18n", "i18n.zip")):
        with zipfile.ZipFile(bundle / package) as archive:
            manifests = {}
            if folder == "Mods":
                for entry in archive.infolist():
                    if PurePosixPath(entry.filename).name.lower() == "manifest.json":
                        manifest = parse_smapi_json(archive.read(entry).decode("utf-8-sig"))
                        parent = manifest.get("ContentPackFor") or {}
                        manifests[PurePosixPath(entry.filename).parent] = (
                            parent.get("UniqueID", "").lower() == "pathoschild.contentpatcher"
                        )

            for entry in archive.infolist():
                if entry.is_dir():
                    continue
                path = f"{folder}/{entry.filename}"
                if (path.lower() in seen or "\\" in path or ":" in path
                        or any(p in {"", ".", ".."} or any(ord(c) < 32 for c in p) for p in path.split("/"))):
                    raise ValueError(f"Invalid or duplicate bundle path: {path}")
                seen.add(path.lower())
                relative = PurePosixPath(entry.filename)
                suffix = relative.suffix.lower()
                if not re.fullmatch(r"\.[a-z0-9]{1,10}", suffix):
                    suffix = ".file"

                # Packs outside Content Patcher may open files directly. Keep their layout on disk.
                pack = next((parent for parent in relative.parents if parent in manifests), None)
                streamed = managed(path) and (
                    folder == "i18n"
                    or (manifests.get(pack, False)
                        and relative.name.lower() != "manifest.json"
                        and "i18n" not in (part.lower() for part in relative.parts[:-1])
                        and suffix in STREAMED_EXTENSIONS)
                )
                data = archive.read(entry)
                sha = hashlib.sha256(data).hexdigest()
                name = f"payload/{sha[:2]}/{sha}{suffix}"
                if name not in unique_assets:
                    target = destination / name
                    target.parent.mkdir(parents=True, exist_ok=True)
                    target.write_bytes(data)
                    unique_assets.add(name)
                placements[path] = {"name": name, "streamed": streamed}
                if managed(path):
                    index["files"][path] = {"size": entry.file_size, "sha256": sha}
                if streamed:
                    streamed_count += 1
                    streamed_bytes += entry.file_size
                else:
                    physical_count += 1
                    physical_bytes += entry.file_size

    index["files"] = dict(sorted(index["files"].items()))
    placements = dict(sorted(placements.items()))
    layout_id = hashlib.sha256(json.dumps([version, minimum_app_code, placements]).encode()).hexdigest()
    write_json(destination / "content-index.json", index)
    write_json(destination / "content-layout.json", {"id": layout_id, "files": placements})
    write_content_layout_bin(destination, layout_id, placements, index["files"])
    write_binary_i18n_packs(bundle / "i18n.zip", destination)
    print(f"APK content: {streamed_count:,} streamed files ({streamed_bytes / 2**20:.1f} MiB), "
          f"{physical_count:,} bootstrap files ({physical_bytes / 2**20:.1f} MiB).")


if __name__ == "__main__":
    stage(Path(sys.argv[1]), Path(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4]))
    compiler = Path(__file__).resolve().parent / "map-compiler"
    subprocess.run(["dotnet", "run", "--project", str(compiler), "-c", "Release", "--", sys.argv[2]], check=True)
