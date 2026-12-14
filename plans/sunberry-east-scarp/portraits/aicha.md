# Aicha

| Trường | Giá trị |
| --- | --- |
| ID runtime | `AichaSBV` |
| Pack | `skellady.SBVCP` |
| Registry | [Dispositions.json](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Data/NPCData/Dispositions.json) |
| Tuổi trong metadata | Adult |
| Khóa gallery dự kiến | `sunberry/aicha` |
| Ảnh mốc nhận diện | [Assets/Portraits/AichaSBV/AichaSBV_spring.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/AichaSBV/AichaSBV_spring.png) |
| Kích thước gốc và slot có ảnh | 128×576 · 17/18 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 |

## Hồ sơ và thiết kế

Ác quỷ cấp cao theo lời tự giới thiệu, HomeRegion Other trong dữ liệu. Hay hỏi nhầm đông tây và có cảnh táo lạ cùng gấu mèo, Alchemist.

- **Nhận diện.** Tóc hồng đỏ ngắn xoăn, sừng tối nhô trên tóc, da ấm, vòng cổ tối, áo tím hồng.
- **Tư thế mốc.** Nghiêng theo hướng mắt nhìn lệch, nhướn mày như vừa đoán phương hướng, chừa biên trên sừng.
- **Phổ biểu cảm.** Ngẫm, đắc ý, giật mình, tủm tỉm khi đoán sai. Khóa sừng, vòng cổ và góc miệng gốc.
- **Trang phục và tình huống.** Four seasons và beach. Giữ sừng và tóc qua mùa, so cảnh Strange Fruit cho nét tò mò.
- **Căn cứ lời thoại và dữ liệu.** `Aicha.Dialogue.Wed, SASS_StrangeFruit.15`.
- **Giọng tiếng Việt.** Tớ – cậu, nói nhanh và chân thành, có nhịp tự sửa.

## Prompt master dùng cho Layer 1

Đính kèm bảng tham chiếu phong cách 2×2 ở vị trí đầu và tile 0 của sheet dẫn ở trên ở vị trí cuối. Hai ảnh phục vụ hai việc riêng. Bảng mẫu định nét vẽ và cách gom màu, tile 0 định nhận diện và phối màu. Chốt pose và hình dáng trước khi tạo bản theo mùa.

```text
Create a single dialogue portrait of Aicha from Stardew Valley for the VeryExpanded portrait pack.

Character identity. Short curled rose-red hair, dark horns emerging above the bangs, warm complexion, dark choker and lilac clothing.
Pose and baseline expression. Tilt the head as if trying to decide which direction to walk, eyes looking slightly sideward, enough margin above both horns.
Age and anatomy. Use an age-appropriate head-and-shoulders composition and the clothes visible on the reference. Retain character-specific proportions and neckline.
Style and framing. Make one isolated square dialogue portrait, delivered at 128×128 logical pixels after reduction. Leave a narrow clean margin above the silhouette and use empty alpha-zero background. Follow the identity reference for hair, skin or fur tones, eyes, costume construction and accessories. Use the Oho Davi 1.6.7 style samples for material-colored outlines, three-to-four tone pixel clusters and readable highlights. Use crisp pixel edges, restrained highlights and a single image with no text or extra props.
```

## Prompt và hướng xử lý Layer 2

```text
Revise the approved Aicha master to match the apparel and accessory geometry shown in the supplied original outfit cell. Use the approved master as the primary identity anchor and crop the matching outfit source at its native tile zero. Change only the visible clothing layers, accessory placement or hairstyle required by that outfit. Keep the character age, species, facial landmarks, camera scale and lighting. Export another isolated 128×128 RGBA master.
```

Bảng ghi file ảnh có trong nguồn. Trật tự số là row-major, bắt đầu từ 0. Alpha có nét được tính là ô có ảnh. Đọc điều kiện CP, sự kiện và profile trước khi đưa ảnh tương thích hoặc dạng đặc biệt vào gallery.

| PNG gốc | Kích thước, số ô có ảnh và index |
| --- | --- |
| [Assets/BeachPortraits/AichaSBV_Beach.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/BeachPortraits/AichaSBV_Beach.png) | 128×576 · 17/18 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 |
| [Assets/Portraits/AichaSBV/AichaSBV.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/AichaSBV/AichaSBV.png) | 128×576 · 17/18 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 |
| [Assets/Portraits/AichaSBV/AichaSBV_fall.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/AichaSBV/AichaSBV_fall.png) | 128×576 · 17/18 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 |
| [Assets/Portraits/AichaSBV/AichaSBV_spring.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/AichaSBV/AichaSBV_spring.png) | 128×576 · 17/18 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 |
| [Assets/Portraits/AichaSBV/AichaSBV_summer.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/AichaSBV/AichaSBV_summer.png) | 128×576 · 17/18 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 |
| [Assets/Portraits/AichaSBV/AichaSBV_winter.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/AichaSBV/AichaSBV_winter.png) | 128×576 · 17/18 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 |

## Prompt và hướng xử lý Layer 3

```text
Edit the provided tight-crop grid for Aicha. Expression degrees for this character. Puzzled, triumphant, startled, amused at her own mistake.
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
| 0 | Open eyes with a curious slightly parted mouth. |
| 1 | Angle the eyes and show the small toothy smile in the source. |
| 2 | Keep the hook of the brow and relaxed lips. |
| 3 | Close the eyes and widen the smile. |
| 4 | Keep the eyes open with a softened grin. |
| 5 | Use the sharper brow and slightly open mouth for the tenser beat. |

## Định tuyến asset khi export

- `Portraits/AichaSBV/AichaSBV` qua ImageLoads.json.
- `Portraits/AichaSBV/AichaSBV_Fall` qua Data/Characters Appearance, ImageLoads.json.
- `Portraits/AichaSBV/AichaSBV_Spring` qua Data/Characters Appearance, ImageLoads.json.
- `Portraits/AichaSBV/AichaSBV_Summer` qua Data/Characters Appearance, ImageLoads.json.
- `Portraits/AichaSBV/AichaSBV_Winter` qua Data/Characters Appearance, ImageLoads.json.
- `Portraits/AichaSBV_Beach` qua Data/Characters Appearance, ImageLoads.json.

## Tiêu chí duyệt riêng

- So ảnh mốc và ảnh 128 cạnh nhau ở kích thước thoại thật, đánh dấu từng chi tiết nhận diện ở phần thiết kế và ở trang phục nguồn.
- Duyệt slot đầu, một slot giữa, slot cuối có ảnh và các slot phụ kiện hoặc đổi hình. Đọc lời thoại tham chiếu để giữ sắc thái.
- Mở Android ngang, chạm để nói, tiếp lời có đổi biểu cảm và thử cảnh đổi trang phục. Kiểm log Content Patcher xác nhận đúng target và nguồn.

