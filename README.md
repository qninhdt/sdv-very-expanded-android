# Stardew Valley Very Expanded — Single-APK Android Monorepo

Monorepo gộp **SMAPI Android Launcher (`abc.smapi.gameloader`)**, **SMAPI 4.5.2.1 Android**, **các mod C# build từ source**, và **toàn bộ gói mod Stardew Valley Very Expanded (đã giải nén + vá lỗi Android)** để xuất ra **1 file APK duy nhất**.

Khi mở APK lần đầu (hoặc nâng cấp bản build mới), Launcher tự động giải nén SMAPI + toàn bộ modpack vào máy (luôn giữ nguyên `files/Saves/`), sau đó tự load `com.chucklefish.stardewvalley` chính hãng như Launcher gốc.

## Cấu trúc Single-Source-of-Truth (SSOT)

- `launcher/` — `SMAPI-Android-Launcher` (.NET 9 Android, `arm64-v8a`, tích hợp `BundleProvisioner`).
- `smapi/` — `SMAPI-Android-1.6` (nhánh `sync/4.5.2`).
- `mods-src/` — Source code C# của các mod ta trực tiếp sửa/tối ưu (Phase 1: `SpaceCore 1.28.4-nrt.3`).
- `mods-prebuilt/` — Các mod C# chưa cần sửa source (khi promote 1 mod lên `mods-src/`, xóa bản cũ ở đây — `pack-bundle.py` chặn lỗi trùng ID).
- `mods-content/` — 65 Content Packs thuần data/asset (JSON, TMX, PNG, OGG) đã giải nén sẵn để tối ưu trực tiếp ở Phase 2.
- `mods-overrides/` — Chính sách mod bị tắt (`pack-policy.json`) và config override (`ItsStardewTime/config.json`).
- `tools/` — Script build SMAPI, build mods, IL patcher (`PatchSwordAndSorcery`), static `HarmonyVerifier`, đóng bundle, build APK và cấu hình Emulator.
- `game-refs/` *(gitignored)* — 6 DLL trích từ Stardew Valley Android `1.6.15.3`.
- `dist/` *(gitignored)* — Output `SDV-VeryExpanded-latest.apk`.

## Lệnh build nhanh

```bash
make smapi     # Build SMAPI 4.5.2.1 Android + build/game-sdk/
make mods      # Build các mod C# trong mods-src/ (SpaceCore, ...)
make bundle    # Gộp SSOT + IL patch + static Harmony verify -> build/bundle/modpack.zip
make apk       # Xuất 1 file APK duy nhất -> dist/SDV-VeryExpanded-latest.apk
```

## Kiểm thử với Emulator (cấu hình Redmi Note 13 Pro+ 5G)

```bash
./tools/emulator/setup-emulator.sh          # Tạo AVD 1220x2712, API 35, x86_64 + KVM + libndk
./tools/emulator/run-emulator.sh            # Chạy AVD
adb install -r dist/SDV-VeryExpanded-latest.apk
```
