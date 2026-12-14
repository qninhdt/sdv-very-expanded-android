# Derya

| Trường | Giá trị |
| --- | --- |
| ID runtime | `DeryaSBV` |
| Pack | `skellady.SBVCP` |
| Registry | [Dispositions.json](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Data/NPCData/Dispositions.json) |
| Tuổi trong metadata | Adult |
| Khóa gallery dự kiến | `sunberry/derya` |
| Ảnh mốc nhận diện | [Assets/Portraits/DeryaSBV/DeryaSBV_spring.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/DeryaSBV/DeryaSBV_spring.png) |
| Kích thước gốc và slot có ảnh | 128×512 · 15/16 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 |

## Hồ sơ và thiết kế

Bạn Diala, làm ở quán cà phê và phụ đạo toán cho Amina. Trêu chuyện bánh quy, hay tự giễu.

- **Nhận diện.** Tóc đen ngắn uốn lọn phồng, da ấm, mắt tối, áo tím viền vàng, silhouette tóc tròn khác Diala.
- **Tư thế mốc.** Nghiêng đầu phía đối diện Diala, mày trái nhấc nhẹ, cười như đang giấu câu đùa.
- **Phổ biểu cảm.** Cười thành tiếng, nhíu mày giả giận, ngán ngày lạnh, dịu khi giảng cho Amina. Giữ từng chùm tóc cạnh má.
- **Trang phục và tình huống.** Four seasons, beach, Đêm Linh Hồn ngày 26 và Derya_Cat cần mapping riêng. So sắc viền và lớp cổ từng mùa.
- **Căn cứ lời thoại và dữ liệu.** `Derya.Dialogue.Introduction, Derya.Dialogue.Mon, Amina.Dialogue.Mon`.
- **Giọng tiếng Việt.** Tớ – cậu. Dạy Amina, chốt cô – cháu hoặc chị – em theo vai vế trong đoạn.

## Prompt master dùng cho Layer 1

Đính kèm bảng tham chiếu phong cách 2×2 ở vị trí đầu và tile 0 của sheet dẫn ở trên ở vị trí cuối. Hai ảnh phục vụ hai việc riêng. Bảng mẫu định nét vẽ và cách gom màu, tile 0 định nhận diện và phối màu. Chốt pose và hình dáng trước khi tạo bản theo mùa.

```text
Create a single dialogue portrait of Derya from Stardew Valley for the VeryExpanded portrait pack.

Character identity. Rounded short black curls with clean dark masses, warm complexion and a plum top with gold trim.
Pose and baseline expression. Tilt the shoulders gently away from Diala’s angle in the neighboring portrait. One eyebrow rises and a small asymmetrical smile suggests an unfinished joke.
Age and anatomy. Use an age-appropriate head-and-shoulders composition and the clothes visible on the reference. Retain character-specific proportions and neckline.
Style and framing. Make one isolated square dialogue portrait, delivered at 128×128 logical pixels after reduction. Leave a narrow clean margin above the silhouette and use empty alpha-zero background. Follow the identity reference for hair, skin or fur tones, eyes, costume construction and accessories. Use the Oho Davi 1.6.7 style samples for material-colored outlines, three-to-four tone pixel clusters and readable highlights. Use crisp pixel edges, restrained highlights and a single image with no text or extra props.
```

## Prompt và hướng xử lý Layer 2

```text
Revise the approved Derya master to match the apparel and accessory geometry shown in the supplied original outfit cell. Use the approved master as the primary identity anchor and crop the matching outfit source at its native tile zero. Change only the visible clothing layers, accessory placement or hairstyle required by that outfit. Keep the character age, species, facial landmarks, camera scale and lighting. Export another isolated 128×128 RGBA master.
```

Bảng ghi file ảnh có trong nguồn. Trật tự số là row-major, bắt đầu từ 0. Alpha có nét được tính là ô có ảnh. Đọc điều kiện CP, sự kiện và profile trước khi đưa ảnh tương thích hoặc dạng đặc biệt vào gallery.

| PNG gốc | Kích thước, số ô có ảnh và index |
| --- | --- |
| [Assets/BeachPortraits/DeryaSBV_Beach.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/BeachPortraits/DeryaSBV_Beach.png) | 128×512 · 15/16 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 |
| [Assets/Portraits/DeryaSBV/DeryaSBV.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/DeryaSBV/DeryaSBV.png) | 128×512 · 15/16 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 |
| [Assets/Portraits/DeryaSBV/DeryaSBV_SpiritsEve.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/DeryaSBV/DeryaSBV_SpiritsEve.png) | 128×512 · 15/16 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 |
| [Assets/Portraits/DeryaSBV/DeryaSBV_fall.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/DeryaSBV/DeryaSBV_fall.png) | 128×512 · 15/16 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 |
| [Assets/Portraits/DeryaSBV/DeryaSBV_spring.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/DeryaSBV/DeryaSBV_spring.png) | 128×512 · 15/16 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 |
| [Assets/Portraits/DeryaSBV/DeryaSBV_summer.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/DeryaSBV/DeryaSBV_summer.png) | 128×512 · 15/16 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 |
| [Assets/Portraits/DeryaSBV/DeryaSBV_winter.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/DeryaSBV/DeryaSBV_winter.png) | 128×512 · 15/16 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 |
| [Assets/Portraits/DeryaSBV/Derya_Cat.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/DeryaSBV/Derya_Cat.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |

## Prompt và hướng xử lý Layer 3

```text
Edit the provided tight-crop grid for Derya. Expression degrees for this character. Dry amusement, mock offense, earnest reassurance, cheerful laughter.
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
| 0 | Rest the mouth and keep the sidelong gaze through the curls. |
| 1 | Bring in a slight smile and show the upper teeth. |
| 2 | Lower one brow and set the mouth in a worried line. |
| 3 | Close both eyes and draw a broad, bright grin. |
| 4 | Keep the gaze off-center and set the small mouth low. |
| 5 | Open the eyes a little more and let the lips part. |

## Định tuyến asset khi export

- `Portraits/DeryaSBV/DeryaSBV` qua ImageLoads.json.
- `Portraits/DeryaSBV/DeryaSBV_Fall` qua Data/Characters Appearance, ImageLoads.json.
- `Portraits/DeryaSBV/DeryaSBV_SpiritsEve` qua Data/Characters Appearance, ImageLoads.json.
- `Portraits/DeryaSBV/DeryaSBV_Spring` qua Data/Characters Appearance, ImageLoads.json.
- `Portraits/DeryaSBV/DeryaSBV_Summer` qua Data/Characters Appearance, ImageLoads.json.
- `Portraits/DeryaSBV/DeryaSBV_Winter` qua Data/Characters Appearance, ImageLoads.json.
- `Portraits/DeryaSBV_Beach` qua Data/Characters Appearance, ImageLoads.json.
- Đọc rule kích hoạt hoặc xác nhận event trong game trước khi tạo override cho PNG phụ. Để nguồn upstream cung cấp biến thể chờ duyệt.

## Tiêu chí duyệt riêng

- So ảnh mốc và ảnh 128 cạnh nhau ở kích thước thoại thật, đánh dấu từng chi tiết nhận diện ở phần thiết kế và ở trang phục nguồn.
- Duyệt slot đầu, một slot giữa, slot cuối có ảnh và các slot phụ kiện hoặc đổi hình. Đọc lời thoại tham chiếu để giữ sắc thái.
- Mở Android ngang, chạm để nói, tiếp lời có đổi biểu cảm và thử cảnh đổi trang phục. Kiểm log Content Patcher xác nhận đúng target và nguồn.

