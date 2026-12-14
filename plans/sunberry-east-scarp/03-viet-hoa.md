# Việt hóa Sunberry và East Scarp

## Nguồn và phạm vi ở mốc tích hợp

Bản Việt nằm trong `i18n/vi/mods` theo UniqueID, cùng cách phân tệp với khóa nguồn ở `i18n/en/mods`. Sunberry Base, ARV, Jonghyuk và Bear Family dùng thư mục theo nhóm dữ liệu. Sunberry CC, Sunberry SMAPI, SASS và Metalcore CP dùng một tệp JSON cho từng pack. Launcher chuyển `i18n.zip` vào thư mục dữ liệu khi provision. Khi chọn **Tiếng Việt** trong menu của game, SMAPI và Content Patcher dùng locale `vi` và giá trị mặc định tiếng Anh nếu thiếu bản dịch.

| UniqueID | Khóa nguồn | VI khác EN | Phạm vi để duyệt |
| --- | ---: | ---: | --- |
| `skellady.SBVCP` | 5.306 | 5.035 | NPC Sunberry, nghề nghiệp, lịch lễ hội, thư, vật phẩm, đơn hàng, quest, hội thoại theo mùa và theo mod tương thích |
| `skellady.SBVCC` | 18 | 18 | Tương tác mèo, chó và thỏ. Đã biên tập từng câu |
| `SunberryTeam.SBVSMAPI` | 76 | 74 | Tarot, mua trang trại, món ưu đãi của Ari, tin nhắn và giao diện. Đã biên tập từng khóa, giữ tên riêng và ký hiệu cần thiết |
| `Himetarts.ARV.CP` | 1.880 | 1.850 | Mia, Muffin, Sterling và Henry. Lịch, tình bạn, hẹn hò, thư, lễ hội, các món bánh |
| `Wildflour.SASS` | 767 | 741 | Nhà giả kim, Rose, sự kiện xưởng, hạt giống, món bánh, đơn hàng. Đã biên tập riêng một mạch kể chuyện trong xưởng |
| `Arknir.Jonghyuk` | 1.691 | 1.566 | Jonghyuk và Spanner, intro, quà, công việc, nhánh xưng hô và các sự kiện quan hệ |
| `MadDog.HashtagBearFam` | 10.597 | 10.364 | Cả nhà Bear, lựa chọn tình cảm, thư, mùa, câu chuyện ở nhà nghỉ, sự kiện, về chung nhà, nội dung tích hợp tùy chọn |
| `Squeaks.MGC.CP` | 729 | 692 | Cambria, Orchid, Jupiter trong thoại, vật phẩm, địa điểm, tương tác East Scarp |
| **Tổng** | **21.064** | **20.340** | Bản dịch vòng một, có nội dung chờ biên tập |

CC Maximum, CC Jupiter, FTM và PC’s Tilesheets không có bộ locale riêng trong nguồn tích hợp. Khi có chữ về các companion, rà theo pack CP hoặc SMAPI sở hữu khóa. Nếu gặp đoạn nguồn hiện tiếng Anh dù game đang ở `vi`, xác định trước giá trị còn để nguyên, thiếu khóa upstream hay trường chữ cứng trong asset khác.

> **QUY ĐỊNH BẮT BUỘC (Cập nhật 14/12/2026):** **CẤM TUYỆT ĐỐI tải model dịch máy local (OPUS-MT, VinAI Translate, MarianMT, NLLB...) về để dịch hoặc tạo bản nháp!** Toàn bộ bản nháp dịch máy còn sót (1.052 khóa trong `skellady.SBVCP/events.json`) đã bị xóa sạch khỏi `i18n/vi/` để game tự fallback về tiếng Anh gốc cho tới khi dịch xong. Mọi chuỗi chưa dịch **bắt buộc phải dịch tay hoàn toàn** dựa trên nguồn EN, đúng ngữ cảnh cảnh chơi và hồ sơ nhân vật.

*(Lịch sử mốc tích hợp cũ:)* Ở mốc tích hợp ban đầu `v1.0.7`, một phần lời thoại dài từng dùng bản nháp từ OPUS và VinAI chạy cục bộ (hiện đã bị thay thế bằng bản dịch tay ở Lô 1A–1F và xóa sạch 1.052 khóa còn sót ở `events.json`). Đã chỉnh tay mục cấu hình, lời gặp mặt chính, UI Sunberry, tương tác thú nhỏ và cảnh `SASS_AwkwardAtelier`. Cần duyệt theo cảnh và đọc cả log lẫn giao diện để hoàn tất bản dịch tay.

## Từ điển dùng trong đợt này

| EN | VI dùng trong thoại và UI | Khi kiểm |
| --- | --- | --- |
| Sunberry Village / Sunberry Forest | Làng Sunberry / Rừng Sunberry | Bảng đường, lời chỉ đường, thư và quest log. Tên khóa CP và tên bản đồ nội bộ giữ nguyên |
| Sunberry Farm | Trang trại Sunberry | Prompt mua, thông báo đã mua, mục tiêu có số vàng |
| Pelican Town / East Scarp | Thị trấn Pelican / East Scarp | Giữ cách gọi đã có trong `i18n/glossary.json` |
| Community Center / Ginger Island | Nhà văn hóa / Đảo Gừng | Đối chiếu lời thoại chéo mod và giao diện |
| Special Order / Perfection | Đơn hàng đặc biệt / Hoàn Hảo | Phân biệt đơn hàng trên bảng và nhiệm vụ thường, phân biệt yêu cầu đóng góp và điều kiện Hoàn Hảo |
| Tarot reading | Xem tarot / trải bài tarot | Kiểm tên lá, mô tả hiệu ứng, tên nguồn buff, dấu cộng trừ và thời hạn hiển thị |
| Serenity Inn / the Lodge / the atelier | Nhà trọ Serenity / nhà nghỉ / xưởng | Dùng tên địa điểm để người chơi tìm đường. Với Bear, chọn cách gọi nhất quán giữa tên map và hội thoại |
| Gem Sea / Sunberry Mountain | Biển Ngọc / Núi Sunberry | Biển Ngọc theo cách gọi trong East Scarp. Dùng Núi Sunberry trong thư chỉ đường, tên bản đồ và sổ tay |
| Sunberries / Moonberry / Golden Sunberry | Dâu Nắng / Đá Dâu Trăng / Dâu Nắng Vàng | Hạt giống, vật phẩm, thư và mục tiêu dùng cùng tên gốc. Moonberry là khoáng vật ăn được |
| Mineral Grinder / Alchemy Table / Cinder Leaf | Máy nghiền khoáng vật / Bàn giả kim / Lá tro | Công thức, thư hướng dẫn, mô tả thiết bị và thông báo thiếu nguyên liệu dùng cùng tên |
| Starlight, Flour, Rei, Sig, Gun | Giữ biệt danh riêng | Biệt danh mặc định phải khớp giữa config, thoại và ô nhập của GMCM |
| Rose, Moon, Pan, Orchid, Muffin, Sassy | Giữ nguyên khi là tên nhân vật | Dịch từ trùng tên nếu ngữ cảnh là vật phẩm, lá bài, món ăn hay danh từ thường |

## Giọng nhân vật và nhánh quan hệ

| Nhóm | Giọng khi mới gặp | Khi duyệt nhánh phụ |
| --- | --- | --- |
| Amina, Moon và Pan | Amina nói ngắn, lễ phép và xưng cháu. Moon tự gọi là Moon. Pan theo nội dung thật sự có trong pack | Giữ mẫu câu trẻ em. So `#$b#` với biểu cảm. Pan có intro placeholder ở upstream |
| Jumana, Ophelia, Miyoung | Jumana ấm áp, Ophelia điềm đạm, Miyoung niềm nở có chuyển nhịp bất ngờ | Jumana nói với Amina khác nói với NPC trưởng thành. Rà mạch nhà trọ và mạch lò rèn |
| Maia, Lyenne, Iman và Nadia | Maia thẳng, Lyenne thân thiện, Iman khô, Nadia tự nhiên và tự tin | Nadia là chị của Ezra. Tránh suy tuổi từ đại từ tiếng Anh và giữ vai vế xuyên hội thoại chung |
| Diala, Derya, Aicha, Reihana | Diala cởi mở, Derya ân cần, Aicha hào hứng, Reihana lạnh và mỉa ngắn | Tách giọng kể về phép thuật khỏi UI tarot. Giữ ‘Rei’ là biệt danh và tránh đổi tính cách giữa intro và event |
| Mia và Muffin | Mia chu đáo, lịch sự. Muffin dùng nhịp hài và chơi chữ mèo | Tìm cách chuyển chơi chữ trong thư và tên bánh. Giữ phần thưởng đi kèm, kể cả khi tên vật phẩm khác trò đùa trong thoại |
| Wildflour và Rose | Wildflour ấm áp, lanh lẹ. Rose bắt đầu bằng tiếng kêu, về sau nói thành lời | Giữ tiết tấu cảnh trốn ở xưởng, đừng tiết lộ lời nói của Rose sớm hơn điều kiện mạch truyện |
| Sondra, Gudrun và Sassy | Sondra lịch thiệp và nói đùa tỉnh bơ. Gudrun nhanh, thẳng, xưng em khi phù hợp. Sassy dùng hành động và tiếng kêu | Giữ Sondra là cô của nhà Bear. Giữ voice marker `%Sondra`, `%Gudrun`, `%Sassy` đúng tên runtime trong chuỗi |
| Cambria và Orchid | Cambria nói thoải mái, hay đề nghị giúp. Orchid là companion của cảnh và phản ứng | Phân biệt Orchid là tên riêng với hoa lan trong tên vật phẩm. Đọc mạch đối thoại xung quanh trước khi dịch mô tả hành động |
| Jonghyuk, Spanner và các NPC Bear khác | Duy trì giọng cho cả NPC nam và thoại phản ứng của NPC gốc | Chuyển xưng hô theo nhánh tình bạn, hẹn hò, kết hôn. Giữ biến biệt danh, đại từ và ngành nghề trong Bear |

Duyệt lời theo tình huống. Chẳng hạn tên người chơi thay cho `@`, tên trang trại thay cho `%farm`, tên chọn qua GMCM thay cho `{{LPJobTitle}}`. Khi quan hệ trưởng thành thay đổi, cần kiểm lời của cả hai người trong cùng sự kiện để giữ chủ thể và chiều xưng hô. Các nhánh pronoun tiếng Anh của Bear vẫn là thiết lập đầu vào. Chọn cấu trúc câu tiếng Việt trung tính ở những nơi chưa có mẫu phù hợp cho mọi giá trị.

## Kiểm trước khi đổi một chuỗi

1. Mở patch nơi tham chiếu khóa để biết đó là dialogue, mail, quest, UI, hay script. So chính xác actor và nhánh điều kiện, chẳng hạn `When`, `Query` hoặc mức tim.
2. Giữ nguyên tham số và thứ tự của `{{...}}`, `{0}`, `{1}`, `@`, `%farm`, `%spouse`, các selector và ID trong ngoặc vuông. Giữ `#$b#`, `#$e#`, `$h`, `$s`, chỉ số mặt và thứ tự đoạn.
3. Giữ nguyên toàn bộ span `%item ... %%`, gồm loại phần thưởng, ID, số lượng và dấu đóng. Kiểm marker `[#]`, `^`, khung thư và hậu tố tên thư.
4. Với `$y`, `$q`, `$r`, `$query` và `$t`, đọc từng câu trả lời cùng các ký tự phân cách. Giữ dấu ngoặc, dấu nháy lệnh, các dấu gạch dưới dùng làm ranh giới và thứ tự lựa chọn. Kiểm nhánh hệ quả sau khi chọn.
5. Với event nguyên chuỗi, sửa lời nói trong vùng đã định. Giữ chuỗi lệnh, dấu gạch chéo, map, vị trí, hướng mặt, pause, warp, actor và command cuối. Kiểm slash và nháy nếu nhập câu trích dẫn. Dùng chữ tiếng Việt NFC trong mọi trường hiển thị.
6. Trong GMCM, sửa nhãn và mô tả. Giữ các tên khóa config, giá trị nội bộ và điều kiện Content Patcher. Khi dịch `.values.*`, đây là nhãn hiển thị của lựa chọn tương ứng.
7. Mở đoạn trong game sau khi lưu. Kiểm chữ dài trên màn nhỏ, text box, xuống trang, style face, dấu tiếng Việt, thoát cảnh và kết quả quest.

## Cảnh cần duyệt ở lượt kế tiếp

| Mod | Bước vào cảnh | Bằng chứng cần ghi |
| --- | --- | --- |
| Sunberry | Gặp Jumana tại khu bán hoa, vào quán của Diala và Derya, kiểm mua nông trại và tarot, sau đó xem một đơn hàng | Ảnh intro đúng tên, giá khớp giao dịch, lá tarot và hiệu ứng hiển thị đúng, mục tiêu đơn hàng tăng theo đóng góp |
| ARV | Mở intro Mia và Sterling, nhận thư mùa hè của Mia và mở một nhánh tình cảm của Sterling | Thư cùng phần thưởng hiện đủ, câu nói theo nhánh và sprite đúng mùa |
| SASS | Vào xưởng trong rừng, mở intro Rose, chạy toàn cảnh `SASS_AwkwardAtelier` | Thứ tự người nói, thao tác trốn, biến cố của Rose và đoạn cuối cảnh khớp kịch bản |
| Jonghyuk | Gặp Jonghyuk và Spanner, thử một lựa chọn phụ trong event và chế độ lọc lời tục | Nội dung lựa chọn và cuộc thoại sau lựa chọn đi cùng một nhánh. Chân dung đúng biểu cảm |
| Bear | Mở intro Sondra và Gudrun, nhận thư chào mừng, thử một lựa chọn Rival Hearts, tương tác Sassy | Tên/đại từ động, phần thưởng nhận được, xuống dòng và ảnh MEEP đúng |
| Metalcore | Vào vịnh, gặp Cambria, chọn style trong GMCM, gặp Orchid và Jupiter | Tên Cambria/Orchid/Jupiter đúng, hội thoại Cambria bám cove, NPC và companion có mặt theo schedule |

```bash
python3 tools/i18n.py verify
python3 tools/i18n.py progress
python3 tools/i18n.py lint-vi --mod skellady.SBVCP --strict
python3 tools/i18n.py lint-vi --mod MadDog.HashtagBearFam --strict
```

Chạy `lint-vi` riêng cho mọi UniqueID trong bảng khi sửa từng đợt. So `TOKEN` với câu nguồn trước, sau đó xem `untranslated`, `token_drop`, `glossary`, `calque`, `pronoun_clash` trong ngữ cảnh. Ngưỡng chiều dài gắn cờ để đọc đối chiếu, nhất là nếu bản dịch rút gọn có thể làm mất ý. Các trường nguồn chưa có nội dung dùng log, actor, condition, file và line để ghi issue. Dịch khi tác giả bổ sung source.

### Kết quả lint ở mốc review

Trình `verify` qua kiểm tra JSON, NFC, bộ khóa và token của locale. Lint biên tập riêng tám pack còn hai báo `MIXED-EN`. Trường hợp ARV là đối số `farmer` của lệnh `\emote farmer 60` trong khóa `ARV.AboutHenry.22`, cần giữ nguyên. Trường hợp Bear nằm trong đoạn tường thuật sau `%Maybe` ở `SigDialogue810R.Spicy.22`. Đọc lại đoạn này cùng lệnh thoại và thử trong game trước khi biên tập tiếp. Các cảnh báo còn lại tập trung vào câu ngắn hơn nguồn, nhánh giữ nguyên tiếng Anh, cách nói bám chữ và xưng hô chưa nhất quán.

### Biên tập tiếng Việt ngày 13 tháng 12

Đã sửa 444 khóa so với locale đóng gói ở mốc tích hợp. Bộ khóa EN và VI vẫn đủ 21.064 mục. Còn 661 giá trị giống hoàn toàn bản EN, gồm cả tên riêng, ký hiệu, câu trống và nội dung chưa dịch. Dùng `lint-vi` cùng câu nguồn và điều kiện patch để phân biệt các trường hợp trước khi sửa.

- Sunberry Base đã rà các nhóm lời thoại hằng ngày, thoại khi nhận quà, lễ hội và xem phim của Aicha và Amina. Aicha xưng tớ, gọi cậu. Amina xưng cháu, gọi tên người chơi ở chỗ bản nguồn dùng `@`. Đã đối chiếu thứ tự lựa chọn ở các câu có `$y` với cách game phân tích câu trả lời.
- ARV đã biên tập lời thoại hằng ngày của Mia, thư và phản hồi gắn với thư, tên và mô tả món ăn. Đã giữ dấu xuống dòng thư, nền thư, tiêu đề và chuỗi phần thưởng. Một số câu của Sterling đã được dịch lại theo mạch gia đình.
- Metalcore đã dịch các câu Cambria và Orchid còn nguyên tiếng Anh trong nhóm rà, gồm thư và cảnh chọn trợ giúp. Rose đã có lời kể tiếng Việt khi làm vườn, đọc sách, nhận quà hoặc tránh gặp người chơi. Jonghyuk đã có thư mời thứ Bảy và một số lời thoại được biên tập lại. Bear có thư chào mừng và một số lời từ chối quà đã sửa, cùng phần thơ và lời kể ở `SigDialogue810R.Spicy.22`. Sunberry SMAPI có các câu bán hàng của Ari đã sửa.
- Trình lint bỏ qua lệnh `\pause` và `\emote` khi phân tích văn phong. Lệnh trong nội dung vẫn giữ nguyên. Kiểm tra chính tả và xưng hô vẫn áp dụng với phần lời thoại xung quanh.

Đã mở save thử ở locale `vi` trên giả lập x64. Dữ liệu game xuất ra có lời thoại mới của Aicha, Amina, Mia, Jonghyuk, Rose và Cambria. Hai câu hỏi của Aicha và Amina có đủ hai lựa chọn cùng câu trả lời tương ứng. Đã đối chiếu thư chào mừng của Mia và Sondra, các lệnh phát quà trong thư và mô tả ba món ARV trong `Data/Objects`.

### Biên tập tiếp theo theo cảnh và nhân vật

Kho locale hiện có đủ 21.064 khóa EN và VI. Đối chiếu giá trị từng khóa với APK ARM64 ở mốc tích hợp ghi nhận 972 khóa đã sửa. Đối chiếu với APK x64 hiện trỏ tới bundle `ve-1.0-130768c2-f6695aeb-2bed50` ghi nhận 532 giá trị mới chỉ có trong workspace.

| Gói locale | Khóa thay đổi so với APK tích hợp | Phần biên tập bổ sung |
| --- | ---: | --- |
| Sunberry Base | 287 | Thư mời, vật phẩm trao đổi và một số lời thoại tại Lễ hội Chạng Vạng. Thư ghi đúng giờ bắt đầu lúc 4 giờ chiều và công dụng của lông vũ |
| Sunberry CC | 0 | Giữ bản biên tập có trong APK tích hợp |
| Sunberry SMAPI | 3 | Giữ các câu bán hàng của Ari đã sửa ở lượt trước |
| Always Raining in the Valley | 238 | Toàn bộ 50 khóa thoại Henry và một nhóm thoại của Sterling theo mùa xuân, các chủ đề sau sự kiện và các mốc quan hệ |
| Rose and the Alchemist | 347 | Lời thoại thường ngày và khi đã thân của Rose, lễ hội, 10 cảnh từ lúc gặp Rose đến bàn kế hoạch tổ chức tiệc, lời dẫn và sáu đơn hàng, thư, tên và mô tả đồ vật trong xưởng |
| Jonghyuk and Spanner | 53 | 49 câu thoại có nội dung của Spanner, từ giới thiệu, sinh hoạt, lễ hội đến phản ứng theo tiến độ của Sterling. Giữ các placeholder của tác giả |
| Bear Family | 12 | Giữ các câu đã biên tập ở lượt trước |
| Metalcore Goes Cottagecore | 32 | Giữ các câu đã biên tập ở lượt trước |

Wildflour và Rose xưng tớ với người chơi. Khi Rose gặp Jumana, Miyoung và Linus, dùng cháu và vai vế tương ứng. Giữ tiếng kêu chít ở các nhánh Rose còn ngại. Các mục liên kết dùng `Nho Giọt Trăng`, `Bàn nhân giống`, `Xưởng giả kim` và `Thiệp mời dự tiệc`. Tên nho, thời gian sinh trưởng, lịch thu hoạch và số lượng trên bảng đơn hàng được đối chiếu với nguồn. `SASS_GardenFete` có 12 khóa trống ngay trong EN và kịch bản tiệc còn nằm trong phần comment. Câu `Rose_Dialogue.Thu6` còn chờ kiểm trong game vì nguồn ghép `$b` vào từ kế tiếp mà thiếu dấu phân đoạn.

Kiểm tra tĩnh đã đối chiếu mọi khóa lời thoại tham chiếu trong 10 cảnh với locale và giữ lệnh phát 5 thiệp mời cùng lệnh mở đơn hàng trong thư của Wildflour. `verify` và `lint-vi --strict` của tám pack đều qua với 0 lỗi. Vẫn còn 658 giá trị trùng EN, gồm tên riêng, placeholder, câu rỗng và nội dung chờ dịch. Đợt biên tập này chưa chạy lại các cảnh trong game và chưa đóng gói APK mới.

Phần tiếp tục rà gồm các mùa và nhánh kết hôn của Sterling, lời của Jonghyuk, tuyến Nhà Bear, các NPC Sunberry ngoài nhóm đã sửa, cùng thoại Wildflour và những vật phẩm phụ còn dịch sai.

### Rà tiếp Wildflour, Jonghyuk và thư nhà Bear

Sau lượt này, workspace có 1.582 giá trị khác APK ARM64 ở mốc tích hợp. APK x64 mới hơn mang bundle `ve-1.0-b29660fb-e8c4e1c3-1cfe15`. Đối chiếu ZIP locale bên trong APK này còn 63 giá trị mới chỉ có trong workspace, gồm 10 của Rose and the Alchemist và 53 của Bear Family. Bộ khóa của tám pack vẫn đủ 21.064 mục.

| Gói locale | Khóa thay đổi so với APK tích hợp | Nội dung đã làm ở lượt này |
| --- | ---: | --- |
| Rose and the Alchemist | 739 | Rà thoại của Wildflour, lời ở lễ hội và khi nhận quà, quầy hàng, thư về linh thú, hạt giống, cây giống, nấm, hoa và bùa dịch chuyển. Đồng bộ tên vật phẩm với từng mô tả và công dụng |
| Jonghyuk and Spanner | 139 | Biên tập thoại thường ngày, theo mùa, khi đi nghỉ và sau các sự kiện của Jonghyuk. Các cặp thoại theo tùy chọn lọc lời tục vẫn có lời riêng. Tên Crops Husband và các placeholder của tác giả được giữ trong ngữ cảnh tương ứng |
| Bear Family | 143 | Biên tập thư công thức, thư về tình bạn, thư nhà nghỉ, khai trương Caritas và lời từ chối vật phẩm nhiệm vụ. Sửa các tiêu đề và tên món mà người chơi nhận cùng thư |
| Sunberry Base | 288 | Thống nhất tên Hang Pha Lê với mô tả bùa cùng tên trong Rose and the Alchemist |

Trong Rose and the Alchemist, 14 giá trị trùng EN là hai tên riêng `Rose` và `Wildflour` cùng 12 dòng trống của `SASS_GardenFete`. Đã khôi phục dấu tách trang `#$b#` trong `Rose_Dialogue.Thu6` ở cả EN và VI. Bộ đọc thoại tách theo ký tự `#` trước khi nhận lệnh `$b`. Cần mở thoại thứ Năm ở sáu tim để xác nhận hai đoạn hiển thị trong game. Kiểm tra tĩnh đã so khớp thời gian, khoảng thu hoạch, số ô trống của cây giống và số lượng giao hàng với EN. Mẫu thư nhà Bear cũng giữ chuỗi phát công thức, nền thư và dấu phân tiêu đề.

Đã chạy `verify` và `lint-vi --strict` cho tám pack, không có lỗi. Chưa kiểm lại các cảnh trong game. Công việc biên tập toàn gói tiếp tục với sự kiện và phản hồi khi tặng quà của Jonghyuk, các nhánh thoại và sự kiện nhà Bear, các mùa còn lại của Sterling, các NPC Sunberry còn lại và Metalcore.

### Rà nhiệm vụ Sunberry và sự kiện Jonghyuk, Cambria

Đã đối chiếu 21.064 khóa của tám gói locale. Bản trong workspace có 2.558 giá trị tiếng Việt khác mốc APK ARM64 tích hợp. APK x64 và ARM64 hiện cùng chứa bundle `ve-1.0-4c632ae9-65b094dc-a880cb`. Mỗi APK còn thiếu 985 giá trị đã biên tập so với workspace.

| Gói locale | Khóa khác mốc tích hợp | Khóa khác APK mới nhất | Phần đã biên tập thêm |
| --- | ---: | ---: | --- |
| Sunberry Base | 690 | 402 | Thư, nhật ký, 19 đơn hàng đặc biệt, tên và mô tả các vật phẩm Bảo tàng, Sổ tay cá và sách gợi ý cá huyền thoại |
| Sunberry CC | 0 | 0 | Nội dung đã có trong APK |
| Sunberry SMAPI | 3 | 0 | Ba câu bán hàng đã có trong APK |
| Always Raining in the Valley | 238 | 0 | Các đoạn đã rà ở lượt trước |
| Rose and the Alchemist | 739 | 2 | Vòng biên tập đã hoàn thành với hai tên riêng và 12 khóa nguồn trống được giữ nguyên |
| Jonghyuk and Spanner | 500 | 361 | Năm nhóm sự kiện nhảy, uống cà phê, xem tarot, thác nước và hồ trong hang. Rà cả 184 khóa phản hồi khi tặng quà |
| Bear Family | 143 | 0 | Các thư và mục liên quan đã rà ở lượt trước |
| Metalcore Goes Cottagecore | 245 | 220 | Cảnh Cambria với Evelyn, các lần Cambria giúp và tâm sự với người chơi, cảnh Orchid cầm dao, vịnh lúc chạng vạng, thư, đơn hàng, vật phẩm, thoại theo chủ đề và xem phim |

Đối chiếu dữ liệu Content Patcher cho 74 mục tiêu Sunberry, gồm số lượng, điểm giao và tên vật phẩm. Bảng đơn hàng Bảo tàng dùng cùng tên với vật phẩm trong túi như `Trượng cổ`, `Đá Dâu Trăng` và bốn `Chìa khóa người lùn`. Hai đơn hoa của Jumana và thử thách câu cá của Elias giữ các biến tên vật phẩm theo lượt. Sổ tay cá giữ nguyên khung giờ, mùa và thời tiết từ nguồn. Đơn hàng Cambria giữ hai mục tiêu giao 12 trứng Hư Không và 1 cá hồi Hư Không vào tủ lạnh nhà kính, cùng lệnh tặng 8 hạt bách hợp cổ trong thư hoàn thành.

Kiểm tham chiếu của 188 khóa sự kiện Jonghyuk đã biên tập cho thấy 187 khóa xuất hiện trong patch, gồm cả các biến thể được chọn bằng `NoProfanity`. `event-cavepool.04` có trong locale EN và VI nhưng không có lệnh gọi trong patch. Các nhánh hiện dùng giữ thứ tự lựa chọn, chỉ số biểu cảm và ID quà. Câu hỏi về ông bà trong cảnh Cambria giữ hai phần văn bản ghép quanh tên người chơi.

`verify` và `lint-vi --strict` cho tám gói đều báo 0 lỗi. Còn 634 giá trị giống EN, gồm tên riêng, ký hiệu và nội dung cần đối chiếu. Cảnh báo về giọng văn, nhánh thoại và tham chiếu nguồn vẫn cần rà theo từng mod. Các cảnh và đơn hàng sửa ở lượt này mới qua đối chiếu dữ liệu tĩnh. Cần mở trong game để xác nhận ngắt trang, lựa chọn, phần thưởng và tên vật phẩm động.

Phần đang chờ biên tập gồm các sự kiện phụ, thoại kết hôn và thoại lễ hội Jonghyuk, các nhánh Sterling, phần lớn tuyến thoại và sự kiện Bear, thoại thường ngày của Cambria cùng hội thoại, bản đồ và sách thư viện Sunberry ngoài các nhóm đã rà.

### Rà thoại theo mùa, sau kết hôn của Sterling và các cảnh đầu nhà Bear

Đã có locale tiếng Việt vòng một cho cả sáu mod, với đủ 21.064 khóa EN và VI trong tám gói. Sau lượt này, kho mã có 3.053 giá trị VI khác mốc tích hợp. Cả hai APK mới nhất trong `dist` vẫn dùng bundle `ve-1.0-4c632ae9-65b094dc-a880cb`. Mỗi bản còn 1.483 giá trị VI khác kho mã, gồm Sunberry Base 402, ARV 278, Rose and the Alchemist 2, Jonghyuk 361, Bear Family 220 và Metalcore 220.

- **Sterling.** Đã biên tập 143 mục thoại mùa hè, thu, đông và hai mục mùa xuân cần sửa cú pháp, cùng 135 mục thoại sau kết hôn trong `dialogue.json`. Giữ `tôi/cậu` trong thoại thường ngày và `anh/em` khi kết hôn. Đã rà cả lời thoại ngày mưa, nhánh tình cảm thấp, chăm con và tùy chọn `SpicyDialogue`. Ở các mục có lỗi trong nguồn, sửa dấu mở của câu hỏi `$y`, dấu ngắt `#$e#`, chỉ số biểu cảm và một ký tự thừa trong cả EN lẫn VI. Đối chiếu mã game cho thấy nhánh `$y` đọc văn bản từ dấu nháy đơn đầu tiên rồi chia theo dấu gạch dưới. Câu hỏi về nghề làm bánh có đúng hai lựa chọn và hai lời đáp.
- **Bear Family.** Đã rà tám lời giới thiệu, 200 khóa tham chiếu trong 10 sự kiện đầu và 17 mục liên quan đến thư, hàng hóa và cuộc gọi của Gunnar. Sondra xưng cô với người chơi và hai cậu nhà Jodi, Robin. Sig nói ngắn, xưng tôi với người chơi, xưng cháu với Sondra. Teren vẫn gọi Sig là Big Bear. Giữ tên tiệm Bear Necessities và tên mạng xã hội Qinstagram. Các cảnh đã rà gồm tổ ong ở nhà nghỉ, máy trợ thính của Sig, chuyện thuốc lá và chẻ củi, Sam và Sebastian mang đồ hộ Sondra, Gunnar mở tiệm, Gudrun chụp sinh vật biển với Haley, Teren đến trạm xe buýt, nhuộm tóc, gặp chó Sassy và thu mật ong.
- **Điều kiện và phần thưởng.** Đã đối chiếu 12 điều kiện sự kiện và 13 lệnh `quickQuestion`, gồm hai phiên bản của cảnh nhuộm tóc khi có hoặc thiếu mod Rasmodia. Cảnh lấy mật và thư gửi khi bỏ lỡ cảnh đều giữ lệnh phát một `Mật ong hoa đào Fersken`. Phần mật Sig để lại có thể lấy vào Chủ nhật mùa xuân và mùa hè, cứ bốn ngày một lần vào mùa thu. Mục cây giống giữ thời gian 28 ngày, mùa ra quả và yêu cầu tám ô xung quanh để trống.

`verify` và `lint-vi --strict` đều báo 0 lỗi cho dữ liệu đã kiểm. Vẫn còn 630 giá trị trùng EN trong tám gói, gồm tên riêng, ký hiệu, placeholder và câu cần kiểm. `verify` còn báo 819 tham chiếu chưa giải quyết trên toàn bộ kho locale. Các cảnh của Sterling và nhà Bear ở lượt này mới được kiểm trên dữ liệu. Cần kiểm trong game cách xuống trang, kết quả từng lựa chọn, vật phẩm được trao và lịch lấy mật.

Phạm vi còn lại gồm phần lớn thoại và các sự kiện sau phần mở đầu của Bear Family, các NPC Sunberry chưa rà cùng dữ liệu bản đồ và sách thư viện, thoại Cambria thường ngày, các cảnh phụ và lễ hội Jonghyuk, cùng thoại sau sự kiện, lễ hội và phản hồi quà trong ARV.

### Hoàn tất vòng biên tập Metalcore Goes Cottagecore

Đã rà đủ 729 khóa của `Squeaks.MGC.CP`. Lượt này cập nhật 481 giá trị VI, gồm phần lớn 333 mục hội thoại Cambria, lời nhận quà, chữ hiện khi xem đồ vật trong nhà và nhà kính, thư của Gabriel và Daehyun, nhãn cấu hình và hai câu tương tác Orchid. Cambria xưng tôi với người chơi trong các đoạn thường ngày, xưng mình khi hai người hẹn hò. Giữ bản sắc của Cambria qua các chi tiết về đàn ong, tai nạn, công việc thợ xăm, tiếng biển và mối quan hệ với gia đình. Thư giữ biệt danh Castle, còn lời hẹn hò dùng đúng biệt danh từ thiết lập của người chơi.

`Data/NPCGiftTastes` lấy lời đáp từ các vị trí 0, 2, 4, 6, 8 và lấy ID vật phẩm từ 1, 3, 5, 7, 9. Vòng một đã dịch nhầm một số ID trong năm danh sách. Đã khôi phục nguyên giá trị nguồn tại cả năm vị trí và giữ hai biểu thức chọn biệt danh trong `Strings/OS.MGC`. Ở hai câu có lỗi cú pháp nguồn, sửa dấu ngắt `#$b#` trong câu Cambria nhìn được trong bóng tối và đưa dấu `%` về đầu đoạn tường thuật trong câu về sổ lá ép, ở cả EN và VI.

Đã kiểm đủ 180 mục thoại theo mức tim và bốn mùa, 25 mục hẹn hò, 78 mục phản hồi quà, cùng các mã biểu cảm, biến biệt danh và ID quà gắn trong câu. `verify` và `lint-vi --strict` báo 0 lỗi. Metalcore còn 12 giá trị bằng EN, gồm bảy giá trị kỹ thuật, hai tên riêng và ba chuỗi ký hiệu. Kiểm tra ZIP của hai APK cho thấy mỗi bản còn thiếu 701 giá trị VI Metalcore đã biên tập. Tổng số giá trị VI khác APK trong tám gói là 1.964, hoặc 3.514 giá trị khác mốc tích hợp.

Phạm vi biên tập còn lại gồm Sunberry Base, Bear Family, các nhánh hôn nhân, lễ hội và cảnh phụ của Jonghyuk, cùng thoại lễ hội, sau sự kiện và phản hồi quà của ARV.

### Rà lễ hội, rạp chiếu phim và lễ cưới của Jonghyuk

Đã rà 190 khóa của `Arknir.Jonghyuk`, gồm 69 mục lễ hội, xem phim và đơn hàng, 92 mục trong cảnh Lễ hội Thả đèn, và 29 mục của lễ cưới. Giữ giọng Jonghyuk `tôi/cậu` khi nói chuyện ngoài lễ cưới, `anh/em` khi nói với bạn đời. Spanner xưng tớ và gọi Jonghyuk là Sếp. Đối chiếu người nói ở cảnh xuống thuyền để Jumana xưng bà với Amina. Cặp lời mời nhảy của bạn đời giữ cả biến thể theo giới tính và biến thể GNM. Ba giá trị trống trong `festivals.json` cũng trống ở nguồn EN.

Kiểm tra patch cho thấy nhiệm vụ dùng cùng điểm giao ở nhà Jonghyuk, với 10 tấm vải, 40 khúc gỗ cứng và 60 cây đuốc, hoặc 30 cây nến khi tích hợp Wildflour Atelier Goods có bật nến. Điều kiện mở nhiệm vụ và cờ `jhLanternFestivalTrigger` được giữ. Đã đối chiếu thứ tự ba câu đáp khi Jonghyuk ôm người chơi, cùng hai lựa chọn xác nhận trong lễ cưới. `jhLewis` và `jhClint` được gọi trong patch lễ hội nhưng thiếu ở cả nguồn EN và VI. Trong 29 khóa lễ cưới đã rà, 28 khóa được gọi từ `WeddingEvent.json`. Khóa `WeddingJonghyuk.27` vẫn có trong locale.

`verify` và `lint-vi --strict` báo 0 lỗi. APK x64 hiện dùng bundle `ve-1.0-e94db034-65b094dc-97da16`. Đã đối chiếu SHA-256 của tệp locale trong cấu trúc payload mới, ghi nhận 665 giá trị VI khác kho mã, gồm Jonghyuk 184 và Metalcore 481. APK ARM64 vẫn dùng bundle `ve-1.0-4c632ae9-65b094dc-a880cb`, còn 2.148 giá trị khác kho mã. Tám gói có 3.698 giá trị khác mốc tích hợp.

Đợt thử Metalcore đã khởi động bản x64 với locale mới. Giả lập chuyển sang hồ sơ Android khác trước khi mở save, nên chưa xác nhận được chữ trong hộp thoại. Đã trả tệp locale thử về bản theo bộ cài và kiểm SHA-256 của save thử. Các cảnh lễ hội và lễ cưới của Jonghyuk đã qua kiểm tra dữ liệu, còn chờ chạy trong game.

Phần còn cần biên tập gồm Sunberry Base, Bear Family, thoại sau kết hôn và sự kiện phụ của Jonghyuk, cùng thoại lễ hội, sau sự kiện và phản hồi quà của ARV.

### Rà thoại sau kết hôn của Jonghyuk

Đã biên tập đủ 200 khóa `Jonghyuk.Marriage.*` trong `dialogue.json`. Gộp các khóa có cùng câu nguồn thành 113 mục để dịch một lần rồi áp vào từng biến thể. Các câu gần giống được đối chiếu riêng để giữ khác biệt về cách gọi bạn đời, mã biểu cảm và dấu ngắt. Jonghyuk xưng anh, gọi bạn đời là em. Các biến thể trung tính dùng cách gọi chung hoặc giữ tên người chơi theo nguồn.

Kiểm tra 62 khóa có lựa chọn xác nhận số lượng và thứ tự lựa chọn, dấu phân đoạn trong câu trả lời và cấu trúc lệnh `$y`. Trình kiểm bản dịch cũng đối chiếu các mã biểu cảm, biến và ID món ăn. `verify` và `lint-vi --strict` của Jonghyuk báo 0 lỗi. Kho mã có 3.898 giá trị VI khác mốc tích hợp. Hai APK hiện trỏ tới bundle `ve-1.0-6d3ee2ac-65b094dc-8c3e1f`, mỗi bản còn thiếu 200 khóa vừa biên tập. Phần thoại này chưa được mở trong game.

### Rà cài đặt nhà Bear và thoại 0–4 tim của Sondra, Gunnar

Đã rà 306 khóa Bear Family, cập nhật 193 giá trị VI. Trong 197 mục cài đặt, đối chiếu cách chọn tuyến tình cảm, điều kiện Hoàn Hảo, các kiểu trang phục, giá trị mặc định và tọa độ xuất hiện của Sassy. Giữ nguyên tên mod tương thích và biệt danh được đưa vào cấu hình.

Đã biên tập đủ 50 khóa `SondraDialogue04.*` và 50 khóa `GunnarDialogue04.*`, gồm lời thường ngày và bốn mùa. Sondra xưng cô, gọi người chơi là cháu. Gunnar xưng tôi, gọi người chơi là cậu. Sửa dấu ngắt trang thiếu ký tự `#` trong câu Sondra mong được ăn cà chua mới hái ở cả EN và VI. Đối chiếu tám nơi dùng `BearFamProfanityJ` và sửa hai giá trị cho chế độ thường và chế độ giảm lời chửi, từ “Khốn kiếp” sang “Trời ạ” khi bật bộ lọc.

`verify` và `lint-vi --strict` của Bear Family báo 0 lỗi. Kiểm tra tĩnh xác nhận mã biểu cảm, biến tên, ID quà và dấu ngắt của 100 mục thoại. Hai APK bundle `ve-1.0-6d3ee2ac-65b094dc-8c3e1f` còn thiếu 193 thay đổi của Bear Family và 200 thay đổi của Jonghyuk. Chưa kiểm menu hoặc hộp thoại trong game.

### Rà thoại 0–4 tim của Sig, Teren, Gudrun và 6–10 tim của Teren

Biên tập thêm 240 khóa Bear Family. Cả năm thành viên chính đã có bản biên tập cho 250 câu thoại thường ngày và theo mùa ở mức 0–4 tim. Riêng Teren đã có thêm 80 câu ở mức 6–10 tim. Sig nói gọn và xưng tôi–cậu. Teren cũng xưng tôi–cậu, gọi Sig là Big Bear và thường tự đùa về mình. Gudrun xưng em, giữ giọng tinh nghịch khi nói về gia đình, trường học và mạng xã hội.

Sửa dấu ngắt trong câu Sig nói về xe goòng ở cả EN và VI. Đã kiểm mã biểu cảm, biến tên, lệnh đặt chủ đề điểm toán của Gudrun, ID bánh mì chuối và kem. Sửa tám giá trị của bốn biến lời chửi dùng chung và hai câu dùng biến trong các nhóm lễ hội, hôn nhân. Những nhóm thoại chưa biên tập còn cần kiểm cách đặt hai biến `BearFamProfanityA` và `BearFamProfanityD` vào câu.

Hai APK hiện thiếu 433 giá trị VI của Bear Family cùng 200 giá trị của Jonghyuk so với kho mã. Còn các nhóm thoại mức tim cao của bốn thành viên khác, các tuyến tình cảm, sự kiện, phản hồi quà và các phần nội dung Bear Family khác. Chưa thử các câu vừa dịch trên Android.

### Rà thoại 6–10 tim của Gunnar, Gudrun và Sondra

Đã biên tập thêm 240 khóa Bear Family, mỗi nhân vật 80 mục gồm lời thường ngày và bốn mùa. Gunnar xưng tôi–cậu, giữ giọng tự trêu về việc học, nghề rèn và chuyến xuống mỏ. Gudrun xưng em, giữ các câu đùa về biển, bạn bè và trường học. Sondra xưng cô–cháu, giữ mạch chuyện nghỉ dạy, gia đình và những kỷ niệm với Wulf.

Sửa dấu ngắt trang, một mã biểu cảm và dấu tường thuật ngáp ở sáu câu nguồn EN để đồng bộ với VI. Kiểm cấu trúc của cả 320 mục 6–10 tim đã biên tập, gồm các chuỗi của Teren từ lượt trước. Đã đối chiếu biến nhân vật, dấu ngắt, mã biểu cảm, ID quà và lệnh mở chủ đề trò chuyện. `verify` và `lint-vi --strict` của Bear Family báo 0 lỗi. Các cảnh và hộp thoại chưa chạy trên Android.

Hai APK bundle `ve-1.0-6d3ee2ac-65b094dc-8c3e1f` còn 673 giá trị Bear Family và 200 giá trị Jonghyuk khác kho mã. Phần thoại 6–10 tim của Sig và các tuyến tình cảm, sự kiện, phản hồi quà của Bear Family vẫn đang chờ biên tập.

### Rà thoại mức tim cao và các nhánh tương thích của Sig

Đã biên tập thêm 278 khóa Bear Family, gồm 125 câu bạn bè, 50 câu hẹn hò, 85 câu tương thích và tuyến tình cảm giữa các nhân vật, cùng 20 mục liên quan đến biến dùng chung. Hai mục tương thích nằm trong cả nhóm câu thoại lẫn nhóm biến nên chỉ tính một lần. Đã đối chiếu cấu trúc của đủ 310 khóa có tiền tố `SigDialogue`, gồm cả 50 câu mức tim thấp đã biên tập đợt trước. Đây là các nhóm dùng tiền tố đó trong tệp thoại. Thư, sự kiện, lễ hội, quà và lời sau kết hôn có nhóm khóa riêng.

Ở nhóm bạn bè, giữ xưng hô tôi–cậu và đối chiếu hai nhánh trước và sau cảnh trị liệu ở trạm xe buýt. Patch đặt nhãn 6–10 tim nhưng dùng điều kiện thực tế từ 5 đến 10 tim. Ở nhóm hẹn hò, dùng anh–em và giữ biệt danh tùy chỉnh cùng hai bộ lời nhẹ nhàng và táo bạo. Hai câu về xây trường giữ các nhánh khi có và khi thiếu mod `Claw.NoTownNoMayor`. Đã rà các vị trí dùng bốn biến lời chửi có mục dịch chung được sửa trong lượt này.

Sửa ba dấu ngắt hoặc tiền tố tường thuật bị sai trong nguồn EN và VI. Sửa mã quà trong câu Sig đưa một quả đào Fersken thành ID vật phẩm đúng theo `Data/FruitTrees.json`. Mã thưởng và câu thoại đã qua kiểm tra tĩnh. Chưa chạy cảnh trị liệu, hiển thị lựa chọn cấu hình lời chửi hoặc nhận quả đào trong game.

Hai APK hiện có còn 950 giá trị Bear Family và 200 giá trị Jonghyuk khác kho mã. Phần biên tập tiếp theo gồm các nhóm thoại tình cảm của Gunnar và Teren, lời sau kết hôn, sự kiện cùng các nhóm lễ hội và phản hồi quà chưa rà.

### Rà thoại hẹn hò của Gunnar và Teren, cùng các nhánh tương thích của Gunnar

Đã rà và cập nhật 223 giá trị VI. Trong đó có 100 câu hẹn hò của Gunnar và Teren, 67 câu tương thích với 18 gói mod của Gunnar, 15 câu Gunnar kể về Thành phố Zuzu, 10 câu trong các chuyến ghé thăm và 31 mục liên quan đến biến dùng chung. Gunnar và Teren xưng anh–em trong thoại hẹn hò. Giữ 25 câu nhẹ nhàng và 25 câu táo bạo cho mỗi người, biệt danh tùy chỉnh và thứ tự ba lựa chọn trong câu hỏi của Gunnar. Dịch cả các giá trị được chèn vào câu, gồm tên sách Plum cho mượn, đề tài sách của Barron, nội dung Mateo hướng dẫn, cách gọi tháp Hector và các từ đi qua bộ lọc lời chửi.

Sửa bốn vị trí ở cả EN và VI. Thêm tiền tố tường thuật cho câu Gunnar cố tỏ ra dũng cảm, bỏ dấu ngắt thừa ở lời mời sang Lodge, sửa biến {{ass}} vốn không được truyền, và chuyển phần nhấn giọng trong câu trả lời $y sang chữ hoa để dấu sao khỏi bị trình phân tích đổi thành điểm ngắt trang. Giữ các ID quà của Gunnar và hai món bánh Teren có thể đưa người chơi.

Đã đối chiếu các biến, mã biểu cảm, dấu ngắt và lựa chọn của lô. Verify và lint-vi --strict báo 0 lỗi. Hai APK hiện có còn 1.372 giá trị VI khác kho mã, gồm 1.172 của Bear Family và 200 của Jonghyuk. Chưa chạy thoại, nhận quà hoặc thử bộ lọc lời chửi trong game. Mốc toàn đợt là khoảng 5.370/21.064 khóa đã rà. Còn các nhóm tương thích của Teren, các nhóm lời sau kết hôn, sự kiện, phản hồi quà và phần locale chưa rà ở các mod khác.

### Rà thoại tương thích của Teren và Gudrun, cùng các chuyện về Sig

Đã rà và cập nhật 218 giá trị VI trong Bear Family. Lô gồm 96 khóa Teren ở các chuyến ghé thăm, các nhánh tương thích, Sassy và Rival Hearts, 77 khóa Gudrun ở các chuyến ghé thăm và các nhánh tương thích, cùng 45 khóa thoại và biến liên quan. Trong 45 khóa này có các câu Sig và Teren kể về nhau, năm phản hồi khi chủ đề Soot mở và tám giá trị xưng hô dành cho Maddie. Một câu của Sig đã qua biên tập ở đợt trước được chỉnh câu chữ lại trong lô này.

Đối chiếu các điều kiện `SassyComesHome`, `EliAndTerenAreTogether`, `SigAndTerenAreTogether` và việc đã xem cảnh `MadDog.BearFam.16199002`. Thử thay các biến Maddie ở cả hai trạng thái của `Airyn.NonbinaryMaddie`. Giữ cách gọi cô ấy hoặc bạn ấy tương ứng và dùng câu không gán giới tính khi Gudrun nói với người chơi. Giữ lệnh `AddConversationTopic SootPocketAdventure`, ID quà bánh quy `223` và lệnh `AddItem (O)MadDog.HashtagBearFam_DronningMaud`. Sửa dấu ngắt thiếu `b` giữa hai đoạn trong câu Teren kể về lần dời trại ra sa mạc, đồng bộ EN và VI.

Kiểm tra cấu trúc của cả lô, `verify` toàn kho và `lint-vi --strict` của Bear Family báo 0 lỗi. Hai APK hiện có còn 1.587 giá trị VI khác kho mã, gồm 1.387 của Bear Family và 200 của Jonghyuk. Mốc toàn đợt khoảng 5.590/21.064 khóa đã rà. Chưa chạy các nhánh hội thoại hay nhận quà trong game.

### Rà thoại tương thích của Sondra và lời sau kết hôn theo mùa

Đã rà 198 khóa Bear Family, gồm 71 câu tương thích của Sondra, 55 câu sau kết hôn theo mùa và lúc ra khỏi nhà hoặc trở về, 36 câu ở sân và phòng riêng, cùng 36 giá trị được chèn vào hội thoại. Sondra xưng cô–cháu. Gunnar, Sig và Teren xưng anh–em với bạn đời và dùng biệt danh do người chơi đặt. Các giá trị chèn gồm người thay mặt điều hành Hội Thám Hiểm, chuyện trong lớp Sig dạy và nội dung sách Sig đọc.

Sửa hai khóa `spouseroom.Gunnar.Chast.2` và `.3` thành `Chaste` ở cả EN và VI để khớp với tên mà Content Patcher tạo. Sửa điều kiện `GunnarRomance=Both` để tùy chọn của Gunnar điều khiển đúng việc chọn ngẫu nhiên giữa `Chaste` và `Spicy`. Sửa `MarlonOrMateoPronoun3` trỏ đến mục động từ thay vì lặp đại từ. Đối chiếu lệnh cộng 1.500g và vật phẩm thuốc Gunnar pha, cùng các quà và biến biệt danh trong lô.

Kiểm tra tĩnh xác nhận đủ các biến thể ở sân, phòng riêng và bốn mùa cho ba NPC. `verify` và `lint-vi --strict` báo 0 lỗi. Khi so hai APK hiện có với repo, đã ghép hai khóa vừa đổi tên theo cùng nội dung để đếm một lần mỗi khóa. Mỗi APK có 1.780 giá trị VI khác repo, gồm 1.580 của Bear Family và 200 của Jonghyuk. Mốc toàn đợt khoảng 5.790/21.064 khóa đã rà. Các nhánh và phần thưởng chưa chạy trong game.

### Rà thoại hôn nhân thường ngày và gia đình của Gunnar

Đã rà 199 khóa Bear Family, gồm 60 câu ở nhà, ngoài trang trại và khi trời mưa, 42 câu theo mức độ tình cảm hoặc số con, 13 câu và thông báo về sinh, nhận nuôi và đón con, cùng 84 giá trị chèn vào thoại. Gunnar xưng anh–em với bạn đời. Giữ tên nghệ sĩ, tên người chơi, biệt danh tùy chỉnh và tên con. Biên tập các tên phim, phụ đề phiên bản trò chơi, cách gọi phần phim hoặc trò chơi và câu đùa của Gunnar về diễn viên. Sửa giá trị tên Louise để các câu dùng mod thay thị trưởng hiện đúng tên. Đối chiếu câu đùa Clewis Slewis Lewis và Clouise Slouise Louise với cả hai cấu hình thị trưởng.

Sửa biến biệt danh mở sai dấu trong câu `OneKid.Gunnar.2`, bỏ biến `{{hell}}` chưa khai báo trong câu `IndoorNight.Gunnar.4`, và bỏ ngoặc vuông thừa sau hai món quà trong `RainyNight.Gunnar.Chaste.3`. Các sửa đổi này có ở cả EN và VI. Trong patch hôn nhân của Gunnar, bỏ lần chèn `GunnarRandomTokens` bị lặp ở ba mục trong nhà ban ngày và dấu `}` dư trong `Indoor_Day_5`. Giữ nguyên hai mã quà `279`, `215` và lệnh thêm 10 đơn vị vật phẩm `709`.

Đối chiếu cấu trúc của cả 199 khóa và xác nhận đủ 60 tổ hợp được gọi ở năm nhóm thoại thường ngày. `verify` và `lint-vi --strict` báo 0 lỗi. Hai APK hiện có còn 1.979 giá trị VI khác repo, gồm 1.779 của Bear Family và 200 của Jonghyuk. Mốc toàn đợt khoảng 5.990/21.064 khóa đã rà. Chưa thử các nhánh hoặc phần thưởng trong game.

### Rà thoại hôn nhân, gia đình và cảnh Đỉnh Núi của Sig

Đã rà 199 khóa Bear Family, gồm 60 câu thường ngày ở nhà, ngoài trang trại và khi trời mưa, 55 câu theo tình trạng quan hệ và số con, 56 giá trị chèn vào hội thoại, 15 câu gợi ý tình cảm, sáu lời đáp khi tặng lại bó hoa hoặc mặt dây chuyền, hai câu của thị trưởng trong lễ cưới và năm đoạn thoại ở Đỉnh Núi. Sig xưng anh–em khi nói với bạn đời và tôi–cậu trong các câu gợi ý tình cảm. Các giá trị chèn gồm tên và nội dung sách, phim, loài chim, điểm tham quan và thời lượng chuyến đi.

Sửa dấu ngắt trang ở câu Sig dọn nhà, đặt tên người chơi vào sau lời gọi trong câu nói về việc chuẩn bị đón con, và thay biến đại từ không được truyền bằng cách diễn đạt trung tính trong lời dẫn lễ cưới. Giữ tham số ngày tháng, tên hai người kết hôn, tên con, biểu cảm, biệt danh và mã vật phẩm. Đối chiếu lệnh `pause 1000` với `speak spouse`, và `pause 500` với `speak MadDog.HashtagBearFam.Sigurd` trong cảnh Đỉnh Núi. Mã đào thái lát trong câu gợi ý tình cảm khớp vật phẩm trong `Data/Objects.json`.

Kiểm tra cấu trúc toàn lô, `verify` toàn kho và `lint-vi --strict` của Bear Family báo 0 lỗi. Hai APK hiện có còn 2.169 giá trị VI khác repo, gồm 1.969 của Bear Family và 200 của Jonghyuk. Mốc toàn đợt khoảng 6.190/21.064 khóa đã rà. Chưa chạy các nhánh hội thoại, lễ cưới, cảnh Đỉnh Núi hoặc thử nhận quà trong game.

### Rà thoại gia đình, hôn nhân và hai cảnh gây quỹ của Teren

Đã biên tập 279 khóa VI của Bear Family. Lô gồm 102 câu ở nhà, ngoài trang trại, khi trời mưa và theo tình trạng gia đình, 75 giá trị món ăn, địa danh, album, nghệ sĩ, lễ hội và động vật, 56 lời gợi ý tình cảm, lời đáp khi tặng quà đính hôn, thoại đón con, lễ cưới, cảnh Đỉnh Núi và biến lời chửi, cùng 46 câu trong buổi bán bánh gây quỹ và ngày khai trương Caritas. Teren xưng anh–em với bạn đời, tôi–cậu khi gợi ý hẹn hò và trong phần lớn thoại gây quỹ. Dùng cùng bản dịch cho lời nhận và từ chối bó hoa trùng nguyên văn ở hai nhóm khóa.

Đồng bộ sửa nguồn EN và VI cho lệnh tặng sáu vật phẩm 595 khi trời mưa, tiền tố tường thuật lúc Teren nháy mắt, lời gọi người chơi và các dấu nháy rời. Sửa lời dẫn lễ cưới dùng biến đại từ chưa được truyền. Giữ các lựa chọn của người chơi trong hai sự kiện, ba ID món ăn Teren làm, và cấu trúc chuyển lượt thoại ở Đỉnh Núi. Lint toàn phạm vi sẽ chạy khi hoàn tất dịch. Mốc lũy kế ước tính khoảng 6.470/21.064 khóa đã rà.

### Rà chuỗi sự kiện của Teren từ buổi thử bánh đến lớp làm bánh

Đã biên tập 279 khóa VI. Lô gồm 45 khóa gặp Teren ở biến thể mở rộng và thử bánh ở quán, 70 khóa Caroline mai mối và cả nhóm nghĩ cách bán bánh gây quỹ, cùng 164 khóa bàn xây Caritas, trò chuyện về vết sẹo, tranh cãi giữa Sig và Teren và lớp làm bánh. Giữ hai nhánh thường và Rival Hearts của cuộc tranh cãi. Câu nguồn lặp giữa hai nhánh, giữa các lượt hỏi và giữa những người cùng đồng thanh dùng chung bản dịch. Giữ lựa chọn người chơi, biến lời chửi, điều kiện Kent đã trở về và các cách gọi theo nghề của người chơi. Mốc lũy kế ước tính khoảng 6.750/21.064 khóa đã rà. Lint toàn phạm vi sẽ chạy sau khi biên tập xong.

### Rà phản hồi quà của Teren và Sondra

Đã biên tập 356 khóa VI, gồm 275 khóa Teren và 81 khóa Sondra. Phạm vi của Teren gồm quà thường, vật phẩm từ mod tương thích, sinh nhật, lễ Sao Mùa Đông và thư khi gửi quà bạn bè hoặc người yêu. Giữ giọng đùa, câu nâng ly, ký ức trong quân ngũ và lý do Teren từ chối đồ có chuối. Sondra xưng cô–cháu và giữ giọng nhẹ nhàng cả khi từ chối. Đã sửa một dấu ngắt thoại hỏng trong phản hồi cocktail Lemon Drop ở cả EN và VI. Giữ lệnh trả hạt giống, ba lệnh trao 705g khi nhận bí và các mã biểu cảm. Mốc lũy kế khoảng 7.100/21.064 khóa đã rà. Lint toàn phạm vi sẽ chạy khi hoàn tất biên tập.

### Rà phản hồi quà thường và quà từ các mod tương thích của Gudrun và Gunnar

Đã biên tập 203 khóa VI, gồm 101 phản hồi của Gudrun và 102 phản hồi của Gunnar. Gudrun xưng em, giữ cách nói bộc trực khi bênh sinh vật biển và hào hứng với đồ ngọt. Gunnar xưng tôi–cậu, giữ giọng đùa về lò rèn, hầm mỏ, thuốc và đồ ăn. Dùng chung lời thoại cho phần mở đầu giống nhau giữa các nhánh nhận sinh vật biển của Gudrun. Giữ lệnh sát thương của các nhánh có SpaceCore, lệnh hoàn 2g, lệnh trả hạt giống và các mã biểu cảm. Mốc lũy kế khoảng 7.300/21.064 khóa đã rà. Các phản hồi qua nhóm khóa cũ, thư và lễ hội của hai nhân vật vẫn còn phần cần biên tập.

### Rà phản hồi quà và thư gửi quà của Sig

Đã biên tập 252 khóa VI gồm 137 phản hồi ở nhóm khóa cũ, 85 phản hồi trong nhóm hiện tại và 30 khóa sinh nhật, lễ Đông Chí, quà lễ, quà từ mod mở rộng và thư. Sig xưng tôi–cậu trong thoại thường và anh–em với bạn đời. Giữ câu đùa về mật ong, đàn ong, máy trợ thính, tên rượu và ký ức ở Nors hoặc trong quân ngũ. Sửa dấu ngắt viết hoa và hai dấu nháy cuối câu rời trong nguồn EN cùng bản VI. Giữ biến bộ lọc lời chửi, mã biểu cảm, lệnh trả hạt giống và ba lệnh trao 705g khi nhận bí. Mốc lũy kế ước tính khoảng 7.550/21.064 khóa đã rà.

### Rà quà sinh nhật, quà lễ, thư và nhóm phản hồi cũ của Gudrun và Sondra

Đã biên tập 272 khóa VI. Gudrun có thêm 246 khóa gồm phản hồi quà thường, quà từ mod mở rộng, lễ Đông Chí, lễ Sao Mùa Đông và thư bạn bè. Sondra có thêm 26 khóa gồm lời nhận quà sinh nhật, quà theo dịp, quà từ Stardew Valley Expanded và thư. Dùng chung phần lời mở đầu cho các cặp phản hồi trùng nguồn của Gudrun, giữ đoạn riêng và lệnh SpaceCore ở những nhánh có lệnh. Sửa hai tiền tố tường thuật của Gudrun trong EN và VI. Giữ số lượng quà cảm ơn của Sondra và ba lệnh trao 705g khi Gudrun nhận bí. Mốc lũy kế ước tính khoảng 7.820/21.064 khóa đã rà. Lint toàn phạm vi sẽ chạy sau khi hoàn tất dịch.

### Rà phản hồi quà cũ của Gunnar và Sondra, cùng thoại quà theo dịp của Gunnar

Đã biên tập 338 khóa VI, gồm 172 phản hồi quà ở nhóm khóa cũ của Gunnar, 114 phản hồi ở nhóm khóa cũ của Sondra và 52 khóa sinh nhật, lễ hội, thư cùng quà từ Stardew Valley Expanded của Gunnar. Dùng chung bản dịch cho năm phản hồi trứng slime và các lời Sondra từ chối đồ uống trùng nguyên văn. Giữ cách gọi người thân, địa danh và tên vật phẩm. Sửa mã biểu cảm sai, dấu ngắt, dấu nháy rời và dấu ngoặc thừa tại lệnh tặng hộp sô-cô-la trong cả EN và VI. Giữ số tiền hoàn, thưởng 705g khi nhận bí và các mức tiền ngẫu nhiên khi nhận khoáng vật. Mốc lũy kế khoảng 8.160/21.064 khóa đã rà.

### Hoàn tất Chặng 1 — Việt hóa và chuẩn hóa toàn bộ 7 mod mới (14/12/2026)

Đã hoàn tất toàn bộ Chặng 1 (`Lô 1A` → `Lô 1H`, chi tiết theo dõi tại `plans/i18n-centralization/07-checkpoint-viet-hoa-not-mod-moi.md`):
- Xóa sạch **100% nháp dịch máy OPUS-MT/VinAI** còn sót và dịch tay toàn bộ từ nguồn EN, đối chiếu trực tiếp actor/nhánh điều kiện trong `mods-content/` (trong đó có trọn bộ 1.113 keys `skellady.SBVCP/events.json`, 749 keys `festivals.json`, 412 keys `items-locations.json`, 260 keys `misc.json`, 196 keys `quests-mail.json`, 2.567 keys `dialogue.json` và 348 keys `Himetarts.ARV.CP/misc.json`).
- Chuẩn hóa hệ thống xưng hô theo gia hệ và vai vế cho toàn bộ **31 NPC mới** và nạp đủ vào `i18n/character-graph.json` (tổng 110 nhân vật, đồng thời sửa `Lenny` thành chị gái Lewis).
- Đồng bộ thuật ngữ Sunberry (`Dâu Nắng`, `Đá Dâu Trăng`, `Biển Ngọc`, `Bàn giả kim`, `Máy nghiền khoáng vật`, `Lá tro`) trong `i18n/glossary.json` và toàn bộ 7 mod (gồm cả `Wildflour.SASS.json:Rose_Dialogue.Thu8`).
- Kiểm định tĩnh: `python3 tools/i18n.py verify` đạt **0 lỗi** (`76.173 / 76.173` keys, 98/98 gói hoàn tất); cả **7/7 mod mới** (`skellady.SBVCP`, `skellady.SBVCC`, `SunberryTeam.SBVSMAPI`, `Himetarts.ARV.CP`, `Arknir.Jonghyuk`, `Wildflour.SASS`, `Squeaks.MGC.CP`) đều qua `lint-vi --strict` với **0 lỗi cứng**.
- Sẵn sàng chuyển sang Chặng 2 (`plans/i18n-centralization/08-checkpoint-ra-soat-sua-xung-ho-existing-npcs.md`) trước khi đóng gói `i18n.zip` và kiểm thử Android ở Lô 2J.

Quy trình lắp locale, gói APK và chụp bằng chứng ở [04-tich-hop-va-kiem-thu.md](04-tich-hop-va-kiem-thu.md). Gợi ý giọng riêng cho từng NPC ở [02-danh-muc-npc.md](02-danh-muc-npc.md).
