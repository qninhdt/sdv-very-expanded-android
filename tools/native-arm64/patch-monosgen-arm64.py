#!/usr/bin/env python3
"""
Patches official Microsoft .NET 9.0.14 android-arm64 libmonosgen-2.0.so so it
matches our pinned .NET 9.0.14 mono-aot-cross (MONO_AOT_FILE_VERSION = 187/0xbb)
while granting unrestricted private/protected access for SMAPI & Harmony/MonoMod:
  - mono_method_can_access_field  -> mov w0, #1; ret (20 00 80 52 c0 03 5f d6)
  - mono_method_can_access_method -> mov w0, #1; ret (20 00 80 52 c0 03 5f d6)
"""
import struct
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent.parent
STOCK_ARM64 = (
    Path.home()
    / ".nuget/packages/microsoft.netcore.app.runtime.mono.android-arm64/9.0.14"
    / "runtimes/android-arm64/native/libmonosgen-2.0.so"
)
OUT_ARM64 = ROOT / "launcher/SharedLibs/native/arm64-v8a/libmonosgen-2.0.so"

ARM64_RET_TRUE = bytes.fromhex("20008052c0035fd6")  # mov w0, #1; ret
TARGETS = [
    "mono_method_can_access_field",
    "mono_method_can_access_method",
]


def vaddr_to_offset(data: bytes, vaddr: int) -> int:
    e_phoff = struct.unpack_from("<Q", data, 32)[0]
    e_phentsize, e_phnum = struct.unpack_from("<HH", data, 54)
    for i in range(e_phnum):
        p_type, p_flags, p_offset, p_vaddr, p_paddr, p_filesz, p_memsz, p_align = struct.unpack_from(
            "<IIQQQQQQ", data, e_phoff + i * e_phentsize
        )
        if p_type == 1 and p_vaddr <= vaddr < p_vaddr + p_filesz:
            return p_offset + (vaddr - p_vaddr)
    raise ValueError(f"vaddr 0x{vaddr:x} not mapped in any PT_LOAD segment")


def main():
    src = Path(sys.argv[1]) if len(sys.argv) > 1 else STOCK_ARM64
    dst = Path(sys.argv[2]) if len(sys.argv) > 2 else OUT_ARM64
    if not src.exists():
        sys.exit(f"ERROR: Stock android-arm64 libmonosgen-2.0.so not found at {src}")

    out = subprocess.check_output(["nm", "-D", "-S", "--defined-only", str(src)], text=True)
    syms = {}
    for line in out.splitlines():
        parts = line.split()
        if len(parts) == 4:
            addr, sz, kind, name = parts
            syms[name] = (int(addr, 16), int(sz, 16))

    buf = bytearray(src.read_bytes())
    # Sanity check ELF64 AArch64 (e_machine == 183)
    e_machine = struct.unpack_from("<H", buf, 18)[0]
    if buf[:4] != b"\x7fELF" or e_machine != 183:
        sys.exit(f"ERROR: Expected ELF64 AArch64 (e_machine=183), got e_machine={e_machine}")

    for name in TARGETS:
        if name not in syms:
            sys.exit(f"ERROR: Symbol {name} not found in {src}")
        va, sz = syms[name]
        if sz < len(ARM64_RET_TRUE):
            sys.exit(f"ERROR: Symbol {name} too small ({sz}B)")
        off = vaddr_to_offset(buf, va)
        orig = buf[off : off + len(ARM64_RET_TRUE)].hex()
        buf[off : off + len(ARM64_RET_TRUE)] = ARM64_RET_TRUE
        print(f"  [patched] {name} @ va=0x{va:x} off=0x{off:x} (size={sz}B): {orig} -> {ARM64_RET_TRUE.hex()} (mov w0,#1; ret)")

    dst.parent.mkdir(parents=True, exist_ok=True)
    dst.write_bytes(buf)
    print(f"Wrote patched arm64-v8a Mono runtime: {dst} ({len(buf)/1024/1024:.2f} MB)")


if __name__ == "__main__":
    main()
