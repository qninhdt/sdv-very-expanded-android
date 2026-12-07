#!/usr/bin/env python3
"""
Patches official Microsoft .NET 9.0.14 android-x64 libmonosgen-2.0.so to match
NRTnarathip's arm64-v8a custom Mono runtime:
  - mono_method_can_access_field  -> mov eax, 1; ret (b8 01 00 00 00 c3)
  - mono_method_can_access_method -> mov eax, 1; ret (b8 01 00 00 00 c3)
Allows SMAPI & Harmony/MonoMod dynamic methods (DMD) to access private/protected
game fields and methods on Android x86_64 without FieldAccessException/MethodAccessException.
"""
import shutil
import struct
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent.parent
STOCK_X64 = (
    Path.home()
    / ".nuget/packages/microsoft.netcore.app.runtime.mono.android-x64/9.0.14"
    / "runtimes/android-x64/native/libmonosgen-2.0.so"
)
OUT_X64 = ROOT / "launcher/SharedLibs/native/x86_64/libmonosgen-2.0.so"

X64_RET_TRUE = bytes.fromhex("b801000000c3")  # mov eax, 1; ret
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
    src = Path(sys.argv[1]) if len(sys.argv) > 1 else STOCK_X64
    dst = Path(sys.argv[2]) if len(sys.argv) > 2 else OUT_X64
    if not src.exists():
        sys.exit(f"ERROR: Stock android-x64 libmonosgen-2.0.so not found at {src}")

    out = subprocess.check_output(["nm", "-D", "-S", "--defined-only", str(src)], text=True)
    syms = {}
    for line in out.splitlines():
        parts = line.split()
        if len(parts) == 4:
            addr, sz, kind, name = parts
            syms[name] = (int(addr, 16), int(sz, 16))

    buf = bytearray(src.read_bytes())
    # Sanity check ELF64 x86_64 (e_machine == 62)
    e_machine = struct.unpack_from("<H", buf, 18)[0]
    if buf[:4] != b"\x7fELF" or e_machine != 62:
        sys.exit(f"ERROR: Expected ELF64 x86_64 (e_machine=62), got e_machine={e_machine}")

    for name in TARGETS:
        if name not in syms:
            sys.exit(f"ERROR: Symbol {name} not found in {src}")
        va, sz = syms[name]
        if sz < len(X64_RET_TRUE):
            sys.exit(f"ERROR: Symbol {name} too small ({sz}B)")
        off = vaddr_to_offset(buf, va)
        orig = buf[off : off + len(X64_RET_TRUE)].hex()
        buf[off : off + len(X64_RET_TRUE)] = X64_RET_TRUE
        print(f"  [patched] {name} @ va=0x{va:x} off=0x{off:x} (size={sz}B): {orig} -> {X64_RET_TRUE.hex()} (mov eax,1; ret)")

    dst.parent.mkdir(parents=True, exist_ok=True)
    dst.write_bytes(buf)
    print(f"Wrote patched x86_64 Mono runtime: {dst} ({len(buf)/1024/1024:.2f} MB)")


if __name__ == "__main__":
    main()
