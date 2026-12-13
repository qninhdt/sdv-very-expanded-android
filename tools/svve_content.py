"""Content inventories and incremental packages for SVVE."""
import hashlib
import json
import shutil
import zipfile


def write_json(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8")


def digest(stream):
    sha = hashlib.sha256()
    for block in iter(lambda: stream.read(128 * 1024), b""):
        sha.update(block)
    return sha.hexdigest()


def managed(path):
    return not (path.startswith("Mods/") and path.rsplit("/", 1)[-1].lower() in {"config.json", "smapi-config.json"})


def inventory(bundle, version, minimum_app_code):
    if version < 1 or minimum_app_code < 1:
        raise ValueError("Content version and minimum app code must be positive.")
    files = {}
    for folder, package in (("Mods", "modpack.zip"), ("i18n", "i18n.zip")):
        with zipfile.ZipFile(bundle / package) as source:
            for entry in source.infolist():
                path = f"{folder}/{entry.filename}"
                if entry.is_dir() or not managed(path):
                    continue
                with source.open(entry) as item:
                    files[path] = {"size": entry.file_size, "sha256": digest(item)}
    return {"version": version, "minimumAppCode": minimum_app_code, "files": dict(sorted(files.items()))}


def package(bundle, target, previous, output):
    old = previous["files"] if previous else {}
    selected = {path: entry for path, entry in target["files"].items() if old.get(path) != entry}
    removed = sorted(old.keys() - target["files"].keys())
    with zipfile.ZipFile(output, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=3) as result:
        metadata = target
        name = "content-index.json"
        if previous:
            name = "content-delta.json"
            metadata = {**target, "files": selected, "from": previous["version"], "removed": removed}
        result.writestr(name, json.dumps(metadata, ensure_ascii=False, separators=(",", ":")))
        for folder, filename in (("Mods", "modpack.zip"), ("i18n", "i18n.zip")):
            with zipfile.ZipFile(bundle / filename) as source:
                for entry in source.infolist():
                    path = f"{folder}/{entry.filename}"
                    if path in selected:
                        with source.open(entry) as item, result.open(path, "w") as destination:
                            shutil.copyfileobj(item, destination, 128 * 1024)
    return len(selected), len(removed)
