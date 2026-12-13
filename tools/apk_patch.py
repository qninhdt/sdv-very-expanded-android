"""Copy matching compressed ZIP payloads verbatim, including stored media."""
import gzip
import mmap
import struct
import zipfile


def data_offset(data, entry):
    name, extra = struct.unpack_from("<HH", data, entry.header_offset + 26)
    return entry.header_offset + 30 + name + extra


def create_patch(base, target, output):
    with (zipfile.ZipFile(base) as old, zipfile.ZipFile(target) as new,
          base.open("rb") as src, target.open("rb") as dst,
          mmap.mmap(src.fileno(), 0, access=mmap.ACCESS_READ) as before,
          mmap.mmap(dst.fileno(), 0, access=mmap.ACCESS_READ) as after,
          gzip.open(output, "wb", compresslevel=3) as patch):
        # Each record is (source offset or -1 for inline data, byte count).
        patch.write(b"SVVE1")
        cursor = 0
        for entry in sorted(new.infolist(), key=lambda e: e.header_offset):
            size = entry.compress_size
            previous = old.NameToInfo.get(entry.filename)
            if size < 64 or not previous or previous.compress_size != size or previous.CRC != entry.CRC:
                continue
            source = data_offset(before, previous)
            start = data_offset(after, entry)
            if before[source:source + size] != after[start:start + size]:
                continue
            if cursor < start:
                patch.write(struct.pack("<qq", -1, start - cursor))
                patch.write(after[cursor:start])
            patch.write(struct.pack("<qq", source, size))
            cursor = start + size
        patch.write(struct.pack("<qq", -1, len(after) - cursor))
        patch.write(after[cursor:])
