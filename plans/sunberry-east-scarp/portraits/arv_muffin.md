# Muffin

| Trường | Giá trị |
| --- | --- |
| ID runtime | `ARVMuffin` |
| Pack | `Himetarts.ARV.CP` |
| Registry | [NPCData.json](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/Data/NPCData.json) |
| Tuổi trong metadata | Child |
| Khóa gallery dự kiến | `sunberry/arv_muffin` |
| Ảnh mốc nhận diện | [assets/Portraits/ARVMuffin.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/ARVMuffin.png) |
| Kích thước gốc và slot có ảnh | 128×704 · 22/22 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21 |

## Hồ sơ và thiết kế

Con gái theo cấu hình tên và giới tính nhà Sterling, nạp khi kết hôn phù hợp. Tên hiển thị lấy từ ChildNames.

- **Nhận diện.** Tóc gợn đỏ nâu, mắt xanh lam, hai phụ kiện sáng bên tóc, cổ áo xanh nhạt và khuôn mặt trẻ.
- **Tư thế mốc.** Chính diện đầu vai, hơi nghiêng lúc chào, giữ vị trí hai phụ kiện và phục trang kín như nguồn.
- **Phổ biểu cảm.** Thích thú, bẽn lẽn, buồn, ngạc nhiên, cười. Chân mày mềm, giữ tỷ lệ tuổi và toàn bộ slot cao.
- **Trang phục và tình huống.** Portraits/ARVMuffin là mục tiêu. QA ChildGenders, ChildNames và sau kết hôn, không ảnh hưởng Cookie.
- **Căn cứ lời thoại và dữ liệu.** `Data/NPCData.json ARVMuffin, content.json ChildNames`.
- **Giọng tiếng Việt.** Cháu – @, dùng con trong đối thoại với bố mẹ.

## Prompt master dùng cho Layer 1

Đính kèm bảng tham chiếu phong cách 2×2 ở vị trí đầu và tile 0 của sheet dẫn ở trên ở vị trí cuối. Hai ảnh phục vụ hai việc riêng. Bảng mẫu định nét vẽ và cách gom màu, tile 0 định nhận diện và phối màu. Chốt pose và hình dáng trước khi tạo bản theo mùa.

```text
Create a single dialogue portrait of Muffin from Stardew Valley for the VeryExpanded portrait pack.

Character identity. A red-brown-haired girl with blue eyes, pale-blue hair accessories and a high pale-blue neckline. Preserve the child's build and source outfit.
Pose and baseline expression. Ordinary head-and-shoulders crop in a relaxed frontal pose. A small shy smile gives the initial appearance.
Age and anatomy. Use an age-appropriate, non-suggestive head-and-shoulders portrait. Maintain youthful proportions and ordinary activity-appropriate clothing.
Style and framing. Make one isolated square dialogue portrait, delivered at 128×128 logical pixels after reduction. Leave a narrow clean margin above the silhouette and use empty alpha-zero background. Follow the identity reference for hair, skin or fur tones, eyes, costume construction and accessories. Use the Oho Davi 1.6.7 style samples for material-colored outlines, three-to-four tone pixel clusters and readable highlights. Use crisp pixel edges, restrained highlights and a single image with no text or extra props.
```

## Prompt và hướng xử lý Layer 2

```text
Revise the approved Muffin master to match the apparel and accessory geometry shown in the supplied original outfit cell. Use the approved master as the primary identity anchor and crop the matching outfit source at its native tile zero. Change only the visible clothing layers, accessory placement or hairstyle required by that outfit. Keep the character age, species, facial landmarks, camera scale and lighting. Export another isolated 128×128 RGBA master.
```

Bảng ghi file ảnh có trong nguồn. Trật tự số là row-major, bắt đầu từ 0. Alpha có nét được tính là ô có ảnh. Đọc điều kiện CP, sự kiện và profile trước khi đưa ảnh tương thích hoặc dạng đặc biệt vào gallery.

| PNG gốc | Kích thước, số ô có ảnh và index |
| --- | --- |
| [assets/Portraits/ARVMuffin.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/ARVMuffin.png) | 128×704 · 22/22 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21 |

## Prompt và hướng xử lý Layer 3

```text
Edit the provided tight-crop grid for Muffin. Expression degrees for this character. Delighted, timid, sad, surprised, animated but natural laughter.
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
| 0 | Bright blue eyes and a little friendly closed smile. |
| 1 | Open a small cheerful grin while retaining the vertical eye glints. |
| 2 | Let the brows and mouth droop into a quiet worried look. |
| 3 | Close both eyes in joyful arcs and widen the toothy grin. |
| 4 | Close the eyes with pink cheeks and a small pursed mouth. |
| 5 | Open the eyes, angle the brows inward and form a small round mouth. |

## Định tuyến asset khi export

- `Portraits/ARVMuffin` qua content.json.

## Tiêu chí duyệt riêng

- So ảnh mốc và ảnh 128 cạnh nhau ở kích thước thoại thật, đánh dấu từng chi tiết nhận diện ở phần thiết kế và ở trang phục nguồn.
- Duyệt slot đầu, một slot giữa, slot cuối có ảnh và các slot phụ kiện hoặc đổi hình. Đọc lời thoại tham chiếu để giữ sắc thái.
- Mở Android ngang, chạm để nói, tiếp lời có đổi biểu cảm và thử cảnh đổi trang phục. Kiểm log Content Patcher xác nhận đúng target và nguồn.

