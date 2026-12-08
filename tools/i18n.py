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
from collections import defaultdict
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
    cleaned = re.sub(r",\s*([}\]])", r"\1", "".join(out))
    # Quote bare numeric object keys used by some SMAPI JSON5 files (e.g. Data/Quests Fields { 2: "..." })
    cleaned = re.sub(r'([{,\s])(\d+)\s*:', r'\1"\2":', cleaned)
    return json.loads(cleaned)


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
            val = bytes(raw, "utf-8").decode("unicode_escape")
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

    args = p.parse_args()
    args.func(args)


if __name__ == "__main__":
    main()
