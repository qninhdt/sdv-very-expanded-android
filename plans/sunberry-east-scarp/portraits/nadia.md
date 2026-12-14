# Nadia

| Trường | Giá trị |
| --- | --- |
| ID runtime | `NadiaSBV` |
| Pack | `skellady.SBVCP` |
| Registry | [Dispositions.json](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Data/NPCData/Dispositions.json) |
| Tuổi trong metadata | Adult |
| Khóa gallery dự kiến | `sunberry/nadia` |
| Ảnh mốc nhận diện | [Assets/Portraits/NadiaSBV/NadiaSBV.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/NadiaSBV/NadiaSBV.png) |
| Kích thước gốc và slot có ảnh | 128×640 · 19/20 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18 |

## Hồ sơ và thiết kế

Chị gái Ezra theo lời tự giới thiệu. Quen đời sống thành phố, thích hàng quán, có ảnh riêng với Airpuff.

- **Nhận diện.** Tóc nâu hạt dẻ xoăn rộng, da nâu ấm, mắt nâu, áo tím than cổ cao.
- **Tư thế mốc.** Xoay nửa thân sang phải, mắt nhìn trở lại với cười nhỏ và vai nâng nhẹ như vừa bắt chuyện.
- **Phổ biểu cảm.** Ngáp mệt, tò mò khi gặp người quen, cười háo hức, thoáng ngập ngừng. Slot có Airpuff tách bố cục.
- **Trang phục và tình huống.** Default. NadiaSBVwithairpuff giữ vị trí Airpuff theo slot gốc. Đối chiếu vương miện tương thích riêng.
- **Căn cứ lời thoại và dữ liệu.** `Nadia.Dialogue.Introduction, Nadia.Dialogue.Mon, NPC_Relationships.NadiaBrother`.
- **Giọng tiếng Việt.** Mình – cậu. Dùng chị – em trong đoạn Nadia nói với Ezra.

## Prompt master dùng cho Layer 1

Đính kèm bảng tham chiếu phong cách 2×2 ở vị trí đầu và tile 0 của sheet dẫn ở trên ở vị trí cuối. Hai ảnh phục vụ hai việc riêng. Bảng mẫu định nét vẽ và cách gom màu, tile 0 định nhận diện và phối màu. Chốt pose và hình dáng trước khi tạo bản theo mùa.

```text
Create a single dialogue portrait of Nadia from Stardew Valley for the VeryExpanded portrait pack.

Character identity. A warm brown woman with broad chestnut curls and a deep purple high neck. Keep the curls distinct from Derya's short black silhouette.
Pose and baseline expression. Turn the shoulders right and have the eyes look back toward the viewer. A soft smile reads as someone about to start a conversation.
Age and anatomy. Use an age-appropriate head-and-shoulders composition and the clothes visible on the reference. Retain character-specific proportions and neckline.
Style and framing. Make one isolated square dialogue portrait, delivered at 128×128 logical pixels after reduction. Leave a narrow clean margin above the silhouette and use empty alpha-zero background. Follow the identity reference for hair, skin or fur tones, eyes, costume construction and accessories. Use the Oho Davi 1.6.7 style samples for material-colored outlines, three-to-four tone pixel clusters and readable highlights. Use crisp pixel edges, restrained highlights and a single image with no text or extra props.
```

## Prompt và hướng xử lý Layer 2

```text
Revise the approved Nadia master to match the apparel and accessory geometry shown in the supplied original outfit cell. Use the approved master as the primary identity anchor and crop the matching outfit source at its native tile zero. Change only the visible clothing layers, accessory placement or hairstyle required by that outfit. Keep the character age, species, facial landmarks, camera scale and lighting. Export another isolated 128×128 RGBA master.
```

Bảng ghi file ảnh có trong nguồn. Trật tự số là row-major, bắt đầu từ 0. Alpha có nét được tính là ô có ảnh. Đọc điều kiện CP, sự kiện và profile trước khi đưa ảnh tương thích hoặc dạng đặc biệt vào gallery.

| PNG gốc | Kích thước, số ô có ảnh và index |
| --- | --- |
| [Assets/Compatibility/DSVFlowerQueensCrown/Portraits/NadiaSBV.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Compatibility/DSVFlowerQueensCrown/Portraits/NadiaSBV.png) | 128×448 · 13/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 |
| [Assets/Portraits/NadiaSBV/NadiaSBV.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/NadiaSBV/NadiaSBV.png) | 128×640 · 19/20 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18 |
| [Assets/Portraits/NadiaSBV/NadiaSBVwithairpuff.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/NadiaSBV/NadiaSBVwithairpuff.png) | 128×448 · 13/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 |

## Prompt và hướng xử lý Layer 3

```text
Edit the provided tight-crop grid for Nadia. Expression degrees for this character. Yawn, curious appraisal, past-midnight fatigue, amused excitement.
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
| 0 | Sidelong eyes and slightly parted lips, with the cheek framed by the large curl. |
| 1 | Bring up the mouth corners and show the upper teeth. |
| 2 | Lift the brows into an uneasy look and open the lips a little. |
| 3 | Use the wide, tense eyes and short toothy grimace. |
| 4 | Close the eyes and open into a broad smile. |
| 5 | Draw the brow down and keep the dark, compact expression. |

## Định tuyến asset khi export

- `Portraits/NadiaSBV` qua DSVFlowerQueensCrown.json.
- `Portraits/NadiaSBV/NadiaSBV` qua ImageLoads.json.
- Đọc rule kích hoạt hoặc xác nhận event trong game trước khi tạo override cho PNG phụ. Để nguồn upstream cung cấp biến thể chờ duyệt.

## Tiêu chí duyệt riêng

- So ảnh mốc và ảnh 128 cạnh nhau ở kích thước thoại thật, đánh dấu từng chi tiết nhận diện ở phần thiết kế và ở trang phục nguồn.
- Duyệt slot đầu, một slot giữa, slot cuối có ảnh và các slot phụ kiện hoặc đổi hình. Đọc lời thoại tham chiếu để giữ sắc thái.
- Mở Android ngang, chạm để nói, tiếp lời có đổi biểu cảm và thử cảnh đổi trang phục. Kiểm log Content Patcher xác nhận đúng target và nguồn.

