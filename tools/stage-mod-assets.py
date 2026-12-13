#!/usr/bin/env python3
"""Stage mod files as APK assets and record which files need a physical path."""
import hashlib
import json
import re
import subprocess
import sys
import zipfile
from pathlib import Path, PurePosixPath

from i18n import parse_smapi_json
from svve_content import managed, write_json


STREAMED_EXTENSIONS = {".fnt", ".json", ".ogg", ".png", ".tbin", ".tmx", ".wav", ".xnb"}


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
    print(f"APK content: {streamed_count:,} streamed files ({streamed_bytes / 2**20:.1f} MiB), "
          f"{physical_count:,} bootstrap files ({physical_bytes / 2**20:.1f} MiB).")


if __name__ == "__main__":
    stage(Path(sys.argv[1]), Path(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4]))
    compiler = Path(__file__).resolve().parent / "map-compiler"
    subprocess.run(["dotnet", "run", "--project", str(compiler), "-c", "Release", "--", sys.argv[2]], check=True)
