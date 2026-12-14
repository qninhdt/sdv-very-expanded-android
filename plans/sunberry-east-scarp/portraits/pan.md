# Pan

| Trường | Giá trị |
| --- | --- |
| ID runtime | `PanSBV` |
| Pack | `skellady.SBVCP` |
| Registry | [Dispositions.json](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Data/NPCData/Dispositions.json) |
| Tuổi trong metadata | Child (nhãn engine cho sinh vật) |
| Khóa gallery dự kiến | `sunberry/pan` |
| Ảnh mốc nhận diện | [Assets/Portraits/PanSBV/PanSBV.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/PanSBV/PanSBV.png) |
| Kích thước gốc và slot có ảnh | 128×320 · 9/10 · 0, 1, 2, 3, 4, 5, 6, 7, 8 |

## Hồ sơ và thiết kế

NPC ẩn khi chưa gặp, nhãn Child trong dữ liệu. Hình gốc là chó vàng tai vểnh.

- **Nhận diện.** Lông vàng cam, kem ở mõm và má, tai tam giác, mũi đen nhỏ, mắt tối tròn, đầu chó chiếm khung.
- **Tư thế mốc.** Chính diện, nghiêng đầu rất ít, giữ cả hai tai và đủ biên lông má.
- **Phổ biểu cảm.** Chớp mắt, vểnh tai, mở miệng vui, nghiêng đầu tò mò theo giải phẫu chó. Khóa hình tam giác ở tai.
- **Trang phục và tình huống.** Default. Slot đổi góc đầu hay tai nhiều đi Wave 2 sub-base.
- **Căn cứ lời thoại và dữ liệu.** `Name.PanSBV, Data/NPCData/Dispositions.json`.
- **Giọng tiếng Việt.** Giữ tiếng con vật và lời kể, dùng Pan trong mô tả.

## Prompt master dùng cho Layer 1

Đính kèm bảng tham chiếu phong cách 2×2 ở vị trí đầu và tile 0 của sheet dẫn ở trên ở vị trí cuối. Hai ảnh phục vụ hai việc riêng. Bảng mẫu định nét vẽ và cách gom màu, tile 0 định nhận diện và phối màu. Chốt pose và hình dáng trước khi tạo bản theo mùa.

```text
Create a single dialogue portrait of Pan from Stardew Valley for the VeryExpanded portrait pack.

Character identity. A small golden dog with triangular upright ears, cream muzzle and cheeks, black nose and dark round eyes.
Pose and baseline expression. Front-facing head with a very small tilt, both ears fully visible, no human clothing or facial anatomy.
Age and anatomy. Retain the original animal or creature anatomy. Use material-colored outlines and keep the source silhouette. Scale the crop to fit the occupied shape.
Style and framing. Make one isolated square dialogue portrait, delivered at 128×128 logical pixels after reduction. Leave a narrow clean margin above the silhouette and use empty alpha-zero background. Follow the identity reference for hair, skin or fur tones, eyes, costume construction and accessories. Use the Oho Davi 1.6.7 style samples for material-colored outlines, three-to-four tone pixel clusters and readable highlights. Use crisp pixel edges, restrained highlights and a single image with no text or extra props.
```

## Prompt và hướng xử lý Layer 2

```text
Revise the approved Pan master to match the visible silhouette, markings and accessories in the supplied original cell. Use the approved master as the primary identity anchor and crop the matching outfit source at its native tile zero. Match each body or accessory difference that is visible in the original cell. Keep animal or creature anatomy throughout. Keep the character age, species, facial landmarks, camera scale and lighting. Export another isolated 128×128 RGBA master.
```

Bảng ghi file ảnh có trong nguồn. Trật tự số là row-major, bắt đầu từ 0. Alpha có nét được tính là ô có ảnh. Đọc điều kiện CP, sự kiện và profile trước khi đưa ảnh tương thích hoặc dạng đặc biệt vào gallery.

| PNG gốc | Kích thước, số ô có ảnh và index |
| --- | --- |
| [Assets/Portraits/PanSBV/PanSBV.png](../../../mods-content/Sunberry%20Village/%5BCP%5D%20Sunberry%20Village/Assets/Portraits/PanSBV/PanSBV.png) | 128×320 · 9/10 · 0, 1, 2, 3, 4, 5, 6, 7, 8 |

## Prompt và hướng xử lý Layer 3

```text
Edit the provided tight-crop grid for Pan. Expression degrees for this character. Alert ear angle, soft closed-mouth interest, cheerful canine mouth, a brief blink.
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
| 0 | Upright ears, forward eyes and small closed muzzle. |
| 1 | Close the eyes and lift the muzzle softly. |
| 2 | Flatten both ears outward. Rebuild the silhouette before changing the eyes. |
| 3 | Keep the ears up and open the happy panting mouth. |
| 4 | Close the eyes and keep the open muzzle and tongue. |
| 5 | Flatten the ears and show teeth in the long mouth. Use the ear pose as the sub-base. |

## Định tuyến asset khi export

- `Portraits/PanSBV/PanSBV` qua ImageLoads.json.

## Tiêu chí duyệt riêng

- So ảnh mốc và ảnh 128 cạnh nhau ở kích thước thoại thật, đánh dấu từng chi tiết nhận diện ở phần thiết kế và ở trang phục nguồn.
- Duyệt slot đầu, một slot giữa, slot cuối có ảnh và các slot phụ kiện hoặc đổi hình. Đọc lời thoại tham chiếu để giữ sắc thái.
- Mở Android ngang, chạm để nói, tiếp lời có đổi biểu cảm và thử cảnh đổi trang phục. Kiểm log Content Patcher xác nhận đúng target và nguồn.

