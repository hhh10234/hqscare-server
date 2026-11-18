# ADR-002: Pin version các thư viện đã đổi sang license thương mại

|               |                                                                       |
| ------------- | --------------------------------------------------------------------- |
| Trạng thái    | ✅ Đã chốt                                                            |
| Ngày          | 2026-09-22                                                            |
| Liên quan     | `Directory.Packages.props` · [ADR-006](ADR-006-mapping-mot-chieu.md)  |
| Cơ chế kiểm tra dự kiến | `[Đã tích hợp]` `ManagePackageVersionsCentrally` trong Directory.Packages.props · `[Quy tắc tài liệu]` rule "không thêm package chưa hỏi" · `[Đã chạy đạt]` NuGet audit + `TreatWarningsAsErrors`, không `NoWarn NU190x` (người duyệt 2026-09-25: hạ tạm AutoMapper về 13.0.1 → restore đỏ 6 lỗi NU1903; `dotnet list package --vulnerable --include-transitive` sạch cả 8 project) |

## Bối cảnh

**MediatR** và **AutoMapper** (cùng tác giả) đều đã chuyển sang license thương mại ở
major version mới. Đồ án sinh viên thuộc diện được dùng miễn phí, nhưng version có thể
bị nâng ngoài ý muốn khi ai đó chạy `dotnet add package` hoặc IDE gợi ý update.

## Quyết định

Pin version tập trung trong `Directory.Packages.props` với
`ManagePackageVersionsCentrally = true`.

Chốt phiên bản (mục gốc bên dưới giữ nguyên để truy lịch sử; pin hiện hành AutoMapper **15.1.4** theo quyết định bổ sung 2026-11-17 ở cuối tài liệu):
- **MediatR**: `12.4.1` (bản Apache 2.0 cuối cùng; tích hợp sẵn DI extension; chưa có lỗ hổng đã biết — giữ nguyên).
- **AutoMapper**: `15.1.3` theo **license Community** của Lucky Penny Software (sửa 2026-09-25, người dùng quyết —
  xem mục dưới). Trước đó chốt `13.0.1` (bản Apache 2.0 cuối cùng).

```xml
<PackageVersion Include="MediatR" Version="12.4.1" />
<PackageVersion Include="AutoMapper" Version="15.1.3" />
```

### Sửa 2026-09-25 — AutoMapper 13.0.1 → 15.1.3

- **Lý do:** 13.0.1 dính [GHSA-rvv3-g6hj-g44x](https://github.com/advisories/GHSA-rvv3-g6hj-g44x) (CVE-2026-32933,
  High — đệ quy không giới hạn khi map object graph lồng sâu làm sập process). Bản vá chỉ có từ 15.1.1 / 16.1.1, đều
  theo license mới. Lỗ hổng từng bị che bằng `NoWarn NU1903` áp cho cả solution — che luôn 2 lỗ hổng High khác không
  ai biết (`Microsoft.OpenApi` 2.0.0, `System.Security.Cryptography.Xml` 9.0.0).
- **License:** từ bản 15, AutoMapper theo RPL-1.5 hoặc license thương mại Lucky Penny. Dự án dùng gói **Community**
  (miễn phí cho mục đích giáo dục — "student coursework" — và tổ chức doanh thu dưới 5 triệu USD). Người dùng đã đăng
  ký; license hiện tại hết hạn **25/09/2027**, gia hạn miễn phí trên luckypennysoftware.com.
- **Key:** đọc từ cấu hình `AutoMapper:LicenseKey` — dev: User Secrets (người dùng tự đặt, agent không đọc); production:
  biến môi trường `AutoMapper__LicenseKey`. Không commit key. Thiếu hoặc hết hạn key thì AutoMapper vẫn chạy, chỉ ghi
  cảnh báo vào log (kiểm offline, không gọi mạng) — test và CI chạy được khi không có key.
- **Chọn 15.x thay vì 16.x:** thay đổi nhỏ nhất so với code hiện có; 15.1.3 là bản 15.x mới nhất và đã vá.
- **Đã cân nhắc:** bỏ hẳn AutoMapper (chỉ 2 map, viết `Select` thủ công) — người dùng chọn giữ vì đăng ký được license.

### Kiểm tra lỗ hổng NuGet (thêm 2026-09-25)

**Không tắt `NU1901`–`NU1904` cho cả solution.** Có lỗ hổng mới thì nâng lên bản vá. Chưa có bản vá mà buộc phải chấp
nhận thì dùng `<NuGetAuditSuppress Include="<URL advisory>" />` cho **đúng advisory đó**, lý do ghi trong ADR.
Kiểm tra: `dotnet list package --vulnerable --include-transitive` không còn dòng nào.

### Bản vá Pkcs — triển khai 2026-10-15, nghiệm thu hồ sơ 2026-10-16

- Đồ thị phụ thuộc đã đo: Microsoft.EntityFrameworkCore.SqlServer 10.0.12 → Microsoft.Data.SqlClient 6.1.6 →
  System.Security.Cryptography.Pkcs 9.0.11. Restore force bị NuGet audit chặn bởi NU1902/NU1903; log list ghi
  hai advisory GHSA-846f-f764-76mx (High) và GHSA-2fmv-rv2c-59x7 (Moderate).
- Theo bản vá người dùng đã duyệt, Directory.Packages.props bật CentralPackageTransitivePinningEnabled=true
  và ghim System.Security.Cryptography.Pkcs=10.0.13. Không thêm PackageReference trực tiếp, không đổi gói khác
  và không tắt audit. Gỡ ghim tạm khi SqlClient mang theo bản Pkcs đã vá, sau khi kiểm lại đồ thị.
- `[Đã chạy đạt]` trên bản vá ngày 2026-10-15: log Navigator 20n restore sạch, 21n audit sạch tám project,
  22n build 0 warning/0 error, 23n/24n mỗi lượt 552/552 test. Chỉ Pkcs đổi ở Api, Infrastructure,
  Api.IntegrationTests và ArchitectureTests; danh sách test, source/test và OpenAPI không đổi.
- Nguồn: [plan CLEAN-03d](../plans/2026-10-15-task-clean-03d-ghim-pkcs-10-0-13.md) và evidence cùng tên (20n–28n).
  Review chỉ hồ sơ ngày 2026-10-16 đối chiếu lại snapshot, log và transcript ở 30n/31n; không chạy lại
  restore/build/test/list. Log 29n là lỗi newline của công cụ Navigator, đã ghi rõ trong Duyệt vòng 2.

## Hệ quả

- Mọi thành viên chạy cùng một bản, không có "máy tôi chạy được"
- Nâng version phải là hành động có chủ đích, không xảy ra ngầm
- AI agent bị cấm thêm/nâng package mà chưa hỏi (`AGENTS.md` mục cuối)

### Bản vá AutoMapper — quyết định bổ sung 2026-11-17 (worktree UC049)

- Người dùng duyệt nâng đúng pin AutoMapper **15.1.3 → 15.1.4**, cùng major 15, để gỡ NU1903 High trong restore baseline UC049. Giữ nguyên MediatR và các PackageVersion khác; không tắt NuGet Audit, thêm NoWarn NU190x hoặc hạ TreatWarningsAsErrors.
- Nguồn: [GHSA-6vhm-j9h7-f9gh](https://github.com/advisories/GHSA-6vhm-j9h7-f9gh), [GHSA-gpwp-5797-mjff](https://github.com/advisories/GHSA-gpwp-5797-mjff), [release v15.1.4](https://github.com/LuckyPennySoftware/AutoMapper/releases/tag/v15.1.4). Cả hai advisory ghi bản vá15.1.4/16.3.0; chọn15.1.4 là patch tối thiểu, không mở major16.
- Giữ quyết định Community/license setup hiện hành và nguồn cấu hình LicenseKey; không đọc hoặc sao chép key. Không xem khảo sát là xác nhận entitlement độc lập. Dependency groups/lower bounds công bố như15.1.3 nhưng resolved graph và compatibility phải kiểm sau patch.
- `[Đã kiểm restore/build baseline và audit ngày 2026-11-17]`: hồ sơ Navigator `2026-11-17-uc049-automapper-patch`, log04 restore exit0; log05/10 đối chiếu resolved graph chỉ AutoMapper15.1.3→15.1.4; log06 build cách ly --no-restore/OpenApiGenerateDocuments=false,0warning/0error; log09 xác minh8project và audit0vulnerability entries trên feed hiện tại. Log07/08 là lỗi giả định JSON của bộ kiểm Navigator, được sửa ở09 và giữ nguyên lịch sử. Test mapping/regression/SQL translation chưa chạy, không coi build/audit là runtime compatibility toàn diện hoặc dùng kết quả15.1.3/Pkcs lịch sử thay kiểm15.1.4.
- Phạm vi hiện tại chỉ worktree `D:/HQSCare_Server_UC049`; không chứng nhận checkout chính, API recovery FE hoặc deployment đã nâng. Lịch sử lựa chọn15.1.3 và audit ngày cũ ở trên được giữ nguyên.

