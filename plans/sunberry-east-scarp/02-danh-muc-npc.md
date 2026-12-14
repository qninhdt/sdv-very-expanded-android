# Danh mục NPC cho vòng chân dung

Phạm vi là các pack mới của đợt tích hợp Sunberry và East Scarp. Danh sách dùng `Data/Characters` và đối chiếu `Data/FarmAnimals` của MEEP khi nhân vật có chân dung tương tác. NPC đã có trong gallery trước đợt này dùng bộ ảnh đã duyệt.

Ghi nhận 22 mục nữ trong `Data/Characters` và Sassy ở `Data/FarmAnimals`. Có 14 mục trong Sunberry Base, hai mục Always Raining in the Valley, hai mục Rose and the Alchemist, hai mục Bear Family cùng một động vật MEEP, hai mục Metalcore. Jonghyuk và Spanner đều Male. PC’s Tilesheets, Jupiter CC và các pack FTM phục vụ bản đồ, companion và spawn. Cori là anh trai của Rose trong lời thoại gốc. RaccoonSASS là tác nhân sự kiện không có xác nhận giới tính nữ.

| Hồ sơ | ID runtime | Nhóm | Tuổi nguồn | Sheet mốc |
| --- | --- | --- | --- | --- |
| [Amina](portraits/amina.md) | `AminaSBV` | sunberry | Child | 128×192 |
| [Jumana](portraits/jumana.md) | `JumanaSBV` | sunberry | Adult | 128×320 |
| [Maia](portraits/maia.md) | `MaiaSBV` | sunberry | Adult | 128×384 |
| [Lyenne](portraits/lyenne.md) | `LyenneSBV` | sunberry | Adult | 128×448 |
| [Ophelia](portraits/ophelia.md) | `OpheliaSBV` | sunberry | Adult | 128×448 |
| [Diala](portraits/diala.md) | `DialaSBV` | sunberry | Adult | 128×512 |
| [Derya](portraits/derya.md) | `DeryaSBV` | sunberry | Adult | 128×512 |
| [Moon](portraits/moon.md) | `MoonSBV` | sunberry | Child | 128×384 |
| [Iman](portraits/iman.md) | `ImanSBV` | sunberry | Adult | 128×448 |
| [Nadia](portraits/nadia.md) | `NadiaSBV` | sunberry | Adult | 128×640 |
| [Aicha](portraits/aicha.md) | `AichaSBV` | sunberry | Adult | 128×576 |
| [Reihana](portraits/reihana.md) | `ReihanaSBV` | sunberry | Adult | 128×832 |
| [Pan](portraits/pan.md) | `PanSBV` | sunberry | Child | 128×320 |
| [Miyoung](portraits/miyoung.md) | `MiyoungSBV` | sunberry | Adult | 128×320 |
| [Mia](portraits/mia.md) | `Mia` | sunberry | Adult | 128×256 |
| [Muffin](portraits/arv_muffin.md) | `ARVMuffin` | sunberry | Child | 128×704 |
| [Wildflour — nhà giả kim](portraits/wildflour.md) | `WildflourSASS` | sunberry | Không khai báo | 128×512 |
| [Rose](portraits/rose_sass.md) | `RoseSASS` | sunberry | Không khai báo | 128×320 |
| [Sondra](portraits/sondra.md) | `MadDog.HashtagBearFam.Sondra` | east_scarp | Adult | 128×576 |
| [Gudrun](portraits/gudrun.md) | `MadDog.HashtagBearFam.Gudrun` | east_scarp | Teen | 128×512 |
| [Sassy](portraits/sassy.md) | `MadDog.HashtagBearFam_Sassy` | east_scarp | Không khai báo | 128×64 |
| [Cambria](portraits/cambria.md) | `Otter.Cambria` | east_scarp | Adult | 128×448 |
| [Orchid](portraits/orchid.md) | `Otter.Orchid` | east_scarp | Child | 128×256 |

## Thứ tự review

1. Dùng Mia, Diala và Sondra cho ba nhánh Load cùng tên, thư mục lồng và appearance nhiều biến thể. Ghim style và tỷ lệ đầu vai.
2. Dùng Amina, Moon, Rose, Gudrun, Orchid và Sassy để chốt cách xử lý trẻ em, thiếu niên, sinh vật và đường render đặc biệt.
3. Chạy nhóm Sunberry thường niên. Làm Mùa Đông, Đêm Linh Hồn ngày 26 và beach sau khi bộ thường dùng đã duyệt.
4. Chạy Bear Family và Metalcore theo đúng cấu hình. Chụp trạng thái ngày thường, tùy chọn, sự kiện và asset nội bộ. So HD bật/tắt.
5. Rà toàn bộ output sau một vòng triển khai trên Android, kèm log cho từng nhánh chuyển ảnh.
