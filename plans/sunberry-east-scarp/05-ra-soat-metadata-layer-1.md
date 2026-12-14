# Rà soát dáng người, dáng ngực và trang phục Layer 1

Đã dựng prompt Layer 1 cho đủ 92 mục trong gallery, gồm 23 hồ sơ của đợt tích hợp và 69 hồ sơ cũ. Đối chiếu các trường JSON với prompt thực tế, ảnh tham chiếu gốc của chín NPC trưởng thành còn thiếu thiết kế, và năm ảnh thử. Phần kiểm tra 69 hồ sơ cũ dựa trên metadata và prompt.

## Các trường ảnh hưởng đến kết quả

| Thành phần | Cách kiểm tra |
| --- | --- |
| Dáng người | `outfits.default.bodyPose`, `handPose`, `designSpec.bodyAndFace` và `anatomy` cần mô tả rõ hướng mặt, trục vai, tay và tỷ lệ. Góc đầu và vị trí tay nên được đọc ngay khi so các ô 128×128. |
| Dáng ngực | Viewer lấy `outfits.default.bust` hoặc `designSpec.bustSize`. Với hồ sơ dùng `framing` riêng, prompt Layer 1 lấy `designSpec.anatomy`, nên chỉ điền `bustSize` sẽ chưa khóa được silhouette lúc sinh. Chú ý cả dáng, độ ôm của vải và đường cổ. |
| Trang phục | Prompt dùng `outfits.default.outfit`. Cần nêu cụ thể phom, đường cổ, lớp vải, độ ôm và màu hoặc phụ kiện giữ nhận diện. Một câu yêu cầu làm theo ref để model tự quyết định các điểm này. |
| Sắc thái | Layer 1 dùng `designSpec.sexyArchetype` và biểu cảm của outfit mặc định. `expressionSet.sensualTone` là dữ liệu riêng của Layer 3. |

## Đợt Sunberry và East Scarp

Trong 14 NPC trưởng thành, **bốn prompt đã khóa đủ dáng, ngực và áo**, **Mia còn thiếu mô tả dáng ngực**, và **chín hồ sơ mới dừng ở mức giữ nhận diện ảnh gốc**. Chín mục còn lại trong đợt là trẻ em, thiếu niên, sinh vật hoặc hồ sơ chưa xác nhận tuổi. Các mục đó dùng thiết kế theo nguồn.

| NPC | Dáng người | Dáng ngực | Trang phục và kết luận |
| --- | --- | --- | --- |
| Diala | Nghiêng đầu, tay nâng một lọn tóc, mắt nhìn lên. | Đầy và tròn mềm, mép vải ôm theo thân. | Ve teal cong, lớp cam cổ tim. Prompt đủ ba phần và ảnh mới thể hiện đúng động tác tay. |
| Maia | Bản mới giữ đầu thẳng, mặt xoay sang phải của ảnh, hai tay ngoài khung, bím nằm về bên trái ảnh. | Độ đầy vừa, đường cong mềm, không đẩy vai hoặc cánh tay ra trước. | Áo thợ rèn emerald ôm nhẹ với cổ tròn thấp. Đã đối chiếu ảnh mới và thấy khác pose nghiêng đầu, chạm tóc của Diala. |
| Sondra | Ngoái đầu qua vai, nhìn ngang, cằm nâng nhẹ. | Dáng đầy tự nhiên, lớp vải ôm chéo tạo đường cong. | Áo petrol lệch vai, hoa và khuyên vàng giúp giữ nhận diện. Đủ chi tiết để render theo hướng pin-up cổ điển. |
| Cambria | Xoay vai, quay mặt lại, tay nắm ve áo ở rìa khung. | Độ đầy vừa, phom áo trong định rõ thân trên. | Jacket olive mở và trễ một vai, áo tối cổ góc cạnh. Đủ chi tiết và dễ phân biệt với Sondra qua chuyển động tay và đường ve. |
| Mia | Đầu nghiêng nhẹ, vai xa lùi, tóc đồng xõa qua vai. | `anatomy` còn mô tả chung; chưa có `bustSize` riêng. | Áo ivory cổ tròn và dây navy đã rõ. Ảnh đã duyệt vẫn giữ nguyên. Khi cần tái tạo, nên lấy silhouette từ chính master đó. |

### Chín hồ sơ trưởng thành cần thiết kế kỹ hơn

Tất cả chín hồ sơ đều có nhận diện và tư thế mốc. Tuy nhiên `anatomy` vẫn yêu cầu tỷ lệ tự nhiên chung, `bustSize` còn trống, và `outfit` chỉ bảo khớp ref. Các phương án dưới đây dựa trên ảnh gốc và chưa ghi vào JSON.

| NPC | Thiếu ở prompt hiện tại | Hướng thiết kế bám ref |
| --- | --- | --- |
| Aicha | Chỉ nghiêng đầu và liếc nhẹ, chưa khóa vai hay đường cổ áo tím hồng. | Quay mặt gần chính diện, nghiêng vai bất đối xứng và giữ đủ chỗ cho hai sừng. Dùng cổ áo vòng rộng vừa phải, đường ôm tự nhiên và vòng cổ tối để tách mặt khỏi áo. |
| Derya | Có nét cười tinh nghịch, nhưng động tác thân quá chung và dễ quay về dáng café của Diala. | Giữ đầu thẳng, xoay thân nhẹ ra xa, khuỷu tay khuất. Tóc xoăn đen đầy, áo tím viền vàng với cổ vuông và độ ôm nhẹ qua thân trên. |
| Iman | Tư thế ngồi làm việc có tính cách, chưa nói rõ phần thân trước và đường vải. | Giữ dáng ngồi thẳng, nhìn trực diện, cổ và vai thả lỏng. Dùng áo đỏ đất thân ôm vừa với cổ tròn rộng, vai gọn và tóc ngôi giữa rơi hai bên. |
| Jumana | Đã mô tả dấu tuổi và vẻ đón khách, chưa chỉ rõ vai, ngực và phom áo. | Giữ tóc bạc tím, hoa và đường cười. Tạo dáng quý phái với cằm nâng nhẹ, vai xoay, áo mận cổ kín có lớp choàng hoặc đường chiết mềm định phom trưởng thành. |
| Lyenne | Đã có ánh nhìn ngang và tóc hai màu, nhưng bố cục từ cổ trở xuống còn bỏ trống. | Vai trước hạ thấp, ánh mắt hướng sang bên, tóc chia màu rõ. Dùng áo xanh cổ bất đối xứng viền sáng, dựng dáng thân trên mềm và giữ mái ngang. |
| Miyoung | Có áo khoác hồng tím trong hồ sơ nguồn, prompt mặc định chưa mô tả các lớp áo. | Giữ dáng đầu nhẹ và bob nâu. Mở áo khoác vừa đủ để thấy đường cổ tim nông của lớp áo sáng, dùng cổ tay ngoài khung và để ve hồng tạo silhouette. |
| Nadia | Có ngoái mắt và áo tím than cổ cao trong ghi chú, chưa chốt dáng thân và phom vải. | Giữ cổ cao đặc trưng, dùng đường chiết nhẹ ở thân áo và chất vải mờ. Xoay vai rõ, đầu thẳng và để lọn tóc nâu xõa sau một bên vai. |
| Ophelia | Thế vai vuông có nhận diện, nhưng prompt chỉ yêu cầu giống ảnh gốc ở trang phục. | Giữ búi cao, khuyên tròn và mảng đỏ. Áo xanh sẫm cổ chữ V có viền đỏ, đường vai gọn và thân áo có cấu trúc; ngẩng cằm và đưa ánh mắt ngang qua người xem. |
| Reihana | Sừng và vàng đã rõ, thiếu cách dựng cổ, vai và lớp áo phía dưới trang sức. | Giữ vóc thẳng và góc nhìn trực diện. Dùng vải tím sẫm ôm theo thân và một đường cổ hoặc vai bất đối xứng để tách chuỗi vàng khỏi mảng vải; chừa viền trống quanh sừng. |

## 69 hồ sơ cũ

| Nhóm | Hồ sơ | Hồ sơ được viewer xếp Adult hoặc YoungAdult và có đủ ba thành phần trong prompt |
| --- | ---: | ---: |
| Stardew Valley Expanded | 8 | 8 |
| East Scarp | 13 | 11 |
| Ridgeside Village | 26 | 23 |
| Nhóm khác | 9 | 8 |
| Vanilla | 13 | 12 |
| **Tổng** | **69** | **62** |

Cả 62 hồ sơ có pose thân, tay, mô tả ngực và thiết kế áo cụ thể. **40/62** pose mặc định ghi góc xoay theo độ, trong đó **26/62** dùng đúng 20°. Đây là điểm dễ lặp silhouette nếu sinh cùng một lượt. Khi duyệt pose gần nhau, nên so cặp hướng mặt, độ lệch vai, vị trí tay và vị trí tóc như trường hợp Diala–Maia.

- **Kennedy.** `Data/Characters` của mod và manifest gallery ghi `Teen`, nhưng JSON thiết kế ghi `YoungAdult`. Prompt hiện lấy tuổi từ JSON thiết kế. Cần đồng bộ với nguồn và bỏ chỉ dẫn pin-up khỏi hồ sơ này trước lượt sinh bất kỳ. [Nguồn tuổi](<../../mods-content/East Scarp REMASTERED/East Scarp NPCs/assets/Data/CharacterData.json>) · [Metadata gallery](../../portrait-gallery/data/east_scarp/kennedy/character.json)
- **Maive.** Dữ liệu Ridgeside và JSON thiết kế đều ghi `Adult`; manifest gallery ghi `Elder`. Prompt thiết kế mô tả phụ nữ khoảng 50 tuổi và có đủ dáng, ngực, áo. Nếu tính theo tuổi nguồn, đây là hồ sơ thứ 63 trong nhóm 69 có đủ ba phần. [Dữ liệu Ridgeside](<../../mods-content/Ridgeside Village/[CP] Ridgeside Village/Data/NPCData/Dispositions.json>) · [Metadata gallery](../../portrait-gallery/data/rsv/maive/character.json)
