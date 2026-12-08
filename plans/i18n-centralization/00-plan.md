# Centralized i18n Architecture & Migration Plan (English-First SSOT)

## 1. Problem Statement & Audit Findings

Across the monorepo, localization strings were scattered across 4 independent layers with inconsistent formats, ~20 unused languages, and hardcoded text mixed into content/code:

| Layer | Manifests | With `i18n/` | Without `i18n/` | Languages Found | Notes |
|---|---|---|---|---|---|
| `mods-content/` | 67 | 35 | 32 | 20 (~7.17 MB) | Mixed flat `default.json` and folder `i18n/Default/*.json`; ~288 hardcoded CP `Entries`, ~309 hardcoded `DisplayName`/`Description`, 16 `ConfigSchema` descriptions |
| `mods-prebuilt/` | 45 | 31 | 14 | 17 (~1.32 MB) | 44/45 use SMAPI `Helper.Translation`; 1 exception (`PredictReactionToGift.dll`) reads `/i18n/` from disk directly |
| `mods-src/` | 6 | 3 | 3 | 11 (~18 KB) | `AndroidUIFixes` and `CalendarAnniversary` have no `i18n/` yet |
| `launcher/` | 1 | `L10nTool.cs` | `BundleProvisioner.cs` | 6 | Hardcoded C# dictionary (47 keys) + hardcoded bundle progress strings |

- **Total existing `i18n` default keys**: ~64,066 across 68 mods (top 4: Ridgeside Village `17,519`, SVE `11,317`, East Scarp NPCs `11,021`, Sword & Sorcery `6,278`).
- **Upstream JSON defects found**: `Sword & Sorcery/i18n/default/Handbook.json` and `ItsStardewTime/i18n/default.json` contain unescaped control characters.
- **Key architectural insight**: Because this monorepo builds **SMAPI**, **ContentPatcher**, and **Launcher** from source, 100% of standard mods and ContentPatcher packs load translations through a single bottleneck: `SCore.ReloadTranslations()` in `smapi/src/SMAPI/Framework/SCore.cs`.

---

## 2. Target Architecture (Single Source of Truth)

### 2.1 Core Principles
1. **Single central `i18n/` tree** at repo root and at `files/i18n/` on Android — zero scattered `*/i18n/` directories across 118 mods (except explicit disk-reading exceptions like `PredictReactionToGift`).
2. **English-first (`en`)**: Phase 1 establishes a 100% clean, verified `i18n/en/` baseline covering Launcher, SMAPI core, and all mods (including dialogues, events, mail, quests, items, configs, and externalized hardcoded strings).
3. **`en` doubles as `default` fallback**: SMAPI loads `i18n/en/` as both `"en"` and `"default"`. When Phase 2 (`vi`) begins, untranslated keys gracefully fall back to `en` — never showing `(no translation: ...)`.
4. **Vanilla Stardew Valley separation**:
   - **Phase 1 (`en`)**: Vanilla English XNBs already ship inside the official `com.chucklefish.stardewvalley` APK. Do **not** duplicate vanilla English into `i18n/en/`.
   - **Phase 2 (`vi`)**: Because vanilla Stardew Valley has no built-in Vietnamese, vanilla Vietnamese + custom language registration (`Data/AdditionalLanguages`) + Vietnamese font pack will be added as a dedicated module loaded only when `vi` is active.
5. **Fast incremental provisioning**: `i18n/` is packaged into its own `bundle/i18n.zip` (~1.5 MB) with its own SHA-256 in `bundle-manifest.json`, so translation edits never trigger re-extracting the 14,000-file `modpack.zip`. Launcher reads `_launcher.json` from embedded APK Assets (`Assets/i18n/<locale>/_launcher.json`) so UI localization works immediately before first-boot extraction.

### 2.2 Repository & Runtime Folder Structure

```text
i18n/
├── manifest.json                         # Schema version, active locales, split threshold, exceptions
├── glossary.json                         # (Phase 2) Shared terminology & pronoun rules for translators
└── en/                                   # Canonical English SSOT (also serves as SMAPI "default" fallback)
    ├── _launcher.json                    # Android Launcher UI (embedded into APK Assets/i18n/en/)
    ├── _smapi.json                       # SMAPI core messages (replaces smapi/src/SMAPI/i18n/)
    └── mods/
        ├── <UniqueID>.json               # Small/medium mods (< 1,000 keys): 1 flat JSON file per mod
        └── <UniqueID>/                   # Large mods (>= 1,000 keys): split by semantic category
            ├── config-ui.json            # GMCM configs, HUD, UI strings
            ├── items-locations.json      # Objects, crops, shops, locations, NPC display names
            ├── quests-mail.json          # Quests, mail, special orders
            ├── festivals.json            # Festivals, movies
            ├── dialogue.json             # NPC dialogue, marriage, engagement, gift tastes
            ├── events.json               # Cutscenes & event scripts
            └── misc.json                 # Remaining keys
```

### 2.3 JSON Format Specification
- **Strict JSON (RFC 8259)**: no comments (`//`, `/* */`), no trailing commas, no raw control characters.
- **Encoding & Formatting**: UTF-8 without BOM, LF (`\n`) line endings, 2-space indent, `ensure_ascii=false` (preserve Unicode characters literally), keys sorted case-insensitively.
- **Flat 1-level schema**: `Record<string, string>` (`Dictionary<string, string>`), required by SMAPI's `JsonHelper.ReadJsonFileIfExists<Dictionary<string, string>>`.
- **Case-insensitive uniqueness**: No two keys within the same `<UniqueID>` (even across split category files) may collide under `OrdinalIgnoreCase`.
- **Key naming**:
  - Preserve existing mod keys verbatim (C# DLLs and `{{i18n:...}}` depend on exact names).
  - Newly externalized hardcoded keys use prefix `ext.<category>.<slug>` (e.g., `ext.dialogue.*`, `ext.event.*`, `ext.mail.*`, `ext.object.*`, `ext.config.*`, `ext.ui.*`).
  - Launcher uses semantic keys (e.g., `nav.home`, `action.play_game`, `bundle.installing_title`) or clean key mapping in `_launcher.json`.

---

## 3. Implementation Phases

### Phase 1 — English Centralized i18n SSOT (Current Execution)
1. **SMAPI Central Loader (`smapi/src/SMAPI/Framework/SCore.cs`)**:
   - Add `ReadCentralTranslations(string relativeSubpath, out IList<string> errors, HashSet<string>? allowedLocales)` reading from `Path.Combine(Constants.DataPath, "i18n")`.
   - Load `_smapi.json` for SMAPI core and `mods/<UniqueID>.json` or `mods/<UniqueID>/*.json` (case-insensitive match) for each mod.
   - Map locale `"en"` into `"default"` fallback automatically when loading from central `i18n/`.
   - Keep fallback to per-mod `i18n/` only if no central entry exists (supports future user-added external mods cleanly).
2. **Launcher Central Loader (`launcher/Launcher/Tool/L10nTool.cs` + `BundleProvisioner.cs`)**:
   - Refactor `L10nTool` to load `Assets/i18n/<locale>/_launcher.json` from Android Assets (with `en` as fallback), removing hardcoded multi-language C# dictionaries.
   - Externalize `BundleProvisioner.cs` UI strings into `_launcher.json`.
   - Extend `BundleProvisioner.cs` to extract `bundle/i18n.zip` → `files/i18n/` atomically with its own `i18nSha256` tracking.
3. **CLI Tool (`tools/i18n.py`)**:
   - `ingest`: Collects `default` translations from SMAPI core + all mods in `mods-content/`, `mods-prebuilt/`, `mods-src/`, fixes upstream control-char defects, splits large mods (`>= 1000` keys) into semantic category files, writes canonical strict JSON to `i18n/en/`, and strips legacy `*/i18n/` folders from mods (respecting `exceptions` in `i18n/manifest.json`).
   - `externalize`: Scans `mods-content/` for hardcoded English text in CP `Entries` (Dialogue/Events/Mail/Quests/Strings/Festivals/GiftTastes), replaces with `{{i18n:ext.<...>}}`, and writes source English strings to `i18n/en/mods/<UniqueID>`.
   - `verify`: Runs in `pack-bundle.py` (like `HarmonyVerifier`) to enforce:
     - Strict JSON validity across all `i18n/` files.
     - Zero case-insensitive duplicate keys per mod.
     - Zero missing `{{i18n:...}}` references in `mods-content/` against `i18n/en/`.
     - Zero stray `*/i18n/` directories in staged mods (except configured exceptions).
     - Token & SDV control-code parity when multiple locales are present.
   - `stats`: Prints per-mod key counts and coverage summary.
4. **Build Pipeline Integration (`tools/pack-bundle.py`, `tools/build-apk.sh`, `Makefile`)**:
   - `pack-bundle.py`: runs `tools/i18n.py verify`, packs `build/bundle/i18n.zip`, records `i18n` entry (SHA-256, fileCount, sizeBytes) in `bundle-manifest.json`.
   - `build-apk.sh`: stages `i18n.zip` into `Assets/bundle/` and stages `i18n/<locale>/_launcher.json` into `Assets/i18n/<locale>/_launcher.json`.
   - `Makefile`: adds `push-i18n` target for instant `<1s` hot-reload on emulator/device.
5. **Migration & Verification**:
   - Run `tools/i18n.py ingest` + `externalize` on the repo.
   - Run `make smapi`, `make mods`, `make bundle`, `make apk-x64` (and `make apk`) to confirm zero build/verification errors.

### Phase 2 — Vietnamese Localization (Follow-up)
1. Enable `"vi"` in `i18n/manifest.json` and mirror `i18n/en/` → `i18n/vi/`.
2. Add Vanilla Vietnamese + `Data/AdditionalLanguages` (`vi`) + Vietnamese font verification (`FontSmasher`).
3. Translate in tiers using `i18n/glossary.json`:
   - Tier 1: `_launcher.json`, `_smapi.json`, UI/HUD/utility mods (~3,500 keys).
   - Tier 2: `config-ui.json`, `items-locations.json`, `quests-mail.json` of major expansions.
   - Tier 3: `festivals.json`, `dialogue.json`, `events.json` in NPC/chapter batches.
