# Reihana

| Trường | Giá trị |
| --- | --- |
| ID runtime | `ReihanaSBV` |
| Pack | `skellady.SBVCP` |
| Registry | [Dispositions.json](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Data/NPCData/Dispositions.json) |
| Tuổi trong metadata | Adult |
| Khóa gallery dự kiến | `sunberry/reihana` |
| Ảnh mốc nhận diện | [Assets/Portraits/ReihanaSBV/ReihanaSBV.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/ReihanaSBV/ReihanaSBV.png) |
| Kích thước gốc và slot có ảnh | 128×832 · 26/26 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25 |

## Hồ sơ và thiết kế

Ác quỷ trưởng thành theo lời tự giới thiệu, ẩn đến khi gặp. Metadata Rude, Outgoing và Negative phù hợp giọng trực diện, ít kiêng dè.

- **Nhận diện.** Tóc xám tím uốn hai bên, hai sừng tối, da nâu tím, mắt tím đậm, trang sức vàng sát mặt và cổ.
- **Tư thế mốc.** Chính diện, hất cằm nhẹ, nhìn thẳng, cân hai sừng bằng khoảng trống phía trên.
- **Phổ biểu cảm.** Cười mỉa, nhíu mày, bình thản, khó chịu, bất ngờ mạnh. Tách ánh mắt sắc khỏi giận, khóa sừng và dây chuyền.
- **Trang phục và tình huống.** Default có nhiều slot. Chia grid theo tối đa 16 slot hoạt động mỗi batch, so nửa cuối theo index gốc.
- **Căn cứ lời thoại và dữ liệu.** `Data/NPCData/Dispositions.json ReihanaSBV, Characters/Dialogue/ReihanaSBV`.
- **Giọng tiếng Việt.** Tôi – cậu, ngắn thẳng, tránh thêm kính ngữ cho mềm.

## Prompt master dùng cho Layer 1

Đính kèm bảng tham chiếu phong cách 2×2 ở vị trí đầu và tile 0 của sheet dẫn ở trên ở vị trí cuối. Hai ảnh phục vụ hai việc riêng. Bảng mẫu định nét vẽ và cách gom màu, tile 0 định nhận diện và phối màu. Chốt pose và hình dáng trước khi tạo bản theo mùa.

```text
Create a single dialogue portrait of Reihana from Stardew Valley for the VeryExpanded portrait pack.

Character identity. Adult with lilac-gray waves, dark horns, deep mauve-brown complexion, strong eyes and gold jewelry from the original.
Pose and baseline expression. Frontal confident stance, chin slightly high. The direct gaze and warm gold against cool hair carry the design.
Age and anatomy. Use an age-appropriate head-and-shoulders composition and the clothes visible on the reference. Retain character-specific proportions and neckline.
Style and framing. Make one isolated square dialogue portrait, delivered at 128×128 logical pixels after reduction. Leave a narrow clean margin above the silhouette and use empty alpha-zero background. Follow the identity reference for hair, skin or fur tones, eyes, costume construction and accessories. Use the Oho Davi 1.6.7 style samples for material-colored outlines, three-to-four tone pixel clusters and readable highlights. Use crisp pixel edges, restrained highlights and a single image with no text or extra props.
```

## Prompt và hướng xử lý Layer 2

```text
Revise the approved Reihana master to match the apparel and accessory geometry shown in the supplied original outfit cell. Use the approved master as the primary identity anchor and crop the matching outfit source at its native tile zero. Change only the visible clothing layers, accessory placement or hairstyle required by that outfit. Keep the character age, species, facial landmarks, camera scale and lighting. Export another isolated 128×128 RGBA master.
```

Bảng ghi file ảnh có trong nguồn. Trật tự số là row-major, bắt đầu từ 0. Alpha có nét được tính là ô có ảnh. Đọc điều kiện CP, sự kiện và profile trước khi đưa ảnh tương thích hoặc dạng đặc biệt vào gallery.

| PNG gốc | Kích thước, số ô có ảnh và index |
| --- | --- |
| [Assets/Portraits/ReihanaSBV/ReihanaSBV.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/ReihanaSBV/ReihanaSBV.png) | 128×832 · 26/26 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25 |

## Prompt và hướng xử lý Layer 3

```text
Edit the provided tight-crop grid for Reihana. Expression degrees for this character. Deadpan, cutting sarcasm, frank irritation, imperious surprise, controlled amusement.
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
| 0 | Level gaze, dark lipstick and closed resting mouth. |
| 1 | Close the eyes and show the broad toothy grin. |
| 2 | Raise and angle the gaze and shape a small uneasy open mouth. |
| 3 | Keep the stare level but make the lips form the subtle source opening. |
| 4 | Lower the brows into a direct guarded look and retain the dark mouth. |
| 5 | Narrow the eyes, keeping the raised outer corners and the same jewelry silhouette. |

## Định tuyến asset khi export

- `Portraits/ReihanaSBV/ReihanaSBV` qua ImageLoads.json.

## Tiêu chí duyệt riêng

- So ảnh mốc và ảnh 128 cạnh nhau ở kích thước thoại thật, đánh dấu từng chi tiết nhận diện ở phần thiết kế và ở trang phục nguồn.
- Duyệt slot đầu, một slot giữa, slot cuối có ảnh và các slot phụ kiện hoặc đổi hình. Đọc lời thoại tham chiếu để giữ sắc thái.
- Mở Android ngang, chạm để nói, tiếp lời có đổi biểu cảm và thử cảnh đổi trang phục. Kiểm log Content Patcher xác nhận đúng target và nguồn.

