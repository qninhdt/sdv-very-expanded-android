#!/usr/bin/env python3
"""Stage the official Android game content and managed assembly store."""
import shutil
import sys
from pathlib import Path
from zipfile import ZipFile

from release_inputs import game_archive

apk_dir, assets_dir = map(Path, sys.argv[1:])
with ZipFile(apk_dir / "split_content.apk") as source:
    entries = [
        entry for entry in source.infolist()
        if entry.filename.startswith("assets/Content/") and not entry.is_dir()
    ]
    if not any(entry.filename == "assets/Content/Minigames/TitleButtons.xnb" for entry in entries):
        raise SystemExit("The official Stardew Valley Content split is missing game assets.")

    for entry in entries:
        relative = Path(entry.filename).relative_to("assets")
        if ".." in relative.parts:
            raise SystemExit(f"Invalid game asset path: {entry.filename}")
        dest = assets_dir / relative
        dest.parent.mkdir(parents=True, exist_ok=True)
        with source.open(entry) as stream, dest.open("wb") as output:
            shutil.copyfileobj(stream, output)

game_archive(assets_dir / "bundle" / "game-assemblies.zip", apk_dir)

print(f"Staged {len(entries)} game assets and the managed assembly store.")
