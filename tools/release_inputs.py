"""Reproducible inputs for the launcher and its replaceable managed runtime."""
import hashlib
import os
import subprocess
import sys
import zipfile
from pathlib import Path

from svve_content import digest, write_json

ROOT = Path(__file__).resolve().parents[1]
GAME = Path(os.environ.get("SVVE_GAME_APK_DIR", ROOT / "game-refs/official-apk"))
STORE = "lib/arm64-v8a/libassemblies.arm64-v8a.blob.so"


def fingerprint(*paths):
    names = subprocess.check_output(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard",
                                     "--", *paths], cwd=ROOT)
    sha = hashlib.sha256()
    for name in sorted(set(names.split(b"\0"))):
        path = ROOT / os.fsdecode(name)
        if path.is_file():
            sha.update(name + b"\0")
            with path.open("rb") as stream:
                sha.update(bytes.fromhex(digest(stream)))
    return sha.hexdigest()


def launcher_hash():
    sha = hashlib.sha256(fingerprint("launcher", "i18n/*/_launcher.json", "tools/build-apk.sh",
                                     "tools/stage-game-assets.py", "tools/stage-mod-assets.py",
                                     "tools/map-compiler", "tools/release_inputs.py").encode())
    for path in (GAME / "split_content.apk", ROOT / "game-refs/MonoGame.Framework.dll",
                 ROOT / "launcher/SharedLibs/native/arm64-v8a/libmm_exhelper.so"):
        with path.open("rb") as stream:
            sha.update(bytes.fromhex(digest(stream)))
    return sha.hexdigest()


def game_archive(destination, game=GAME):
    with zipfile.ZipFile(game / "split_config.arm64_v8a.apk") as source, zipfile.ZipFile(destination, "w") as archive:
        archive.writestr(zipfile.ZipInfo(STORE), source.read(STORE))


def runtime_hashes(bundle):
    result = {}
    for name in ("smapi.zip", "game-assemblies.zip"):
        with (bundle / name).open("rb") as stream:
            result[name] = digest(stream)
    return result


if __name__ == "__main__":
    if sys.argv[1] == "smapi":
        print(fingerprint("smapi/src")[:12])
    else:
        bundle = Path(sys.argv[1])
        write_json(bundle / "release-inputs.json", {"launcher": launcher_hash(), "runtime": runtime_hashes(bundle)})
