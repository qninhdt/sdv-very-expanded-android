#!/usr/bin/env python3
import argparse
from pathlib import Path

from PIL import Image


def assemble(source: Path, frames: Path, output: Path, tile_size: int = 64) -> None:
    with Image.open(source) as image:
        original = image.convert("RGBA")
    if original.width % 64 or original.height % 64:
        raise ValueError(f"{source}: sheet dimensions must be multiples of 64")

    columns = original.width // 64
    source_alpha = original.getchannel("A")
    slots = {}
    for index in range(columns * (original.height // 64)):
        x, y = index % columns * 64, index // columns * 64
        if source_alpha.crop((x, y, x + 64, y + 64)).getbbox():
            slots[f"{index:03}.png"] = (x // 64 * tile_size, y // 64 * tile_size)

    sheet = Image.new("RGBA", (columns * tile_size, original.height // 64 * tile_size))
    files = {path.name: path for path in frames.glob("*.png")}
    if files.keys() != slots.keys():
        missing = ", ".join(sorted(slots.keys() - files.keys())) or "none"
        extra = ", ".join(sorted(files.keys() - slots.keys())) or "none"
        raise ValueError(f"Frame IDs differ from the source (missing: {missing}; extra: {extra})")

    for name, offset in slots.items():
        with Image.open(files[name]) as tile:
            if tile.format != "PNG" or tile.size != (tile_size, tile_size) or tile.mode != "RGBA":
                raise ValueError(f"{files[name]}: expected a {tile_size}x{tile_size} RGBA PNG")
            alpha = tile.getchannel("A")
            if not alpha.getbbox() or any(alpha.histogram()[1:255]):
                raise ValueError(f"{files[name]}: expected nonempty artwork with alpha 0 or 255")
            sheet.paste(tile, offset, alpha)

    with output.open("xb") as target:
        sheet.save(target, format="PNG")
    print(f"{output}: {sheet.width}x{sheet.height}, {len(slots)} frames")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Assemble numbered portrait frames in the source layout.")
    parser.add_argument("source", type=Path, help="Original mod portrait sheet")
    parser.add_argument("frames", type=Path, help="Directory of 000.png, 001.png, etc.")
    parser.add_argument("output", type=Path, help="New output PNG")
    parser.add_argument("--tile-size", type=int, choices=(64, 128), default=64)
    args = parser.parse_args()
    try:
        assemble(args.source, args.frames, args.output, args.tile_size)
    except (OSError, ValueError) as exc:
        parser.exit(1, f"{exc}\n")
