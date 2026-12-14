# Mạng lưới Mối quan hệ Nhân vật (Character Relationship Graph)

Tài liệu này xây dựng **hồ sơ quan hệ, vai vế, xưng hô và giọng văn** cho **Player (Farmer)** và toàn bộ **~190 nhân vật** trong modpack *Stardew Valley Very Expanded*. Mục tiêu kép:
1. Làm **nguồn chuẩn thống nhất** khi dịch mới (Nhóm C) và biên tập lại (Nhóm B).
2. Chuyển hóa thành file dữ liệu máy đọc **`i18n/character-graph.json`** để `tools/i18n.py lint-vi` **tự động kiểm định ngược (validate)** toàn bộ 65,642 keys đã có sẵn, bắt ngay các lỗi lệch xưng hô, lệch giới tính hoặc lệch tính cách.

---

## 1. Sơ đồ Mạng lưới Tổng thể & Các Cầu nối Liên-Mod (Cross-Mod Bridges)

Điểm dễ gây **conflict xưng hô** nhất trong một siêu-modpack là các nhân vật xuất hiện ở nhiều mod cùng lúc (ví dụ: *Rasmodia* xuất hiện ở Vanilla + SVE + RomRas; *Caroline* ở Vanilla + SVE + Childhood Sweetheart; *Lewis* có em gái *Lenny* ở RSV; *Elliott* có chú *Rodney* ở East Scarp; *Pika* có vợ cũ/người thương *Leilani*).

```mermaid
flowchart TB
    P["PLAYER (Farmer Nam / Nữ)\nTrục trung tâm xưng hô"]

    subgraph VAN["Pelican Town (Vanilla + Overhauls)"]
        LEWIS["Lewis (Thị trưởng)"]
        CARO["Caroline ★ Overhaul\n(Bạn thuở nhỏ -> Hẹn hò)"]
        CLINT["Clint ★ Overhaul\n(Hẹn hò được)"]
        RAS["Rasmodia ★ Nữ\n(Thay Wizard Vanilla)"]
        ELL["Elliott"]
        KROB["Krobus"]
        LEO["Leo"]
        ABBY["Abigail"]
    end

    subgraph SVE["Stardew Valley Expanded"]
        MORGAN["Morgan (Trẻ em - Học trò)"]
        CAM["Camilla (Phù thủy)"]
        OLIV["Olivia"]
        VIC["Victor"]
        SOPH["Sophia"]
        MARL["Marlon & Gunther"]
    end

    subgraph RSV["Ridgeside Village"]
        LENNY["Lenny (Em gái Lewis)"]
        PIKA["Pika & Keahi"]
        LEIL["Leilani (Mẹ Keahi)"]
        NINJA["Jio / Daia / Aguar"]
    end

    subgraph ES["East Scarp & Add-ons"]
        JACOB["Jacob & Eloise"]
        ROD["Rodney (Chú của Elliott)"]
        SEN["Sen (Người bóng tối)"]
        SNS["Sword & Sorcery\n(Mateo, Hector, Cirrus...)"]
        ED["Eli & Dylan (Anh em)"]
        NORA["Nora"]
    end

    subgraph GI["Đảo Gừng (GiEX)"]
        JAVI["Javi"]
    end

    P <--> VAN
    P <--> SVE
    P <--> RSV
    P <--> ES
    P <--> GI

    LEWIS <-->|"Anh em ruột"| LENNY
    ELL <-->|"Chú - Cháu"| ROD
    PIKA <-->|"Gia đình / Keahi"| LEIL
    RAS <-->|"Sư đồ"| MORGAN
    RAS <-->|"Đồng đạo / Đối thủ"| CAM
    RAS -.->|"Bí mật huyết thống"| ABBY
    CARO <-->|"Mẹ - Con"| ABBY
    KROB <-->|"Cùng tộc bóng tối"| SEN
    LEO <-->|"Bạn trên đảo"| JAVI
    OLIV <-->|"Mẹ - Con"| VIC
```

---

## 2. Hồ sơ Xưng hô & Giọng văn theo từng Cụm Nhân vật

> **Quy ước ký hiệu trong bảng:**
> - `A – B`: Nhân vật tự xưng `A`, gọi Player là `B`.
> - `Nam^Nữ`: Chia động theo giới tính Player (Farmer Nam trước dấu `^`, Farmer Nữ sau dấu `^`).
> - `★`: Nhân vật bị mod trong pack thay đổi sâu (ưu tiên đối chiếu chống conflict với Vanilla).

---

### Cụm 1: Pelican Town (Vanilla 1.6 + 4 Bản Overhaul trong Pack)

#### 1A. Nhóm Độc thân / Hẹn hò được (12 Vanilla + 3 Overhaul ★)
| Nhân vật | Tuổi / Giới | Xưng hô với Player (Quen → Thân → Yêu/Cưới) | Quan hệ NPC khác | Giọng văn & Lưu ý Validate |
|---|---|---|---|---|
| **Abigail** | Trẻ / Nữ | `em – anh^em – chị` → `em – anh^em – chị` | Con Caroline & Pierre; bạn Sam, Sebastian | Tinh nghịch, thích phiêu lưu, ăn đá quý. Chuẩn Vanilla `ILoveFish`. |
| **Penny** | Trẻ / Nữ | `em – anh^em – chị` (hoặc `tôi – cậu` lúc đầu) | Con Pam; dạy Jas & Vincent | Dịu dàng, lịch sự, hay ngại ngùng. Không dùng khẩu ngữ cộc lốc. |
| **Haley** | Trẻ / Nữ | `tôi – cậu` (chảnh lúc đầu) → `em – anh^em – chị` | Chị em với Emily; bạn Alex | Đầu game chảnh chọe, phũ; từ 6 tim trở đi ấm áp, dễ thương. |
| **Emily** | Trẻ / Nữ | `tôi – cậu` → `mình – cậu` → `em – anh^em – chị` | Chị Haley; làm quán Gus; Clint thầm thích | Năng lượng tích cực, hơi lập dị, yêu tâm linh & may vá. |
| **Leah** | Trẻ / Nữ | `tôi – cậu` → `mình – cậu` → `em – anh^em – chị` | Bạn Elliott; nghệ sĩ | Tự do, điềm đạm, mộc mạc, yêu thiên nhiên. |
| **Maru** | Trẻ / Nữ | `tôi/em – cậu/anh^chị` → `em – anh^em – chị` | Con Robin & Demetrius; em cùng mẹ khác cha Sebastian; phụ Harvey | Thông minh, mê khoa học & cơ khí, lịch sự. |
| **Alex** | Trẻ / Nam | `tôi – cậu` → `tớ – cậu` → `anh – em` | Cháu George & Evelyn; bạn Haley | Tự tin, mê thể thao, lúc đầu hơi khoác lác, về sau chân thành. |
| **Sam** | Trẻ / Nam | `tôi – cậu` → `tớ – cậu` → `anh – em` | Con Jodi & Kent; anh Vincent; bạn Sebastian & Abigail | Trẻ trung, năng động, hay đùa kiểu thanh niên. |
| **Sebastian** | Trẻ / Nam | `tôi – cậu` → `tớ – cậu` → `anh – em` | Con Robin, con riêng với Demetrius; anh Maru; bạn Sam & Abigail | Trầm tính, hướng nội, hơi bất cần, đêm mới ra ngoài. |
| **Shane** | Trưởng thành / Nam | `tôi – cậu` (cộc cằn) → `tôi – cậu` (mở lòng) → `anh – em` | Cháu Marnie; cha đỡ đầu Jas | Đầu game gắt gỏng, chán đời; dần ấm áp nhờ nuôi gà & trị liệu. |
| **Harvey** | Trưởng thành / Nam | `tôi – cậu` → `anh – em` | Bác sĩ thị trấn; sếp Maru | Lịch thiệp, hay lo lắng sức khỏe, hơi ngại ngùng kiểu trí thức. |
| **Elliott** | Trưởng thành / Nam | `tôi – cậu` → `anh – em` | Bạn Leah; **cháu của Rodney O'Brien (East Scarp)** | Văn vẻ, lãng mạn, hơi hoa mỹ nhưng không sến kiểu AI. |
| **★ Caroline** *(Childhood Sweetheart)* | Trưởng thành / Nữ | `tớ – cậu` (bạn thuở nhỏ!) → `em – anh^em – chị` *(yêu/cưới)* | Vợ (cũ) Pierre; mẹ Abigail; bạn Jodi | **CỰC QUAN TRỌNG:** Mod biến Caroline thành bạn thanh mai trúc mã của Player → **tuyệt đối không để gọi *"cô – cháu"* hay *"tôi – bạn"* xa lạ!** Giọng hoài niệm, dịu dàng, tình cảm. |
| **★ Clint** *(Clint Reforged)* | Trưởng thành / Nam | `tôi – cậu` (lúng túng) → `anh – em` | Thợ rèn; từng thầm thích Emily | Tự ti, thật thà, chất phác. **Validate:** khớp tuyến chuyển cảm xúc từ ngại ngùng sang tự tin, không dùng `"Anh/Chị"`. |
| **★ Rasmodia** *(Female Wizard)* | Huyền bí / **Nữ** | `ta – ngươi` / `ta – cháu` → `ta – cậu` → `ta/chị/em – anh^em` *(cưới)* | **Sư phụ của Morgan (SVE)**; quen Camilla, Marlon, Linus; bí mật với Caroline/Abigail | **CỰC QUAN TRỌNG:** Đổi giới tính sang **NỮ**! Khử 100% từ `"ông ấy"`, `"lão pháp sư"`. Giọng bí ẩn, cao ngạo nhẹ lúc đầu, dịu dàng sâu sắc khi yêu. **Cấm để dịch `"ectoplasm"` là `"chất nguyên sinh"`!** |

#### 1B. Dân làng Pelican Town (Không hẹn hò + Bạn cùng phòng)
| Nhóm | Nhân vật | Xưng hô chuẩn với Player | Quan hệ chính | Giọng văn |
|---|---|---|---|---|
| **Trẻ em (CẤM xưng `tôi`)** | **Jas**, **Vincent**, **Leo** | `cháu – chú^cháu – cô` (Leo có thể gọi thẳng tên `@` lúc đầu, sau dùng `cháu/em`) | Jas ở với Marnie & Shane; Vincent em Sam; Leo sống với vẹt & Linus, **bạn Javi (GiEX)** | Ngây thơ, nói ngắn, câu cảm thán tự nhiên (*"Chú ơi!"*, *"Thật à?"*). |
| **Trung niên bình dân** | **Robin**, **Demetrius**, **Jodi**, **Kent**, **Pierre**, **Marnie**, **Gus**, **Pam**, **Willy**, **Sandy** | `tôi – cậu` (hoặc `chú/cô – cháu` với Marnie, Willy, Pam, Jodi khi thân) | Vợ chồng Robin–Demetrius, Jodi–Kent; Marnie–Lewis (bí mật); Gus chủ quán; Willy ngư dân | Mộc mạc, đúng nghề: Willy đậm chất biển (*"này anh bạn trẻ / cậu"*), Pam bộc trực cộc lốc, Demetrius hơi học thuật, Sandy vui vẻ. |
| **Cao tuổi** | **Lewis**, **Evelyn**, **George**, **Linus**, **Gil**, **Birdie** | `ông/bà/ta – cháu` (George lúc đầu hơi cộc: `ta – cậu/cháu`, sau dịu thành `ông – cháu`) | **Lewis anh trai Lenny (RSV)**; vợ chồng George–Evelyn; Birdie ở Đảo Gừng | Ấm áp kiểu ông bà (Evelyn), trang trọng thị trưởng (Lewis), cộc cằn ngoài lạnh trong nóng (George), triết lý tự do (Linus). |
| **Đặc biệt** | **Krobus**, **Dwarf**, **Mr. Qi** | Krobus: `tôi – cậu`; Dwarf: `ta – cậu/ngươi`; Mr. Qi: `ta – cậu/nhóc` | **Krobus cùng tộc với Sen (LitD)** | Krobus hiền lành, rụt rè, trân trọng tình bạn; Dwarf tò mò văn hóa loài người; Mr. Qi bí ẩn, ngạo nghễ, hay thử thách. |

---

### Cụm 2: Stardew Valley Expanded (SVE — 40 NPCs)

| Nhóm | Nhân vật | Tuổi / Giới / Hẹn hò | Xưng hô chuẩn với Player | Quan hệ & Ghi chú |
|---|---|---|---|---|
| **Độc thân trẻ** | **Sophia** | Thanh niên / Nữ / ✅ | `em – anh^em – chị` | Chủ Vườn nho Blue Moon, mê cosplay & anime, sống nội tâm sau khi bố mẹ mất; bạn thân **Scarlett**. Giọng nhẹ nhàng, hay ấp úng, ngọt ngào. |
| | **Victor** | Thanh niên / Nam / ✅ | `tôi – cậu` → `tớ – cậu` → `anh – em` | Con trai **Olivia**, thích cầu đường & kỹ thuật, hay áp lực vì sống phụ thuộc mẹ. Giọng nhã nhặn, lịch sự. |
| | **Scarlett** | Thanh niên / Nữ / ✅ | `tớ/mình – cậu` → `em – anh^em – chị` | Bạn thân **Sophia**, làm việc ở Grampleton. Hoạt bát, thẳng thắn, giàu năng lượng. |
| **Độc thân trưởng thành** | **Olivia** | Trưởng thành / Nữ / ✅ | `tôi – cậu` → `chị – em` / `em – anh^chị` | Mẹ **Victor**, giàu có, tinh tế, yêu nghệ thuật & rượu vang. Giọng quý phái, chững chạc. |
| | **Claire** | Trưởng thành / Nữ / ✅ | `tôi – cậu` → `em – anh^em – chị` | Nhân viên thu ngân Joja / Rạp phim, vất vả, từng mơ làm diễn viên. Giọng mệt mỏi lúc đầu, chân thành ấm áp khi thân. |
| | **Lance** | Trưởng thành / Nam / ✅ | `tôi – cậu` → `anh – em` | Thành viên cao cấp Hội Thám Hiểm, người gác Tiền đồn Đầu Lâu / Cao nguyên. Điềm tĩnh, hào hoa, chuẩn phong thái hiệp sĩ/mạo hiểm giả. |
| **Trẻ em / Thiếu niên (CẤM xưng `tôi`)** | **Morgan** | Trẻ em / — / ❌ | `cháu – chú^cháu – cô` hoặc `em – anh^em – chị` | Học trò phép thuật của **Rasmodia**. **VALIDATE MẠNH:** Bản Rasmodia cũ để Morgan xưng `"Tôi"` → **bắt buộc sửa về `cháu` / `em`**! |
| | **Apples** | Tinh linh Junimo nhỏ / ❌ | `Apples – @` hoặc `em/tớ – cậu` | Junimo nói tiếng người sống ở Vườn nho Aurora. Ngây thơ, đáng yêu, thích khế (Starfruit). |
| | **Martin** | Thiếu niên / Nam / ❌ | `em – anh^em – chị` | Nhân viên trẻ Joja / Rạp phim, năng nổ, lễ phép. |
| | **Peaches** | Trẻ em / Nữ / ❌ | `cháu – chú^cô` | Trẻ em ở Grampleton. |
| **Dân làng & Hội Thám Hiểm** | **Andy** | Trung niên / Nam / ❌ | `tôi/bác – cậu/cháu` | Chủ trang trại Fairhaven, nông dân bảo thủ, thẳng tính, hay càu nhàu nhưng tốt bụng. |
| | **Susan** | Trung niên / Nữ / ❌ | `tôi/cô – cậu/cháu` | Chủ trang trại Emerald gần đường ray, thợ thủ công giỏi, đôn hậu. |
| | **Marlon** (`MarlonFay`) | Cao tuổi / Nam / ❌ | `ta/ông – cháu` (hoặc `tôi – cậu` kiểu đồng đội) | Thủ lĩnh Hội Thám Hiểm, quen **Rasmodia**, **Lance**, **Isaac**, **Alesia**, **Mateo (SnS)**. Nghiêm nghị, từng trải. |
| | **Gunther** (`GuntherSilvian`) | Trưởng thành / Nam / ❌ | `tôi – cậu` | Quản lý Bảo tàng, lịch lãm, đam mê khảo cổ. |
| | **Morris** (`MorrisTod`) | Trưởng thành / Nam / ❌ | `tôi – ngài/cậu` | Quản lý Joja, giọng công sở mượt mà nhưng thực dụng, khôn lỏi. |
| | **Camilla** | Huyền bí / Nữ / ❌ | `ta – cậu/ngươi` | Phù thủy Lâu đài Làng, quen **Rasmodia**. Sắc sảo, bí ẩn, hơi châm chọc. |
| | **Alesia**, **Isaac**, **Gale**, **HighlandsDwarf**, **SVE_Henchman** | Trưởng thành / ❌ | `tôi – cậu` (Henchman: `tôi/ta – cậu`, ngố đáng yêu; Dwarf: `ta – ngươi`) | Nhân vật cốt truyện Cao nguyên & Pháo đài. |

---

### Cụm 3: Ridgeside Village (RSV — 60 NPCs, tổ chức theo Gia tộc)

> **Lưu ý đặc thù RSV:** Bản `2.5.17` của Tevahadoro đã chia xưng hô khá tốt và dùng `${anh^chị}$`, nhưng **bị pha ~851 từ miền Nam** (*nha, hả?, quá trời, tụi nhỏ, xíu, chén*). Nhiệm vụ chính với RSV là **giữ nguyên cấu trúc quan hệ gia đình, chỉ đồng bộ sang giọng miền Bắc + soát trẻ con không xưng `tôi`**.

| Gia tộc / Nhóm | Thành viên & Quan hệ nội bộ | Xưng hô chuẩn với Player | Giọng văn đặc trưng |
|---|---|---|---|
| **Nhà Pika – Leilani** | **Pika** (bố, chủ nhà hàng) – **Leilani** *(mod riêng)* (vợ/mẹ) – **Keahi** (con trai nhỏ) | Pika: `tôi/chú – cậu/cháu`; Leilani: `tôi/chị – cậu/em`; **Keahi**: `cháu – chú^cô` *(CẤM xưng `tôi`)* | Pika nồng hậu kiểu đầu bếp đảo; Keahi nghịch ngợm, hiếu động; Leilani duyên dáng, sâu sắc. |
| **Nhà Kimpoi – Malaya – Bert – Olga** | **Kimpoi** & **Malaya** (vợ chồng) → con gái **Alissa** (độc thân ✅); **Olga** (em gái Kimpoi) & **Bert** (chồng) → con gái nhỏ **Trinnie** | Kimpoi/Malaya/Bert/Olga: `chú/cô/bác – cháu`; Alissa: `em – anh^chị` / `tớ – cậu`; **Trinnie**: `cháu – chú^cô` | Gia đình đầm ấm, gốc đảo nhiệt đới; Alissa mê ca hát, trong sáng; Trinnie nhí nhảnh. |
| **Nhà Ezekiel – Corine** | **Ezekiel** (bố, cựu binh) – **Helen** (mẹ) – **Corine** (con gái, độc thân ✅) | Ezekiel: `chú/ta – cháu` (nghiêm nhưng thương con); Corine: `em – anh^chị` | Ezekiel hào sảng, hơi nghiêm khắc; Corine năng động, vui tươi, thích học từ Gus & Emily. |
| **Nhà Naomi – Shiro – Yuuma** | **Naomi** (mẹ) – **Shiro** (anh cả, cựu binh, độc thân ✅) – **Yuuma** (em trai nhỏ) | Naomi: `cô/tôi – cháu/cậu`; Shiro: `tôi – cậu` → `anh – em`; **Yuuma**: `cháu – chú^cô` hoặc `em – anh^chị` | Shiro điềm đạm, trách nhiệm, có chút tổn thương tâm lý chiến tranh; Yuuma ngoan ngoãn, nhạy cảm. |
| **Nhà Maive – Sonny – Ariah – Zayne – Louie** | **Maive** (bà nội, tộc trưởng giàu có) – **Sonny** (con trai) – các cháu: **Zayne** (độc thân ✅), **Ariah** (thiếu niên), **Louie** (trẻ em) | Maive: `bà/ta – cháu`; Sonny: `tôi – cậu`; Zayne: `tôi – cậu` → `anh – em`; Ariah: `em – anh^chị`; **Louie**: `cháu – chú^cô` | Maive uy nghiêm, sắc sảo; Zayne tự trọng; Louie mê siêu anh hùng, hay tưởng tượng. |
| **Nhà Carmen – Blair** | **Carmen** (mẹ, ngư dân) – **Blair** (con gái, độc thân ✅) | Carmen: `cô/tôi – cháu/cậu`; Blair: `tớ/em – cậu/anh^chị` | Carmen phóng khoáng; Blair cá tính, gần gũi, thích câu cá & tụ tập với Sean. |
| **Nhà Richard – Ysabelle** | **Richard** (ông nội, chủ khách sạn) – **Ysabelle** (cháu gái, vũ công, độc thân ✅) | Richard: `ông/bác – cháu`; Ysabelle: `em/tớ – anh^chị/cậu` | Richard bận rộn, chu đáo; Ysabelle duyên dáng, có tâm hồn nghệ sĩ. |
| **Nhà Freddie – Lola** | **Freddie** & **Lola** (vợ chồng cao tuổi, cựu chiến binh/nhà thám hiểm) | `ông/bà – cháu` | Dễ mến, giàu kinh nghiệm, đôi lúc kể chuyện xưa đầy khí chất. |
| **Nhà Lorenzo – Shanice** | **Lorenzo** & **Shanice** (vợ chồng chủ cửa hàng/phòng khám) | `tôi/chú/cô – cậu/cháu` | Lịch sự, vui tính, đậm không khí gia đình hạnh phúc. |
| **Nhà Lenny (Chị gái Lewis)** | **Lenny** (Thị trưởng Ridgeside — **chị gái Thị trưởng Lewis ở Pelican Town**) | `cô/bác – cháu` | **Cầu nối Vanilla:** Khi nhắc Lewis, gọi *"em trai tôi / chú Lewis"* (nguồn EN `Lenny.Dialogue.Fri4`: *"Lewis's older sister"*). Giọng nhanh nhẹn, tận tâm, có phần hài hước hơn Lewis. |
| **Nhóm Độc thân khác** | **Ian**, **Jeric**, **June** (nghệ sĩ piano), **Kenneth**, **Philip**, **Sean**, **Flor** (nhà tâm lý), **Maddie** (nhà khoa học), **Kiarra** (chị/em với **Anton**) | `tôi – cậu` → `tớ – cậu` → `anh/em` (chia giới tính `${anh^chị}$`) | Jeric hào hoa; June lãng tử, lịch thiệp; Maddie lập dị thông minh; Flor nhẹ nhàng; Ian thực tế; Kiarra năng động. |
| **Nhóm Ninja & Tinh linh Rừng** | **Jio** (độc thân ✅), **Daia** (độc thân ✅), **Aguar**, **Belinda**, **Raeriyala**, **Bliss**, **Kiwi**, **Torts**, **RelicSpirit**, **Undreya**, **Sari & Pipo** | Jio: `ta – cậu` → `anh – em`; Daia: `tôi/em – cậu/anh^chị`; Aguar/Raeriyala/Torts: `ta – cháu/ngươi`; **Kiwi/Bliss/Pipo/Undreya**: giọng trẻ nhỏ/tinh linh hồn nhiên | Cốt truyện huyền bí/tâm linh của RSV. Giữ nét cổ trang nhẹ cho Raeriyala, Aguar, Torts (rùa cổ); Jio lạnh lùng ngoài mặt nhưng trọng nghĩa; Daia sắc sảo, tinh nghịch. |

---

### Cụm 4: East Scarp & Toàn bộ Add-on NPCs

> **Cảnh báo Validate:** `East Scarp NPCs` hiện là gói dính **AI slop nặng nhất (2.44%)** và lạm dụng **`"Anh/Chị"`** trong lời thoại. Khi viết lại, **bắt buộc bám sát hồ sơ dưới đây**.

#### 4A. East Scarp Core & NPCs (`Lemurkat.EastScarp*`)
| Gia đình / Nhóm | Nhân vật | Tuổi / Hẹn hò | Xưng hô chuẩn với Player | Giọng văn & Quan hệ |
|---|---|---|---|---|
| **Nhà bác sĩ Jacob** | **Jacob** (bố, bác sĩ thú y) – **Eloise** (con gái nhỏ) – **Vivienne** (người thân) | Jacob: Trưởng thành; **Eloise: Trẻ em** | Jacob: `tôi – cậu`; **Eloise**: `cháu – chú^cháu – cô` *(CẤM `"Anh/chị ... bác nông dân"`!)* | Jacob trầm ấm, yêu động vật; Eloise hiếu kỳ, ngây thơ, thích hỏi chuyện biển & cá. |
| **Nhà Hart** | **Michael** & **Edith** (vợ chồng) – **Stella** (con gái lớn) – **Ethan** (con trai nhỏ) | Ethan: Trẻ em | Michael/Edith: `tôi/chú/cô – cậu/cháu`; Stella: `tớ/em – cậu/anh^chị`; **Ethan**: `cháu – chú^cô` | Gia đình nông dân/cư dân hiền hòa. |
| **Nhà Josephine – Oliver** | **Josephine** (mẹ) – **Oliver** (con trai thiếu niên) | Oliver: Thiếu niên | Josephine: `tôi/cô – cậu/cháu`; Oliver: `em – anh^chị` | Đời thường, gần gũi. |
| **Nhóm học giả** | **Jasper** (giáo sư khảo cổ) – **Kataryna** – **Cameron** | Trưởng thành | `tôi – cậu` | Jasper uyên bác, lịch sự kiểu quý ông Anh, mê nghiên cứu người lùn & lịch sử. |
| **Cư dân & Độc thân** | **Rosa** (chủ quán trọ), **Beatrice**, **Captain Rod**, **Juliet**, **Jessie**, **Aideen** ✅, **Corwin** ✅, **Dale** ✅, **Jade** ✅, **Tori** ✅, **Tristan** ✅, **Kennedy** (thiếu niên), **Keanu**, **Eyvinder** | Đa dạng | Rosa/Beatrice/Jessie: `tôi/cô – cậu/cháu`; Captain Rod: `ta/lão – cháu/cậu`; nhóm ✅: `tôi – cậu` → `anh/em` (`^` hoặc `${anh^chị}$`); **Tori** CẤM `"Anh/Chị"`! | Rosa nhiệt tình, thẳng thắn; Beatrice điềm tĩnh thích trà; Aideen yêu làm vườn; Tori tò mò sinh vật biển; Tristan bí ẩn. |
| **Sinh vật & Thú** | **Lexi** (`Leximonster`), **LumaJunimo**, **HappySlime**, **Pepper**, **Sheba**, **Valkyrie**, **Richie**, **LittleGruff** | Sinh vật | Ngây thơ / câu ngắn đặc trưng loài | Không dịch cứng như người lớn đi làm. |

#### 4B. Các Add-on Lớn của East Scarp (5 mod cốt lõi)
| Mod | Nhân vật | Tuổi / Hẹn hò | Xưng hô chuẩn với Player | Giọng văn & Quan hệ |
|---|---|---|---|---|
| **Sword & Sorcery** (`DN.SnS`) | **Mateo**, **Hector**, **Cirrus**, **Dandelion**, **Roslin**, **Solomon** | Trưởng thành / Nhóm Guild | Mateo/Hector: `tôi – cậu` → `anh/tôi – em/cậu` *(kiểm tra giới tính động `^`, tránh khóa cứng gọi Farmer nam là `"em"` nếu không phù hợp)*; Cirrus: `chị/tôi – em/cậu`; Dandelion/Roslin/Solomon: `tôi – cậu` | Phong thái phiêu lưu D&D hiện đại pha hài hước đời thường (bản Tevahadoro dịch rất tốt & thuần Bắc — giữ nguyên hồn này, chỉ sửa tên quái & xưng hô chia giới tính). |
| **Eli & Dylan** | **Eli** (anh trai) & **Dylan** (em trai) | Thanh niên / Anh em ruột | Hai anh em gọi nhau: `anh – em` (*"em trai"*). Với Player: `tôi – cậu` → `tớ/mình – cậu`. Với Emily/dân làng đồng trang lứa: `tôi/mình – cậu` *(sửa lỗi bản cũ để Eli gọi Emily là `"Cô – tôi"`!)*. | Eli hướng ngoại, thích phiêu lưu, hơi bốc đồng; Dylan hướng nội, điềm tĩnh, thích đọc sách/công nghệ. |
| **Lurking in the Dark** | **Sen** (`SenS`) | Người Bóng Tối / Bạn cùng phòng | `tôi – cậu` (lịch sự, rụt rè, hơi ngỡ ngàng trước văn hóa con người) | **Cùng tộc với Krobus.** Văn phong dịu dàng, chân thành, giàu chiều sâu nội tâm, hơi trang trọng nhẹ. |
| **Rodney O'Brien** | **Rodney** (nhà văn, **chú của Elliott**), **Meredith** | Trung niên / Độc thân | Rodney: `tôi/chú – cậu` (với Elliott: `chú – cháu`); Meredith: `tôi/cô – cậu/cháu` | Rodney văn chương, dí dỏm, sâu sắc, ấm áp — hợp gu với Elliott nhưng từng trải hơn. |
| **Nora the Herpetologist** | **Nora** | Trưởng thành / Độc thân | `tôi – cậu` → `tớ/em – cậu/anh^chị` | Nhà nghiên cứu bò sát & lưỡng cư, thông minh, đam mê chuyên môn, thẳng thắn nhưng ấm áp. |

---

### Cụm 5: Các Mod Mở rộng Khác
- **Downhill Project (`DH.Kiyuga.Characters`):** **Anderson**, **Arthur**, **Julia** — dân làng trưởng thành (`tôi – cậu`), giọng mộc mạc.
- **GI Extra Locations (`mistyspring.GiEXredux`):** **Javi** (`JaviGiex`) — trưởng thành sống ở Đảo Gừng, thân thiết với **Leo** (`anh/chú – em/cháu`) và **Birdie** (`cháu – bà`). Với Player: `tôi – cậu`, phong thái phóng khoáng miền biển.
- **Vendor Portraits (`DolphINaF.VendorPortraits`):** **Daena**, **Naufal** — thương nhân, giọng lịch sự mua bán (`tôi – quý khách / cậu`).

---

## 3. Thiết kế File Dữ liệu Máy đọc `i18n/character-graph.json` để Validate Tự động

Thay vì chỉ để trên giấy, ở Phase 2B chúng ta sẽ mã hóa bảng trên thành file `i18n/character-graph.json` theo cấu trúc chuẩn sau:

```json
{
  "schemaVersion": 1,
  "characters": {
    "Eloise": {
      "mod": "Lemurkat.EastScarpNPCs",
      "ageGroup": "child",
      "gender": "female",
      "romanceable": false,
      "toPlayer": {
        "allowedSelf": ["cháu", "em"],
        "forbiddenSelf": ["tôi", "ta", "tao", "mình"],
        "allowedTarget": ["chú", "cô", "anh", "chị", "@"],
        "forbiddenPatterns": ["Anh/chị", "Anh/Chị", "bác nông dân"]
      },
      "relations": {
        "Jacob": { "type": "father", "self": "con", "target": "bố" },
        "Jasper": { "type": "elder_friend", "self": "cháu", "target": "ông|chú|Giáo sư" }
      },
      "voice": "Trẻ em ngây thơ, hiếu kỳ, câu ngắn, không nói giọng hành chính"
    },
    "Wizard": {
      "displayNameVi": "Rasmodia",
      "mod": "Nom0ri.RomRas",
      "ageGroup": "ageless",
      "gender": "female",
      "romanceable": true,
      "toPlayer": {
        "allowedSelf": ["ta", "chị", "em"],
        "forbiddenSelf": ["ông", "lão"],
        "forbiddenPatterns": ["ông ấy", "lão pháp sư", "chất nguyên sinh"]
      },
      "relations": {
        "Morgan": { "type": "apprentice", "self": "ta|cô", "target": "con|trò|Morgan" }
      },
      "voice": "Pháp sư nữ bí ẩn, uy nghiêm nhẹ lúc đầu, ấm áp sâu sắc khi thân"
    }
  }
}
```

### Cách `tools/i18n.py lint-vi` dùng `character-graph.json` để tự động kiểm định:
1. **Suy ra nhân vật đang nói từ key i18n** (ví dụ `Eloise_summer_Fri10` → `Eloise`; `Morgan.CharacterDialogue.058` → `Morgan`; `Core.Hector.Summer.15` → `Hector`).
2. **Kiểm tra tự động từng dòng dịch (cả cũ lẫn mới):**
   - Báo lỗi ngay nếu nhân vật `ageGroup: "child"` (Eloise, Morgan, Keahi, Yuuma, Louie, Trinnie, Ethan, Jas, Vincent, Leo) tự xưng `"tôi"` hoặc `"ta"`.
   - Báo lỗi ngay nếu `Wizard/Rasmodia` xuất hiện `"ông ấy"`, `"lão"`, `"chàng"`.
   - Báo lỗi ngay nếu bất kỳ nhân vật nào chứa `"Anh/Chị"`, `"anh/chị"`, `"bạn/cậu"` viết kiểu gạch chéo.
   - Báo cảnh báo nếu nhân vật `ageGroup: "elder"` (Lewis, Evelyn, George, Maive, Freddie, Lola, Richard, Marlon) gọi Player là `"bạn"` thay vì `"cháu"` hoặc `"cậu"`.
   - Báo lỗi nếu 1 câu chứa 2 cách xưng hô tự mâu thuẫn nhau (như *"Anh/chị ... bác nông dân"*).
