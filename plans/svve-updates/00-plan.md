# Kế hoạch phát hành và cập nhật SVVE trên Android

## Bản cài đặt đầu tiên

Phát hành **Stardew Valley Very Expanded (SVVE)** dưới dạng một APK cho mỗi kiến trúc hỗ trợ. APK chứa game gốc, runtime và toàn bộ nội dung để chơi offline ngay sau khi cài. Chạm biểu tượng SVVE để mở thẳng game. Dùng tạm biểu tượng của launcher hiện có.

- Đóng gói ảnh, bản đồ, âm thanh và dữ liệu dưới dạng từng asset của APK. Game đọc từng asset khi cần. Ảnh và âm thanh cần tua được lưu ở dạng APK có thể đọc trực tiếp theo offset.
- Lần đầu chỉ ghi phần khởi tạo cần đường dẫn thật vào bộ nhớ nội bộ, gồm manifest mod, DLL, cấu hình và các pack dùng API đọc file trực tiếp. Đo riêng thời gian chuẩn bị phần này và thời gian tải game.
- Build vẫn dùng archive trên máy để tạo danh mục và delta. Dữ liệu phát hành trong APK dùng bố cục asset mới.

## Package ID

Dùng đúng package ID **`com.qninhdt.svve`** cho bản phát hành đầu tiên. Android cài SVVE như một ứng dụng mới, với vùng dữ liệu và tùy chọn riêng.

- Từ bản `com.qninhdt.svve` đầu tiên, giữ package ID và cùng khóa ký Android cho các bản public, đồng thời tăng `versionCode` mỗi lần phát hành APK. Cập nhật cấu hình build, tên output APK, task affinity, FileProvider và các đường dẫn ADB để dùng package ID mới.
- Công tắc **SVVE AI Portraits** trong **Options** dùng cấu hình của riêng pack `VeryExpanded.HDPortraits`. Cập nhật nội dung sẽ giữ lựa chọn này.

## Ba loại cập nhật

| Thay đổi | Artifact trên GitHub Releases | Luồng trên thiết bị |
| --- | --- | --- |
| Mod, chân dung, bản dịch | Manifest, delta nội dung và gói nội dung đầy đủ mới nhất | Chọn đúng delta từ phiên bản đang cài. Nếu bản nguồn quá cũ, tải gói nội dung đầy đủ |
| SMAPI và assembly store của game | Gói runtime theo `versionCode` của APK | Thử nạp trong thư mục riêng và xác nhận khi menu chính xuất hiện. Nếu khởi động thất bại, lần mở tiếp theo dùng lại bản trước. |
| Launcher, tài nguyên game gốc, native và Android | Bản vá từ APK liền trước và APK đầy đủ | Phục dựng APK, xác minh SHA-256, package ID, chữ ký và `versionCode`, rồi mở trình cài đặt Android |

APK chứa một phiên bản nội dung mặc định. Danh mục nội dung đang chơi xác định asset nào đọc từ APK, file nào đọc từ vùng ghi nội bộ và file nào đã bị xóa. Delta và gói đầy đủ chỉ ghi các file cần khác với dữ liệu đọc trực tiếp từ APK. Một bản APK mới giữ phiên bản nội dung đã tải khi các file của nó còn đủ và còn tương thích. Khi manifest mới yêu cầu ứng dụng mới hơn, menu hướng dẫn cài APK trước khi áp dụng nội dung tương ứng.

## Manifest, delta và chính sách lưu file

- Mỗi release stable có một manifest JSON cùng chữ ký. Manifest ghi phiên bản ứng dụng, `versionCode` tối thiểu, phiên bản nội dung, APK theo kiến trúc, delta theo phiên bản nguồn và gói nội dung dự phòng. Mỗi artifact có URL, dung lượng và SHA-256. Khóa xác minh được đóng trong APK.
- Build tạo danh sách file do pack quản lý kèm SHA-256. Delta chứa file mới hoặc đã sửa và danh sách đường dẫn cần xóa. Ví dụ, delta từ nội dung `22` lên `24` chứa ba ảnh mới nếu đó là ba file duy nhất thay đổi. File cấu hình người chơi và save nằm ngoài các đường dẫn được áp dụng.
- Giữ **một APK mới nhất cho mỗi kiến trúc phát hành**, **một gói nội dung đầy đủ mới nhất** và **delta từ tối đa 12 phiên bản nội dung gần nhất**. Release chỉ đổi nội dung trỏ đến APK hiện hành, kể cả khi APK đó nằm ở một release cũ hơn.
- Script upload lên release nháp và xác minh các file trước khi công bố. Sau khi manifest công khai và các URL đã xác minh tải được, script xóa những asset đã hết hạn và giữ tag cùng ghi chú. Chỉ xóa APK cũ khi manifest mới đã trỏ tới APK thay thế đúng kiến trúc. Sau 100 lần phát hành APK, số APK được giữ vẫn theo chính sách trên.

## Tải và áp dụng trong game

1. Nút **Cập nhật** nằm trên màn hình chính của Stardew Valley. Dùng hộp thoại Material với phiên bản ứng dụng, phiên bản nội dung, phiên bản mới, dung lượng tải, nút kiểm tra và công tắc thông báo. Khi bật thông báo, game kiểm tra GitHub lúc vào màn hình chính.
2. Tải theo luồng vào vùng tạm, hiển thị số byte đã tải và tổng dung lượng. Kiểm tra chữ ký manifest, kích thước, hash và đường dẫn hợp lệ. Nếu URL của một artifact đã được dọn, làm mới manifest để chọn URL hiện hành.
3. Khi delta sẵn sàng, yêu cầu khởi động lại. Trước khi SMAPI nạp mod, ghi nhật ký áp dụng và chỉ giữ bản phục hồi của các file bị thay hoặc xóa. Ghi phiên bản mới sau khi hoàn tất. Lần mở sau dùng nhật ký để phục hồi nếu quá trình trước bị gián đoạn. Giữ nhật ký đến khi vào được menu chính để có thể khôi phục nếu mod gây lỗi khi nạp.
4. Với APK, kiểm tra định danh và chữ ký của file tải rồi chuyển cho trình cài đặt Android để người chơi xác nhận. Hộp thoại báo rõ khi Android yêu cầu cấp quyền cài APK từ SVVE.

## Thứ tự triển khai và nghiệm thu

| Mốc | Kiểm thử để hoàn tất |
| --- | --- |
| APK độc lập và package ID mới | Xác nhận `com.qninhdt.svve` và bố cục asset trên APK đã ký. Cài sạch trên emulator, mở thẳng game và tạo farm offline. Đo thời gian và dung lượng ghi khi mở lần đầu. |
| Tạo và phát hành delta | So sánh fixture có ba file sửa, một file mới và một file bị xóa. Kiểm tra file tải, tổng số byte và việc chọn delta khi bỏ qua phiên bản. Kiểm tra gói nội dung dự phòng và quy trình dọn asset |
| Updater trong game | Chạy với endpoint mô phỏng GitHub Releases. Thử mất mạng, hết dung lượng, hash hoặc chữ ký sai, và tắt app giữa lúc áp dụng. Xác nhận quay lại bản dùng được, giữ save và giữ trạng thái tắt chân dung AI |
| APK update và thiết bị thật | Cài đè từ bản mới đầu tiên lên bản mới nhất bằng khóa ký phát hành. Đo dung lượng tải, dung lượng tạm, RAM, thời gian mở game và tải save trên thiết bị arm64. Kiểm tra một release GitHub thật khi có artifact phát hành |
