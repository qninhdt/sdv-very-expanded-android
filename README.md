# Stardew Valley Very Expanded — Single-APK Android Monorepo

APK **Stardew Valley Very Expanded (SVVE)** chứa Stardew Valley Android 1.6.15.3, SMAPI 4.5.2.1 và toàn bộ modpack. Chạm biểu tượng SVVE để mở thẳng game.

Game đọc ảnh, bản đồ, âm thanh và dữ liệu của pack từ từng asset trong APK. Lần mở đầu tiên chỉ chuẩn bị những file cần đường dẫn thật trong bộ nhớ nội bộ của `com.qninhdt.svve`. APK chứa đủ dữ liệu để cài và chơi offline.

## Cấu trúc Single-Source-of-Truth (SSOT)

- `launcher/` — Ứng dụng SVVE (.NET 11 Android), khởi động game và quản lý cập nhật.
- `smapi/` — `SMAPI-Android-1.6` (nhánh `sync/4.5.2`).
- `mods-src/` — Source code C# của các mod ta trực tiếp sửa/tối ưu (Phase 1: `SpaceCore 1.28.4-nrt.3`).
- `mods-prebuilt/` — Các mod C# chưa cần sửa source (khi promote 1 mod lên `mods-src/`, xóa bản cũ ở đây — `pack-bundle.py` chặn lỗi trùng ID).
- `mods-content/` — 65 Content Packs thuần data/asset (JSON, TMX, PNG, OGG) đã giải nén sẵn để tối ưu trực tiếp ở Phase 2.
- `mods-overrides/` — Chính sách mod bị tắt (`pack-policy.json`) và config override (`ItsStardewTime/config.json`).
- `tools/` — Script build SMAPI, build mods, IL patcher (`PatchSwordAndSorcery`), static `HarmonyVerifier`, đóng bundle, build APK ARM64.
- `game-refs/` *(gitignored)* — 6 DLL dùng để build. Script đóng gói lấy dữ liệu game từ `game-refs/official-apk/split_content.apk` và mã game từ `split_config.arm64_v8a.apk`. Có thể trỏ đến thư mục APK khác bằng `SVVE_GAME_APK_DIR`.
- `dist/` *(gitignored)* — Output `SDV-VeryExpanded-latest.apk`.

## Lệnh build nhanh

```bash
make smapi     # Build SMAPI 4.5.2.1 Android + build/game-sdk/
make mods      # Build các mod C# trong mods-src/ (SpaceCore, ...)
make bundle    # Gộp SSOT + IL patch + static Harmony verify -> build/bundle/modpack.zip
make apk       # APK arm64 -> dist/SDV-VeryExpanded-latest.apk
python3 tools/update-tests/test_release.py   # Tạo gói mẫu, chạy bộ kiểm thử .NET và khôi phục APK
```

## Cài đặt trong game

- Khi khởi động, thanh tiến độ theo dõi quá trình nạp mod, khởi tạo mod và nạp dữ liệu game. SMAPI vẫn ghi log vào file để chẩn đoán lỗi.
- Nút **Cập nhật** nằm ở góc dưới bên trái menu chính, phía trên nút cấu hình mod. Bấm để xem phiên bản và dung lượng tải. Bật thông báo để tự kiểm tra GitHub khi vào menu. Game chỉ tải gói khi bạn xác nhận.
- SVVE ưu tiên gói thay đổi nhỏ nhất phù hợp với phiên bản nội dung đang dùng và áp dụng khi mở lại game. Nếu nội dung yêu cầu ứng dụng mới hơn, Android sẽ yêu cầu xác nhận cài APK trước.
- Trong game, vào **Options → SVVE AI Portraits** để đổi **Enabled** và lưu. Công tắc dùng cấu hình của riêng pack `VeryExpanded.HDPortraits`.

## GitHub Releases

Chỉ phát hành APK ARM64. Người dùng bản cũ cần cài một lần bản APK có bộ cập nhật mới. Các bản sau dùng nút **Cập nhật** ở menu chính. Nếu một release đổi cả runtime và nội dung, cập nhật runtime trước rồi mở lại menu để tải nội dung.

| Thay đổi | Gói người chơi tải |
| --- | --- |
| Mod DLL, bản đồ, ảnh, âm thanh, JSON, bản dịch mod và SMAPI | Delta từ một trong 12 phiên bản nội dung gần nhất nếu nhỏ hơn gói đầy đủ. Save và cấu hình riêng nằm ngoài danh sách cập nhật. |
| SMAPI hoặc assembly store của game | Gói runtime tích lũy theo đúng `versionCode` của APK. Bản vá SMAPI dùng lại game assemblies có sẵn. |
| Launcher, bản dịch launcher, thư viện native, tài nguyên Android hoặc dữ liệu game gốc | Bản vá nhị phân từ APK liền trước nếu có lợi. Phiên bản khác dùng APK đầy đủ. |

Giữ khóa ký Android trong `signing/ve-release.keystore` và cấu hình khóa trong `signing/keystore.env`. Dùng `signing/update-private.pem` để ký manifest và nhúng `signing/update-public.pem` vào APK. Sao lưu khóa riêng an toàn.

### Chuẩn bị bản phát hành

```bash
make release
# Hoặc chạy offline với lịch sử cục bộ theo thứ tự mới nhất trước
make release TAG=v1.0.7 HISTORY="build/release-v1.0.6 build/release-v1.0.2-arm64"
```

`make release` đọc lịch sử bằng GitHub CLI, tăng số cuối của tag dạng `vX.Y.Z` nếu chưa đặt `TAG`, rồi chuẩn bị file trong `build/release-<tag>/`. APK mới nằm trong `dist/`. Lệnh này chỉ tạo file cục bộ. Giữ APK đã ký lần trước trong `dist/` hoặc truyền `RELEASE_ARGS="--previous-apk /path/to/old.apk"`. Mã SHA-256 của APK nguồn phải khớp lịch sử. Nếu thay đổi phụ thuộc đòi hỏi APK tối thiểu khác, truyền `--minimum-app-code`. Kiểm tra tương thích mod và runtime trước khi phát hành.

### Công bố

Khi đã có tag trên GitHub và file ghi chú, dùng thư mục đầu ra mới. Ví dụ sau **công bố release và dọn các gói cũ** sau khi kiểm tra upload.

```bash
make release TAG=v1.0.7 RELEASE_ARGS="--publish --notes notes.md --output build/public-v1.0.7"
```

Có thể dùng trực tiếp `python3 tools/release-svve.py --help` nếu đã có bundle. Khi chỉ định APK thủ công bằng `--apk`, đặt `--content-version` và `--minimum-app-code` đúng với dữ liệu trong APK. Với `--publish`, script lấy lịch sử đã ký từ GitHub và tải APK nguồn nếu thiếu trên máy.

### Khôi phục và dung lượng

Game giữ phiên bản trước cho đến khi bản cập nhật nội dung hoặc runtime mở được menu chính. Nếu ứng dụng dừng trước đó, lần khởi động tiếp theo sẽ phục hồi bản trước. Bản vá APK cần chỗ trống cho cả file vá và APK khôi phục, chưa tính chỗ trống Android cần để cài. Nếu khôi phục thất bại, hộp thoại cho phép xác nhận tải bản đầy đủ. Android vẫn yêu cầu xác nhận cài APK.

Xem [kế hoạch cập nhật](plans/svve-updates/00-plan.md) để kiểm tra trên thiết bị.
