# Mia

| Trường | Giá trị |
| --- | --- |
| ID runtime | `Mia` |
| Pack | `Himetarts.ARV.CP` |
| Registry | [NPCData.json](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/Data/NPCData.json) |
| Tuổi trong metadata | Adult |
| Khóa gallery dự kiến | `sunberry/mia` |
| Ảnh mốc nhận diện | [assets/Portraits/Mia/spring_mia.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/spring_mia.png) |
| Kích thước gốc và slot có ảnh | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |

## Hồ sơ và thiết kế

Ở Custom_ARVHouse. Nhắc Sterling làm ở tiệm Pierre, thích hoa và chuẩn bị chocolate hình thỏ cho bọn trẻ.

- **Nhận diện.** Tóc dài gợn cam đỏ ánh mật, mái lệch, mắt xanh lá, áo sáng với dây xanh đậm theo sheet xuân.
- **Tư thế mốc.** Nghiêng đầu sang phải, mắt ngước thân thiện, cười sáng, giữ tóc bao vai.
- **Phổ biểu cảm.** Hỏi han, cười vui lễ hội, bất ngờ, lo về gia đình. Khóa hướng mái và lớp tóc rơi xuống vai.
- **Trang phục và tình huống.** Spring làm master, sau đó mùa, biển, thể thao, lễ, royal/super và hai Winter Star. Nyapu phụ thuộc cấu hình, cần so parity trước khi override.
- **Căn cứ lời thoại và dữ liệu.** `Mia.Dialogue.Introduction, Mia.Dialogue.spring_Mon, Mia.Dialogue.spring_12`.
- **Giọng tiếng Việt.** Tôi – cậu hoặc gọi @, giọng chăm sóc và hiếu khách.

## Prompt master dùng cho Layer 1

Đính kèm bảng tham chiếu phong cách 2×2 ở vị trí đầu và tile 0 của sheet dẫn ở trên ở vị trí cuối. Hai ảnh phục vụ hai việc riêng. Bảng mẫu định nét vẽ và cách gom màu, tile 0 định nhận diện và phối màu. Chốt pose và hình dáng trước khi tạo bản theo mùa.

```text
Create a single dialogue portrait of Mia from Stardew Valley for the VeryExpanded portrait pack.

Character identity. Warm auburn-orange hair in long waves with honey highlights, side-swept fringe, green eyes, pale top and dark blue straps from the spring original.
Pose and baseline expression. Head inclined lightly right, friendly raised eyes and a lively shop-family greeting. Keep the hair framing both shoulders.
Age and anatomy. Use an age-appropriate head-and-shoulders composition and the clothes visible on the reference. Retain character-specific proportions and neckline.
Style and framing. Make one isolated square dialogue portrait, delivered at 128×128 logical pixels after reduction. Leave a narrow clean margin above the silhouette and use empty alpha-zero background. Follow the identity reference for hair, skin or fur tones, eyes, costume construction and accessories. Use the Oho Davi 1.6.7 style samples for material-colored outlines, three-to-four tone pixel clusters and readable highlights. Use crisp pixel edges, restrained highlights and a single image with no text or extra props.
```

## Prompt và hướng xử lý Layer 2

```text
Revise the approved Mia master to match the apparel and accessory geometry shown in the supplied original outfit cell. Use the approved master as the primary identity anchor and crop the matching outfit source at its native tile zero. Change only the visible clothing layers, accessory placement or hairstyle required by that outfit. Keep the character age, species, facial landmarks, camera scale and lighting. Export another isolated 128×128 RGBA master.
```

Bảng ghi file ảnh có trong nguồn. Trật tự số là row-major, bắt đầu từ 0. Alpha có nét được tính là ô có ảnh. Đọc điều kiện CP, sự kiện và profile trước khi đưa ảnh tương thích hoặc dạng đặc biệt vào gallery.

| PNG gốc | Kích thước, số ô có ảnh và index |
| --- | --- |
| [assets/Portraits/Mia/cat_mia.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/cat_mia.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/fall_mia.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/fall_mia.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/mia_aerobics.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/mia_aerobics.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/mia_beach.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/mia_beach.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/mia_eggfestival.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/mia_eggfestival.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/mia_flowerdance.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/mia_flowerdance.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/mia_icefestival.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/mia_icefestival.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/mia_moonlightjellies.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/mia_moonlightjellies.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/mia_royal.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/mia_royal.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/mia_sports.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/mia_sports.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/mia_super.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/mia_super.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/mia_svfair.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/mia_svfair.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/mia_winterstar01.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/mia_winterstar01.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/mia_winterstar02.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/mia_winterstar02.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/spring_mia.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/spring_mia.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/summer_mia.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/summer_mia.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/Portraits/Mia/winter_mia.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/Portraits/Mia/winter_mia.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/cat_mia.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/cat_mia.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/fall_mia.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/fall_mia.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/mia_aerobics.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/mia_aerobics.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/mia_beach.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/mia_beach.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/mia_eggfestival.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/mia_eggfestival.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/mia_flowerdance.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/mia_flowerdance.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/mia_icefestival.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/mia_icefestival.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/mia_moonlightjellies.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/mia_moonlightjellies.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/mia_royal.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/mia_royal.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/mia_sports.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/mia_sports.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/mia_super.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/mia_super.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/mia_svfair.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/mia_svfair.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/mia_winterstar01.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/mia_winterstar01.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/mia_winterstar02.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/mia_winterstar02.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/spring_mia.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/spring_mia.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/summer_mia.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/summer_mia.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |
| [assets/PortraitsNyapu/Mia/winter_mia.png](../../../mods-content/Always%20Raining%20in%20the%20Valley%20SBV/%5BCP%5D%20Always%20Raining%20in%20the%20Valley/assets/PortraitsNyapu/Mia/winter_mia.png) | 128×256 · 8/8 · 0, 1, 2, 3, 4, 5, 6, 7 |

## Prompt và hướng xử lý Layer 3

```text
Edit the provided tight-crop grid for Mia. Expression degrees for this character. Welcoming, openly delighted, pleasantly surprised, practical concern for family.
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
| 0 | Relaxed open eyes and a small closed smile. |
| 1 | Keep both eyes open and lift the mouth corners a little. |
| 2 | Keep the downward mouth and tense inner brows visible. |
| 3 | Closed smiling eyes with a broad open smile. |
| 4 | Lower the brows, retain the warm cheek tint and tighten the mouth. |
| 5 | Use the slightly raised gaze and small restrained mouth in the source. |

## Định tuyến asset khi export

- `Portraits/Mia` qua DynamicChanges.json, PortraitsNyapu.json, content.json.
- `Portraits/Mia_Beach` qua DynamicChanges.json, PortraitsNyapu.json.

## Tiêu chí duyệt riêng

- So ảnh mốc và ảnh 128 cạnh nhau ở kích thước thoại thật, đánh dấu từng chi tiết nhận diện ở phần thiết kế và ở trang phục nguồn.
- Duyệt slot đầu, một slot giữa, slot cuối có ảnh và các slot phụ kiện hoặc đổi hình. Đọc lời thoại tham chiếu để giữ sắc thái.
- Mở Android ngang, chạm để nói, tiếp lời có đổi biểu cảm và thử cảnh đổi trang phục. Kiểm log Content Patcher xác nhận đúng target và nguồn.

