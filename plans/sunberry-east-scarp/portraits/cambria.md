# Cambria

| Trường | Giá trị |
| --- | --- |
| ID runtime | `Otter.Cambria` |
| Pack | `Squeaks.MGC.CP` |
| Registry | [NPCData.json](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Data/NPCData.json) |
| Tuổi trong metadata | Adult |
| Khóa gallery dự kiến | `east_scarp/cambria` |
| Ảnh mốc nhận diện | [Assets/Portraits/Otter.Cambria/Original/spring_Otter.Cambria.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/Original/spring_Otter.Cambria.png) |
| Kích thước gốc và slot có ảnh | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |

## Hồ sơ và thiết kế

32 tuổi, từng làm nhà kính Love & Peace Floral. Tóc theo ảnh cha, có hình xăm, khuyên và sẹo sét trên lưng. Jupiter là chó hỗ trợ đã nghỉ.

- **Nhận diện.** Tóc đỏ sẫm quét lệch một bên, mắt xanh, da sáng, áo olive tối, vị trí khuyên hoặc hình xăm theo phần nhìn được của nguồn.
- **Tư thế mốc.** Ba phần tư, mắt dưới mái lệch, nụ cười nhỏ như vừa quen. Bóng vai tối tương phản tóc đỏ.
- **Phổ biểu cảm.** Thận trọng, cười kín, xúc động, trầm khi kể chuyện cũ, vui ở cảnh thân. Khóa mái lệch và tông mắt qua hai style nguồn.
- **Trang phục và tình huống.** Original làm mốc. Bốn mùa, biển và Spirit's Eve. NinTheCactus có flowerdance riêng cần xác minh. Giữ scar ở lưng và kiểm nickname sau event Dating_Cambria.
- **Căn cứ lời thoại và dữ liệu.** `Character Profiles.txt, content.json CambriaRomance, Cambria.CT.CamieEvelynTalk`.
- **Giọng tiếng Việt.** Tôi – cậu khi mới quen, mình – cậu khi thân, nickname lấy giá trị tùy chỉnh qua token.

## Prompt master dùng cho Layer 1

Đính kèm bảng tham chiếu phong cách 2×2 ở vị trí đầu và tile 0 của sheet dẫn ở trên ở vị trí cuối. Hai ảnh phục vụ hai việc riêng. Bảng mẫu định nét vẽ và cách gom màu, tile 0 định nhận diện và phối màu. Chốt pose và hình dáng trước khi tạo bản theo mùa.

```text
Create a single dialogue portrait of Cambria from Stardew Valley for the VeryExpanded portrait pack.

Character identity. A 32-year-old former florist and musician with dark swept red hair, a restrained blue gaze, a dark olive jacket, and the source's visible piercings. Her lightning scar is on her back.
Pose and baseline expression. Confident quiet three-quarter pose, gazing back from beneath the swept forelock. Keep the asymmetry and adult age cues.
Age and anatomy. Use an age-appropriate head-and-shoulders composition and the clothes visible on the reference. Retain character-specific proportions and neckline.
Style and framing. Make one isolated square dialogue portrait, delivered at 128×128 logical pixels after reduction. Leave a narrow clean margin above the silhouette and use empty alpha-zero background. Follow the identity reference for hair, skin or fur tones, eyes, costume construction and accessories. Use the Oho Davi 1.6.7 style samples for material-colored outlines, three-to-four tone pixel clusters and readable highlights. Use crisp pixel edges, restrained highlights and a single image with no text or extra props.
```

## Prompt và hướng xử lý Layer 2

```text
Revise the approved Cambria master to match the apparel and accessory geometry shown in the supplied original outfit cell. Use the approved master as the primary identity anchor and crop the matching outfit source at its native tile zero. Change only the visible clothing layers, accessory placement or hairstyle required by that outfit. Keep the character age, species, facial landmarks, camera scale and lighting. Export another isolated 128×128 RGBA master.
```

Bảng ghi file ảnh có trong nguồn. Trật tự số là row-major, bắt đầu từ 0. Alpha có nét được tính là ô có ảnh. Đọc điều kiện CP, sự kiện và profile trước khi đưa ảnh tương thích hoặc dạng đặc biệt vào gallery.

| PNG gốc | Kích thước, số ô có ảnh và index |
| --- | --- |
| [Assets/Portraits/Otter.Cambria/NinTheCactus/Otter.Cambria_beach.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/NinTheCactus/Otter.Cambria_beach.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/Otter.Cambria/NinTheCactus/fall_Otter.Cambria.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/NinTheCactus/fall_Otter.Cambria.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/Otter.Cambria/NinTheCactus/flowerdance_Otter.Cambria.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/NinTheCactus/flowerdance_Otter.Cambria.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/Otter.Cambria/NinTheCactus/spiritseve_Otter.Cambria.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/NinTheCactus/spiritseve_Otter.Cambria.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/Otter.Cambria/NinTheCactus/spring_Otter.Cambria.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/NinTheCactus/spring_Otter.Cambria.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/Otter.Cambria/NinTheCactus/summer_Otter.Cambria.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/NinTheCactus/summer_Otter.Cambria.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/Otter.Cambria/NinTheCactus/winter_Otter.Cambria.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/NinTheCactus/winter_Otter.Cambria.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/Otter.Cambria/Original/Otter.Cambria_beach.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/Original/Otter.Cambria_beach.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/Otter.Cambria/Original/fall_Otter.Cambria.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/Original/fall_Otter.Cambria.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/Otter.Cambria/Original/spiritseve_Otter.Cambria.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/Original/spiritseve_Otter.Cambria.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/Otter.Cambria/Original/spring_Otter.Cambria.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/Original/spring_Otter.Cambria.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/Otter.Cambria/Original/summer_Otter.Cambria.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/Original/summer_Otter.Cambria.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |
| [Assets/Portraits/Otter.Cambria/Original/winter_Otter.Cambria.png](../../../mods-content/Metalcore%20Goes%20Cottagecore/%5BCP%5D%20Metalcore%20Goes%20Cottagecore/Assets/Portraits/Otter.Cambria/Original/winter_Otter.Cambria.png) | 128×448 · 14/14 · 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 |

## Prompt và hướng xử lý Layer 3

```text
Edit the provided tight-crop grid for Cambria. Expression degrees for this character. Cautious greeting, slight private smile, recollected grief, grounded calm, visibly earned warmth.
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
| 0 | Neutral open gaze, steady brow and closed mouth. Retain facial markings. |
| 1 | Raise the cheek and the corner of the mouth into a half smile. |
| 2 | Tighten the mouth and draw the brow down slightly. |
| 3 | Keep the asymmetric grin and bring the gaze back toward the viewer. |
| 4 | Use the more pronounced side glance and the centered lip line. |
| 5 | Lower or close the visible eyelids as shown and keep the subtle source mouth. |

## Định tuyến asset khi export

- `Portraits/Otter.Cambria` qua AppearanceData.json.
- `Portraits/Otter.Cambria_beach` qua AppearanceData.json, Data/Characters Appearance.
- `Portraits/fall_Otter.Cambria` qua AppearanceData.json, Data/Characters Appearance.
- `Portraits/spiritseve_Otter.Cambria` qua AppearanceData.json, Data/Characters Appearance.
- `Portraits/spring_Otter.Cambria` qua AppearanceData.json, Data/Characters Appearance.
- `Portraits/summer_Otter.Cambria` qua AppearanceData.json, Data/Characters Appearance.
- `Portraits/winter_Otter.Cambria` qua AppearanceData.json, Data/Characters Appearance.

## Tiêu chí duyệt riêng

- So ảnh mốc và ảnh 128 cạnh nhau ở kích thước thoại thật, đánh dấu từng chi tiết nhận diện ở phần thiết kế và ở trang phục nguồn.
- Duyệt slot đầu, một slot giữa, slot cuối có ảnh và các slot phụ kiện hoặc đổi hình. Đọc lời thoại tham chiếu để giữ sắc thái.
- Mở Android ngang, chạm để nói, tiếp lời có đổi biểu cảm và thử cảnh đổi trang phục. Kiểm log Content Patcher xác nhận đúng target và nguồn.

