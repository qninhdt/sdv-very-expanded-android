# Bổ sung Sunberry Village và East Scarp

## Phạm vi review

Đợt này gồm bản sửa ô xanh trên Android, sáu mod nội dung, một dependency tilesheet, locale tiếng Việt và kế hoạch chân dung cho các NPC nữ được đưa vào qua nhóm mod mới. **Đề xuất chân dung dừng ở thiết kế và prompt để duyệt.** Các bản APK của đợt tích hợp dùng chân dung gốc của những mod này.

| Hạng mục | Hồ sơ | Nội dung để duyệt |
| --- | --- | --- |
| Tích hợp Android | [04-tich-hop-va-kiem-thu.md](04-tich-hop-va-kiem-thu.md) | Phiên bản, dependency, bản đồ, bước kiểm thử và quy trình nâng cấp |
| Pipeline chân dung | [01-pipeline-chan-dung.md](01-pipeline-chan-dung.md) | Nhập dữ liệu, ba layer, thứ tự CP, QA và nhóm việc thực thi |
| Danh mục và prompt | [02-danh-muc-npc.md](02-danh-muc-npc.md) | 23 hồ sơ riêng, ảnh nguồn, pose, biến thể, slot và prompt tiếng Anh |
| Việt hóa | [03-viet-hoa.md](03-viet-hoa.md) | Cách lưu locale, bản đồ giọng, thuật ngữ và kế hoạch duyệt bản dịch |

## Quyết định cần chốt

| Chủ đề | Phương án đề xuất | Bài thử trước khi triển khai hàng loạt |
| --- | --- | --- |
| Dấu ấn của từng NPC | Khóa nhận diện theo portrait và sprite gốc, dùng Oho Davi làm tham chiếu nét màu và cách gom pixel | So Maia, Lyenne, Aicha, Reihana và Cambria như một dải ảnh ở đúng kích thước hộp thoại |
| Trẻ em và động vật | Crop đầu vai theo tuổi với Amina, Muffin, Gudrun. Giữ hình động vật hoặc sinh vật với Moon, Pan, Rose, Sassy, Orchid | Mở cùng lúc Amina, Moon, Rose, Orchid. Kiểm khoảng thở, độ đọc của contour và nhận diện gốc |
| Lựa chọn thiết kế upstream | Giữ các điều kiện seasonal, festival, event và cấu hình của từng mod. Dùng ảnh mặc định của upstream làm mốc khi có hai style | Mia Original/Nyapu, Cambria Original/NinTheCactus, Bear Full/Lite/Vanilla |
| Nhóm gallery | Thêm nhóm Sunberry vào catalog, nhóm East Scarp dùng khóa hiện hành cho Bear và Metalcore | Gallery hiện đủ 23 hồ sơ, filter và tab phân nhóm hoạt động, manifest cũ giữ nguồn ảnh |
| Việt hóa | Chốt Làng Sunberry, Rừng Sunberry và tên riêng. Chữ giao diện, thoại mở đầu, mạch truyện và nhánh lựa chọn review theo thứ tự tác động | So script gốc, thử minh họa ngôn ngữ và locale fallback trên giả lập |
| Phát hành | Giữ một pack HD độc lập, dùng cơ chế bật tắt sẵn. Tách việc phát hành HD khỏi nhịp phát hành nội dung nếu bộ ảnh vẫn đang review | Mở cùng save với HD bật và tắt, xem thoại, mặt, hội thoại động và map cho từng nhóm |

## Mốc sản xuất sau review

1. **Duyệt roster và xác minh runtime target.** Đọc cùng ảnh gốc của 23 hồ sơ. Chốt nhóm nào làm chung, trường hợp chưa có bằng chứng về tuổi, độ đậm màu, và file phụ nào thật sự xuất hiện trong game.
2. **Pilot Layer 1.** Mia, Sondra, Diala, Amina, Moon và Cambria để bao quát ô mặc định, mùa, nhiều cấu hình, NPC nhỏ tuổi và nhân vật phi nhân. Xuất ảnh đối chiếu đúng 64 px và 128 px. Mỗi NPC có một ảnh được ký duyệt theo hash.
3. **Pilot Layer 2.** Mia vào lễ hội, Diala mùa đông và đảo, Sondra Spirit’s Eve năm lẻ/chẵn, Cambria hai nguồn style, Orchid mùa đông và Wildflour trước/sau Sprout. Chốt mapping trong Content Patcher trước khi tạo hàng loạt.
4. **Pilot Layer 3.** Chạy đủ lớp FACE_PURE, FACE_PLUS_EMOTE, SUB_BASE, FACE_ON_SUB_BASE và giữ ô rỗng. So cử chỉ, crop và sense của thoại ở index 0, index dùng nhiều, index cuối.
5. **Sản xuất theo nhóm.** Sunberry Base, ARV/SASS, Bear Family và Metalcore. Vào từng đợt nhỏ, chỉ render bộ kế tiếp khi máy đọc đủ file và bộ trước đạt điểm dừng.
6. **Duyệt và phát hành.** Cập nhật catalog, CP pack, chụp Android và chạy các bước QA. Lưu hash asset, phiên bản source pack và tên APK. Duyệt lời Việt theo nhánh cùng ảnh để thấy chính xác cách emote và xuống đoạn hiển thị.

## Hồ sơ review nên ghi

| Trường | Cách điền |
| --- | --- |
| NPC, outfit, asset target | Ghi ID runtime và path CP, thêm điều kiện nếu có |
| Slot và dấu hiệu nhận diện | Ví dụ Diala winter, slot 0 và slot cuối, tóc tím lạnh và áo đúng nguồn |
| Chỗ muốn sửa | Chỉ rõ màu, hình, biểu cảm, tuổi, phụ kiện hoặc cách diễn đạt. Ghi kèm số slot hoặc key locale |
| Phê duyệt | Duyệt master, duyệt outfit, duyệt slot và duyệt in-game là bốn mức khác nhau |
| Vấn đề mở | Lưu case, điều kiện tái hiện, so sánh với bản gốc, quyết định giữ upstream hoặc sửa mapping |
