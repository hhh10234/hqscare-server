# HQSCare — Backend Server

HQSCare là hệ thống quản lý và giám sát chăm sóc cây trồng tại Hoa Quả Sơn. Dự án hướng tới mục tiêu cung cấp giải pháp chuyển đổi số cho công tác quản trị nông nghiệp và giám sát chăm sóc cây ăn quả, trong đó backend hiện tại cung cấp nền tảng cốt lõi về xác thực, quản lý tài khoản và người dùng (auth, account, users). Hệ thống được xây dựng theo kiến trúc Clean Architecture 4 tầng, áp dụng mô hình CQRS qua MediatR, lưu trữ và ánh xạ dữ liệu qua Entity Framework Core với Microsoft SQL Server, quản lý bộ nhớ đệm và trạng thái bảo mật thời gian thực qua Redis, và theo dõi qua Serilog. Frontend là ứng dụng độc lập (Angular 21) giao tiếp duy nhất qua giao thức REST API và tài liệu hợp đồng OpenAPI (`openapi.json`).

## Công nghệ sử dụng (Tech Stack)

- **Ngôn ngữ & Nền tảng:** .NET 10 (C# 14), ASP.NET Core
- **Kiến trúc:** Clean Architecture (Domain, Application, Infrastructure, Api), CQRS với MediatR
- **Cơ sở dữ liệu:** Microsoft SQL Server, Entity Framework Core 10
- **Bộ nhớ đệm & Bảo mật:** Redis (bắt buộc cho trạng thái khoá đăng nhập, thu hồi phiên và token)
- **Xác thực & Phân quyền:** JWT (HS256 đối xứng, phân quyền RBAC qua claims)
- **Ghi log:** Serilog (structured logging với Correlation/TraceId)
- **Kiểm thử:** NUnit, NetArchTest (Architecture Tests)
- **Tài liệu API:** Microsoft.AspNetCore.OpenApi (sinh hợp đồng `openapi.json`)

---

## Yêu cầu môi trường & Cài đặt

1. **.NET SDK 10:** Dùng SDK .NET 10 phù hợp với dự án. Repo hiện chưa có `global.json` để pin SDK; không tự nâng SDK hoặc package chỉ vì có bản mới. Nếu bổ sung pin sau này, dùng phiên bản theo `global.json` đã được duyệt.
2. **SQL Server cục bộ:**
   - Nhà phát triển tự cài đặt và kích hoạt SQL Server (Developer hoặc Express edition) trên máy cục bộ (`localhost`), hỗ trợ Windows Authentication (`Trusted_Connection=True`). Hệ thống không tự bật SQL Server hay Docker container.
   - Môi trường dev sử dụng cơ sở dữ liệu: `HQSCareDb`.
   - Môi trường test tích hợp sử dụng cơ sở dữ liệu riêng: `HQSCareDb_IntegrationTests`. Chú ý: Fixture kiểm thử tích hợp sẽ tự động XOÁ và migrate/tạo lại cơ sở dữ liệu này ở đầu mỗi phiên chạy test, toàn bộ dữ liệu trong DB này sẽ bị mất.
3. **Redis cục bộ (`localhost:6379`):**
   - **Bắt buộc cho mọi môi trường:** Nhà phát triển tự cài đặt và kích hoạt Redis cục bộ. Thiếu Redis, ứng dụng API sẽ dừng khởi động ngay lập tức và integration tests sẽ thất bại (xem chi tiết tại [ADR-018](.sdd/rfcs/ADR-018-trang-thai-bao-mat-redis-rate-limit-401.md)). Hệ thống không tự động khởi chạy Redis.
   - Xem hướng dẫn cài đặt và cấu hình Redis qua Docker Desktop hoặc WSL2 tại [docs/redis-setup.md](docs/redis-setup.md).

---

## Cấu hình User Secrets (môi trường Development)

Dự án áp dụng quy tắc bảo mật nghiêm ngặt: **tuyệt đối không lưu secret, mật khẩu hay khoá ký trong file mã nguồn**. Các giá trị cấu hình nhạy cảm trên máy phát triển cục bộ phải được lưu qua .NET User Secrets của project `src/Api`.

Mở PowerShell tại thư mục gốc của repository và thực hiện cấu hình:

### 1. Khoá ký JWT (`Jwt:Key`)
Khoá ký HS256 bắt buộc phải là chuỗi ngẫu nhiên tối thiểu 32 byte (256-bit) dạng base64. Sinh khoá ngẫu nhiên an toàn bằng Windows PowerShell 5.1 và lưu vào User Secrets:

```powershell
$bytes = New-Object byte[] 32
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
$jwtKey = [Convert]::ToBase64String($bytes)
dotnet user-secrets set "Jwt:Key" $jwtKey --project src/Api
```

### 2. Mật khẩu khởi tạo quản trị viên (`SeedAdmin:Password`)
Email quản trị viên dev (`admin@hqscare.com`) đã được cấu hình sẵn trong `src/Api/appsettings.Development.json`. Mật khẩu khởi tạo tài khoản Admin do nhà phát triển tự thiết lập an toàn qua User Secrets:

```powershell
dotnet user-secrets set "SeedAdmin:Password" "<YourStrongPasswordHere>" --project src/Api
```

> **Lưu ý quan trọng:**
> - Tài khoản Admin mặc định chỉ được tự động khởi tạo khi cấu hình hợp lệ và cơ sở dữ liệu chưa có tài khoản Admin nào.
> - Mật khẩu phải thoả mãn chính sách mật khẩu đăng ký của hệ thống: tối thiểu 8 ký tự, bao gồm ít nhất một chữ hoa (`[A-Z]`), một chữ thường (`[a-z]`), một chữ số (`[0-9]`), và một ký tự đặc biệt trong tập `!?*.@#$%^&+=`.
> - Nếu cấu hình `SeedAdmin:Password` không rỗng nhưng không thoả mãn chính sách mật khẩu nêu trên, ứng dụng sẽ dừng khởi động với ngoại lệ `InvalidOperationException`.
> - Nếu không cấu hình `SeedAdmin:Password` (hoặc để trống), ứng dụng vẫn khởi động bình thường nhưng sẽ bỏ qua tiến trình tạo tài khoản Admin và ghi log cảnh báo (`LogWarning`).
> - Việc cấu hình hoặc cập nhật `SeedAdmin:Password` trong User Secrets sau khi cơ sở dữ liệu đã khởi tạo tài khoản Admin sẽ **không** thay đổi mật khẩu của tài khoản Admin đã có trong DB. Không tự ý reset DB hay can thiệp tài khoản dev.

### 3. Cấu hình khác (tuỳ chọn)
- **AutoMapper Community License:** Nếu có license key, cấu hình qua `dotnet user-secrets set "AutoMapper:LicenseKey" "<Key>" --project src/Api`. Thiếu key thì ứng dụng vẫn hoạt động bình thường (chỉ xuất hiện cảnh báo license trong log khi khởi động).

---

## Lệnh thao tác cơ bản

Các lệnh dưới đây dành cho nhà phát triển thao tác thủ công. **Agent chỉ được thực thi trong phạm vi đã duyệt; mọi lệnh `dotnet` và kiểm chứng tạo evidence phải qua [run-evidence.ps1](.claude/tools/run-evidence.ps1), theo [AGENTS.md](AGENTS.md).** Không dùng ví dụ README để bỏ runner, tự chạy runtime hoặc can thiệp API đang phục vụ FE.

### Biên dịch hệ thống (Build)
```powershell
dotnet build
```
Hệ thống bật `TreatWarningsAsErrors=true`. Mọi cảnh báo trình biên dịch hoặc analyzer đều bị tính là lỗi.

### Chạy ứng dụng API
```powershell
dotnet run --project src/Api
```
Sau khi khởi động thành công ở môi trường Development, giao diện tài liệu Swagger UI khả dụng tại:
- `https://localhost:54021/swagger` hoặc `http://localhost:54022/swagger` (có chuyển hướng HTTPS tự động)

### Chạy kiểm thử tự động (Test)
```powershell
dotnet test
```
> **Lưu ý khi chạy kiểm thử:**
> - Bộ kiểm thử tích hợp (`HQSCare.Api.IntegrationTests`) yêu cầu SQL Server và Redis cục bộ phải đang hoạt động trước khi chạy (hệ thống không tự bật SQL Server, Redis hay Docker).
> - Khi bắt đầu chạy, fixture kiểm thử tích hợp sẽ tự động XOÁ (`EnsureDeletedAsync`) rồi migrate/tạo lại (`MigrateAsync`) cơ sở dữ liệu `HQSCareDb_IntegrationTests`, do đó toàn bộ dữ liệu trong cơ sở dữ liệu này sẽ bị mất.
> - **Tuyệt đối không chạy hai phiên kiểm thử tích hợp đồng thời** trên cùng một cơ sở dữ liệu để tránh xung đột và làm sai lệch kết quả.

---

## Quy trình làm việc và Quy chuẩn dự án

- **Nguồn sự thật kiến trúc:** Đọc [AGENTS.md](AGENTS.md) trước khi thực hiện bất kỳ thay đổi nào. Mọi quy tắc về ranh giới tầng, bảo mật actor, logging, và kiểm thử đều được định nghĩa tại đây.
- **Ngữ cảnh & Quyết định kiến trúc:** Xem [CLAUDE.md](CLAUDE.md) và các bản ghi kiến trúc đầy đủ tại thư mục [.sdd/rfcs/](.sdd/rfcs/).
- **Luật dự án:** Xem [CONSTITUTION.md](CONSTITUTION.md) (quy ước cam kết giữa 2 repository Backend và Frontend).
- **Quy tắc phát triển theo Spec (SDD/ADD):**
  - Mọi tính năng thuộc nhóm CORE (xác thực, phân quyền, dữ liệu nhạy cảm) phải có spec được duyệt tại `.sdd/specs/`.
  - Kế hoạch thực hiện task ghi tại `.sdd/plans/`.
  - Quy tắc chi tiết từng mảng kỹ thuật nằm tại thư mục `.rules/`.
- **Hợp đồng giao tiếp với Frontend:**
  - [src/Api/openapi.json](src/Api/openapi.json): Nguồn sự thật duy nhất về hợp đồng API giữa 2 repo, được tự động cập nhật khi build dự án `src/Api`.
  - [API-CHANGELOG.md](API-CHANGELOG.md): Bắt buộc ghi nhận mọi thay đổi về endpoint, query/body hoặc response shape tại file này để đội ngũ Frontend cập nhật.
