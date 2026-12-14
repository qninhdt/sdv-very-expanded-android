# Pipeline chân dung 128 px

## Những gì đã có trong repository

| Việc | Nguồn đang dùng | Dữ liệu vào và kết quả |
| --- | --- | --- |
| Catalog | [catalog.py](../../portrait-gallery/pipeline/catalog.py) | Roster nhập portrait gốc, thống kê ô 64 và tạo/cập nhật gallery manifest |
| Prompt master | [build_prompt.py](../../portrait-gallery/pipeline/build_prompt.py), [OHO_STYLE_GUIDE.md](../../portrait-gallery/pipeline/OHO_STYLE_GUIDE.md) | Đọc spec NPC, trang phục, nét, pose và tham chiếu |
| Master và trang phục | [vilao_gen.py](../../portrait-gallery/pipeline/vilao_gen.py), [register.py](../../portrait-gallery/pipeline/register.py), [layer2_outfits.py](../../portrait-gallery/pipeline/layer2_outfits.py) | Lưu bản master 128, tạo biến thể từ master đã duyệt và hỗ trợ mirror |
| Phân loại slot | [layer3_classify.py](../../portrait-gallery/pipeline/layer3_classify.py), [layer3_manual_reviews.json](../../portrait-gallery/data/layer3_manual_reviews.json) | Phân loại từ ảnh gốc và review thủ công để làm đầu vào cho hai wave |
| Prompt và grid | [layer3_prompt.py](../../portrait-gallery/pipeline/layer3_prompt.py), [layer3_grid_batch.py](../../portrait-gallery/pipeline/layer3_grid_batch.py) | Face bbox, grid màu đen, chỉ dẫn theo row/column và index |
| Tổng hợp | [layer3_run.py](../../portrait-gallery/pipeline/layer3_run.py), [layer3_wave2.py](../../portrait-gallery/pipeline/layer3_wave2.py), [layer3_emote_filter.py](../../portrait-gallery/pipeline/layer3_emote_filter.py) | Chèn face crop, làm sub-base, gắn biểu tượng và ghi sheet 128 |
| Export | [export_cp_pack.py](../../portrait-gallery/pipeline/export_cp_pack.py), [HDPortraitScale](../../mods-src/HDPortraitScale/ModEntry.cs) | CP Load dùng đúng target, source clip được đổi từ 64 sang 128 trong Android |

## A. Nhập dữ liệu và khóa identity

1. Thêm roster từ [danh mục](02-danh-muc-npc.md) vào catalog. Với mỗi NPC, ghi ID runtime đầy đủ, khóa thư mục gallery và tên hiển thị. Đặt Bear Family và Metalcore trong East Scarp, thêm nhóm Sunberry cho SBV/ARV/SASS. Cập nhật danh sách nhóm mà catalog, UI gallery, prompt và runner đang đọc. Chạy thử trên một NPC Sunberry và một NPC East Scarp.
2. Dùng link file từ hồ sơ để sao sheet nguyên bản vào thư mục original. Các ảnh có policy Case/Variant riêng dùng map explicit từ tên file → outfit → CP target, nhất là Sunberry có thư mục lồng và Bear có namespace dấu chấm. Dữ liệu identity lấy tile 0 đúng phiên bản cùng sprite khi cần kiểm phụ kiện.
3. Ghi size vật lý, số cột, số hàng, tile 64 và occupied slots. Lưu hash sheet theo nguồn, hash tile 0 khi định mirror, và danh sách key thoại tham chiếu từng số ô. Hai sheet giống ô 0 có thể dùng cùng master Layer 2. Chỉ mirror **nguyên sheet** khi mọi ô có ảnh, thứ tự, mask alpha và nội dung đều khớp.
4. Xem ảnh gốc cạnh ảnh nhân vật trong game. Nếu đường phân nhánh thuộc config/event, chụp mỗi trạng thái trước khi vẽ. Chốt danh sách tài sản đang được game tải trước khi ước lượng số lời gọi tạo ảnh.
5. Lập character.json theo schema catalog và production. DesignSpec bao gồm tuổi, persona, tóc, màu da hoặc lông, nét mặt, pose, khung và các style refs. Outfits giữ source, label, mô tả và bounding box liên quan. ExpressionSet giữ metadata cho slot và mood. Cấu hình generator hiện có nhánh teen và elder. Thêm nhánh trẻ em và phi nhân dựa hồ sơ trước khi gọi bất kỳ batch cho nhóm này để giữ đúng thể loại cơ thể, phục trang và biểu cảm.

### Dữ liệu bàn giao từ hồ sơ sang catalog

| Trường đang dùng | Nguồn trong hồ sơ | Ví dụ khi nhập pilot |
| --- | --- | --- |
| `name`, `mod`, `age` | Tên hiển thị, pack, tuổi và loài ở header | Diala dùng age Adult. Moon giữ tuổi và loài từ source để chọn crop riêng |
| `designSpec.ageBracket`, `persona`, `hair`, `bodyAndFace`, `pose`, `expressions` | Nhận diện, tư thế, biểu cảm và prompt Layer 1 | Copy sắc tóc tím lạnh, nếp áo xanh đậm, hướng mặt và ánh nhìn của Diala, rồi giữ nét và vai vừa khung thoại |
| `designSpec.styleRefs` | Link ảnh mốc và tile nhận diện đã cắt | Phần tử hợp lệ đầu tiên là tile gốc của chính NPC. Style board đặt trước ảnh này khi gửi model |
| `outfits.<key>` gồm `label`, `outfit`, `accessories`, `faceBbox`, `mirrorOf` khi cần | Bảng PNG, prompt Layer 2 và asset routing | Tách winter, beach và phiên bản lễ hội của Diala. Chỉ khai `mirrorOf` sau khi so ảnh và slot |
| `expressionSet.sensualTone`, `expressionSet.slots.<index>` | Mô tả sắc thái và bảng ô mốc. Điền `label`, `brows`, `eyes`, `mouth`, `cheeks` | Đo bbox trên bản thiết kế 128. Viết đủ slot có ảnh, giữ thứ tự và mô tả nét mặt phù hợp tuổi. Nếu pose thay đổi thì ghi phân loại cho wave 2 |
| Khóa asset CP | Mục định tuyến theo file nguồn, ngay trong hồ sơ | Ghi đầy đủ tên có dấu chấm, slash, điều kiện thời gian hoặc lựa chọn config |

Bảng bàn giao chỉ dùng cho vòng chuyển sang dữ liệu sản xuất sau review. Các khóa gallery và đường dẫn output trong hồ sơ là đề xuất để người duyệt đối chiếu với ID game.

## B. Layer 1 và Layer 2

### Master mặc định

- Đặt bảng tham chiếu phong cách 2×2 ở ảnh đầu và ô nhận diện của NPC ở ảnh cuối. Theo luồng `vilao_gen.py`, ảnh nhận diện lấy từ phần tử đầu hợp lệ của `designSpec.styleRefs`. Runner hiện chọn bảng adult hoặc elder theo tuổi. Với trẻ em và sinh vật, duyệt bảng mẫu phù hợp trước khi gọi runner. Nét viền lấy màu vật liệu, 3–4 cấp độ sáng theo mảng, ít pixel sáng có chủ đích. Phiên bản trẻ em, thiếu niên, người lớn tuổi và phi nhân dùng prompt phù hợp vóc dáng nguồn.
- Sinh một ảnh 1:1 mỗi lần, tách nền và rút về 128×128 RGBA. Căn phần trên vừa đủ cho mũ Wildflour, sừng Aicha/Reihana, tai Rose/Sassy và cuống trăng sao Moon. Mắt, tóc và silhouette phải đọc được ở kích thước 64 hiển thị.
- Lưu ảnh đã duyệt ở designs/default.png. Các PNG gốc nguyên byte trong original. Ảnh raw và đối chiếu QA lưu ở thư mục QA theo NPC. Khi đổi master, tính lại bbox và làm lại những sheet phụ thuộc master cũ.
- Pilot cần một ảnh trước/sau và ảnh gốc cùng crop. Chốt vị trí mắt, tỷ lệ đầu, silhouette, độ đậm outline, đặc trưng loài, phụ kiện, tuổi và diện mạo sau ngắt trang. Sử dụng pilot làm ảnh mốc cho nhóm kế tiếp.

### Bản trang phục

- Mở master đã duyệt và tile 0 của đúng outfit. Duyệt Layer 2 từ ảnh mùa, kiểu tóc biến thể và trang phục cạnh nhau. Giữ geometry vùng mặt để tái dùng bbox nếu đủ chặt. Nếu góc đầu hoặc phụ kiện đi vào crop thì gắn bbox riêng.
- Dùng tên mặc định, spring/summer/fall/winter và beach theo khả năng exporter. Giá trị có điều kiện riêng như sunberry_spirits_eve, bear_spirits_eve_odd hoặc cambria_ninthecactus chỉ là khóa đề xuất, ghi thêm mapping và điều kiện có thể chạy. So tên token và Content Patcher patch trước khi quyết định cách đặt.
- Sondra/Gudrun có nhiều ảnh cùng mùa. Đọc đúng Season, festival, năm lẻ/chẵn và lựa chọn SeasonalOutfits. Mia có ảnh cùng target với style, festival, sports và Random keyed. Tạo master tương ứng từng bố cục sau khi xác nhận CP chọn được biến thể. Những PNG có sẵn mà chưa thấy rule giữ trong bảng scout để người duyệt quyết định.

## C. Layer 3 và assembly

| Nhãn | Cách xử lý | Ví dụ kiểm |
| --- | --- | --- |
| FACE_PURE | Chỉ vẽ lại mắt, mày, miệng, má trong bbox | Maia đổi mệt sang cười trong cùng pose |
| FACE_PLUS_EMOTE | Edit mặt. Ghép lại dấu gốc và điểm neo bằng EmoteFilter khi có | Moon hoặc Lyenne có icon nằm ngoài vùng mặt |
| SUB_BASE | Tạo master phụ khi tay, đầu, góc hoặc silhouette thay đổi đáng kể | Rose vểnh tai, Pan nghiêng đầu, Nadia cùng Airpuff nếu ô gốc sử dụng |
| FACE_ON_SUB_BASE | Tái dùng bbox trên sub-base, xử lý biểu cảm rồi ghép vào đúng slot | Nhóm slot sau thay đổi pose nhưng chỉ khác mắt/mồm |
| COPY_MIRROR_SHEET | Gắn bản sao sheet đã hoàn thiện khi file ảnh và metadata tương đương | Nhánh outfit khác tên nhưng dùng đúng texture và điều kiện |
| Ô rỗng | Giữ alpha 0 tại chỉ số gốc | Cuối sheet lẻ để chừa đủ hai cột |

1. Dùng layer3_classify.py stage1, đọc contact sheet và so vùng thay đổi. Ghi nhận review vào layer3_manual_reviews.json theo khóa sheet. Bbox tight khởi điểm cộng pad nhỏ, nới đúng phần chạm mặt. Vùng nền đen 12 px dùng khóa biên, mỗi batch tối đa 16 slot, dùng grid vừa số ô. Layout là grid thao tác. Index output luôn lấy từ ô gốc.
2. Chạy validate-all trước khi dùng runner. Prompt mỗi cell ghi nhãn, mày, mắt, miệng, má. Các slot chứa động vật, trẻ em, tuổi già hoặc trang sức cần mô tả rõ ràng từ ảnh. Điền spec cho mọi ô có ảnh ở các nhóm này để fallback archetype có sẵn khỏi tạo sai biểu cảm hoặc vóc dáng.
3. Đầu ra 256 px bề rộng, cao bằng số hàng gốc × 128. Với slot i, điểm đặt là x = i mod 2 × 128 và y = floor(i / 2) × 128. Kiểm source alpha rỗng vẫn rỗng. Tránh render ảnh to rồi lắp với resampling làm mờ outline.
4. So pixel ngoài bbox với master hoặc sub-base, kiểm chống lệch đầu và mất emote. Duyệt riêng kính, sừng, tai, má và chu vi lông. Nếu sinh ảnh lỗi, chỉ chạy lại batch/slot của NPC đó.
5. Rebuild gallery manifest, mở trang ở viewport điện thoại và desktop. So Original, Design, Output từng outfit. Ghi kết quả kèm trạng thái approved và hash ảnh xuất.

## D. Xuất Content Patcher và đường render Android

| Tình huống | Cách mapping dự kiến | Ca kiểm |
| --- | --- | --- |
| Sunberry canonical path | Giữ chính xác Portraits/ID/ID hoặc asset mùa trong Dispositions và ImageLoads | Diala spring, winter, beach. Amina về đông đổi đúng áo |
| ARV ghi đè cùng target | Mirror When và nhánh ưu tiên của CP. Giữ random key, thứ tự season → festival → điều kiện chi tiết hơn | Mia sport, dress-up, Moonlight Jellies và Winter Star |
| Bear namespaced | Dùng Portraits/MadDog.HashtagBearFam.Tên_suffix đúng field Appearance, giữ nhánh Full/Lite/Vanilla và năm | Sondra và Gudrun ở năm lẻ, chẵn, default và beach |
| Wildflour EditImage | Tạo full sheet HD cho cả hai trạng thái và chọn theo HasSeenEvent hoặc làm rõ rule nối ảnh. Kiểm vùng ảnh theo tile 128 | Trước/sau SproutMoonDrops và hội thoại sau warp |
| Metalcore hai nguồn style | Những target mùa & event đã định danh giữ nguyên ID. Ánh xạ style theo config đã xác minh hoặc ưu tiên style HD đã chốt | Cambria đổi mùa và Spirit’s Eve, so Original/NinTheCactus |
| Orchid InternalAssetKey | Load asset namespaced dưới Portraits/, EditData đúng slot Appearance và trường Portrait như exporter đã làm cho Nora/Meredith | Cả bốn mùa, địa điểm, không làm đổi Characters/ và nhánh mưa |
| Sassy và shop panel Rose | Đọc tọa độ cắt thực tế trước khi áp HD. Những chỗ vẽ MEEP, UI shop và portrait thoại có thể yêu cầu đường asset riêng | Sassy khi tương tác close-up và Rose khi mở quầy |

- Dùng optional dependencies trong manifest HD và guard HasMod ở những patch dựa trên nguồn mới. Thử thứ tự CP thực tế với patch summary. Exporter đang phát Load High + 10 cho nhiều chân dung và High + 11 cho một số appearance target. Kiểm xung đột theo target và độ ưu tiên cụ thể.
- HDPortraitScale hiện áp cho texture tên bắt đầu Portraits/ hoặc Portraits\, source rectangle 64×64 và bố cục 2 cột với width từ 256 trở lên. Giữ chuẩn này khi ghép và kiểm những menu vẽ rect cố định. Portrait của NPC và character sprite là hai pipeline asset riêng.
- Trường hợp ảnh bị chồng có nhiều patch, mở đúng ngữ cảnh với HD bật rồi HD tắt và ghi CP winner. Kiểm slot lớn, chuyển địa điểm, reload locale và lễ hội.
- Gộp các PNG đã duyệt vào pack độc lập VeryExpanded.HDPortraits. Chạy build bundle và ký x64/ARM64. So bản update với save thật đã sao dự phòng, giữ lại snapshot hiệu năng trên thiết bị thật trước khi chốt phát hành HD.

## Lệnh kiểm tra sau khi triển khai roster

~~~bash
python3 portrait-gallery/pipeline/catalog.py
python3 portrait-gallery/pipeline/build_prompt.py sunberry mia --outfit default
python3 portrait-gallery/pipeline/layer2_outfits.py sunberry/mia --dry-run
python3 portrait-gallery/pipeline/layer3_classify.py stage1
python3 portrait-gallery/pipeline/layer3_prompt.py --validate-all
python3 portrait-gallery/pipeline/layer3_run.py --targets sunberry/mia:default --no-write-output
python3 portrait-gallery/pipeline/export_cp_pack.py
~~~

Dòng layer3_run gọi dịch vụ tạo ảnh dù có cờ no-write-output. Chạy sau khi chốt master, slot và chi phí pilot, có thể chỉ in prompt qua layer3_prompt.py trong lượt review.
