#!/usr/bin/env python3
"""Prepare a signed SVVE release, or publish it and prune superseded assets."""
import argparse
import json
import os
import re
import subprocess
import sys
import tempfile
import time
import urllib.parse
import urllib.request
import zipfile
from pathlib import Path

from apk_patch import create_patch
from release_inputs import game_archive, launcher_hash, runtime_hashes
from svve_content import digest, inventory, package, write_json


ROOT = Path(__file__).resolve().parents[1]
REPO = "qninhdt/sdv-very-expanded-android"
PACKAGE_ID = "com.qninhdt.svve"
INDEX = "svve-content-index.json"
MANIFEST = "svve-update.json"
SIGNATURE = "svve-update.sig"
MANAGED_NAME = re.compile(r"SVVE-.*-Release-(arm64|x64)\.apk|svve-content-\d+(-from-\d+)?\.zip|svve-runtime-\d+-\d+\.zip|svve-apk-\d+-from-\d+\.patch")
HISTORY = 12


def run(*cmd, capture=False):
    return subprocess.run(cmd, check=True, stdout=subprocess.PIPE if capture else None).stdout


def gh(*args):
    return run("gh", *args, capture=True)


def releases():
    return json.loads(gh("api", "--paginate", "--slurp", f"repos/{REPO}/releases?per_page=100"))


def stable_releases():
    return [release for page in releases() for release in page if not release["draft"] and not release["prerelease"]]


def asset_names(release):
    return {asset["name"]: asset for asset in release["assets"]}


def fetch_asset(release, filename, path):
    run("gh", "release", "download", release["tag_name"], "--repo", REPO, "--pattern", filename, "--output", str(path))


def signed_manifest(release, public_key, directory):
    manifest = directory / MANIFEST
    signature = directory / SIGNATURE
    fetch_asset(release, MANIFEST, manifest)
    fetch_asset(release, SIGNATURE, signature)
    run("openssl", "dgst", "-sha256", "-verify", str(public_key), "-signature", str(signature), str(manifest), capture=True)
    return json.loads(manifest.read_text(encoding="utf-8"))


def read_apk(path, args):
    tools = args.android_build_tools
    output = run(str(tools / "aapt"), "dump", "badging", str(path), capture=True).decode()
    app = re.search(r"package: name='([^']+)' versionCode='(\d+)' versionName='([^']+)'", output)
    if (app is None or app[1] != PACKAGE_ID or "native-code: 'arm64-v8a'" not in output.splitlines()
            or not path.name.endswith("-Release-arm64.apk")):
        raise ValueError(f"Expected an ARM64-only SVVE release APK: {path}")
    certs = run(str(tools / "apksigner"), "verify", "--print-certs", str(path), capture=True).decode()
    signing = re.findall(r"^.+certificate SHA-256 digest: (\w+)$", certs, re.MULTILINE)
    if len(signing) != 1 or ("CN=Android Debug" in certs and args.publish):
        raise ValueError("A single non-debug Android release signer is required to publish.")
    pem = run("openssl", "pkey", "-in", str(args.key), "-pubout", capture=True)
    with zipfile.ZipFile(path) as archive:
        if ("assets/bundle/qa-release-url.txt" in archive.namelist()
                or archive.read("assets/bundle/update-public.pem").strip() != pem.strip()):
            raise ValueError("The APK must contain the release verification key and use the GitHub endpoint.")
        content = json.loads(archive.read("assets/bundle/content-index.json"))
        inputs = json.loads(archive.read("assets/bundle/release-inputs.json")) if "assets/bundle/release-inputs.json" in archive.namelist() else None
        if inputs:
            for name in ("game-assemblies.zip", "smapi.zip"):
                with archive.open("assets/bundle/" + name) as stream:
                    if digest(stream) != inputs["runtime"][name]:
                        raise ValueError("Embedded runtime does not match its inventory.")
    return app[3], int(app[2]), signing[0], content, inputs


def describe(path, tag, base_url):
    with path.open("rb") as stream:
        sha = digest(stream)
    url = f"{base_url}/{urllib.parse.quote(tag, safe='')}/{urllib.parse.quote(path.name, safe='')}"
    return {"url": url, "size": path.stat().st_size, "sha256": sha}


def add_apk_patch(args, previous, app, artifacts):
    if not previous or not previous.get("inputs"):
        return  # Older launchers only know how to install a full APK.
    asset = previous["apks"]["arm64"]
    name = Path(urllib.parse.unquote(urllib.parse.urlparse(asset["url"]).path)).name
    base = args.previous_apk or ROOT / "dist" / name
    if not base.is_file() and args.publish and not args.previous_apk:
        base = args.output / "previous.apk"
        run("gh", "release", "download", asset["url"].split("/")[-2], "--repo", REPO,
            "--pattern", name, "--output", str(base))
    if not base.is_file():
        raise ValueError("Provide the previous signed APK using --previous-apk.")
    with base.open("rb") as stream:
        if digest(stream) != asset["sha256"]:
            raise ValueError("Previous APK does not match release history.")
    code = previous["versionCode"]
    patch = args.output / f"svve-apk-{app['versionCode']}-from-{code}.patch"
    create_patch(base, args.apk[0], patch)
    if base == args.output / "previous.apk" and not args.previous_apk:
        base.unlink()
    if patch.stat().st_size < app["apks"]["arm64"]["size"]:
        app["patches"] = {str(code): describe(patch, args.tag, args.base_url)}
        artifacts.append(patch)
    else:
        patch.unlink()


def runtime_update(args, previous, artifacts):
    app = previous["app"]
    embedded = app["inputs"]["runtime"]
    last = previous.get("runtime")
    game_archive(args.bundle / "game-assemblies.zip")
    hashes = runtime_hashes(args.bundle)
    if hashes == (last["hashes"] if last else embedded):
        return last
    version = last["version"] + 1 if last else 1
    package_path = args.output / f"svve-runtime-{app['versionCode']}-{version}.zip"
    with zipfile.ZipFile(package_path, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=3) as archive:
        for name in hashes:
            if name == "smapi.zip" or hashes[name] != embedded[name]:
                archive.write(args.bundle / name, name)
    artifacts.append(package_path)
    return {"version": version, "appCode": app["versionCode"], "hashes": hashes,
            "asset": describe(package_path, args.tag, args.base_url)}


def build_app(args, index, previous, old_content):
    version = args.tag.removeprefix("v")
    if not re.fullmatch(r"\d+\.\d+\.\d+", version):
        raise ValueError("Automatic APK builds require a vX.Y.Z tag.")
    code = int(os.environ.get("SVVE_VERSION_CODE", max(int(time.time()), previous.get("versionCode", 0) + 1)))
    if args.minimum_app_code is None and index["version"] > old_content.get("version", 0):
        index["minimumAppCode"] = code
    subprocess.run([str(ROOT / "tools/build-apk.sh"), "Release", "arm64"], check=True,
                   env={**os.environ, "SVVE_VERSION": version, "SVVE_VERSION_CODE": str(code),
                        "SVVE_CONTENT_VERSION": str(index["version"]), "SVVE_MIN_APP_CODE": str(index["minimumAppCode"])})
    args.apk = [(ROOT / "dist/SDV-VeryExpanded-latest.apk").resolve(strict=True)]


def prepare(args, previous_manifest, previous_indices):
    output = args.output
    if output.exists():
        raise ValueError(f"Output already exists: {output}")
    previous_app = previous_manifest["app"] if previous_manifest else None
    previous_content = previous_manifest["content"] if previous_manifest else None
    old = previous_content or {}
    minimum = args.minimum_app_code if args.minimum_app_code is not None else old.get("minimumAppCode", 1)
    version = args.content_version if args.content_version is not None else old.get("version", 1)
    index = inventory(args.bundle, version, minimum)
    if args.content_version is None and previous_content and index != previous_indices[version]:
        index["version"] += 1
    if args.auto and not args.apk and (previous_app or {}).get("inputs", {}).get("launcher") != launcher_hash():
        build_app(args, index, previous_app or {}, old)
    output.mkdir(parents=True, exist_ok=False)
    write_json(output / INDEX, index)
    with (output / INDEX).open("rb") as stream:
        index_hash = digest(stream)

    if args.apk:
        if len(args.apk) != 1:
            raise ValueError("Provide only the ARM64 APK.")
        path = args.apk[0]
        version, code, signer, embedded, inputs = read_apk(path, args)
        if embedded != index:
            raise ValueError(f"Mismatched embedded content: {path}")
        if previous_app and (code <= previous_app["versionCode"] or signer != previous_app["signer"]):
            raise ValueError("The updated APK needs the existing signature and a higher versionCode.")
        app = {"version": version, "versionCode": code, "signer": signer, "embeddedContent": index["version"],
               "apks": {"arm64": describe(path, args.tag, args.base_url)}}
        if inputs:
            app["inputs"] = inputs
    elif previous_app and "arm64" in previous_app["apks"]:
        app = {**previous_app, "apks": {"arm64": previous_app["apks"]["arm64"]}}
    else:
        raise ValueError("An ARM64 APK is required for the first release.")

    if index["minimumAppCode"] > app["versionCode"]:
        raise ValueError("The content requires a newer app than this release provides.")

    artifacts = [output / INDEX]
    runtime = None
    if args.apk:
        add_apk_patch(args, previous_app, app, artifacts)
    elif app.get("inputs"):
        if app["inputs"]["launcher"] != launcher_hash():
            raise ValueError("Launcher inputs changed. Use --auto or provide the new APK.")
        runtime = runtime_update(args, previous_manifest, artifacts)
    if previous_content and index["version"] <= previous_content["version"]:
        if index["version"] < previous_content["version"] or index != previous_indices.get(index["version"]):
            raise ValueError("Content changed. Increment --content-version.")
        content = {**previous_content, "indexSha256": index_hash}
    else:
        full = output / f"svve-content-{index['version']}.zip"
        package(args.bundle, index, None, full)
        content = {"version": index["version"], "minimumAppCode": index["minimumAppCode"],
                   "indexSha256": index_hash, "full": describe(full, args.tag, args.base_url), "deltas": {}}
        artifacts.append(full)
        sources = sorted((version for version in previous_indices if version < index["version"]), reverse=True)
        for source in sources[:HISTORY]:
            delta = output / f"svve-content-{index['version']}-from-{source}.zip"
            written, removed = package(args.bundle, index, previous_indices[source], delta)
            if delta.stat().st_size >= full.stat().st_size:
                delta.unlink()
                continue
            print(f"{source} -> {index['version']}: {written} files, {removed} removed, {delta.stat().st_size} bytes")
            content["deltas"][str(source)] = describe(delta, args.tag, args.base_url)
            artifacts.append(delta)

    payload = {"schema": 1, "packageId": PACKAGE_ID, "app": app, "content": content}
    if runtime:
        payload["runtime"] = runtime
    print(f"APK: {app['version']} | runtime: {(runtime or {}).get('version', 0)} | content: {content['version']}")
    write_json(output / MANIFEST, payload)
    run("openssl", "dgst", "-sha256", "-sign", str(args.key), "-out", str(output / SIGNATURE), str(output / MANIFEST))
    return payload, [*artifacts, output / MANIFEST, output / SIGNATURE, *args.apk]


def verify_uploaded(release, artifacts):
    remote = asset_names(release)
    for path in artifacts:
        with path.open("rb") as stream:
            expected = f"sha256:{digest(stream)}"
        asset = remote[path.name]
        if asset["size"] != path.stat().st_size or asset.get("digest") != expected:
            raise ValueError(f"Uploaded asset did not match the local file: {path.name}")


def artifact_urls(payload):
    content = payload["content"]
    app = payload["app"]
    assets = [content["full"], *content["deltas"].values(), *app["apks"].values(), *app.get("patches", {}).values()]
    if payload.get("runtime"):
        assets.append(payload["runtime"]["asset"])
    return {item["url"] for item in assets}


def prune(payload, current):
    keep = artifact_urls(payload)
    # Read latest again before deleting assets in case another release was published in the meantime.
    latest = json.loads(gh("api", f"repos/{REPO}/releases/latest"))
    if latest["id"] != current["id"]:
        raise RuntimeError("The latest release changed. No old assets were removed.")
    for release in stable_releases():
        for asset in release["assets"]:
            url = asset["browser_download_url"]
            if MANAGED_NAME.fullmatch(asset["name"]) and url not in keep:
                run("gh", "api", "--method", "DELETE", f"repos/{REPO}/releases/assets/{asset['id']}")
                print(f"Removed {release['tag_name']}/{asset['name']}")


def publish(args, payload, artifacts):
    run("gh", "release", "create", args.tag, "--repo", REPO, "--draft", "--verify-tag", "--notes-file", str(args.notes))
    run("gh", "release", "upload", args.tag, *(str(path) for path in artifacts), "--repo", REPO)
    release = next(item for page in releases() for item in page
                   if item["draft"] and item["tag_name"] == args.tag)
    verify_uploaded(release, artifacts)
    run("gh", "release", "edit", args.tag, "--repo", REPO, "--draft=false", "--latest")

    public = json.loads(gh("api", f"repos/{REPO}/releases/{release['id']}"))
    verify_and_prune(payload, public)


def verify_and_prune(payload, release):
    public_assets = artifact_urls(payload)
    public_assets.update(asset["browser_download_url"] for asset in release["assets"]
                         if asset["name"] in {MANIFEST, SIGNATURE, INDEX})
    for url in public_assets:
        request = urllib.request.Request(url, method="HEAD", headers={"User-Agent": "SVVE-Release"})
        with urllib.request.urlopen(request, timeout=30) as response:
            if response.status != 200:
                raise RuntimeError(f"Published asset unavailable: {url}")
    prune(payload, release)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("tag", nargs="?")
    parser.add_argument("--content-version", type=int)
    parser.add_argument("--auto", action="store_true", help="Build an APK only when launcher inputs change.")
    parser.add_argument("--previous-apk", type=Path)
    parser.add_argument("--minimum-app-code", type=int)
    parser.add_argument("--bundle", type=Path, default=ROOT / "build/bundle")
    parser.add_argument("--key", type=Path, default=ROOT / "signing/update-private.pem")
    parser.add_argument("--apk", type=Path, action="append", default=[])
    parser.add_argument("--output", type=Path)
    parser.add_argument("--notes", type=Path)
    parser.add_argument("--publish", action="store_true")
    parser.add_argument("--history", type=Path, action="append", default=[],
                        help="Local prepared release directories, newest first")
    parser.add_argument("--base-url", default=f"https://github.com/{REPO}/releases/download")
    sdk = Path(os.environ.get("ANDROID_SDK_ROOT", str(Path.home() / "Android/Sdk")))
    parser.add_argument("--android-build-tools", type=Path, default=sdk / "build-tools/37.0.0")
    args = parser.parse_args()
    if args.auto and not args.tag and not args.publish:
        if args.history:
            latest = args.history[0].name.removeprefix("release-")
        else:
            latest = gh("release", "view", "--repo", REPO, "--json", "tagName", "--jq", ".tagName").decode().strip()
        if not re.fullmatch(r"v\d+\.\d+\.\d+", latest):
            parser.error("Specify the next release tag explicitly.")
        prefix, patch = latest.rsplit(".", 1)
        args.tag = f"{prefix}.{int(patch) + 1}"
    if not args.tag or not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9._-]*", args.tag):
        parser.error("Use a tag with letters, numbers, periods, underscores or hyphens.")
    if args.output is None:
        args.output = ROOT / "build" / f"release-{args.tag}"
    if args.publish and (not args.notes or args.history or args.base_url != f"https://github.com/{REPO}/releases/download"):
        parser.error("Publishing requires --notes and uses GitHub release history and URLs.")

    previous_indices = {}
    with tempfile.TemporaryDirectory() as temp:
        temp = Path(temp)
        previous = None
        if args.publish or (args.auto and not args.history):
            stable = [item for item in stable_releases() if {MANIFEST, SIGNATURE, INDEX}.issubset(asset_names(item))]
            if stable:
                latest = json.loads(gh("api", f"repos/{REPO}/releases/latest"))
                if latest["id"] != stable[0]["id"]:
                    if not {MANIFEST, SIGNATURE, INDEX}.issubset(asset_names(latest)):
                        raise ValueError("The latest GitHub release is missing SVVE update metadata.")
                    stable = [latest, *(item for item in stable if item["id"] != latest["id"])]
            public_key = temp / "public.pem"
            public_key.write_bytes(run("openssl", "pkey", "-in", str(args.key), "-pubout", capture=True))
            for release in stable:
                index_path = temp / INDEX
                payload = signed_manifest(release, public_key, temp)
                if previous is None:
                    previous = payload
                content = payload["content"]
                if content["version"] not in previous_indices:
                    fetch_asset(release, INDEX, index_path)
                    with index_path.open("rb") as stream:
                        if digest(stream) != content["indexSha256"]:
                            raise ValueError(f"Unexpected content inventory for {release['tag_name']}.")
                    index = json.loads(index_path.read_text(encoding="utf-8"))
                    if index["version"] != content["version"]:
                        raise ValueError(f"Unexpected content version for {release['tag_name']}.")
                    previous_indices[index["version"]] = index
                    index_path.unlink()
                (temp / MANIFEST).unlink()
                (temp / SIGNATURE).unlink()
                if len(previous_indices) == HISTORY:
                    break
        elif args.history:
            previous = json.loads((args.history[0] / MANIFEST).read_text(encoding="utf-8"))
            for directory in args.history:
                index = json.loads((directory / INDEX).read_text(encoding="utf-8"))
                previous_indices.setdefault(index["version"], index)

        payload, artifacts = prepare(args, previous, previous_indices)
        if args.publish:
            publish(args, payload, artifacts)
        else:
            print(f"Prepared {args.tag}: " + ", ".join(path.name for path in artifacts))


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, subprocess.CalledProcessError) as error:
        sys.exit(str(error))
