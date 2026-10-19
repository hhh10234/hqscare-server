# Thư viện dự kiến cho HQSCare trên .NET 10

> **Tài liệu lịch sử — danh mục dự kiến ngày 2026-09-22, không dùng để cài đặt hoặc hạ version hiện hành.** Các mốc phê duyệt dưới đây thuộc thời điểm lập tài liệu. Version pin hiện hành xem [Directory.Packages.props](../Directory.Packages.props); stack xem [AGENTS.md](../AGENTS.md); thay đổi AutoMapper/license và bản vá Pkcs xem [ADR-002](rfcs/ADR-002-pin-thu-vien-license-thuong-mai.md). Mọi thêm/nâng package vẫn cần phê duyệt riêng.

Ngày lập: 2026-09-22. Cập nhật: 2026-09-22 (Đã được người dùng duyệt các mốc chính).

## Trạng thái phê duyệt

Đã được người dùng phê duyệt:
1. **MediatR**: Chốt bản `12.4.1` (bản 12.x cuối cùng theo license Apache 2.0, tích hợp sẵn DI extension).
2. **AutoMapper**: Chốt bản `13.0.1` (bản 13.x cuối cùng theo license Apache 2.0, tương thích .NET 8/10).
3. **OpenAPI UI (Development)**: Chốt dùng **Swagger UI** (qua middleware `Swashbuckle.AspNetCore.SwaggerUI` trỏ `/openapi/v1.json`; schema tài liệu do `Microsoft.AspNetCore.OpenApi` sinh ra, không dùng `AddSwaggerGen()`).
4. **Database (Dev/Test)**: Chốt dùng **SQL Server LocalDB**.
   > Cập nhật sau Bước 7 scaffold: dev/test đã chuyển sang SQL Server instance `localhost`
   > (xem `.sdd/plans/2026-09-22-scaffold-backend.md`). `AGENTS.md` là nguồn hiện hành.

## Danh mục package chi tiết theo layer (cho `Directory.Packages.props`)

| Package / công cụ | Vị trí (Layer) | Version đề xuất | License | Ghi chú & Ràng buộc kiến trúc |
| --- | --- | --- | --- | --- |
| `MediatR` | Application | `12.4.1` | Apache 2.0 | [ADR-002](rfcs/ADR-002-pin-thu-vien-license-thuong-mai.md). Không tự nâng major. Tích hợp sẵn DI |
| `AutoMapper` | Application | `13.0.1` | Apache 2.0 | [ADR-002](rfcs/ADR-002-pin-thu-vien-license-thuong-mai.md), [ADR-006](rfcs/ADR-006-mapping-mot-chieu.md). Chỉ `ProjectTo` Entity → DTO |
| `FluentValidation` | Application | `11.11.0` | Apache 2.0 | Validate qua pipeline behaviour |
| `FluentValidation.DependencyInjectionExtensions` | Application | `11.11.0` | Apache 2.0 | Đăng ký tự động qua `AddValidatorsFromAssemblyContaining` |
| `Microsoft.EntityFrameworkCore.SqlServer` | Infrastructure | `10.0.0` | MIT | Chỉ Infrastructure được reference (ADR-001) |
| `Microsoft.EntityFrameworkCore.Design` | Infrastructure | `10.0.0` | MIT | Migration tooling, `PrivateAssets="all"` |
| `StackExchange.Redis` | Infrastructure | `2.8.24` | MIT | Singleton connection; GETDEL (OTP), SETNX (Idempotency), prefix removal |
| `Microsoft.AspNetCore.OpenApi` | Api | `10.0.0` | MIT | Sinh tài liệu OpenAPI built-in .NET 10 |
| `Microsoft.Extensions.ApiDescription.Server` | Api | `10.0.0` | MIT | Tự động sinh `openapi.json` lúc `dotnet build`, `PrivateAssets="all"` |
| `Microsoft.AspNetCore.Authentication.JwtBearer` | Api | `10.0.0` | MIT | Cấu hình xác thực JWT, ClockSkew=0 (.rules/auth.md) |
| `Swashbuckle.AspNetCore.SwaggerUI` | Api | `7.3.1` | MIT | Chỉ bật ở Development để xem giao diện Swagger trỏ `/openapi/v1.json` |
| `Serilog.AspNetCore` | Api | `9.0.0` | Apache 2.0 | Tích hợp Serilog host, structured logging (ADR-011) |
| `Serilog.Settings.Configuration` | Api | `9.0.0` | Apache 2.0 | Đọc cấu hình log levels từ appsettings.json |
| `Serilog.Sinks.Console` | Api | `6.0.0` | Apache 2.0 | Sink console cho Development |
| `Serilog.Sinks.File` | Api | `6.0.0` | Apache 2.0 | Sink file rolling cho Production |
| `NUnit` | tests/* | `4.3.2` | MIT | Test framework bắt buộc (CẤM xUnit) |
| `NUnit3TestAdapter` | tests/* | `4.6.0` | MIT | Runner adapter cho dotnet test |
| `Microsoft.NET.Test.Sdk` | tests/* | `17.13.0` | MIT | Test SDK runner |
| `NUnit.Analyzers` | tests/* | `4.6.0` | MIT | Analyzer phát hiện lỗi test |
| `NetArchTest.Rules` | tests/HQSCare.ArchitectureTests | `1.3.2` | MIT | Kiểm tra tự động 4 layer Clean Architecture |
| `Microsoft.Extensions.TimeProvider.Testing` | tests/* | `10.0.0` | MIT | FakeTimeProvider kiểm tra múi giờ VN/UTC (ADR-010) |
| `Microsoft.AspNetCore.Mvc.Testing` | tests/HQSCare.Api.IntegrationTests | `10.0.0` | MIT | Test host in-memory cho API Integration Tests |
| `Microsoft.VisualStudio.Threading.Analyzers` | Toàn solution | `17.13.2` | MIT | Cung cấp VSTHRD100 (`async void`) theo .editorconfig, `PrivateAssets="all"` |
| `Microsoft.CodeAnalysis.BannedApiAnalyzers` | src/* (ngoại trừ tests/*) | `5.6.0` | MIT | Cấm gọi DateTime.Now/UtcNow/Today, DateTimeOffset.Now/UtcNow trong code sản phẩm; bắt buộc inject TimeProvider (ADR-010, AGENTS.md), `PrivateAssets="all"` |

## Để sau khi có nhu cầu rõ

| Package / lựa chọn | Điều kiện | Version / TFM / license | Nguồn cần kiểm tra |
| --- | --- | --- | --- |
| Microsoft.AspNetCore.Mvc.Testing | Khi scaffold Api.IntegrationTests | Chưa xác minh; dòng 10.x dự kiến | [NuGet](https://www.nuget.org/packages/Microsoft.AspNetCore.Mvc.Testing) |
| Testcontainers.MsSql | Khi chọn DB test qua container; cần môi trường chạy container | Chưa xác minh | [NuGet](https://www.nuget.org/packages/Testcontainers.MsSql) |
| coverlet.collector | Nếu chọn collector tương thích runner để đo coverage | Chưa xác minh | [NuGet](https://www.nuget.org/packages/coverlet.collector) |
| Microsoft.AspNetCore.Authentication.JwtBearer | Khi có SPEC auth duyệt; không triển khai nghiệp vụ auth ở đợt tài liệu | Chưa xác minh; dòng 10.x dự kiến | [NuGet](https://www.nuget.org/packages/Microsoft.AspNetCore.Authentication.JwtBearer) |
## Điểm cần kiểm tra khi scaffold

- `Directory.Packages.props`: nạp đúng các package và version đã duyệt ở trên với `ManagePackageVersionsCentrally = true`.
- Các package analyzer/design/build-time (`Microsoft.EntityFrameworkCore.Design`, `Microsoft.Extensions.ApiDescription.Server`, `Microsoft.VisualStudio.Threading.Analyzers`) cần cấu hình `PrivateAssets="all"`.
- Chạy `dotnet restore` và `dotnet build` kiểm tra không có warning (`TreatWarningsAsErrors=true`).

## Kết luận

Danh mục thư viện và version cho HQSCare trên .NET 10 đã được thống nhất và duyệt đầy đủ.
Sẵn sàng bước vào **Bước 1 — Khung solution** theo [init-prompts.md](init-prompts.md).
