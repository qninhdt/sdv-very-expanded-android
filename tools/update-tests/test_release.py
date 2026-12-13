"""Exercise the local release builder and the Android patch reader together."""
import importlib.util
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import zipfile

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS))
spec = importlib.util.spec_from_file_location("release", TOOLS / "release-svve.py")
release = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release)


def write_zip(path, **entries):
    with zipfile.ZipFile(path, "w") as archive:
        for name, value in entries.items():
            archive.writestr(name, value)


with tempfile.TemporaryDirectory() as temp:
    root = Path(temp)
    base, target, patch = root / "a.apk", root / "b.apk", root / "a.patch"
    media = bytes(range(256)) * 1024
    write_zip(base, audio=media, code=b"before")
    write_zip(target, code=b"after", audio=media, extra=b"new")
    release.create_patch(base, target, patch)
    assert patch.stat().st_size < target.stat().st_size
    subprocess.run(["dotnet", "run", "--project", str(TOOLS / "update-tests"), "--",
                    str(base), str(patch), str(target)], check=True)

    key = root / "key.pem"
    subprocess.run(["openssl", "genrsa", "-out", str(key), "2048"], check=True)
    write_zip(root / "modpack.zip", **{"test/mod.dll": media, "test/config.json": "user"})
    write_zip(root / "i18n.zip", **{"vi/test.json": "old"})
    write_zip(root / "smapi.zip", **{"dir/StardewModdingAPI.dll": b"v1"})
    release.game_archive = lambda path: write_zip(path, game=b"game")
    release.launcher_hash = lambda: "launcher"
    release.game_archive(root / "game-assemblies.zip")
    inputs = {"launcher": "launcher", "runtime": release.runtime_hashes(root)}
    index = release.inventory(root, 1, 1)
    release.read_apk = lambda path, args: ("1.0.0", 1, "signer", index, inputs)
    from argparse import Namespace
    args = Namespace(bundle=root, output=root / "first", key=key, auto=True, apk=[base], content_version=None,
                     minimum_app_code=None, tag="v1.0.0", base_url="https://example.org", previous_apk=base)
    first, _ = release.prepare(args, None, {})
    args.apk = []
    args.output = root / "second"
    args.tag = "v1.0.1"
    write_zip(root / "i18n.zip", **{"vi/test.json": "new"})
    second, _ = release.prepare(args, first, {1: index})
    assert second["app"] == first["app"] and "runtime" not in second
    with zipfile.ZipFile(args.output / "svve-content-2-from-1.zip") as delta:
        assert set(delta.namelist()) == {"content-delta.json", "i18n/vi/test.json"}
    index = json.loads((args.output / release.INDEX).read_bytes())
    args.output = root / "third"
    args.tag = "v1.0.2"
    write_zip(root / "smapi.zip", **{"dir/StardewModdingAPI.dll": b"v2"})
    third, _ = release.prepare(args, second, {2: index})
    assert third["content"] == second["content"] and third["runtime"]["version"] == 1
    with zipfile.ZipFile(args.output / "svve-runtime-1-1.zip") as runtime:
        assert runtime.namelist() == ["smapi.zip"]
    assert third["runtime"]["asset"]["url"] in release.artifact_urls(third)
    args.output = root / "fourth"
    args.tag = "v1.0.3"
    args.apk = [target]
    release.read_apk = lambda path, args: ("1.0.3", 2, "signer", index, inputs)
    fourth, _ = release.prepare(args, third, {2: index})
    assert "runtime" not in fourth and fourth["app"]["patches"]["1"]["url"] in release.artifact_urls(fourth)
    assert (args.output / "svve-apk-2-from-1.patch").is_file()
    print("Release selection and asset retention passed.")
