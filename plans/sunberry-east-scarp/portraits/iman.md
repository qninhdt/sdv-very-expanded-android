# Iman

| Trường | Giá trị |
| --- | --- |
| ID runtime | `ImanSBV` |
| Pack | `skellady.SBVCP` |
| Registry | [Dispositions.json](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Data/NPCData/Dispositions.json) |
| Tuổi trong metadata | Adult |
| Khóa gallery dự kiến | `sunberry/iman` |
| Ảnh mốc nhận diện | [Assets/Portraits/ImanSBV/ImanSBV.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/ImanSBV/ImanSBV.png) |
| Kích thước gốc và slot có ảnh | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |

## Hồ sơ và thiết kế

Bạn Ezra, làm website và từng cân nhắc mua đất làm trang trại. Thẳng lời và hơi càu nhàu lúc bận.

- **Nhận diện.** Da nâu, tóc thẳng nâu sẫm ngôi giữa dài qua vai, ánh mắt điềm, áo cổ tròn đỏ đất.
- **Tư thế mốc.** Chính diện cân, cằm hạ nhỏ, như vừa rời mắt khỏi việc đang làm.
- **Phổ biểu cảm.** Hoài nghi, tập trung, bực vì yêu cầu của khách, cười lệch nhẹ với Ezra. Khóa ngôi giữa và đường chân tóc.
- **Trang phục và tình huống.** Áo đỏ đất ở default. Vương miện xuất hiện khi asset tương thích được nạp.
- **Căn cứ lời thoại và dữ liệu.** `Iman.Dialogue.Introduction, Iman.Dialogue.Mon, Iman.Dialogue.Fri`.
- **Giọng tiếng Việt.** Tôi – cậu. Câu gọn, hơi khô, lời phàn nàn đúng mức.

## Prompt master dùng cho Layer 1

Đính kèm bảng tham chiếu phong cách 2×2 ở vị trí đầu và tile 0 của sheet dẫn ở trên ở vị trí cuối. Hai ảnh phục vụ hai việc riêng. Bảng mẫu định nét vẽ và cách gom màu, tile 0 định nhận diện và phối màu. Chốt pose và hình dáng trước khi tạo bản theo mùa.

```text
Create a single dialogue portrait of Iman from Stardew Valley for the VeryExpanded portrait pack.

Character identity. A brown-skinned adult with long brown center-parted hair, relaxed eyelids and a russet crew-neck top.
Pose and baseline expression. Front-facing, lowered chin and an alert direct gaze as if taking a break from working at her desk.
Age and anatomy. Use an age-appropriate head-and-shoulders composition and the clothes visible on the reference. Retain character-specific proportions and neckline.
Style and framing. Make one isolated square dialogue portrait, delivered at 128×128 logical pixels after reduction. Leave a narrow clean margin above the silhouette and use empty alpha-zero background. Follow the identity reference for hair, skin or fur tones, eyes, costume construction and accessories. Use the Oho Davi 1.6.7 style samples for material-colored outlines, three-to-four tone pixel clusters and readable highlights. Use crisp pixel edges, restrained highlights and a single image with no text or extra props.
```

## Prompt và hướng xử lý Layer 2

```text
Revise the approved Iman master to match the apparel and accessory geometry shown in the supplied original outfit cell. Use the approved master as the primary identity anchor and crop the matching outfit source at its native tile zero. Change only the visible clothing layers, accessory placement or hairstyle required by that outfit. Keep the character age, species, facial landmarks, camera scale and lighting. Export another isolated 128×128 RGBA master.
```

Bảng ghi file ảnh có trong nguồn. Trật tự số là row-major, bắt đầu từ 0. Alpha có nét được tính là ô có ảnh. Đọc điều kiện CP, sự kiện và profile trước khi đưa ảnh tương thích hoặc dạng đặc biệt vào gallery.

| PNG gốc | Kích thước, số ô có ảnh và index |
| --- | --- |
| [Assets/Compatibility/DSVFlowerQueensCrown/Portraits/ImanSBV.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Compatibility/DSVFlowerQueensCrown/Portraits/ImanSBV.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/ImanSBV/ImanSBV.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/ImanSBV/ImanSBV.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |

## Prompt và hướng xử lý Layer 3

```text
Edit the provided tight-crop grid for Iman. Expression degrees for this character. Skeptical, focused, slightly exasperated, then a small crooked smile for a friend.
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
| 0 | Centered gaze with a calm, closed mouth. |
| 1 | Keep the brows steady and show the upper teeth in a brief grin. |
| 2 | Lift the inner brow and turn the mouth slightly down. |
| 3 | Close both eyes with a wide smile and slightly lifted cheeks. |
| 4 | Keep the original eyes open and use the short angled mouth. |
| 5 | Change the gaze softly and retain the relaxed, narrow mouth. |

## Định tuyến asset khi export

- `Portraits/ImanSBV` qua DSVFlowerQueensCrown.json.
- `Portraits/ImanSBV/ImanSBV` qua ImageLoads.json.

## Tiêu chí duyệt riêng

- So ảnh mốc và ảnh 128 cạnh nhau ở kích thước thoại thật, đánh dấu từng chi tiết nhận diện ở phần thiết kế và ở trang phục nguồn.
- Duyệt slot đầu, một slot giữa, slot cuối có ảnh và các slot phụ kiện hoặc đổi hình. Đọc lời thoại tham chiếu để giữ sắc thái.
- Mở Android ngang, chạm để nói, tiếp lời có đổi biểu cảm và thử cảnh đổi trang phục. Kiểm log Content Patcher xác nhận đúng target và nguồn.

