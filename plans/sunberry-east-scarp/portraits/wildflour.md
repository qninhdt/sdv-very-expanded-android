# Wildflour — nhà giả kim

| Trường | Giá trị |
| --- | --- |
| ID runtime | `WildflourSASS` |
| Pack | `Wildflour.SASS` |
| Registry | [Dispositions.json](../../../mods-content/Rose%20and%20the%20Alchemist/%5BCP%5D%20Rose%20and%20the%20Alchemist/Data/NPC/Dispositions.json) |
| Tuổi trong metadata | Không khai báo |
| Khóa gallery dự kiến | `sunberry/wildflour` |
| Ảnh mốc nhận diện | [Assets/Portraits/WildflourSASS/WildflourSASS.png](../../../mods-content/Rose%20and%20the%20Alchemist/%5BCP%5D%20Rose%20and%20the%20Alchemist/Assets/Portraits/WildflourSASS/WildflourSASS.png) |
| Kích thước gốc và slot có ảnh | 128×512 · 16/16 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 |

## Hồ sơ và thiết kế

Nhà giả kim ở atelier. Giúp anh em Rose và Cori sau chuyện với Morris, làm cầu nối để Rose gặp người làng.

- **Nhận diện.** Mũ rộng màu kem hồng có hoa lá, tóc hồng nâu, khuôn mặt nghiêng dưới bóng mũ, vệt sáng san hô.
- **Tư thế mốc.** Ba phần tư, cằm hơi chếch xuống và mắt đọc rõ dưới vành. Lùi khung vừa đủ cho vành lớn, giữ đầu vai đọc tốt.
- **Phổ biểu cảm.** Tự tin giải thích, cười tinh quái, lắng lại khi kể chuyện khó, tập trung soi vật. Khóa bóng vành và lớp hoa lá.
- **Trang phục và tình huống.** Default và Sprout cùng bảng màu. Sprout là EditImage theo event, kiểm vùng ảnh và thứ tự patch khi xuất HD.
- **Căn cứ lời thoại và dữ liệu.** `SASS_AwkwardAtelier.04, SASS_AwkwardAtelier.07, SASS_PartyPlanning.04`.
- **Giọng tiếng Việt.** Tôi – cậu, tươi nhưng chuyển điềm khi giải thích. Nhà giả kim làm danh xưng chung.

## Prompt master dùng cho Layer 1

Đính kèm bảng tham chiếu phong cách 2×2 ở vị trí đầu và tile 0 của sheet dẫn ở trên ở vị trí cuối. Hai ảnh phục vụ hai việc riêng. Bảng mẫu định nét vẽ và cách gom màu, tile 0 định nhận diện và phối màu. Chốt pose và hình dáng trước khi tạo bản theo mùa.

```text
Create a single dialogue portrait of Wildflour — nhà giả kim from Stardew Valley for the VeryExpanded portrait pack.

Character identity. A fantasy alchemist with an exceptionally broad warm cream-pink floral hat, rosy-brown hair and layered botanical details. Use the palette and hat placement in her source portrait.
Pose and baseline expression. Show a three-quarter face under the hat, chin slightly down with eyes clear of the shadow. Crop close enough to read the face while preserving the hat brim.
Age and anatomy. Use an age-appropriate head-and-shoulders composition and the clothes visible on the reference. Retain character-specific proportions and neckline.
Style and framing. Make one isolated square dialogue portrait, delivered at 128×128 logical pixels after reduction. Leave a narrow clean margin above the silhouette and use empty alpha-zero background. Follow the identity reference for hair, skin or fur tones, eyes, costume construction and accessories. Use the Oho Davi 1.6.7 style samples for material-colored outlines, three-to-four tone pixel clusters and readable highlights. Use crisp pixel edges, restrained highlights and a single image with no text or extra props.
```

## Prompt và hướng xử lý Layer 2

```text
Revise the approved Wildflour — nhà giả kim master to match the apparel and accessory geometry shown in the supplied original outfit cell. Use the approved master as the primary identity anchor and crop the matching outfit source at its native tile zero. Change only the visible clothing layers, accessory placement or hairstyle required by that outfit. Keep the character age, species, facial landmarks, camera scale and lighting. Export another isolated 128×128 RGBA master.
```

Bảng ghi file ảnh có trong nguồn. Trật tự số là row-major, bắt đầu từ 0. Alpha có nét được tính là ô có ảnh. Đọc điều kiện CP, sự kiện và profile trước khi đưa ảnh tương thích hoặc dạng đặc biệt vào gallery.

| PNG gốc | Kích thước, số ô có ảnh và index |
| --- | --- |
| [Assets/Portraits/WildflourSASS/WildflourSASS.png](../../../mods-content/Rose%20and%20the%20Alchemist/%5BCP%5D%20Rose%20and%20the%20Alchemist/Assets/Portraits/WildflourSASS/WildflourSASS.png) | 128×512 · 16/16 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 |
| [Assets/Portraits/WildflourSASS/WildflourSASS_Sprout.png](../../../mods-content/Rose%20and%20the%20Alchemist/%5BCP%5D%20Rose%20and%20the%20Alchemist/Assets/Portraits/WildflourSASS/WildflourSASS_Sprout.png) | 128×512 · 16/16 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 |

## Prompt và hướng xử lý Layer 3

```text
Edit the provided tight-crop grid for Wildflour — nhà giả kim. Expression degrees for this character. Assured explanation, gentle mischief, absorbed research, subdued empathy.
Edit only the brows, eyes, mouth and cheek region inside each active tight crop. Use the exact row, column and original expression index in the batch instructions. Preserve the hair or fur boundary, pose, palette and accessory silhouette, preserve the pure-black gutters and leave unused cells solid black.
Keep the silhouette, identity marks and fitted outfit unchanged. Assign each expression only where the source sheet and dialogue command confirm the index. For a shape or gesture change outside the face box, reference the matching original and build a sub-base before the grid edit.
```

- Đánh dấu vùng mặt trên master đã duyệt. Với tai, sừng, vành mũ, lông/mào hoặc phụ kiện chạm biên crop, mở vừa đủ để bảo toàn nét, rồi kiểm cả vùng ngoài bbox.
- Với mỗi outfit, ghi quan sát trên PNG gốc vào hàng slot trước khi gọi batch. Đối chiếu ảnh, `$h`, `$s`, `$u`, `$a` và `$<index>` trong lời thoại. Dùng ảnh dựng để kiểm tra thứ tự.
- Giữ ô alpha rỗng, xuất sheet hai cột × 128 px với mỗi hàng cao 128 px. Kiểm slot cuối và slot thay đổi hình dáng. Tái sử dụng slot khi nghệ thuật và alpha thật sự trùng.

### Chỉ dẫn ô mốc cho batch đầu

Đọc theo cột trái, cột phải rồi sang hàng tiếp của **sheet mốc**. Các dòng tiếng Anh dưới đây đi vào dữ liệu từng ô của Layer 3 sau khi kiểm lại với ảnh gốc. Ô 0 là đối chiếu master. Khi có thay đổi nét ở ngoài vùng mặt, giữ toàn pose ở tile nguồn làm tham chiếu trước khi đặt bbox và dựng batch. Áp mapping riêng cho từng outfit nếu vị trí hoặc nội dung ô thay đổi.

| Index | Chỉ dẫn từ ô gốc |
| --- | --- |
| 0 | Match the lowered hat brim and the visible hand in flowers near the face. |
| 1 | Match the lifted head and smile in the source pose, retaining the hat decorations. |
| 2 | Use the more subdued mouth past the brim on the hand-free base. |
| 3 | Build the hand-near-mouth pose with the finger silhouettes first. |
| 4 | Use the source flower-and-hand silhouette and the small perturbed mouth. |
| 5 | Use the hand-free pose with a smaller resting mouth and the original tilt. |

## Định tuyến asset khi export

- `Portraits/WildflourSASS` qua content.json.
- Default và Sprout dùng cùng target. Kiểm thứ tự Content Patcher, vùng ảnh gắn thêm và cảnh trước/sau nhận Sprout.

## Tiêu chí duyệt riêng

- So ảnh mốc và ảnh 128 cạnh nhau ở kích thước thoại thật, đánh dấu từng chi tiết nhận diện ở phần thiết kế và ở trang phục nguồn.
- Duyệt slot đầu, một slot giữa, slot cuối có ảnh và các slot phụ kiện hoặc đổi hình. Đọc lời thoại tham chiếu để giữ sắc thái.
- Mở Android ngang, chạm để nói, tiếp lời có đổi biểu cảm và thử cảnh đổi trang phục. Kiểm log Content Patcher xác nhận đúng target và nguồn.

