#!/usr/bin/env python3
"""
Centralized i18n Single-Source-of-Truth (SSOT) tool for SDV Very Expanded Android.

Commands:
  ingest      Collect default/en translations from SMAPI core, Launcher, and all mods
              into i18n/en/ (strict JSON, split by category for large mods).
              Pass --strip-legacy to remove migrated per-mod i18n/ directories.
  externalize Scan mods-content/ for safe hardcoded text in ContentPatcher Entries,
              replace with {{i18n:ext.<cat>.<slug>}}, and add source text to i18n/en/.
  verify      Validate strict JSON, zero case-insensitive duplicate keys, zero stray
              per-mod i18n/ folders, and {{i18n:...}} reference integrity.
  stats       Print summary statistics for i18n/.
"""
import argparse
import hashlib
import json
import os
import re
import shutil
import sys
import unicodedata
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
I18N_ROOT = ROOT / "i18n"
MANIFEST_PATH = I18N_ROOT / "manifest.json"
MOD_ROOTS = [ROOT / "mods-content", ROOT / "mods-prebuilt", ROOT / "mods-src"]
SMAPI_CORE_I18N = ROOT / "smapi" / "src" / "SMAPI" / "i18n"
LAUNCHER_SRC = ROOT / "launcher" / "Launcher"

DEFAULT_MANIFEST = {
    "schemaVersion": 1,
    "defaultLocale": "en",
    "locales": ["en"],
    "splitThresholdKeys": 1000,
    "sortKeys": True,
    "exceptions": {
        "directDiskI18n": [
            "aedenthorn.PredictReactionToGift",
            "Galdor.PredictReactionToGift",
            "Mizzion.PredictReactionToGift",
        ]
    },
}

TEXT_TARGETS = (
    "characters/dialogue",
    "data/events",
    "data/mail",
    "data/quests",
    "strings/",
    "data/festivals",
    "data/npcgiftastes",
    "data/npcgift",
    "data/engagementdialogue",
    "data/marriagedialogue",
    "data/movies",
    "data/specialorders",
)


def parse_smapi_json(text: str):
    """Parse SMAPI's relaxed JSON (BOM, // and /* */ comments, trailing commas, raw control chars in strings)."""
    text = text.lstrip("\ufeff")
    out = []
    i, n = 0, len(text)
    in_str = False
    while i < n:
        c = text[i]
        if in_str:
            if c == "\\" and i + 1 < n:
                out.append(c)
                out.append(text[i + 1])
                i += 2
                continue
            if c == '"':
                in_str = False
                out.append(c)
            elif c == "\n":
                out.append("\\n")
            elif c == "\r":
                out.append("\\r")
            elif c == "\t":
                out.append("\\t")
            elif ord(c) < 0x20:
                out.append(f"\\u{ord(c):04x}")
            else:
                out.append(c)
            i += 1
        else:
            if c == '"':
                in_str = True
                out.append(c)
                i += 1
            elif c == "/" and i + 1 < n and text[i + 1] == "*":
                end = text.find("*/", i + 2)
                i = n if end == -1 else end + 2
            elif c == "/" and i + 1 < n and text[i + 1] == "/":
                end = text.find("\n", i + 2)
                i = n if end == -1 else end + 1
            else:
                out.append(c)
                i += 1
    parts = re.split(r'("(?:[^"\\]|\\.)*")', "".join(out))
    # Rewrite JSON syntax between quoted strings so numbers in dialogue stay intact.
    for index in range(0, len(parts), 2):
        part = re.sub(r",\s*([}\]])", r"\1", parts[index])
        parts[index] = re.sub(r'([{,\s])(\d+)\s*:', r'\1"\2":', part)
    return json.loads("".join(parts))


def write_strict_json(path: Path, data: dict, sort_keys: bool = True):
    path.parent.mkdir(parents=True, exist_ok=True)
    if sort_keys:
        ordered = dict(sorted(data.items(), key=lambda kv: kv[0].lower()))
    else:
        ordered = data
    content = json.dumps(ordered, indent=2, ensure_ascii=False) + "\n"
    path.write_text(content, encoding="utf-8", newline="\n")


def load_manifest() -> dict:
    if MANIFEST_PATH.exists():
        return json.loads(MANIFEST_PATH.read_text(encoding="utf-8"))
    return json.loads(json.dumps(DEFAULT_MANIFEST))


def discover_mods() -> list[dict]:
    """Return list of all mods across mods-content, mods-prebuilt, mods-src."""
    mods = []
    seen = {}
    for base in MOD_ROOTS:
        if not base.exists():
            continue
        for mpath in sorted(base.rglob("manifest.json")):
            if any(p in mpath.parts for p in ("bin", "obj", ".git", "node_modules")):
                continue
            try:
                m = parse_smapi_json(mpath.read_text(encoding="utf-8-sig", errors="ignore"))
            except Exception as e:
                print(f"  [WARN] Failed to parse {mpath.relative_to(ROOT)}: {e}")
                continue
            uid = str(m.get("UniqueID", "")).strip()
            if not uid:
                continue
            key = uid.lower()
            if key in seen:
                # mods-src overrides mods-prebuilt if ever duplicated
                continue
            entry = {
                "uid": uid,
                "name": str(m.get("Name", uid)),
                "dir": mpath.parent,
                "root": base.name,
            }
            seen[key] = entry
            mods.append(entry)
    return mods


def classify_key(key: str, value: str) -> str:
    """Classify a translation key into a semantic category file for large mods."""
    kl = key.lower()
    vl = value.lower() if isinstance(value, str) else ""

    # 1. Config / UI
    if any(
        kl.startswith(p)
        for p in (
            "config.", "gmcm.", "ui.", "menu.", "hud.", "option.", "setting.",
            "button.", "tooltip.", "label.", "section.", "page.", "tab.",
        )
    ) or ".config." in kl or kl.endswith((".name", ".desc", ".tooltip")) and "config" in kl:
        return "config-ui"

    # 2. Events / Cutscenes
    if any(t in kl for t in ("event", "cutscene", "heartevent")) or any(
        cmd in vl for cmd in ("/speak ", "/emote ", "/pause ", "/skippable", "/move ", "/end")
    ):
        return "events"

    # 3. Festivals / Movies
    if any(
        t in kl
        for t in (
            "festival", "luau", "eggfest", "flower", "jelly", "fair", "spirit",
            "winterstar", "nightmarket", "movie", "ember", "gathering", "icefest",
        )
    ):
        return "festivals"

    # 4. Quests / Mail / Special Orders / Books
    if any(
        t in kl
        for t in ("quest", "mail", "letter", "specialorder", "order.", "handbook", "book.", "note.")
    ):
        return "quests-mail"

    # 5. Dialogue / Gift tastes / Marriage / Engagement
    if any(
        t in kl
        for t in (
            "dialogue", "dialog", "marriage", "engagement", "gift", "disposition",
            "rainy", "spouse", "intro", "chat", "talk", "greeting", "accept", "reject",
        )
    ) or any(cmd in value for cmd in ("#$e#", "#$b#", "$h", "$s", "$u", "$l", "$a", "$q ", "$r ")):
        return "dialogue"

    # 6. Items / Objects / Crops / Locations / NPCs / Shops
    if any(
        t in kl
        for t in (
            "object", "item", "crop", "seed", "fish", "recipe", "weapon", "hat",
            "shirt", "boot", "furniture", "location", "map", "shop", "building",
            "animal", "npc", "power", "achievement", "bundle", "craft", "cook",
            "tool", "trinket", "ring", "monster", "buff", "display",
        )
    ):
        return "items-locations"

    return "misc"


def read_mod_default_i18n(mod_dir: Path) -> tuple[dict[str, str], dict[str, dict[str, str]]]:
    """
    Read default translations from <mod_dir>/i18n/.
    Returns (flat_dict, per_subfile_dict).
    per_subfile_dict is non-empty when the mod uses i18n/default/*.json subfolders.
    """
    i18n_dir = mod_dir / "i18n"
    if not i18n_dir.is_dir():
        return {}, {}

    # Check top-level default.json (case-insensitive)
    for f in sorted(i18n_dir.iterdir()):
        if f.is_file() and f.name.lower() == "default.json":
            data = parse_smapi_json(f.read_text(encoding="utf-8-sig", errors="ignore"))
            if isinstance(data, dict):
                return _dedup_ci({str(k): str(v) for k, v in data.items() if v is not None}), {}

    # Check subfolder default/*.json or Default/*.json
    for d in sorted(i18n_dir.iterdir()):
        if d.is_dir() and d.name.lower() == "default":
            combined = {}
            subfiles = {}
            seen_ci = set()
            for jf in sorted(d.glob("*.json"), key=lambda p: p.name.lower()):
                data = parse_smapi_json(jf.read_text(encoding="utf-8-sig", errors="ignore"))
                if not isinstance(data, dict):
                    continue
                slug = re.sub(r"[^a-z0-9]+", "-", jf.stem.lower()).strip("-") or "misc"
                clean_sub = {}
                for k, v in data.items():
                    if v is None:
                        continue
                    ks, vs = str(k), str(v)
                    if ks.lower() in seen_ci:
                        continue
                    seen_ci.add(ks.lower())
                    clean_sub[ks] = vs
                    combined[ks] = vs
                if clean_sub:
                    subfiles[slug] = clean_sub
            return combined, subfiles

    return {}, {}


def _dedup_ci(d: dict[str, str]) -> dict[str, str]:
    out = {}
    seen = set()
    for k, v in d.items():
        kl = k.lower()
        if kl not in seen:
            seen.add(kl)
            out[k] = v
    return out


def write_mod_i18n(locale_mods_dir: Path, uid: str, flat: dict[str, str], subfiles: dict[str, dict[str, str]], threshold: int):
    """Write a mod's translations either as <uid>.json or <uid>/*.json."""
    single_file = locale_mods_dir / f"{uid}.json"
    split_dir = locale_mods_dir / uid

    # Clean old output for this mod before writing
    if single_file.exists():
        single_file.unlink()
    if split_dir.exists():
        shutil.rmtree(split_dir)

    if not flat:
        return

    if len(flat) < threshold:
        write_strict_json(single_file, flat)
        return

    # Large mod: if upstream already split nicely (multiple files, each reasonably sized), preserve & split oversized ones
    buckets: dict[str, dict[str, str]] = defaultdict(dict)
    if len(subfiles) >= 3 and max(len(v) for v in subfiles.values()) < 8000:
        for slug, data in subfiles.items():
            buckets[slug].update(data)
    else:
        for k, v in flat.items():
            cat = classify_key(k, v)
            buckets[cat][k] = v

    for cat, data in sorted(buckets.items()):
        if data:
            write_strict_json(split_dir / f"{cat}.json", data)


def load_central_mod_keys(locale_mods_dir: Path, uid: str) -> dict[str, str]:
    """Load existing central keys for a mod (either single file or split dir)."""
    single = locale_mods_dir / f"{uid}.json"
    if single.is_file():
        return json.loads(single.read_text(encoding="utf-8"))
    split_dir = locale_mods_dir / uid
    if split_dir.is_dir():
        out = {}
        for jf in sorted(split_dir.glob("*.json")):
            out.update(json.loads(jf.read_text(encoding="utf-8")))
        return out
    return {}


def extract_launcher_en_keys() -> dict[str, str]:
    """Extract all L10nTool.T("...") call-site strings from launcher/Launcher/**/*.cs."""
    keys = {}
    if not LAUNCHER_SRC.exists():
        return keys
    pattern = re.compile(r'L10nTool\.T\(\s*"((?:[^"\\]|\\.)*)"\s*\)')
    for cs in sorted(LAUNCHER_SRC.rglob("*.cs")):
        if any(p in cs.parts for p in ("bin", "obj", ".git")) or cs.name == "L10nTool.cs":
            continue
        text = cs.read_text(encoding="utf-8", errors="ignore")
        for m in pattern.finditer(text):
            raw = m.group(1)
            val = raw.encode("ascii", "backslashreplace").decode("unicode_escape")
            keys[val] = val
    return keys


def cmd_ingest(args):
    manifest = load_manifest()
    threshold = int(manifest.get("splitThresholdKeys", 1000))
    en_dir = I18N_ROOT / "en"
    en_mods_dir = en_dir / "mods"
    en_mods_dir.mkdir(parents=True, exist_ok=True)

    # Detect actual UniqueID of PredictReactionToGift to keep exact exception list
    mods = discover_mods()
    direct_disk = set(x.lower() for x in manifest.get("exceptions", {}).get("directDiskI18n", []))
    for m in mods:
        if "predictreactiontogift" in m["uid"].lower() or "predictreactiontogift" in m["dir"].name.lower():
            direct_disk.add(m["uid"].lower())
            if m["uid"] not in manifest.setdefault("exceptions", {}).setdefault("directDiskI18n", []):
                manifest["exceptions"]["directDiskI18n"].append(m["uid"])

    # Clean canonical list of directDiskI18n to only mods that exist
    existing_uids = {m["uid"].lower(): m["uid"] for m in mods}
    manifest["exceptions"]["directDiskI18n"] = sorted(
        existing_uids[u] for u in direct_disk if u in existing_uids
    )
    write_strict_json(MANIFEST_PATH, manifest, sort_keys=False)

    # 1. SMAPI core
    smapi_default = SMAPI_CORE_I18N / "default.json"
    if smapi_default.exists():
        smapi_data = parse_smapi_json(smapi_default.read_text(encoding="utf-8-sig"))
        smapi_clean = _dedup_ci({str(k): str(v) for k, v in smapi_data.items() if v is not None})
        write_strict_json(en_dir / "_smapi.json", smapi_clean)
        print(f"  [_smapi]    {len(smapi_clean):6d} keys -> i18n/en/_smapi.json")

    # 2. Launcher
    launcher_keys = extract_launcher_en_keys()
    # Merge with any existing _launcher.json so manual keys aren't lost
    launcher_path = en_dir / "_launcher.json"
    if launcher_path.exists():
        existing_l = json.loads(launcher_path.read_text(encoding="utf-8"))
        existing_l.update(launcher_keys)
        launcher_keys = existing_l
    write_strict_json(launcher_path, launcher_keys)
    print(f"  [_launcher] {len(launcher_keys):6d} keys -> i18n/en/_launcher.json")

    # 3. Mods
    migrated = 0
    total_keys = 0
    stripped = 0
    for m in mods:
        uid = m["uid"]
        flat, subfiles = read_mod_default_i18n(m["dir"])
        if flat:
            # Merge with any already-externalized ext.* keys in central i18n/en/mods/
            existing_central = load_central_mod_keys(en_mods_dir, uid)
            for ek, ev in existing_central.items():
                if ek.startswith("ext.") and ek.lower() not in {k.lower() for k in flat}:
                    flat[ek] = ev
            write_mod_i18n(en_mods_dir, uid, flat, subfiles, threshold)
            migrated += 1
            total_keys += len(flat)

        if args.strip_legacy:
            legacy_i18n = m["dir"] / "i18n"
            if legacy_i18n.is_dir():
                if uid.lower() in direct_disk:
                    # Exception mod reads disk directly: strip non-default locales only
                    for item in list(legacy_i18n.iterdir()):
                        if item.name.lower() != "default.json":
                            if item.is_dir():
                                shutil.rmtree(item)
                            else:
                                item.unlink()
                    print(f"  [exception] kept default.json on disk for {uid} (stripped other locales)")
                else:
                    shutil.rmtree(legacy_i18n)
                    stripped += 1

    print(f"\nIngest complete: {migrated} mods migrated ({total_keys:,} keys into i18n/en/mods/).")
    if args.strip_legacy:
        print(f"Stripped {stripped} legacy per-mod i18n/ directories.")


USER_TEXT_FIELD_KEYS = {
    "displayname",
    "description",
    "title",
    "text",
    "message",
    "closedmessage",
    "lockedmessage",
    "shopdialog",
    "greeting",
    "intro",
    "tooltip",
    "header",
    "body",
}


def _should_externalize_value(val: str, allow_cp_tokens: bool = False) -> bool:
    """Return True if a CP string is safe, user-facing hardcoded text to externalize."""
    if not isinstance(val, str):
        return False
    s = val.strip()
    if len(s) < 3:
        return False
    # Already localized
    if "{{i18n:" in s or "[LocalizedText" in s:
        return False
    if "{{" in s and "}}" in s:
        if not allow_cp_tokens:
            return False
        # Only allow simple tokens without pipes or nested braces so {{i18n:k | p0={{Tok}}}} is 100% valid
        tokens = re.findall(r"\{\{([^{}]+)\}\}", s)
        if not tokens or any("|" in t for t in tokens):
            return False
        # Ensure there is real English text outside the tokens
        stripped = re.sub(r"\{\{[^{}]+\}\}", "", s).strip()
        if not re.search(r"[A-Za-z]{2,}", stripped):
            return False
    else:
        # Must contain at least one English word (2+ ASCII letters)
        if not re.search(r"[A-Za-z]{2,}", s):
            return False
    # Skip pure asset paths / technical IDs without spaces
    if " " not in s and ("/" in s or "\\" in s or "_" in s or "." in s):
        return False
    return True


def _build_i18n_replacement(i18n_key: str, original_val: str) -> tuple[str, str]:
    """
    Convert original_val into (i18n_source_value, cp_token_expr).
    If original_val contains simple CP tokens like {{PlayerName}}, parameterizes them:
      i18n_source_value = "Hello {{p0}}!"
      cp_token_expr     = "{{i18n:<key> | p0={{PlayerName}}}}"
    """
    if "{{" not in original_val:
        return original_val, f"{{{{i18n:{i18n_key}}}}}"

    params = []
    seen = {}

    def repl(m):
        tok_expr = m.group(0)
        if tok_expr not in seen:
            pname = f"p{len(params)}"
            seen[tok_expr] = pname
            params.append((pname, tok_expr))
        return f"{{{{{seen[tok_expr]}}}}}"

    source_val = re.sub(r"\{\{[^{}]+\}\}", repl, original_val)
    arg_str = " | ".join(f"{pname}={tok}" for pname, tok in params)
    return source_val, f"{{{{i18n:{i18n_key} | {arg_str}}}}}"


def _slugify(text: str, max_len: int = 36) -> str:
    s = re.sub(r"[^a-zA-Z0-9]+", "-", text).strip("-").lower()
    return s[:max_len].strip("-") or "str"


def _make_unique_key(prefix: str, seed: str, existing_ci: set[str]) -> str:
    h = hashlib.sha1(seed.encode("utf-8")).hexdigest()[:6]
    key = f"{prefix}.{h}"
    while key.lower() in existing_ci:
        h = hashlib.sha1((h + "x").encode("utf-8")).hexdigest()[:6]
        key = f"{prefix}.{h}"
    existing_ci.add(key.lower())
    return key


def _externalize_nested_fields(
    obj,
    rel_file: str,
    target: str,
    entry_key: str,
    existing_ci: set[str],
    new_keys: dict[str, str],
    path_parts: list[str],
) -> int:
    count = 0
    if isinstance(obj, dict):
        for k, v in list(obj.items()):
            kl = str(k).lower()
            if kl in USER_TEXT_FIELD_KEYS and _should_externalize_value(v, allow_cp_tokens=True):
                # Skip single-word internal IDs on MEEP SpawnData or similar technical targets
                if "spawn" in target.lower() and " " not in v.strip():
                    continue
                target_slug = _slugify(target.split("/")[-1], 20)
                ek_slug = _slugify(entry_key, 20)
                fk_slug = _slugify(str(k), 16)
                seed = f"{rel_file}|{target}|{entry_key}|{'.'.join(path_parts)}|{k}"
                i18n_key = _make_unique_key(f"ext.field.{target_slug}.{ek_slug}.{fk_slug}", seed, existing_ci)
                src_val, cp_expr = _build_i18n_replacement(i18n_key, v)
                new_keys[i18n_key] = src_val
                obj[k] = cp_expr
                count += 1
            elif isinstance(v, (dict, list)):
                count += _externalize_nested_fields(v, rel_file, target, entry_key, existing_ci, new_keys, path_parts + [str(k)])
    elif isinstance(obj, list):
        for idx, item in enumerate(obj):
            if isinstance(item, (dict, list)):
                count += _externalize_nested_fields(item, rel_file, target, entry_key, existing_ci, new_keys, path_parts + [str(idx)])
    return count


def cmd_externalize(args):
    """Externalize hardcoded English strings in mods-content/ (Entries, nested fields, Fields patches, ConfigSchema)."""
    manifest = load_manifest()
    threshold = int(manifest.get("splitThresholdKeys", 1000))
    en_mods_dir = I18N_ROOT / "en" / "mods"
    en_mods_dir.mkdir(parents=True, exist_ok=True)

    mods = [m for m in discover_mods() if m["root"] == "mods-content"]
    totals = defaultdict(int)
    touched_mods = 0

    for m in mods:
        uid = m["uid"]
        mdir = m["dir"]
        existing = load_central_mod_keys(en_mods_dir, uid)
        existing_ci = {k.lower() for k in existing}
        new_keys: dict[str, str] = {}
        mod_counts = defaultdict(int)

        for jp in sorted(mdir.rglob("*.json")):
            if "i18n" in jp.parts or jp.name in ("manifest.json", "config.json"):
                continue
            raw_text = jp.read_text(encoding="utf-8-sig", errors="ignore")
            try:
                data = parse_smapi_json(raw_text)
            except Exception:
                continue
            if not isinstance(data, dict):
                continue

            rel_file = str(jp.relative_to(mdir))
            file_changed = False

            # 1. ConfigSchema -> official ContentPatcher GMCM i18n keys (no JSON rewrite needed!)
            cs = data.get("ConfigSchema")
            if isinstance(cs, dict):
                for cname, cdef in cs.items():
                    if not isinstance(cdef, dict):
                        continue
                    k_name = f"config.{cname}.name"
                    if k_name.lower() not in existing_ci:
                        existing_ci.add(k_name.lower())
                        new_keys[k_name] = str(cname)
                        mod_counts["config"] += 1
                    desc = cdef.get("Description")
                    if isinstance(desc, str) and desc.strip():
                        k_desc = f"config.{cname}.description"
                        if k_desc.lower() not in existing_ci:
                            existing_ci.add(k_desc.lower())
                            new_keys[k_desc] = desc
                            mod_counts["config"] += 1
                    sec = cdef.get("Section")
                    if isinstance(sec, str) and sec.strip():
                        k_sec = f"config.section.{sec}.name"
                        if k_sec.lower() not in existing_ci:
                            existing_ci.add(k_sec.lower())
                            new_keys[k_sec] = sec
                            mod_counts["config"] += 1

            changes = data.get("Changes")
            if not isinstance(changes, list):
                continue

            for ch in changes:
                if not isinstance(ch, dict):
                    continue
                when = ch.get("When") or ch.get("when")
                if isinstance(when, dict) and str(when.get("Language", "")).lower() == "vi":
                    continue
                target = str(ch.get("Target", ""))
                tl = target.lower()
                is_text_target = any(t in tl for t in TEXT_TARGETS)

                # 2. Entries (flat text targets + nested user-facing fields on any target)
                entries = ch.get("Entries")
                if isinstance(entries, dict):
                    if is_text_target:
                        if "events" in tl:
                            cat = "event"
                        elif "dialogue" in tl or "gift" in tl:
                            cat = "dialogue"
                        elif "mail" in tl:
                            cat = "mail"
                        elif "quest" in tl or "specialorders" in tl:
                            cat = "quest"
                        elif "festival" in tl or "movie" in tl:
                            cat = "festival"
                        else:
                            cat = "string"
                        target_slug = _slugify(target.split("/")[-1], 24)

                        for ek, ev in list(entries.items()):
                            if isinstance(ev, str):
                                if not _should_externalize_value(ev, allow_cp_tokens=True):
                                    continue
                                if cat == "event" and "speak " not in ev and "message " not in ev and "question " not in ev:
                                    continue
                                seed = f"{rel_file}|{target}|{ek}"
                                i18n_key = _make_unique_key(f"ext.{cat}.{target_slug}.{_slugify(str(ek), 24)}", seed, existing_ci)
                                src_val, cp_expr = _build_i18n_replacement(i18n_key, ev)
                                new_keys[i18n_key] = src_val
                                entries[ek] = cp_expr
                                file_changed = True
                                mod_counts["entries"] += 1
                            elif isinstance(ev, (dict, list)):
                                n = _externalize_nested_fields(ev, rel_file, target, str(ek), existing_ci, new_keys, [])
                                if n > 0:
                                    file_changed = True
                                    mod_counts["nested"] += n
                    else:
                        # Non-text target (e.g. Data/Objects, Data/Locations, Data/FarmAnimals, Data/Shops): check nested user-facing fields
                        for ek, ev in list(entries.items()):
                            if isinstance(ev, (dict, list)):
                                n = _externalize_nested_fields(ev, rel_file, target, str(ek), existing_ci, new_keys, [])
                                if n > 0:
                                    file_changed = True
                                    mod_counts["nested"] += n

                # 3. EditData Fields patches (user-facing field names OR text-target numeric fields like Data/Quests)
                fields = ch.get("Fields")
                if isinstance(fields, dict):
                    target_slug = _slugify(target.split("/")[-1], 20)
                    for fk, fv in list(fields.items()):
                        if not isinstance(fv, dict):
                            continue
                        for subk, subv in list(fv.items()):
                            skl = str(subk).lower()
                            is_user_field = (skl in USER_TEXT_FIELD_KEYS) or (is_text_target and str(subk).isdigit())
                            if not is_user_field:
                                continue
                            if not _should_externalize_value(subv, allow_cp_tokens=True):
                                continue
                            # Skip quest objective item IDs like "Pam 350"
                            if "quests" in tl and str(subk) == "4":
                                continue
                            seed = f"{rel_file}|{target}|fields|{fk}|{subk}"
                            i18n_key = _make_unique_key(
                                f"ext.patch.{target_slug}.{_slugify(str(fk), 18)}.{_slugify(str(subk), 12)}",
                                seed,
                                existing_ci,
                            )
                            src_val, cp_expr = _build_i18n_replacement(i18n_key, subv)
                            new_keys[i18n_key] = src_val
                            fv[subk] = cp_expr
                            file_changed = True
                            mod_counts["fields"] += 1

            if file_changed and not args.dry_run:
                write_strict_json(jp, data, sort_keys=False)

        mod_total = sum(mod_counts.values())
        if mod_total > 0:
            touched_mods += 1
            for k, v in mod_counts.items():
                totals[k] += v
            detail = ", ".join(f"{k}={v}" for k, v in sorted(mod_counts.items()))
            print(f"  [externalize] {uid:45s}: +{mod_total:4d} ({detail})")
            if not args.dry_run:
                merged = dict(existing)
                merged.update(new_keys)
                split_dir = en_mods_dir / uid
                if split_dir.is_dir():
                    for k, v in new_keys.items():
                        cat_file = split_dir / f"{classify_key(k, v)}.json"
                        cur = json.loads(cat_file.read_text(encoding="utf-8")) if cat_file.exists() else {}
                        cur[k] = v
                        write_strict_json(cat_file, cur)
                else:
                    write_mod_i18n(en_mods_dir, uid, merged, {}, threshold)

    mode = "(DRY RUN) " if args.dry_run else ""
    grand = sum(totals.values())
    detail_all = ", ".join(f"{k}={v}" for k, v in sorted(totals.items()))
    print(f"\n{mode}Externalize complete: +{grand} keys across {touched_mods} content mods ({detail_all}).")


def _extract_tokens(val: str) -> set[str]:
    return set(re.findall(r"\{\{[^}]+\}\}|\{\d+\}", val))


def cmd_verify(args):
    errors = []
    warnings = []

    if not MANIFEST_PATH.exists():
        sys.exit("ERROR: i18n/manifest.json not found. Run 'python3 tools/i18n.py ingest' first.")

    manifest = load_manifest()
    locales = manifest.get("locales", ["en"])
    default_locale = manifest.get("defaultLocale", "en")
    direct_disk = {x.lower() for x in manifest.get("exceptions", {}).get("directDiskI18n", [])}

    # 1. Validate strict JSON + case-insensitive uniqueness per locale/mod
    locale_data: dict[str, dict[str, dict[str, str]]] = {}  # locale -> target -> {key_lower: (orig_key, val)}
    for loc in locales:
        loc_dir = I18N_ROOT / loc
        if not loc_dir.is_dir():
            errors.append(f"Missing locale directory: i18n/{loc}/")
            continue
        locale_data[loc] = {}

        # Core files
        for core in ("_launcher.json", "_smapi.json"):
            cf = loc_dir / core
            if not cf.exists():
                errors.append(f"Missing core i18n file: i18n/{loc}/{core}")
                continue
            try:
                raw = json.loads(cf.read_text(encoding="utf-8"))
                if not isinstance(raw, dict) or not all(isinstance(k, str) and isinstance(v, str) for k, v in raw.items()):
                    errors.append(f"Invalid flat string map in i18n/{loc}/{core}")
                    continue
                seen = {}
                for k, v in raw.items():
                    kl = k.lower()
                    if kl in seen:
                        errors.append(f"Duplicate CI key '{k}' in i18n/{loc}/{core}")
                    if loc == "vi" and v != unicodedata.normalize("NFC", v):
                        errors.append(f"Non-NFC Unicode string for '{k}' in i18n/{loc}/{core}")
                    seen[kl] = (k, v)
                locale_data[loc][core] = seen
            except Exception as e:
                errors.append(f"Strict JSON parse error in i18n/{loc}/{core}: {e}")

        # Mod files
        mods_dir = loc_dir / "mods"
        if not mods_dir.is_dir():
            errors.append(f"Missing mods directory: i18n/{loc}/mods/")
            continue

        seen_mods_ci = {}
        for item in sorted(mods_dir.iterdir()):
            if item.is_file() and item.suffix == ".json":
                uid = item.stem
                files = [item]
            elif item.is_dir():
                uid = item.name
                files = sorted(item.glob("*.json"))
            else:
                continue

            ul = uid.lower()
            if ul in seen_mods_ci:
                errors.append(f"Duplicate mod i18n entry for '{uid}' in i18n/{loc}/mods/ (both file and dir)")
                continue
            seen_mods_ci[ul] = uid

            mod_keys = {}
            for jf in files:
                try:
                    raw = json.loads(jf.read_text(encoding="utf-8"))
                    if not isinstance(raw, dict) or not all(isinstance(k, str) and isinstance(v, str) for k, v in raw.items()):
                        errors.append(f"Invalid flat string map in {jf.relative_to(ROOT)}")
                        continue
                    for k, v in raw.items():
                        kl = k.lower()
                        if kl in mod_keys:
                            errors.append(f"Duplicate CI key '{k}' in {jf.relative_to(ROOT)}")
                        if loc == "vi" and v != unicodedata.normalize("NFC", v):
                            errors.append(f"Non-NFC Unicode string for '{k}' in {jf.relative_to(ROOT)}")
                        mod_keys[kl] = (k, v)
                except Exception as e:
                    errors.append(f"Strict JSON parse error in {jf.relative_to(ROOT)}: {e}")
            locale_data[loc][ul] = mod_keys

    # 2. Check no stray per-mod i18n/ directories remain (including nested assets/i18n)
    mods = discover_mods()
    for m in mods:
        uid = m["uid"]
        if uid.lower() in direct_disk:
            continue
        for legacy in m["dir"].rglob("i18n"):
            if legacy.is_dir() and not any(p in legacy.parts for p in ("bin", "obj", ".git")):
                errors.append(f"Stray legacy i18n/ folder in {legacy.relative_to(ROOT)} (UniqueID={uid})")

    # 3. Check {{i18n:...}} references in mods-content/ resolve against default locale
    default_map = locale_data.get(default_locale, {})
    i18n_ref_re = re.compile(r"\{\{i18n:([^}|]+?)(?:\|[^}]*)?\}\}")
    missing_refs = 0
    for m in mods:
        if m["root"] != "mods-content":
            continue
        ul = m["uid"].lower()
        mod_keys = default_map.get(ul, {})
        for jp in m["dir"].rglob("*.json"):
            if "i18n" in jp.parts or jp.name in ("manifest.json", "config.json"):
                continue
            txt = jp.read_text(encoding="utf-8-sig", errors="ignore")
            for match in i18n_ref_re.finditer(txt):
                ref = match.group(1).strip()
                # Skip dynamic key references containing nested {{tokens}}
                if "{{" in ref or "}}" in ref:
                    continue
                if ref.lower() not in mod_keys:
                    missing_refs += 1
                    if missing_refs <= 25:
                        warnings.append(f"Unresolved {{{{i18n:{ref}}}}} in {jp.relative_to(ROOT)} (mod {m['uid']})")

    # 3b. Check all L10nTool.T("...") call-sites in launcher exist in _launcher.json
    launcher_map = default_map.get("_launcher.json", {})
    for lk in sorted(extract_launcher_en_keys()):
        if lk.lower() not in launcher_map:
            errors.append(f"Missing Launcher key in i18n/{default_locale}/_launcher.json: {lk!r}")

    # 3c. Check zero remaining externalizable hardcoded strings in mods-content/
    remaining_hc = 0
    for m in mods:
        if m["root"] != "mods-content":
            continue
        mod_keys = default_map.get(m["uid"].lower(), {})
        for jp in m["dir"].rglob("*.json"):
            if "i18n" in jp.parts or jp.name in ("manifest.json", "config.json"):
                continue
            try:
                data = parse_smapi_json(jp.read_text(encoding="utf-8-sig", errors="ignore"))
            except Exception:
                continue
            if not isinstance(data, dict):
                continue
            cs = data.get("ConfigSchema")
            if isinstance(cs, dict):
                for cname, cdef in cs.items():
                    if isinstance(cdef, dict) and isinstance(cdef.get("Description"), str) and cdef["Description"].strip():
                        if f"config.{cname}.description".lower() not in mod_keys:
                            remaining_hc += 1
            changes = data.get("Changes")
            if not isinstance(changes, list):
                continue
            for ch in changes:
                if not isinstance(ch, dict):
                    continue
                when = ch.get("When") or ch.get("when")
                if isinstance(when, dict) and str(when.get("Language", "")).lower() == "vi":
                    continue
                target = str(ch.get("Target", ""))
                tl = target.lower()
                is_text_target = any(t in tl for t in TEXT_TARGETS)
                entries = ch.get("Entries")
                if isinstance(entries, dict) and is_text_target:
                    for ek, ev in entries.items():
                        if isinstance(ev, str) and _should_externalize_value(ev, allow_cp_tokens=True):
                            if "events" in tl and "speak " not in ev and "message " not in ev and "question " not in ev:
                                continue
                            remaining_hc += 1
    if remaining_hc > 0:
        errors.append(f"Found {remaining_hc} un-externalized hardcoded strings in mods-content/. Run 'python3 tools/i18n.py externalize'.")

    # 4. Cross-locale parity (for Phase 2 when vi is added)
    for loc in locales:
        if loc == default_locale or loc not in locale_data:
            continue
        for target, en_keys in default_map.items():
            loc_keys = locale_data[loc].get(target, {})
            orphans = set(loc_keys.keys()) - set(en_keys.keys())
            if orphans:
                errors.append(f"[{loc}] {len(orphans)} orphan keys in {target} not present in {default_locale}")
            for kl, (orig_k, loc_val) in loc_keys.items():
                if kl in en_keys:
                    en_toks = _extract_tokens(en_keys[kl][1])
                    loc_toks = _extract_tokens(loc_val)
                    if en_toks != loc_toks:
                        errors.append(f"[{loc}] Token mismatch in {target}:{orig_k}: expected {sorted(en_toks)}, got {sorted(loc_toks)}")

    # Report
    if warnings:
        print(f"i18n verify warnings ({len(warnings)}, total unresolved refs={missing_refs}):")
        for w in warnings[:15]:
            print(f"  [WARN] {w}")
        if len(warnings) > 15:
            print(f"  ... and {len(warnings) - 15} more warnings")

    if errors:
        print(f"i18n verify FAILED with {len(errors)} error(s):")
        for e in errors[:30]:
            print(f"  [ERR] {e}")
        sys.exit(1)

    en_total_mods = sum(1 for k in default_map if not k.startswith("_"))
    en_total_keys = sum(len(v) for v in default_map.values())
    print(f"i18n verify OK: locales={locales}, {en_total_mods} mods + 2 core files, {en_total_keys:,} canonical keys, 0 errors.")


def cmd_stats(args):
    manifest = load_manifest()
    locales = manifest.get("locales", ["en"])
    for loc in locales:
        loc_dir = I18N_ROOT / loc
        if not loc_dir.is_dir():
            continue
        total_files = 0
        total_bytes = 0
        total_keys = 0
        split_mods = 0
        single_mods = 0
        top = []

        for core in ("_launcher.json", "_smapi.json"):
            cf = loc_dir / core
            if cf.exists():
                d = json.loads(cf.read_text(encoding="utf-8"))
                total_files += 1
                total_bytes += cf.stat().st_size
                total_keys += len(d)
                top.append((len(d), core, 1))

        mods_dir = loc_dir / "mods"
        if mods_dir.is_dir():
            for item in sorted(mods_dir.iterdir()):
                if item.is_file() and item.suffix == ".json":
                    d = json.loads(item.read_text(encoding="utf-8"))
                    single_mods += 1
                    total_files += 1
                    total_bytes += item.stat().st_size
                    total_keys += len(d)
                    top.append((len(d), item.stem, 1))
                elif item.is_dir():
                    split_mods += 1
                    m_keys = 0
                    m_files = 0
                    for jf in sorted(item.glob("*.json")):
                        d = json.loads(jf.read_text(encoding="utf-8"))
                        m_keys += len(d)
                        m_files += 1
                        total_files += 1
                        total_bytes += jf.stat().st_size
                    total_keys += m_keys
                    top.append((m_keys, item.name, m_files))

        top.sort(reverse=True)
        print(f"=== Locale '{loc}' ===")
        print(f"  Mods: {single_mods} single-file + {split_mods} split-dir = {single_mods + split_mods} mods")
        print(f"  Files: {total_files} JSON files | Size: {total_bytes/1024/1024:.2f} MB | Total keys: {total_keys:,}")
        print("  Top 12 by key count:")
        for k, name, fc in top[:12]:
            print(f"    {k:6d} keys ({fc:2d} file{'s' if fc > 1 else ' '}) | {name}")


def _forgiving_load_vi(path: Path) -> tuple[dict[str, str], str | None]:
    """Load a community SMAPI JSON file; fallback to line parser if unescaped quotes exist."""
    txt = path.read_text(encoding="utf-8-sig", errors="replace")
    try:
        data = parse_smapi_json(txt)
        if isinstance(data, dict):
            return {k: v for k, v in data.items() if isinstance(v, str)}, None
    except Exception as e:
        err = str(e)
    d: dict[str, str] = {}
    for line in txt.splitlines():
        m = re.match(r'^\s*"([^"]+)"\s*:\s*"(.*)"\s*,?\s*(?://.*)?$', line)
        if m:
            d[m.group(1)] = m.group(2).replace(r'\"', '"').replace(r'\n', '\n').replace(r'\t', '\t')
    return d, err


def _load_locale_mod_files(locale: str, uid: str) -> list[tuple[Path, dict[str, str]]]:
    mods_dir = I18N_ROOT / locale / "mods"
    sdir = mods_dir / uid
    if sdir.is_dir():
        return [(f, json.loads(f.read_text(encoding="utf-8"))) for f in sorted(sdir.glob("*.json"))]
    sf = mods_dir / f"{uid}.json"
    if sf.exists():
        return [(sf, json.loads(sf.read_text(encoding="utf-8")))]
    return []


def cmd_import_pack(args):
    """Import Vietnamese translations from community JSON file(s) into i18n/vi/mods/<UniqueID>."""
    uid = args.mod
    en_files = _load_locale_mod_files("en", uid)
    if not en_files:
        sys.exit(f"ERROR: Mod '{uid}' not found in i18n/en/mods/")

    src_paths: list[Path] = []
    for sp in args.src:
        p = Path(sp)
        if p.is_dir():
            src_paths.extend(sorted(p.glob("*.json")))
        elif p.is_file():
            src_paths.append(p)
        else:
            sys.exit(f"ERROR: Source path not found: {sp}")

    src_map: dict[str, str] = {}
    parse_notes = []
    for sp in src_paths:
        d, err = _forgiving_load_vi(sp)
        for k, v in d.items():
            src_map[k.lower()] = v
        if err:
            parse_notes.append(f"{sp.name} (auto-recovered from JSON error: {err[:80]})")

    vi_mods_dir = I18N_ROOT / "vi" / "mods"
    vi_mods_dir.mkdir(parents=True, exist_ok=True)
    is_split = (I18N_ROOT / "en" / "mods" / uid).is_dir()

    matched = 0
    missing = 0
    unchanged = 0
    tok_fixed = 0
    total_en = 0

    for en_path, en_dict in en_files:
        vi_path = (vi_mods_dir / uid / en_path.name) if is_split else (vi_mods_dir / f"{uid}.json")
        existing_vi = json.loads(vi_path.read_text(encoding="utf-8")) if vi_path.exists() else {}
        out_dict: dict[str, str] = {}
        for k, en_val in en_dict.items():
            total_en += 1
            kl = k.lower()
            if kl in src_map:
                vi_val = src_map[kl]
                if _extract_tokens(en_val) != _extract_tokens(vi_val):
                    tok_fixed += 1
                    # Keep existing valid translation if present, else skip importing broken-token value
                    if k in existing_vi and _extract_tokens(en_val) == _extract_tokens(existing_vi[k]):
                        out_dict[k] = existing_vi[k]
                    continue
                out_dict[k] = vi_val
                matched += 1
                if vi_val.strip() == en_val.strip() and len(en_val.strip()) > 4:
                    unchanged += 1
            elif k in existing_vi:
                out_dict[k] = existing_vi[k]
                matched += 1
            else:
                missing += 1
        if not args.dry_run and out_dict:
            write_strict_json(vi_path, out_dict)

    mode = "(DRY RUN) " if args.dry_run else ""
    print(f"{mode}import-pack [{uid}]: matched={matched}/{total_en} ({matched*100/max(total_en,1):.1f}%), missing={missing}, unchanged_en={unchanged}, skipped_token_mismatch={tok_fixed}")
    for n in parse_notes:
        print(f"  [NOTE] {n}")


def _preserve_case_replace(match: re.Match, repl: str) -> str:
    src = match.group(0)
    if src.isupper() and len(src) > 1:
        return repl.upper()
    if src[0].isupper():
        return repl[0].upper() + repl[1:]
    return repl


def cmd_normalize_north(args):
    """Normalize safe Southern dialect words to Northern standard using i18n/glossary.json."""
    glossary = json.loads((I18N_ROOT / "glossary.json").read_text(encoding="utf-8"))
    rules = [(re.compile(r["pattern"], re.IGNORECASE), r["replace"], r.get("casePreserve", True)) for r in glossary.get("southToNorthSafe", [])]
    review_res = [re.compile(p, re.IGNORECASE) for p in glossary.get("southReviewPatterns", [])]

    vi_root = I18N_ROOT / "vi"
    targets = []
    if args.mod:
        targets = [p for p, _ in _load_locale_mod_files("vi", args.mod)]
    else:
        for p in sorted(vi_root.rglob("*.json")):
            targets.append(p)

    changed_files = 0
    changed_keys = 0
    total_subs = 0
    review_hits = 0

    for fp in targets:
        data = json.loads(fp.read_text(encoding="utf-8"))
        file_dirty = False
        for k, v in list(data.items()):
            nv = v
            for pat, repl, cp in rules:
                if cp:
                    nv, n = pat.subn(lambda m: _preserve_case_replace(m, repl), nv)
                else:
                    nv, n = pat.subn(repl, nv)
                total_subs += n
            if nv != v:
                data[k] = nv
                changed_keys += 1
                file_dirty = True
            for rp in review_res:
                if rp.search(nv):
                    review_hits += 1
                    break
        if file_dirty:
            changed_files += 1
            if args.apply:
                write_strict_json(fp, data)

    mode = "APPLIED" if args.apply else "DRY RUN (pass --apply to write)"
    print(f"normalize-north [{mode}]: {total_subs} replacements across {changed_keys} keys in {changed_files} files | remaining_review_keys={review_hits}")


_EVENT_CMD_RE = re.compile(r"(?:^|/)(?:skippable|pause\s+\d|move\s+|speak\s+|splitSpeak\s+|faceDirection\s+|viewport\s+|emote\s+|warp\s+|end(?:/|$))")
_SPEAK_ACTOR_RE = re.compile(r'(?:^|/|\))\s*(?:speak|splitSpeak)\s+([A-Za-z0-9_.-]+)\s+"([^"]+)"')
_NON_ACTOR_SPEECH_RE = re.compile(r'(?:^|/|\))\s*(?:message|textAboveHead\s+\S+)\s+"([^"]+)"')
_QUICK_Q_RE = re.compile(r"quickQuestion\s+#([^(/]+)")
_VI_DIAC_RE = re.compile(r"[àáảãạăằắẳẵặâầấẩẫậđèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵ]", re.I)
_VI_TONES = "àáảãạằắẳẵặầấẩẫậèéẻẽẹềếểễệìíỉĩịòóỏõọồốổỗộờớởỡợùúủũụừứửữựỳýỷỹỵ"
_DOUBLE_TONE_VOWEL_RE = re.compile(rf"[{_VI_TONES}]{{2,}}", re.I)
_BAD_CLUSTER_RE = re.compile(
    rf"\b[a-zà-ỹđ]*[{_VI_TONES}ăâđêôơư][a-zà-ỹđ]*(?:gn|hg|hc|hn|hm|hp|ht|hk|nhg)\b"
    rf"|\b[a-zà-ỹđ]*(?:ưo|oư|iê[aăâeêoôơ]|ươ[aăâeêoôơy])[{_VI_TONES}a-zà-ỹđ]*\b",
    re.I,
)
_FRIEND_PHRASE_RE = re.compile(
    r"\b(?:(?:người|ông|bà|cô|chú|cậu|anh|em|chị|tình|kết|làm|bầu|các|những|hai|chỉ\s+là)\s+bạn|bạn\s+(?:thân|bè|tốt|cũ|mới|học|đời|cùng|đồng\s+hành|tâm\s+giao|mình|lâu\s+năm|nhảy|trẻ|trai|gái))\b",
    re.IGNORECASE,
)
_UNIT_CONVERSION_EN_RE = re.compile(r"\b(?:lbs?|pounds?|miles?|feet|foot|inch(?:es)?|fahrenheit|°f)\b", re.I)


def _extract_spoken_segments(val: str) -> list[tuple[str | None, str]]:
    """Extract (actor_or_none, spoken_text) tuples cleanly from event scripts or plain dialogue."""
    if _EVENT_CMD_RE.search(val):
        segs: list[tuple[str | None, str]] = []
        for m in _SPEAK_ACTOR_RE.finditer(val):
            segs.append((m.group(1), m.group(2)))
        for m in _NON_ACTOR_SPEECH_RE.finditer(val):
            segs.append((None, m.group(1)))
        for m in _QUICK_Q_RE.finditer(val):
            for opt in m.group(1).split("#"):
                if opt.strip():
                    segs.append((None, opt.strip()))
        return segs
    return [(None, val)]


_RE_QUERY = re.compile(r"\$query\s+[^#]+#")
_RE_CP_TOK = re.compile(r"\$\{\{[^}]+\}\}")
_RE_GENDER_TOK = re.compile(r"(?<!\$)\$\{(?!\{)([^{}]*)\}(\$)?")
_RE_BRACE_TOK = re.compile(r"\{\{[^}]+\}\}|\{\d+\}")
_RE_HASH_TOK = re.compile(r"#\$[a-zA-Z0-9_]+#?")
_RE_DOLLAR_TOK = re.compile(r"\$[a-zA-Z0-9]+")
_RE_PCT_TOK = re.compile(r"%(?:adj|noun|nouns|farm|pet|spouse|fork|name|place|time|season|year|band|book|rival|favorite|kid1|kid2|item|noturn|secretsanta|revealtaste|firstnameletter)\b")
_RE_BRACKET_TOK = re.compile(r"\[[^\]]+\]")
_RE_MULTI_WS = re.compile(r"\s+")

_RE_STRUCT_TOK_PATS = [
    re.compile(r"\$\{\{[^}]+\}\}"),
    re.compile(r"#\$[a-zA-Z0-9]+#?"),
    _RE_PCT_TOK,
    re.compile(r"\$q\s+-?\d+\s+[A-Za-z0-9_./-]+\s*#|\$r\s+-?\d+\s+\d+\s+[A-Za-z0-9_.-]+#"),
]
_RE_Q_SPACE = re.compile(r"(\$q\s+-?\d+\s+\S+)\s+#")
_RE_TYPO_HASH_MOOD = re.compile(r"#(\$[0-9]+)(?!#)|#(\$[hsuael])(?=#\$[be]#)")
_RE_MD_BOLD = re.compile(r"(?:^|\s)\*\*[^*\n]{1,60}\*\*(?=\s|[.,!?]|$)")
_RE_STYLE_NUM_TOK = re.compile(r"(?<![\[0-9\$])\$[0-9]+(?![0-9]*(?:g|G|\s*vàng|\s*gold|[.,]\d))")
_RE_STYLE_MOOD_TOK = re.compile(r"\$[hsuael](?![a-zA-Z0-9])")
_RE_STYLE_AT_TOK = re.compile(r"(?<![a-zA-Z0-9_])@(?!\w)")
_RE_PCT_WORD = re.compile(r"\b(\d+(?:[.,]\d+)?)\s*(?:percent|phần\s+trăm)\b", re.IGNORECASE)
_RE_HUNDRED_PCT = re.compile(r"\b(?:a\s+|one\s+)?hundred\s+(?:percent|phần\s+trăm)\b", re.IGNORECASE)
_RE_NUM_VAL = re.compile(r"(?<![a-zA-Z0-9_])\d+(?:[.,]\d+)?%?")
_RE_LY_WORD = re.compile(r"\b([a-z]{4,}ly)\b")
_RE_GENDER_START = re.compile(r"(?<!\$)\$\{(?!\{)")
_RE_MISSING_DOLLAR = re.compile(r"[^\s\d\$]\d+#\$[be]#")
_RE_TRIGGER_T = re.compile(r"(?:#)?\$t\s+[A-Za-z0-9_.-]+(?:\s+\d+)?")
_RE_ACTION_CMD = re.compile(r"#\$action\s+[^#_'\"|]+")
_RE_ITEM_PCT = re.compile(r"%item\s+[^%]+%%")
_RE_GIFT_ID = re.compile(r"\[\s*(?:(?:\([A-Z]+\)[A-Za-z0-9_.-]+|\d+)(?:\s+(?:\([A-Z]+\)[A-Za-z0-9_.-]+|\d+))*)\s*\]")
_RE_STUCK_AT = re.compile(r"(?<![A-Za-z0-9_.])@[A-Za-zÀ-ỹ]")
_RE_DOT_DOLLAR = re.compile(r"\.\$#\$[be]#")
_RE_STRAY_NOTE = re.compile(r"♪")
_RE_MAIL_BARE_CARET = re.compile(r"(?<!\$\{)\b(?:anh\^chị|chị\^anh|chú\^cô|cô\^chú|cậu\^cô|cô\^cậu|ông\^bà|chàng\^nàng)\b", re.IGNORECASE)
_RE_MIXED_EN_SPAN = re.compile(r"(?<![A-Za-zÀ-ỹ/\\._-])([A-Za-z]+(?:['’][A-Za-z]+)?(?:\s+[A-Za-z]+(?:['’][A-Za-z]+)?){3,})(?![A-Za-zÀ-ỹ/\\._-])")
_RE_EN_STOPWORD = re.compile(
    r"\b(?:the|you|your|you're|is|are|was|were|she|he|her|his|that|this|with|from|for|to|of|in|on|at|not|but|and|seems|looks|appears|trying|going|have|has|had|just|what|when|where|how|why|who|did|does|don't|can't|won't|didn't|i'm|it's|she's|he's)\b",
    re.IGNORECASE,
)
_RE_MID_CAP_PRONOUN = re.compile(r"(?:[a-zàáảãạăắằẳẵặâấầẩẫậđèéẻẽẹêếềểễệìíỉĩịòóỏõọôốồổỗộơớờởỡợùúủũụưứừửữựỳýỷỹỵ]|,)\s+(Anh|Em|Tôi|Cậu|Chị)\b")
_RE_MID_CAP_EXCEPT = re.compile(
    r"(?:nước|tiếng|người|chữ|xứ|văn\s+học|môn|quyền|đế\s+chế|vương\s+quốc|vườn|tượng|bồ\s+công|thạch|hoàng|trái|quả|hội|cây|hoa|ốc)\s+Anh\b|\bAnh\s+(?:Đào|Hùng|Quốc|Túc|Vũ)\b|\bCậu\s+Bé\s+Cú\b",
    re.IGNORECASE,
)
_VN_UNACCENTED_LEAD = {"nghe", "cho", "xem", "phim", "trong", "ta", "khi", "cosplay", "nhung", "cac", "nhieu", "voi"}
_EN_TITLE_CONNECTORS = {"of", "the", "and", "a", "an", "in", "on", "at", "to", "for", "from", "by", "with", "or"}


def _is_title_case_en_span(phrase: str) -> bool:
    """Return True if an English span is just a Title Case game/movie/book proper name."""
    words = phrase.split()
    while words and words[0].lower() in _VN_UNACCENTED_LEAD:
        words.pop(0)
    while words and words[-1].lower() in _VN_UNACCENTED_LEAD:
        words.pop()
    if len(words) < 3:
        return True
    cap_cnt = 0
    for i, w in enumerate(words):
        if w[0].isupper():
            cap_cnt += 1
        elif w.lower() in _EN_TITLE_CONNECTORS:
            continue
        elif w.lower() == "do" and 0 < i < len(words) - 1 and words[i - 1][0].isupper() and words[i + 1][0].isupper():
            continue
        else:
            return False
    return cap_cnt >= 2
_RE_ANH_NON_VOC = re.compile(
    r"\banh\s+(?:ấy|ta|trai|chàng|họ|rể|cả|hai|ba|bạn|em|hùng|đào|quốc|túc)\b|\b(?:các|mấy|những|người|đàn|ông|thằng|chàng|vườn|trái|quả|thạch|bồ\s+công|tiếng|nước|tượng)\s+anh\b",
    re.IGNORECASE,
)
_RE_PEER_CAU_CO = re.compile(r"\$\{cậu\^cô\}\$", re.IGNORECASE)
_RE_CUNG_VOC = re.compile(r"(?<!thú )(?<!vật )(?<!con )(?<!bé )(?<!thỏ )(?<!mèo )(?<!chó )(?<!chim )(?<!cá )\b(?:cục\s+cưng|cưng(?!\s+(?:bé|nó|chiều|nựng|nhất|lắm|quá|ơi)))\b", re.IGNORECASE)
_RE_EN_CARET_SPLIT = re.compile(r"[a-zA-Z]\^[a-zA-Z]")
_RE_GENDERED_VI = re.compile(r"\b(?:anh|chị|chồng|vợ|trai|gái|chàng|nàng|cô|chú|đẹp\s+trai|xinh)\b", re.IGNORECASE)
_RE_MALE_HARD_PLAYER = re.compile(
    r"\b(?:chồng\s+(?:ơi|yêu|à|ạ)|chàng\s+nông\s+dân|anh\s+(?:chàng\s+)?nông\s+dân|anh\s+bạn(?!\s+(?:nhỏ|cùng|thân|tốt|cũ|già|mới))|ông\s+bạn(?!\s+(?:già|thân|tốt|cũ|ngư\s+dân|ơi|[A-ZÀ-Ỹ])))\b",
    re.IGNORECASE,
)
_RE_FEM_HARD_PLAYER = re.compile(
    r"\b(?:vợ\s+(?:ơi|yêu|à|ạ)|cô\s+vợ|xinh\s+gái|cô\s+(?:gái\s+)?nông\s+dân|nữ\s+thần\s+của\s+anh)\b",
    re.IGNORECASE,
)
_RE_CHI_NON_PLAYER = re.compile(
    r"\bchị\s+(?:ấy|ta|gái|dâu|em|họ|cả|hai|ba|bạn|[A-ZÀ-Ỹ][a-zà-ỹ]+)\b|\b(?:các|mấy|những|người|cô|em)\s+chị\b"
)
_RE_CHI_VOC = re.compile(
    r"(?:\b(?:chào|cảm\s+ơn|cám\s+ơn|xin\s+lỗi|giúp|với|cho|của|nhờ|hỏi|nghe|gặp|tặng|biếu|bảo|nhìn|thấy|nhớ)\s+chị\b|\bchị\s+(?:ơi|à|ạ|nhé|nhỉ|đấy)\b)",
    re.IGNORECASE,
)
_RE_CHUCO_NON_PLAYER = re.compile(
    r"\b(?:chú|cô)\s+(?:ấy|ta|giáo|gái|nàng|bé|nhóc|cháu|bác|mèo|cún|chó|thỏ|chim|vịt|bướm|cá|gà|bò|lợn|heo|cừu|ngựa|hề|rùa|sóc|gấu|cáo|chuột|ếch|ong|sứa|khỉ|rồng|[A-ZÀ-Ỹ][a-zà-ỹ]+)\b|\b(?:ông|bà|anh|chị|mấy|các|những|hai|ba|người|con)\s+(?:chú|cô)\b"
)
_RE_CHILD_HARD_CHUCO = re.compile(
    r"(?:\b(?:chào|cảm\s+ơn|cám\s+ơn|xin\s+lỗi|giúp|với|cho|nhờ|hỏi|nhà|tặng|biếu)\s+(?:chú|cô)\b|\b(?:chú|cô)\s+(?:ơi|à|ạ|nhé|nhỉ|có|đang|đã|sẽ|muốn|biết|thấy|nghe)\b)",
    re.IGNORECASE,
)
_RE_WIZ_REF = re.compile(r"\b(?:pháp\s*sư|phù\s*thủy|rasmodia|razz|raz)\b", re.IGNORECASE)
_RE_WIZ_MALE_CONFLICT = re.compile(
    r"\b(?:lão\s+pháp\s*sư|ông\s+pháp\s*sư|xin\s+ông|việc\s+của\s+ông|ông\s+đừng|ông\s+Rasmodius)\b",
    re.IGNORECASE,
)
_RE_SQ_GAME_TAG = re.compile(
    r"\[(?:LocalizedText|EscapedText|ItemDisplayName|AchievementName|LocationName|MonsterName|MovieName|NumberWithCommas|PositiveAdjective|SpecialOrderName|ArticleFor|CapitalizeFirstLetter|DayOfWeek|SeasonName|FarmName|CharacterName)(?:\s+[^\]]+)?\]"
)
_RE_MALFORMED_BREAK = re.compile(r"(?<!#)\$[be]#|\$#[be]#|#\$[be](?!#)|#\$b\$|#e#|#b#")
_RE_DUP_GENDER_TOK = re.compile(r"\$\{[^}]+\}\$\s*\$\{[^}]+\}\$")
_RE_MID_PCT_NARR = re.compile(r"(?<=\S)\s+%[A-ZÀ-Ỹ][a-zà-ỹ]{2,}")
_RE_PCT_KNOWN = re.compile(r"%(?:farm|spouse|pet|kid[12]?|adj|noun|place|time|band|book|rival|favorite|secretsanta|revealtaste|firstnameletter|fork|noturn|item|end)\b", re.IGNORECASE)
_RE_PRICE_DOLLAR = re.compile(r"(?:\d|\})\$(?=\s|[.,!?]|$)")
_RE_DANGLING_DOLLAR = re.compile(r"\$(?:$|#\$[be]#|\s)")
_RE_NARR_PCT = re.compile(r"%[A-Z][^\n#$]*")
_RE_BAN_WORD = re.compile(r"\bbạn\b")
_RE_INTIMATE_WORD = re.compile(
    r"(?<!thú )(?<!tôi )(?<!trông )(?<!con )(?<!bé )(?<!nhân )\b(?:em yêu|anh yêu|cục cưng|cưng(?!\s+(?:bé|nó|chiều|nựng|nhất|lắm|quá|ơi)))\b",
    re.IGNORECASE,
)
_RE_CUA_WORD = re.compile(r"\bcủa\b", re.IGNORECASE)
_RE_COLLAPSE_CHAR = re.compile(r"(.)\1+", re.IGNORECASE)
_RE_DIALOGUE_SPLIT = re.compile(r"#\$[be]#")
_RE_VI_Q_ENDING = re.compile(r"(?:\b(?:không|chưa|chứ|sao|nhỉ|à|hả|ư|nào|đâu|ai|gì|tại\s+sao|vì\s+sao|bao\s+nhiêu|bao\s+giờ|phải\s+không|đúng\s+không))\s*\.?$", re.IGNORECASE)
_APOSTROPHES = str.maketrans({"\u2018": "'", "\u2019": "'"})


def _extract_y_underscores(s: str) -> list[int]:
    """Count '_' separators inside each '$y ...' choice block."""
    res = [m.group(1).count("_") for m in re.finditer(r"\$y\s*'(.+?)'(?=\s*(?:#\$[be]#|\||$))", s)]
    if not res and re.search(r"\$y\s*'", s):
        m2 = re.search(r"\$y\s*'([^|]+)$", s)
        if m2:
            res.append(m2.group(1).count("_"))
    return res


def _strip_gender_split_for_len(raw_vi: str, raw_en: str) -> tuple[str, str]:
    """Return (et_plain, vt_plain) choosing a single branch when one side uses M^F '^' splitting."""
    vi_norm = _RE_GENDER_TOK.sub(" X ", raw_vi)
    en_norm = _RE_GENDER_TOK.sub(" X ", raw_en)

    def _pick_branch(s_norm: str) -> str:
        if s_norm.count("^") == 1:
            left, right = s_norm.split("^", 1)
            if ("#$e#" in left and "#$e#" in right) or ("#$b#" in left and "#$b#" in right and "#$e#" not in right) or ("#$e#" not in s_norm and "#$b#" not in s_norm):
                return _strip_sdv_tokens(left)
        kept = []
        for chunk in _RE_DIALOGUE_SPLIT.split(s_norm):
            if "^" in chunk:
                l_c, r_c = chunk.split("^", 1)
                kept.append(r_c if len(r_c) > len(l_c) * 1.4 else l_c)
            else:
                kept.append(chunk)
        return _strip_sdv_tokens(" ".join(kept))

    et_res = _pick_branch(en_norm) if ("^" in en_norm and "^" not in vi_norm) else _strip_sdv_tokens(raw_en)
    vt_res = _pick_branch(vi_norm) if ("^" in vi_norm and "^" not in en_norm) else _strip_sdv_tokens(raw_vi)
    return et_res, vt_res


def _strip_sdv_tokens(val: str) -> str:
    """Strip Stardew/SMAPI formatting, dialogue conditions, and tags for prose analysis."""
    s = re.sub(r"\\(?:pause +\d+|emote +[^\s\\]+ +\d+(?: +true)?)(?=\s|\\|$)", " ", val)
    s = _RE_QUERY.sub(" ", s)
    s = _RE_CP_TOK.sub(" ", s)
    s = _RE_GENDER_TOK.sub(" X ", s)
    s = _RE_BRACE_TOK.sub(" X ", s)
    s = _RE_HASH_TOK.sub(" ", s)
    s = _RE_DOLLAR_TOK.sub(" ", s)
    s = _RE_PCT_TOK.sub(" X ", s)
    s = re.sub(r"%(?!\d)(?=\w)", "", s)
    s = _RE_BRACKET_TOK.sub(" ", s)
    return _RE_MULTI_WS.sub(" ", s).strip()


def _branch_for_token_check(raw_vi: str, raw_en: str, prefer_right: bool = False) -> str:
    """When VI duplicates lines via 'male^female' while EN doesn't, inspect one branch per split."""
    vi_ph = _RE_GENDER_TOK.sub(" ${GEN} ", raw_vi)
    en_ph = _RE_GENDER_TOK.sub(" ${GEN} ", raw_en)
    if "^" not in vi_ph or "^" in en_ph:
        return raw_vi
    if vi_ph.count("^") == 1:
        left, right = vi_ph.split("^", 1)
        if ("#$e#" in left and "#$e#" in right) or ("#$b#" in left and "#$b#" in right and "#$e#" not in right):
            return right if prefer_right else left
    parts_vi = re.split(r"(#\$[be]#)", vi_ph)
    out = []
    for p in parts_vi:
        if "^" in p and not p.startswith("#$"):
            l_p, r_p = p.split("^", 1)
            out.append(r_p if prefer_right else l_p)
        else:
            out.append(p)
    return "".join(out)


def _extract_struct_tokens(val: str) -> tuple[dict[str, int], dict[str, int]]:
    """Extract (critical_tokens, style_tokens) counts for EN-VI parity verification."""
    norm = val.replace("#$b$", "#$b#").replace("#e#", "#$e#")
    norm = _RE_TYPO_HASH_MOOD.sub(lambda m: m.group(1) or m.group(2), _RE_Q_SPACE.sub(r"\1#", norm))
    crit: dict[str, int] = defaultdict(int)
    style: dict[str, int] = defaultdict(int)
    for pat in _RE_STRUCT_TOK_PATS:
        for tok in pat.findall(norm):
            crit[tok] += 1
    for tok in _RE_STYLE_NUM_TOK.findall(norm):
        style[tok] += 1
    for tok in _RE_STYLE_MOOD_TOK.findall(norm):
        style[tok] += 1
    for tok in _RE_STYLE_AT_TOK.findall(norm):
        style[tok] += 1
    return dict(crit), dict(style)


def _norm_numbers(text: str) -> list[str]:
    """Extract normalized numeric tokens >= 100 or percentages to detect missing/changed values."""
    s = _RE_HUNDRED_PCT.sub("100%", text)
    s = _RE_PCT_WORD.sub(r"\1%", s)
    out = []
    for raw in _RE_NUM_VAL.findall(s):
        is_pct = raw.endswith("%")
        digits = raw.replace(".", "").replace(",", "").replace("%", "")
        if not digits:
            continue
        if is_pct or int(digits) >= 100:
            out.append(digits + ("%" if is_pct else ""))
    return sorted(out)


def _has_true_english_adverb_ly(en_text: str, non_adv_ly: set[str]) -> bool:
    for w in _RE_LY_WORD.findall(en_text.lower()):
        if w not in non_adv_ly:
            return True
    return False


def cmd_lint_vi(args):
    """Bilingual, actor-aware, low-FP Vietnamese LQA linter against glossary.json and character-graph.json."""
    glossary = json.loads((I18N_ROOT / "glossary.json").read_text(encoding="utf-8"))
    graph = json.loads((I18N_ROOT / "character-graph.json").read_text(encoding="utf-8"))

    forbidden_terms = [(re.compile(x["pattern"], re.IGNORECASE), x["reason"]) for x in glossary.get("forbiddenTerms", [])]
    known_typos = [(re.compile(x["pattern"]), x["reason"]) for x in glossary.get("knownTypos", [])]
    slash_res = [re.compile(p) for p in glossary.get("forbiddenPronounSlash", [])]
    south_safe = [re.compile(r["pattern"], re.IGNORECASE) for r in glossary.get("southToNorthSafe", [])]
    south_rev = [re.compile(p, re.IGNORECASE) for p in glossary.get("southReviewPatterns", [])]
    slop_res = [re.compile(p, re.IGNORECASE) for p in glossary.get("aiSlopPatterns", [])]
    calque_rules = [(re.compile(x["pattern"], re.IGNORECASE), x["reason"]) for x in glossary.get("calquePatterns", [])]

    terms_map: dict[str, str] = glossary.get("terms", {})
    term_aliases: dict[str, list[str]] = glossary.get("termAliases", {})
    term_res = [
        (
            en_t,
            re.compile(r"\b" + re.escape(en_t.translate(_APOSTROPHES)) + r"\b", re.IGNORECASE),
            tuple(a.lower().translate(_APOSTROPHES) for a in (vi_t, *term_aliases.get(en_t, []))),
        )
        for en_t, vi_t in terms_map.items()
    ]

    boi_allowed = glossary.get("passiveAllowedBoiVerbs", [])
    boi_allowed_alt = "|".join(boi_allowed) if boi_allowed else "$^"
    passive_boi_re = re.compile(rf"\b(?:bị|được)\s+(?!{boi_allowed_alt})[a-zà-ỹ]+(?:\s+[a-zà-ỹ]+)?\s+bởi\b", re.IGNORECASE)

    mot_allowed = "|".join(glossary.get("motCachAllowedNext", ["để"]))
    mot_cach_re = re.compile(rf"\bmột\s+cách\s+(?!{mot_allowed}\b)[a-zà-ỹ]{{2,}}", re.IGNORECASE)
    non_adv_ly = {w.lower() for w in glossary.get("nonAdverbLyWords", [])}

    mixed_words = [re.escape(w) for w in glossary.get("mixedEnWords", [])]
    mixed_en_re = re.compile(r"\b(?:" + "|".join(mixed_words) + r")\b", re.IGNORECASE) if mixed_words else None

    child_names: set[str] = set()
    teen_names: set[str] = set()
    elder_names: set[str] = set()
    female_rom_names: set[str] = set()
    female_names: set[str] = set()
    male_names: set[str] = set()
    all_char_names: set[str] = set()
    char_forbid: dict[str, tuple[str | None, list[re.Pattern]]] = {}
    for c, info in graph.get("characters", {}).items():
        names_c = [c.lower(), *(a.lower() for a in info.get("aliases", []))]
        all_char_names.update(names_c)
        ag = info.get("ageGroup")
        if ag == "child":
            child_names.update(names_c)
        elif ag == "teen":
            teen_names.update(names_c)
        elif ag == "elder":
            elder_names.update(names_c)
        if info.get("gender") == "female":
            female_names.update(names_c)
            if info.get("romanceable"):
                female_rom_names.update(names_c)
        elif info.get("gender") == "male":
            male_names.update(names_c)
        if info.get("forbiddenPatterns"):
            rule = (
                info.get("mod", "").lower() if info.get("scopeModOnly") else None,
                [re.compile(p, re.IGNORECASE) for p in info.get("forbiddenPatterns", [])],
            )
            for nc in names_c:
                char_forbid[nc] = rule
    child_forbid = [re.compile(p, re.IGNORECASE) for p in graph.get("ageGroupRules", {}).get("child", {}).get("forbiddenSelf", [])]
    teen_forbid = [re.compile(p, re.IGNORECASE) for p in graph.get("ageGroupRules", {}).get("teen", {}).get("forbiddenSelf", [])]

    en_root = I18N_ROOT / "en"
    vi_root = I18N_ROOT / "vi"
    targets = [p for p, _ in _load_locale_mod_files("vi", args.mod)] if args.mod else sorted(vi_root.rglob("*.json"))

    errs: list[tuple[str, str]] = []
    warn_details: dict[str, list[str]] = defaultdict(list)
    warns: dict[str, int] = defaultdict(int)
    marr_cung_stats: dict[tuple[str, str], list[int]] = defaultdict(lambda: [0, 0])  # (mod, npc) -> [cung_keys, total_marr_keys]

    def add_err(cat: str, msg: str):
        errs.append((cat, f"[{cat}] {msg}"))

    def add_warn(cat: str, msg: str):
        warns[cat] += 1
        if len(warn_details[cat]) < max(args.limit, 50):
            warn_details[cat].append(msg)

    for fp in targets:
        rel_p = fp.relative_to(vi_root)
        rel = str(fp.relative_to(ROOT))
        rel_l = str(rel_p).lower()
        parts = rel_p.parts
        mod_uid_l = Path(parts[1]).stem.lower() if len(parts) >= 2 and parts[0] == "mods" else ""

        en_fp = en_root / rel_p
        en_data = json.loads(en_fp.read_text(encoding="utf-8")) if en_fp.exists() else {}
        data = json.loads(fp.read_text(encoding="utf-8"))

        is_ev_file = "events" in rel_l
        is_cfg = "config" in rel_l or rel_l in ("_launcher.json", "_smapi.json")
        is_prose_dialogue = any(x in rel_l for x in ("dialogue", "events", "festivals", "misc"))

        for k, v in data.items():
            en_v = en_data.get(k, "")
            kl = k.lower()
            is_cfg_key = is_cfg or kl.startswith("config.") or "credits" in kl

            # 0. NFC normalization check
            if unicodedata.normalize("NFC", v) != v:
                add_err("UNICODE-NFD", f"{rel}:{k} -> non-NFC decomposed Vietnamese")

            # Skip linguistic checks on untranslated strings (vi == en), ignoring pure tokens/punct/numbers
            if en_v and v.strip() == en_v.strip():
                plain_chk = _strip_sdv_tokens(en_v)
                plain_alpha = re.sub(r"[^a-zA-Z]+", "", plain_chk)
                if len(plain_alpha) >= 3 and re.search(r"[a-z]{2,}", plain_chk):
                    add_warn("untranslated", f"{rel}:{k} -> {plain_chk[:90]}")
                continue

            # 1. Forbidden terms & Pronoun slash
            for pat, reason in forbidden_terms:
                if pat.search(v):
                    add_err("TERM", f"{rel}:{k} -> {reason}")
            for pat in slash_res:
                if pat.search(v):
                    add_err("SLASH", f"{rel}:{k} -> {v[:90]}")

            # 2. Broken gender token ${...^...}, duplicated ${...}$${...}$, & punctuation/syntax corruption
            for start in _RE_GENDER_START.finditer(v):
                m = _RE_GENDER_TOK.match(v, start.start())
                if not m or not m.group(2) or "^" not in m.group(1):
                    add_err("GENDER-TOKEN", f"{rel}:{k} -> expected '${{male^female}}$': {v[start.start():start.start() + 35]}")
            if _RE_DUP_GENDER_TOK.search(v):
                add_err("GENDER-TOKEN", f"{rel}:{k} -> duplicated gender token '${{...}}$${{...}}$': {v[:90]}")
            if _RE_MISSING_DOLLAR.search(v) and not (en_v and _RE_MISSING_DOLLAR.search(en_v)):
                add_err("TOKEN-CRIT", f"{rel}:{k} -> missing '$' before expression digit: {v[:90]}")
            if _RE_MALFORMED_BREAK.search(v) and not (en_v and _RE_MALFORMED_BREAK.search(en_v)):
                add_err("TOKEN-CRIT", f"{rel}:{k} -> malformed dialogue break (expected '#$b#'/'#$e#'): {v[:90]}")
            if "##" in v and not (en_v and "##" in en_v):
                add_err("TOKEN-CRIT", f"{rel}:{k} -> stray double '##' delimiter: {v[:90]}")
            m_mid_pct = _RE_MID_PCT_NARR.search(v)
            if m_mid_pct and not _RE_PCT_KNOWN.search(m_mid_pct.group(0)) and not (en_v and _RE_MID_PCT_NARR.search(en_v)):
                add_err("TOKEN-CRIT", f"{rel}:{k} -> misplaced mid-sentence narration '{m_mid_pct.group(0).strip()}': {v[:90]}")
            v_no_gd = _RE_PRICE_DOLLAR.sub(" P ", _RE_GENDER_TOK.sub(" X ", v))
            e_no_gd = _RE_PRICE_DOLLAR.sub(" P ", _RE_GENDER_TOK.sub(" X ", en_v)) if en_v else ""
            if _RE_DANGLING_DOLLAR.search(v_no_gd) and not _RE_DANGLING_DOLLAR.search(e_no_gd):
                add_err("TOKEN-CRIT", f"{rel}:{k} -> dangling '$' (missing mood digit or stray '$'): {v[-90:]}")
            if en_v and "^^" in en_v and "^" not in v:
                add_err("TOKEN-CRIT", f"{rel}:{k} -> dropped '^^' paragraph break: {v[:90]}")
            if v.count("{{") != v.count("}}"):
                add_err("TOKEN-CRIT", f"{rel}:{k} -> unbalanced '{{{{' / '}}}}' braces: {v[:90]}")
            if en_v and en_v.count("[") == en_v.count("]") and v.count("[") != v.count("]"):
                add_err("TOKEN-CRIT", f"{rel}:{k} -> unbalanced '[' / ']' brackets: {v[:90]}")
            if _RE_DOT_DOLLAR.search(v) and not (en_v and _RE_DOT_DOLLAR.search(en_v)):
                add_err("TYPO", f"{rel}:{k} -> stray '$' before '#$b#'/'#$e#': {v[:90]}")
            if _RE_STUCK_AT.search(v) and not (en_v and _RE_STUCK_AT.search(en_v)):
                add_err("TYPO", f"{rel}:{k} -> missing space after '@': {v[:90]}")
            if _RE_STRAY_NOTE.search(v) and not (en_v and _RE_STRAY_NOTE.search(en_v)):
                add_err("TYPO", f"{rel}:{k} -> stray MT symbol '♪': {v[:90]}")
            if v.strip() == "Comment" and (not en_v or en_v.strip().lower() != "comment"):
                add_err("TYPO", f"{rel}:{k} -> OPUS MT placeholder 'Comment' (EN='{en_v[:60]}')")
            if _RE_MD_BOLD.search(v) and not (en_v and "**" in en_v):
                add_err("TYPO", f"{rel}:{k} -> stray markdown bold '**' in dialogue: {v[:90]}")

            # 2b. Game-mechanic token parity: [LocalizedText ...], $t/#$t, #$action, %item ... %%, gift IDs [N]/[(O)...], $y '_' count
            if en_v:
                esq_tags = _RE_SQ_GAME_TAG.findall(en_v)
                if esq_tags:
                    vsq_tags = _RE_SQ_GAME_TAG.findall(v)
                    if Counter(esq_tags) != Counter(vsq_tags):
                        if not ("^" in v and "^" not in en_v and all(vsq_tags.count(x) == 2 * esq_tags.count(x) for x in set(esq_tags))):
                            add_err("TOKEN-CRIT", f"{rel}:{k} -> game token '[LocalizedText/..]' mismatch EN={esq_tags} vs VI={vsq_tags}")
                et_t = _RE_TRIGGER_T.findall(en_v)
                vt_t = _RE_TRIGGER_T.findall(v)
                if et_t != vt_t:
                    add_err("TOKEN-CRIT", f"{rel}:{k} -> trigger '$t' mismatch EN={et_t} vs VI={vt_t}")
                ea_act = [x.strip() for x in _RE_ACTION_CMD.findall(en_v)]
                va_act = [x.strip() for x in _RE_ACTION_CMD.findall(v)]
                if ea_act != va_act:
                    add_err("TOKEN-CRIT", f"{rel}:{k} -> '#$action' mismatch EN={ea_act} vs VI={va_act}")
                ei_pct = _RE_ITEM_PCT.findall(en_v)
                vi_pct = _RE_ITEM_PCT.findall(v)
                if ei_pct != vi_pct:
                    add_err("TOKEN-CRIT", f"{rel}:{k} -> '%item' reward mismatch EN={ei_pct} vs VI={vi_pct}")
                eg_id = _RE_GIFT_ID.findall(en_v)
                vg_id = _RE_GIFT_ID.findall(v)
                if Counter(eg_id) != Counter(vg_id):
                    if not ("^" in v and "^" not in en_v and all(vg_id.count(x) == 2 * eg_id.count(x) for x in set(eg_id))):
                        add_err("TOKEN-CRIT", f"{rel}:{k} -> gift/item ID mismatch EN={eg_id} vs VI={vg_id}")
                elif any(re.search(r"^\[\s+|\s+\]$", g) for g in vg_id) and not any(re.search(r"^\[\s+|\s+\]$", g) for g in eg_id):
                    add_err("TOKEN-CRIT", f"{rel}:{k} -> stray spaces inside gift/item bracket ID: {vg_id}")
                if "$y " in en_v or "$y'" in en_v:
                    ey_u = _extract_y_underscores(en_v)
                    vy_u = _extract_y_underscores(v)
                    if ey_u != vy_u:
                        if not ("^" in v and "^" not in en_v and len(vy_u) == 2 * len(ey_u)):
                            add_err("TOKEN-CRIT", f"{rel}:{k} -> '$y' choice '_' count mismatch EN={ey_u} vs VI={vy_u}")

            # 2c. Bare '^' gender-switch inside Mail (where '^' means newline)
            if ("mail" in rel_l or "mail" in kl) and _RE_MAIL_BARE_CARET.search(v):
                add_warn("mail_bare_caret", f"{rel}:{k} -> bare '^' pronoun split in mail (newline char): {v[:90]}")

            # 3. Structural EN-VI token parity (all non-script lines, including single-line events.json entries!)
            if en_v and not _EVENT_CMD_RE.search(en_v):
                if _EVENT_CMD_RE.search(v):
                    add_err("TOKEN-CRIT", f"{rel}:{k} -> stray event command leaked into dialogue: {v[:90]}")
                else:
                    ec, es = _extract_struct_tokens(en_v)
                    v_tok_src = _branch_for_token_check(v, en_v, prefer_right=False)
                    vc, vs = _extract_struct_tokens(v_tok_src)
                    if ec != vc:
                        vc_r, vs_r = _extract_struct_tokens(_branch_for_token_check(v, en_v, prefer_right=True))
                        if ec == vc_r:
                            vc, vs = vc_r, vs_r
                        else:
                            vc_full, vs_full = _extract_struct_tokens(v)
                            if ec == vc_full:
                                vc, vs = vc_full, vs_full
                            elif "^" in _RE_GENDER_TOK.sub("", v) and "^" not in en_v and sum(vc_r.values()) >= sum(vc.values()):
                                # Pick the branch closer in structure when mixed shared suffix exists after '^'
                                vc, vs = vc_r, vs_r
                    if ec != vc:
                        # Allow EN '#$b' or '#$I' typo when VI fixes it to '#$b#', and allow extra '#$b#' breaks in VI for mobile wrapping
                        ec_norm = dict(ec)
                        vc_norm = dict(vc)
                        if "#$b" in ec_norm and "#$b#" in vc_norm:
                            ec_norm["#$b#"] = ec_norm.get("#$b#", 0) + ec_norm.pop("#$b")
                        if "#$I" in ec_norm and "#$b#" in vc_norm:
                            ec_norm["#$b#"] = ec_norm.get("#$b#", 0) + ec_norm.pop("#$I")
                        # Check non-#$b# tokens match strictly, and #$b# is not dropped (vc >= ec)
                        ec_no_b = {tk: cnt for tk, cnt in ec_norm.items() if tk != "#$b#"}
                        vc_no_b = {tk: cnt for tk, cnt in vc_norm.items() if tk != "#$b#"}
                        # Ignore Penny.2hearts.09 style fix where EN omitted leading '$q -1 null#' before '#$r'
                        if en_v.startswith("#") and "#$r " in en_v and "$q " not in en_v and "$q -1 null#" in vc_no_b:
                            vc_no_b.pop("$q -1 null#", None)
                        if ec_no_b == vc_no_b and vc_norm.get("#$b#", 0) >= ec_norm.get("#$b#", 0):
                            add_warn("token_split", f"{rel}:{k} -> extra '#$b#' line breaks EN={ec_norm.get('#$b#',0)} vs VI={vc_norm.get('#$b#',0)}")
                        else:
                            add_err("TOKEN-CRIT", f"{rel}:{k} -> EN/VI structural token mismatch {ec} vs {vc}")
                    if ec == vc and es != vs:
                        # Out-of-range/double-typed tokens ($55, $00) vs plain expression deltas ($0..$35, @)
                        bad_v = {}
                        for tk, cnt in vs.items():
                            if cnt > es.get(tk, 0) and tk.startswith("$"):
                                num_s = tk[1:]
                                if (num_s.isdigit() and (int(num_s) > 35 or (len(num_s) >= 2 and num_s.startswith("0")))):
                                    bad_v[tk] = cnt
                        if bad_v:
                            add_err("TOKEN-CRIT", f"{rel}:{k} -> invalid expression token {bad_v} (expected {es})")
                        else:
                            add_warn("token_drop", f"{rel}:{k} -> token delta EN={es} vs VI={vs}")

            # 4. Actor-aware pronoun rules (dialogue + inside event speak commands)
            segs_v = _extract_spoken_segments(v)
            segs_e = _extract_spoken_segments(en_v) if en_v else []

            if is_ev_file or _EVENT_CMD_RE.search(v) or kl.startswith("event"):
                for actor, line in segs_v:
                    if not actor:
                        continue
                    al = actor.lower()
                    if al in child_names:
                        for cf in child_forbid:
                            if cf.search(line):
                                add_err("EVENT-PRONOUN", f"{rel}:{k} [{actor}] -> {line[:90]}")
                                break
                    if al in char_forbid:
                        req_mod, pats = char_forbid[al]
                        if not (req_mod and req_mod != mod_uid_l):
                            for cf in pats:
                                if cf.search(line):
                                    add_err("CHAR-RULE", f"{rel}:{k} [{actor}] -> {line[:90]}")
                                    break
            else:
                segs_key = [s.lower() for s in re.split(r"[._/\-]", k) if s]
                is_event_multi = (
                    "hearts" in kl or "heart." in kl or "apprentice" in kl
                    or "orderevent" in kl or "playwith" in kl
                )
                for seg in segs_key[:2]:
                    if seg in child_names and not is_event_multi:
                        # Skip keys addressing the child (e.g. Morgan.Arrival.06: "There are rules, Morgan.")
                        is_addressed = ".arrival." in kl or bool(re.search(rf"\b{re.escape(seg)}\b\s*(?:ạ|ơi|,|!|\?)", v, re.IGNORECASE))
                        if not is_addressed:
                            for cf in child_forbid:
                                if cf.search(v):
                                    add_err("CHILD-PRONOUN", f"{rel}:{k} -> {v[:90]}")
                                    break
                    if seg in char_forbid:
                        req_mod, pats = char_forbid[seg]
                        if req_mod and req_mod != mod_uid_l:
                            continue
                        for cf in pats:
                            if cf.search(v):
                                add_err("CHAR-RULE", f"{rel}:{k} -> {v[:90]}")

            # Prose text for linguistic & bilingual checks
            vt_plain = " ".join(_strip_sdv_tokens(t) for _, t in segs_v).strip()
            et_plain = " ".join(_strip_sdv_tokens(t) for _, t in segs_e).strip() if segs_e else ""
            if not vt_plain:
                continue

            # 5. Known typos & Telex cluster glitches (only on Vietnamese text)
            for pat, reason in known_typos:
                if pat.search(vt_plain):
                    add_err("TYPO", f"{rel}:{k} -> {reason}: {vt_plain[:90]}")
            if _VI_DIAC_RE.search(vt_plain):
                for m in _DOUBLE_TONE_VOWEL_RE.finditer(vt_plain):
                    collapsed = re.sub(r"(.)\1+", r"\1", m.group(0), flags=re.IGNORECASE)
                    if _DOUBLE_TONE_VOWEL_RE.search(collapsed):
                        add_err("TYPO", f"{rel}:{k} -> adjacent double tone '{m.group(0)}' in: {vt_plain[:80]}")
                for m in _BAD_CLUSTER_RE.finditer(vt_plain):
                    add_err("TYPO", f"{rel}:{k} -> invalid Vietnamese cluster '{m.group(0)}': {vt_plain[:80]}")

            # 6. Mixed untranslated English words & multi-word spans inside Vietnamese-translated text
            if not is_cfg_key and _VI_DIAC_RE.search(vt_plain):
                if mixed_en_re:
                    for m in mixed_en_re.finditer(vt_plain):
                        w = m.group(0)
                        # Ignore if the exact quoted span exists in EN (e.g., song/movie/book title)
                        if en_v and re.search(rf"['\"][^'\"]*{re.escape(w)}[^'\"]*['\"]", en_v, re.IGNORECASE):
                            continue
                        add_err("MIXED-EN", f"{rel}:{k} -> leftover '{w}' in: {vt_plain[:90]}")
                        break
                # Multi-word untranslated English span (e.g. leftover '%Nadia shows you...' or half-translated line)
                span_src = re.sub(r"['\"][^'\"]{2,80}['\"]", " ", vt_plain)
                for m_en in _RE_MIXED_EN_SPAN.finditer(span_src):
                    phrase = m_en.group(1)
                    if _is_title_case_en_span(phrase):
                        continue
                    if _RE_EN_STOPWORD.search(phrase):
                        if en_v and re.search(rf"['\"][^'\"]*{re.escape(phrase[:25])}[^'\"]*['\"]", en_v, re.IGNORECASE):
                            continue
                        add_warn("mixed_en_span", f"{rel}:{k} -> '{phrase[:65]}'")
                        break

            # 7. Bilingual checks (warnings, low-FP)
            if et_plain:
                # 7a. Calque '-ly' gated by true English -ly adverb
                if mot_cach_re.search(vt_plain) and _has_true_english_adverb_ly(et_plain, non_adv_ly):
                    add_warn("calque", f"{rel}:{k} -> '-ly' calque ('một cách ...'): {vt_plain[:90]}")

                # 7b. Number mismatch (>=100 or %), ignoring unit conversion
                if not is_ev_file and not is_cfg_key and not _UNIT_CONVERSION_EN_RE.search(et_plain):
                    en_nums = _norm_numbers(et_plain)
                    vi_nums = _norm_numbers(vt_plain)
                    if en_nums != vi_nums:
                        add_warn("num_mismatch", f"{rel}:{k} -> EN={en_nums} vs VI={vi_nums} | {vt_plain[:75]}")

                # 7c. Length ratio anomaly (gender-split aware)
                if not is_ev_file and not is_cfg_key and len(et_plain) >= 35:
                    et_len_str, vt_len_str = _strip_gender_split_for_len(v, en_v)
                    if len(et_len_str) >= 35:
                        ratio = len(vt_len_str) / max(len(et_len_str), 1)
                        if ratio > 2.8 or ratio < 0.40:
                            add_warn("len_anomaly", f"{rel}:{k} -> ratio={ratio:.2f} | EN='{et_len_str[:45]}' | VI='{vt_len_str[:45]}'")

                # 7d. Missing question mark in non-event dialogue (only when VI clause ends with interrogative cue)
                if not is_ev_file and len(et_plain) >= 15 and et_plain.endswith("?") and "?" not in vt_plain:
                    if _RE_VI_Q_ENDING.search(vt_plain):
                        add_warn("punct_mismatch", f"{rel}:{k} -> EN ends '?' missing in VI: {vt_plain[:80]}")

                # 7e. Glossary term consistency (non-config)
                if not is_cfg_key:
                    et_terms = et_plain.translate(_APOSTROPHES)
                    vt_l = vt_plain.lower().translate(_APOSTROPHES)
                    for en_t, en_pat, aliases in term_res:
                        if en_pat.search(et_terms) and not any(a in vt_l for a in aliases):
                            add_warn("glossary", f"{rel}:{k} -> EN '{en_t}' missing standard '{terms_map[en_t]}': {vt_plain[:75]}")
                            break

            # 8. Monolingual low-FP smells: passive 'bởi', 'của' chain, calques, AI slop, pronoun clash, dialect
            if passive_boi_re.search(vt_plain):
                add_warn("calque", f"{rel}:{k} -> passive '... bởi': {vt_plain[:90]}")
            elif len(vt_plain) < 160 and len(re.findall(r"\bcủa\b", vt_plain, re.IGNORECASE)) >= 3:
                add_warn("calque", f"{rel}:{k} -> dense 'của' (>=3): {vt_plain[:90]}")
            else:
                for pat, reason in calque_rules:
                    if is_cfg_key and "bạn có thể" in reason:
                        continue
                    if pat.search(vt_plain):
                        add_warn("calque", f"{rel}:{k} -> {reason}: {vt_plain[:90]}")
                        break

            # Pronoun clash inside same speaker/branch direct dialogue (excluding %Narration, $query | branches, and 'bạn' nouns)
            if is_prose_dialogue and "guidebook" not in kl:
                clashed = False
                for _, spk_txt in segs_v:
                    for branch in spk_txt.split("|"):
                        no_narr = _strip_sdv_tokens(_RE_NARR_PCT.sub(" ", branch))
                        no_friend = _FRIEND_PHRASE_RE.sub(" ", no_narr)
                        if _RE_BAN_WORD.search(no_friend) and _RE_INTIMATE_WORD.search(no_friend):
                            add_warn("pronoun_clash", f"{rel}:{k} -> mixed 'bạn' with intimate vocative: {no_narr[:85]}")
                            clashed = True
                            break
                    if clashed:
                        break

            # 8b. Five extended pronoun/persona checks (warnings — tracked via --cat)
            segs_k_all = [s.lower() for s in re.split(r"[._/\-]", k) if s]
            actor_key: str | None = None
            if not is_ev_file and segs_k_all:
                if segs_k_all[0] in all_char_names:
                    actor_key = segs_k_all[0]
                elif len(segs_k_all) >= 2 and segs_k_all[1] in all_char_names and segs_k_all[0] in (
                    "core", "dialogue", "marriage", "marriagedialogue", "gift", "gifts", "festivals", "romance",
                    "acceptgift", "acceptstardroptea", "ct",
                ):
                    actor_key = segs_k_all[1]
                # Skip guest speaker override when last segment names a different character (e.g. Claire.14hearts3.Victor)
                if actor_key and len(segs_k_all) >= 3 and segs_k_all[-1] in all_char_names and segs_k_all[-1] != actor_key:
                    actor_key = segs_k_all[-1]

            # (i) mid_cap_pronoun: capitalized Anh/Em/Tôi/Cậu/Chị mid-sentence in prose
            is_title_item = "items-locations" in rel_l or "guidebook" in kl or kl.endswith((".name", ".displayname", ".title"))
            if not is_cfg_key and not is_title_item and _VI_DIAC_RE.search(vt_plain):
                for _, spk_txt in segs_v:
                    found_cap = False
                    for chunk in re.split(r"#\$[be]#|\||\^", spk_txt):
                        c_plain = _strip_sdv_tokens(chunk)
                        cleaned_cap = _RE_MID_CAP_EXCEPT.sub(" ", c_plain)
                        m_cap = _RE_MID_CAP_PRONOUN.search(cleaned_cap)
                        if m_cap:
                            add_warn("mid_cap_pronoun", f"{rel}:{k} -> '{m_cap.group(0)}': {c_plain[:85]}")
                            found_cap = True
                            break
                    if found_cap:
                        break

            # (ii) female_hard_anh: female romanceable NPC saying 'em ... anh' without ${} or ^
            if is_prose_dialogue and actor_key in female_rom_names and "${" not in v and "^" not in v:
                no_narr_f = _strip_sdv_tokens(_RE_NARR_PCT.sub(" ", v)).lower()
                no_narr_f = _RE_ANH_NON_VOC.sub(" ", no_narr_f)
                if re.search(r"(?<!\w)em(?!\w)", no_narr_f) and re.search(r"(?<!\w)anh(?!\w)", no_narr_f):
                    add_warn("female_hard_anh", f"{rel}:{k} [{actor_key}] -> hardcoded 'em - anh': {vt_plain[:85]}")

            # (iii) teen_toi: teen NPC self-referring as 'tôi'
            if is_ev_file or _EVENT_CMD_RE.search(v):
                for actor, line in segs_v:
                    if actor and actor.lower() in teen_names:
                        if any(tf.search(line) for tf in teen_forbid):
                            add_warn("teen_toi", f"{rel}:{k} [{actor}] -> teen uses 'tôi': {line[:85]}")
                            break
            elif is_prose_dialogue and actor_key in teen_names:
                is_addr_teen = ".arrival." in kl or bool(re.search(rf"\b{re.escape(actor_key)}\b\s*(?:ạ|ơi|,|!|\?)", v, re.IGNORECASE))
                if not is_addr_teen:
                    no_narr_t = _strip_sdv_tokens(_RE_NARR_PCT.sub(" ", v))
                    if any(tf.search(no_narr_t) for tf in teen_forbid):
                        add_warn("teen_toi", f"{rel}:{k} [{actor_key}] -> teen uses 'tôi': {no_narr_t[:85]}")

            # (iv) cung_spam: 'em ... cưng' from female NPC, 'cưng' in Bad_* fight lines, and per-NPC >25% marriage rate
            if is_prose_dialogue and not is_cfg_key:
                no_narr_c = _strip_sdv_tokens(_RE_NARR_PCT.sub(" ", v))
                has_cung = bool(_RE_CUNG_VOC.search(no_narr_c))
                if ("marriage" in kl or "spouse" in kl) and actor_key:
                    marr_cung_stats[(mod_uid_l, actor_key)][1] += 1
                    if has_cung:
                        marr_cung_stats[(mod_uid_l, actor_key)][0] += 1
                if has_cung:
                    if ("bad_" in kl or ".bad." in kl or "_bad_" in kl):
                        add_warn("cung_spam", f"{rel}:{k} -> 'cưng' in Bad/fight line: {no_narr_c[:85]}")
                    elif actor_key in female_names and re.search(r"(?<!\w)em(?!\w)", no_narr_c.lower()):
                        add_warn("cung_spam", f"{rel}:{k} [{actor_key}] -> female 'em - cưng': {no_narr_c[:85]}")

            # (v) peer_cau_co: '${cậu^cô}$' used by non-elder peer NPC
            if not is_cfg_key and _RE_PEER_CAU_CO.search(v) and actor_key not in elder_names:
                add_warn("peer_cau_co", f"{rel}:{k} -> '${{cậu^cô}}$' peer vocative: {v[:85]}")

            # (vi) player_gender_hardcode: hardcoded Male OR Female player without ${...^...}$ / ^
            is_mail_file = ("mail" in rel_l or "quests" in rel_l)
            if not is_cfg_key and not is_title_item:
                has_gender_tok = ("${" in v) or ("^" in v and not is_mail_file)
                if en_v and not is_mail_file and _RE_EN_CARET_SPLIT.search(en_v) and not has_gender_tok and _RE_GENDERED_VI.search(v):
                    add_warn("player_gender_hardcode", f"{rel}:{k} -> dropped EN M^F gender split: {v[:85]}")
                elif not has_gender_tok and is_prose_dialogue:
                    v_pg = _strip_sdv_tokens(_RE_NARR_PCT.sub(" ", v))
                    m_mhard = _RE_MALE_HARD_PLAYER.search(v_pg)
                    m_fhard = _RE_FEM_HARD_PLAYER.search(v_pg)
                    if m_mhard:
                        add_warn("player_gender_hardcode", f"{rel}:{k} -> hardcoded male player '{m_mhard.group(0)}': {v_pg[:80]}")
                    elif m_fhard:
                        add_warn("player_gender_hardcode", f"{rel}:{k} -> hardcoded female player '{m_fhard.group(0)}': {v_pg[:80]}")
                    elif actor_key and not is_ev_file and (actor_key in male_names or actor_key in teen_names or actor_key in child_names):
                        v_chi = _RE_CHI_NON_PLAYER.sub(" ", v_pg)
                        if _RE_CHI_VOC.search(v_chi) and not re.search(r"\bchị\b.{0,20}\b(?:của|nhà|ấy)\b", v_chi, re.IGNORECASE):
                            add_warn("player_gender_hardcode", f"{rel}:{k} [{actor_key}] -> hardcoded female player 'chị' (use ${{anh^chị}}$): {v_pg[:80]}")
                    elif actor_key in child_names and not is_ev_file:
                        v_chuco = _RE_CHUCO_NON_PLAYER.sub(" ", v_pg)
                        if _RE_CHILD_HARD_CHUCO.search(v_chuco):
                            add_warn("player_gender_hardcode", f"{rel}:{k} [{actor_key}] -> child hardcodes 'chú/cô' (use ${{chú^cô}}$): {v_pg[:80]}")

            # (vii) wizard_gender_conflict: RomRas (Female Wizard) conflict check
            if not is_cfg_key and not kl.endswith((".false", "_male", "_male1", "_male2", "_male3")) and ".masc." not in kl:
                if "rasmodia" in kl and kl.endswith(".true") and re.search(r"\bRasmodius\b", v):
                    add_warn("wizard_gender_conflict", f"{rel}:{k} -> 'Rasmodius' inside RomRas .True branch: {v[:85]}")
                elif (_RE_WIZ_REF.search(v) or "wizard" in kl or "rasmod" in kl) and _RE_WIZ_MALE_CONFLICT.search(v):
                    add_warn("wizard_gender_conflict", f"{rel}:{k} -> male Wizard pronoun conflicts with RomRas: {v[:85]}")

            for pat in south_safe:
                if pat.search(v):
                    add_warn("south_safe", f"{rel}:{k} -> {v[:80]}")
                    break
            for pat in south_rev:
                if pat.search(v):
                    add_warn("south_review", f"{rel}:{k} -> {v[:80]}")
                    break
            for pat in slop_res:
                if pat.search(vt_plain):
                    add_warn("ai_slop", f"{rel}:{k} -> {vt_plain[:90]}")
                    break

    for (m_uid, npc_k), (cung_cnt, tot_cnt) in sorted(marr_cung_stats.items()):
        if tot_cnt >= 10 and (cung_cnt / tot_cnt) > 0.25:
            add_warn("cung_spam", f"{m_uid}:{npc_k} -> marriage 'cưng' rate {cung_cnt}/{tot_cnt} ({cung_cnt*100/tot_cnt:.0f}% > 25%)")

    err_cats: dict[str, int] = defaultdict(int)
    for c, _ in errs:
        err_cats[c] += 1

    print(f"lint-vi summary: errors={len(errs)} {dict(err_cats)} | warnings={dict(warns)}")
    lim = args.limit
    if args.cat:
        for req_cat in [c.strip() for c in args.cat.split(",") if c.strip()]:
            cat_u = req_cat.upper()
            matched_errs = [msg for c, msg in errs if c == cat_u or req_cat.lower() in c.lower()]
            matched_warns = warn_details.get(req_cat, [])
            if matched_errs:
                print(f"  Errors [{req_cat}] ({len(matched_errs)}):")
                for m in matched_errs[:lim]:
                    print(f"    [ERR] {m}")
            if matched_warns:
                print(f"  Warnings [{req_cat}] (total={warns.get(req_cat, len(matched_warns))}, showing {min(lim, len(matched_warns))}):")
                for m in matched_warns[:lim]:
                    print(f"    [WARN:{req_cat}] {m}")
    else:
        for _, msg in errs[:lim]:
            print(f"  [ERR] {msg}")
        if len(errs) > lim:
            print(f"  ... and {len(errs) - lim} more errors (use --cat <CAT> or --limit)")
        for sample_cat in ("calque", "ai_slop"):
            if warn_details[sample_cat]:
                print(f"  {sample_cat} samples (top {min(5, len(warn_details[sample_cat]))} of {warns[sample_cat]}):")
                for s in warn_details[sample_cat][:5]:
                    print(f"    [{sample_cat.upper()}] {s}")

    if args.strict and errs:
        sys.exit(1)


def cmd_progress(args):
    """Show Vietnamese translation coverage per mod compared against i18n/en/."""
    en_root = I18N_ROOT / "en"
    vi_root = I18N_ROOT / "vi"
    rows = []

    for core in ("_launcher.json", "_smapi.json"):
        en_d = json.loads((en_root / core).read_text(encoding="utf-8"))
        vi_f = vi_root / core
        vi_d = json.loads(vi_f.read_text(encoding="utf-8")) if vi_f.exists() else {}
        rows.append((core, len(en_d), len(vi_d)))

    en_mods = en_root / "mods"
    for item in sorted(en_mods.iterdir()):
        uid = item.stem if item.is_file() else item.name
        en_cnt = sum(len(d) for _, d in _load_locale_mod_files("en", uid))
        vi_cnt = sum(len(d) for _, d in _load_locale_mod_files("vi", uid))
        rows.append((uid, en_cnt, vi_cnt))

    tot_en = sum(r[1] for r in rows)
    tot_vi = sum(r[2] for r in rows)
    done_mods = sum(1 for _, e, v in rows if v >= e and e > 0)
    partial_mods = sum(1 for _, e, v in rows if 0 < v < e)
    print(f"=== Vietnamese (vi) Progress: {tot_vi:,} / {tot_en:,} keys ({tot_vi*100/max(tot_en,1):.2f}%) ===")
    print(f"  Completed: {done_mods}/{len(rows)} | Partial: {partial_mods} | Pending: {len(rows)-done_mods-partial_mods}")
    for name, e, v in sorted(rows, key=lambda x: (-x[2], -x[1]))[:20]:
        if v > 0 or args.all:
            pct = v * 100 / max(e, 1)
            print(f"  {pct:5.1f}% | {v:6d}/{e:6d} | {name}")


def main():
    p = argparse.ArgumentParser(description="Centralized i18n SSOT tool")
    sub = p.add_subparsers(dest="cmd", required=True)

    p_ing = sub.add_parser("ingest", help="Ingest SMAPI, Launcher, and mod i18n into i18n/en/")
    p_ing.add_argument("--strip-legacy", action="store_true", help="Remove migrated per-mod i18n/ folders")
    p_ing.set_defaults(func=cmd_ingest)

    p_ext = sub.add_parser("externalize", help="Externalize hardcoded CP Entries in mods-content/ to i18n/en/")
    p_ext.add_argument("--dry-run", action="store_true", help="Preview without writing changes")
    p_ext.set_defaults(func=cmd_externalize)

    p_ver = sub.add_parser("verify", help="Verify centralized i18n integrity")
    p_ver.set_defaults(func=cmd_verify)

    p_st = sub.add_parser("stats", help="Show i18n statistics")
    p_st.set_defaults(func=cmd_stats)

    p_imp = sub.add_parser("import-pack", help="Import community VI JSON(s) into i18n/vi/mods/<UniqueID>")
    p_imp.add_argument("--mod", required=True, help="Target mod UniqueID")
    p_imp.add_argument("--src", nargs="+", required=True, help="Source JSON file(s) or directory")
    p_imp.add_argument("--dry-run", action="store_true", help="Preview without writing")
    p_imp.set_defaults(func=cmd_import_pack)

    p_nor = sub.add_parser("normalize-north", help="Normalize safe Southern dialect words to Northern standard")
    p_nor.add_argument("--mod", help="Single mod UniqueID (default: all i18n/vi)")
    p_nor.add_argument("--apply", action="store_true", help="Write changes in-place")
    p_nor.set_defaults(func=cmd_normalize_north)

    p_lnt = sub.add_parser("lint-vi", help="Bilingual & actor-aware Vietnamese LQA linter")
    p_lnt.add_argument("--mod", help="Single mod UniqueID (default: all i18n/vi)")
    p_lnt.add_argument("--strict", action="store_true", help="Exit 1 on errors")
    p_lnt.add_argument("--cat", help="Inspect specific error/warning category (e.g. calque, token_crit, mixed_en, glossary)")
    p_lnt.add_argument("--limit", type=int, default=25, help="Max detailed lines to print (default: 25)")
    p_lnt.set_defaults(func=cmd_lint_vi)

    p_prg = sub.add_parser("progress", help="Show vi translation progress")
    p_prg.add_argument("--all", action="store_true", help="Show pending mods too")
    p_prg.set_defaults(func=cmd_progress)

    args = p.parse_args()
    args.func(args)


if __name__ == "__main__":
    main()
