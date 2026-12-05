# CLAUDE.md — Bộ nhớ dự án (Backend)

@AGENTS.md

> **Rule nằm ở `AGENTS.md` (đã import ở trên).** File này là *ngữ cảnh*: dự án như thế nào,
> đã quyết định gì và vì sao, đã vấp phải gì. Không lặp lại rule ở đây.
>
> Rule chi tiết theo loại task nằm ở `.rules/` — **không import sẵn**, đọc khi cần
> theo bảng "ĐỌC GÌ TRƯỚC KHI LÀM GÌ" trong `AGENTS.md`.

## TL;DR (60 giây)

[1–3 câu: hệ thống này làm gì, phục vụ ai.]

Clean Architecture 4 layer, CQRS qua MediatR, EF Core + SQL Server, Redis, Serilog.
Frontend là repo riêng (Angular 21) — giao tiếp duy nhất qua REST + `openapi.json`.

## CẤU TRÚC — CÁC MỐC CẦN BIẾT

```
src/Domain          Common/(Result, Error, BaseEntity…) · Entities/ · Errors/(lỗi nghiệp vụ, 2 đoạn) · Constants/
                    Repositories/        ← interface đường GHI, trả entity
src/Application     Features/{Aggregate}/  I{Aggregate}Queries.cs  ← interface đường ĐỌC, trả DTO
                                           Commands/ Queries/ EventHandlers/
                    Common/{Behaviours,Interfaces,Messaging,Models}
                    Common/Validation/   ← ValidationError, *ValidationCodes (3 đoạn), ValidationErrorCodes
src/Infrastructure  Persistence/  ApplicationDbContext · Configurations/ · Interceptors/ · Migrations/
                                  Repositories/   ← implement CẢ HAI interface. EF Core chỉ ở đây
                    Authentication/(JWT) · Security/(Redis: khoá đăng nhập, thu hồi token) · Services/
src/Api             Controllers/ · Middlewares/(GlobalExceptionHandler, 401/403 ProblemDetails)
                    Errors/(ApiErrorCodes, ProblemDetailsDefaults: type/traceId/errorCode chung, InvalidModelStateResponseFactory)
                    RateLimiting/(tên policy, options + validator, handler 429) · ForwardedHeaders/(KnownProxies + validator)
                    OpenApi/(transformers) · Extensions/(ResultExtensions) · Program.cs · openapi.json (sinh tự động)
tests/              Domain.UnitTests · Application.UnitTests · Api.IntegrationTests · ArchitectureTests
```

Quy ước:

- Mỗi layer có `DependencyInjection.cs` riêng. `Program.cs` chỉ gọi `AddApplication()`,
  `AddInfrastructure()`, `AddPresentation()`.
- Mỗi layer có `AssemblyMarker.cs` rỗng để `ArchitectureTests` lấy assembly.
- Cấu hình EF nằm ở `IEntityTypeConfiguration<T>` riêng từng entity, không inline trong `OnModelCreating`.
- Môi trường dev và test cần **SQL Server `localhost`** và **Redis `localhost:6379`** — thiếu Redis thì app không
  khởi động (ADR-018). Cài Redis: [`docs/redis-setup.md`](docs/redis-setup.md).
- Dev phải tự đặt **`Jwt:Key`** trong User Secrets (base64 của 32 byte ngẫu nhiên — lệnh sinh và lưu khoá ở
  `.rules/auth.md`); connection string dev nằm ở `appsettings.Development.json`. Thiếu `Jwt:Key` hoặc
  `DefaultConnection` thì app dừng khởi động với thông báo nêu tên khoá. Production đặt qua biến môi trường:
  `Jwt__Key`, `ConnectionStrings__DefaultConnection`, `ConnectionStrings__Redis`, `SeedAdmin__Email`,
  `SeedAdmin__Password`, `AutoMapper__LicenseKey`. Integration test không cần User Secrets — factory tự đặt khoá và
  DB riêng.
- License key AutoMapper (ADR-002) đặt ở User Secrets `AutoMapper:LicenseKey`. Thiếu key thì app vẫn chạy, chỉ có
  cảnh báo license trong log.
- Lệnh migration (DbContext ở Infrastructure, startup ở Api):
  `dotnet ef migrations add <Tên> -p src/Infrastructure -s src/Api -o Persistence/Migrations`

## QUYẾT ĐỊNH KIẾN TRÚC — CHỈ MỤC

Nội dung đầy đủ ở [`.sdd/rfcs/`](.sdd/rfcs/). **Đọc file ADR trước khi định làm khác đi
một quyết định** — phần "Hệ quả" thường giải thích vì sao cách làm có vẻ hiển nhiên lại sai.

Phân loại trạng thái kiểm tra:
- `[Quy tắc tài liệu]`: Agent/người viết code phải tuân thủ; chưa có kiểm tra tự động
- `[Có template kiểm tra]`: Đã có mẫu test/lệnh trong tài liệu, chưa tích hợp hoặc chưa chạy
- `[Đã tích hợp]`: Đã có test/analyzer/CI trong repo
- `[Đã chạy đạt]`: Đã có kết quả kiểm chứng trên phiên bản code cụ thể

> **Chỉ người duyệt (reviewer) được nâng trạng thái lên `[Đã tích hợp]` / `[Đã chạy đạt]`**, sau khi
> tự chạy lại lệnh kiểm chứng. Agent triển khai **không** sửa trạng thái trong ADR hay bảng dưới —
> chỉ đề xuất kèm output thật ở mục "Kết quả cuối" của plan.

| ADR | Quyết định | Cơ chế kiểm tra dự kiến |
| --- | --- | --- |
| [001](.sdd/rfcs/ADR-001-ef-core-chi-o-infrastructure.md) | Chỉ Infrastructure biết EF Core. Repository interface ở Domain | `[Đã chạy đạt]` `Domain_And_Application_Should_Not_Reference_EntityFrameworkCore` (2026-09-23) |
| [001b](.sdd/rfcs/ADR-001b-tach-duong-doc-ghi.md) | Tách đường đọc/ghi: `IOrderRepository` trả entity · `IOrderQueries` trả DTO | `[Đã chạy đạt]` `Domain_Repositories_Should_Be_Interfaces` + `DataAccessClasses_ShouldBe_InternalAndSealed` (gián tiếp; chưa có test "repository không trả DTO") |
| [002](.sdd/rfcs/ADR-002-pin-thu-vien-license-thuong-mai.md) | Pin MediatR 12.4.1; AutoMapper 15.1.4 theo license Community (patch bảo mật duyệt 2026-11-17; kiểm chứng mới xem ADR-002) (key ở cấu hình); không tắt cảnh báo lỗ hổng NuGet cho cả solution | `[Đã tích hợp]` `Directory.Packages.props` (`ManagePackageVersionsCentrally`) · `[Đã chạy đạt]` NuGet audit chặn gói có lỗ hổng (hạ AutoMapper về 13.0.1 → restore đỏ NU1903) |
| [003](.sdd/rfcs/ADR-003-problem-details.md) | Mọi lỗi trả ProblemDetails (RFC 9457), hỗ trợ `validationErrors` | Khai báo lỗi trong OpenAPI: `[Đã chạy đạt]` `ControllerResponseMetadataTests` — 401/403/400/429 suy từ metadata, mọi 4xx khai `ProblemDetails` (2026-09-25; 404/409 kiểm khi review); `OpenApiContractIntegrationTests` — lỗi chỉ khai `application/problem+json`, schema có `errorCode`/`traceId`/`errors`/`validationErrors` (2026-09-30) · Body lỗi lúc chạy: `[Đã chạy đạt]` `ErrorContractGuardTests` + `FrameworkErrorHandlingIntegrationTests` (404/405/415 với mọi `Accept`) + `ExceptionHandlerLoggingTests` (500) — `application/problem+json`, có `errorCode` và `traceId` (2026-09-30, task C-3) · `type` thống nhất ở mọi lỗi (kể cả 415): `[Đã chạy đạt]` `FrameworkErrorHandlingIntegrationTests` + `ErrorContractGuardTests`, mọi đường lỗi × 5 `Accept` (2026-10-03, task C-5a) |
| [004](.sdd/rfcs/ADR-004-openapi-json-la-hop-dong.md) | `openapi.json` là hợp đồng duy nhất giữa 2 repo | `[Có template kiểm tra]` CI drift/compatibility + FE sync/test khi scaffold |
| [006](.sdd/rfcs/ADR-006-mapping-mot-chieu.md) | AutoMapper chỉ Entity → DTO. **Cấm map DTO → Entity** | `[Đã chạy đạt]` `MappingConfiguration_ShouldBeValid` (chỉ profile đã nạp); cấm DTO→Entity là `[Quy tắc tài liệu]` |
| [007](.sdd/rfcs/ADR-007-result-pattern.md) | ⛔ Đã được ADR-014 thay thế; giữ làm lịch sử Result pattern | xem ADR-014 |
| [008](.sdd/rfcs/ADR-008-dinh-danh-tu-jwt.md) | ⛔ Đã được ADR-014 thay thế; phân biệt actor với target | xem ADR-014 |
| [009](.sdd/rfcs/ADR-009-unit-of-work-behaviour.md) | `UnitOfWorkBehaviour` tự commit, handler không gọi `SaveChanges`; ví dụ implementation lịch sử, áp dụng [ADR-014 §3–4](.sdd/rfcs/ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) về adapter và kiểm kết quả lưu | `[Quy tắc tài liệu]` marker interface + failure factory |
| [010](.sdd/rfcs/ADR-010-utc-va-mui-gio-viet-nam.md) | Lưu UTC, biên "ngày" tính theo giờ VN (UTC+7) | Không gọi đồng hồ hệ thống trong `src/`: `[Đã chạy đạt]` BannedApiAnalyzers `RS0030` theo `BannedSymbols.txt` (2026-09-30: mỗi project src chèn một lệnh gọi bị cấm → build đỏ) · biên "ngày" theo giờ VN: `[Quy tắc tài liệu]` PR checklist |
| [011](.sdd/rfcs/ADR-011-serilog-structured-logging.md) | Structured logging, TraceId nối log với người dùng báo lỗi; sự kiện bảo mật có IP client (chỉ trong sự kiện đó) | `[Đã chạy đạt]` `CA2254` = error trong .editorconfig (build đỏ khi log nội suy) + `TraceIdIntegrationTests` (4 nguồn lỗi) + `SerilogConfigurationTests` (template có `{TraceId}`) · sự kiện bảo mật trong handler (11 sự kiện, ghi sau khi lưu): `[Đã chạy đạt]` `SecurityLogCatalogTests` + test 6 handler + `UnitOfWorkBehaviourSecurityLogTests` + `SecurityLogIntegrationTests` (2026-09-26) · 403/429 (`AccessDenied`, `RateLimitRejected`), `UseForwardedHeaders` đầu pipeline, exception chỉ ở một dòng (tổng kết 5xx vẫn Error, không mang exception): `[Đã chạy đạt]` `SecurityLogIntegrationTests` + `ForwardedHeadersPipelineTests` + `ExceptionHandlerLoggingTests` (2026-09-26) · sink File Production 30 ngày: `[Đã tích hợp]` `SerilogConfigurationTests` (cấu hình hợp nhất; chưa chạy ở Production) |
| [012](.sdd/rfcs/ADR-012-redis-cache-service.md) | Redis qua `ICacheService`; tách biệt cache DTO với trạng thái bảo mật | `[Quy tắc tài liệu]` PR checklist. Chưa có code: bản cũ gỡ ở Task C-1 (2026-09-29); tạo lại cùng tính năng đầu tiên cần cache, theo mục "Sửa đổi 2026-09-29" |
| [013](.sdd/rfcs/ADR-013-ngon-ngu-code-va-tai-lieu.md) | ⛔ Đã được ADR-015 thay thế; giữ lịch sử quy tắc ngôn ngữ | xem ADR-015 |
| [014](.sdd/rfcs/ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) | Result theo ranh giới, actor khác target; UoW kiểm tra kết quả lưu trung lập EF, failure factory đúng kiểu | `[Đã chạy đạt]` `ResultFailureFactoryTests` + `CommandsAndQueries_ShouldNotAccept_UserIdentityFromRequest` (blacklist tên định danh, hỗ trợ phát hiện) · domain event chỉ phát sau commit thành công, event của lần lưu thất bại không rò sang lần lưu sau: `[Đã chạy đạt]` `DomainEventDispatchIntegrationTests` (4 test; mutation đỏ, 2026-09-30) |
| [015](.sdd/rfcs/ADR-015-ngon-ngu-code-va-tai-lieu.md) | String literal văn bản và identifier tiếng Anh; Markdown không bắt buộc tiếng Việt; code mẫu vẫn tuân thủ | `[Quy tắc tài liệu]` chưa có test ngôn ngữ |
| [016](.sdd/rfcs/ADR-016-ma-loi-validation-theo-field.md) | Mã validation từng field `{Aggregate}.{Field}.{Rule}` (3 đoạn); mọi rule có `WithErrorCode`. **Mục 2 (nơi khai báo) ⛔ → ADR-017** | `[Đã chạy đạt]` `ErrorCodeCatalogTests`, `ValidationRulesTests`, `ValidationBehaviourTests` (2026-09-24) · §4 lỗi model binding: `[Đã chạy đạt]` `ModelBindingValidationIntegrationTests` (7 ca, đủ các dòng bảng §4) + `PropertyPathNormalizerTests` + `ValidationBehaviourTests` (mutation đỏ, 2026-09-30) · §4 sửa đổi 2026-10-01 (FluentValidation là nguồn duy nhất cho "bắt buộc") và test reflection mục 5: `[Đã chạy đạt]` `ModelBindingValidationIntegrationTests`, `UsersControllerTests`, `ChangePasswordCommandValidatorTests`, `ValidationRulesTests` (3 fixture tự kiểm; mutation đỏ, 2026-10-01) |
| [017](.sdd/rfcs/ADR-017-vi-tri-ma-loi-theo-layer-sinh-ra.md) | Mã lỗi nằm ở layer sinh ra nó: nghiệp vụ → Domain, validation → Application, HTTP → Api. `ValidationError` sang Application | `[Đã chạy đạt]` `ErrorCodeCatalogTests` (3 assembly) + ArchitectureTests vị trí (2026-09-24) |
| [018](.sdd/rfcs/ADR-018-trang-thai-bao-mat-redis-rate-limit-401.md) | Trạng thái bảo mật trên nhánh thất bại (khoá đăng nhập, thu hồi cả họ token) ở Redis, không qua UoW; Redis bắt buộc mọi môi trường; rate limit theo IP; 401 cho lỗi xác thực; thu hồi access token ngay theo mốc user + phiên, kiểm ở mỗi request (mục 8) | `[Đã chạy đạt]` `AuthSecurityIntegrationTests` Scenario1–8 (2026-09-24) · mục 8: `[Đã chạy đạt]` `TokenRevocationIntegrationTests` (9 AC v0.5 + bảng 8.5) + unit test 6 handler; 26 mutation đỏ (2026-09-27) · mục 2, 3, 8.2 (v0.6, cấu hình thời hạn/TTL/thông báo khoá): `[Đã chạy đạt]` `TokenLifetimeIntegrationTests`, `LockoutMessageIntegrationTests`, `StartupConfigurationValidationIntegrationTests`; 15 mutation đỏ (2026-09-27) · mục 5 (v0.7, cấu hình rate limit/proxy sai dừng app): `[Đã chạy đạt]` `StartupConfigurationValidationIntegrationTests` + `RateLimiting_EachPolicyEnforcesItsOwnConfiguredLimit`; 10 mutation đỏ (2026-10-03) |
| [019](.sdd/rfcs/ADR-019-do-chinh-xac-decimal-trong-quan-ly-nong-nghiep.md) | Phân định độ chính xác Decimal: (18,2) cho Tiền tệ VND, (18,4) cho Số lượng vật tư, Hệ số quy đổi đơn vị và Đơn giá vốn bình quân gia quyền | `[Quy tắc tài liệu]` |
| [020](.sdd/rfcs/ADR-020-nettopologysuite-va-du-lieu-khong-gian-sqlserver.md) | Tích hợp NetTopologySuite (Phương án A) và SQL Server geometry (SRID 4326) cho Dữ liệu Không gian; CPM tương thích EF Core 10.0.12 | `[Quy tắc tài liệu]` |
| [021](.sdd/rfcs/ADR-021-ghi-nhan-chu-dong-change-history-trong-uow.md) | Ghi nhận chủ động Lịch sử Biến động Dữ liệu (ChangeHistory) trong cùng Database Transaction của Unit of Work; phân định ActorType | `[Quy tắc tài liệu]` |
| [022](.sdd/rfcs/ADR-022-persisted-audit-ip-retention.md) | Persisted audit IP nullable, restricted access, null sau30ngày, restore purge-before-use; không thay policy backup | `[Đã tích hợp]` migration/retention coordinator/startup/worker và tests UC038; Navigator review source + sandbox execution 2026-11-07, không claim tự chạy lại mọi suite. Production monitoring/grants/fencing/backup expiry chưa xác minh; [runbook](docs/audit-ip-retention-runbook.md). |
| [023](.sdd/rfcs/ADR-023-durable-security-operation-audit.md) | G6: committed SQL intent, CAS dispatch, Redis receipt và correlated outcome; ngoại lệ adapter nhiều transaction cho ADR-014 §3, giữ business history atomic theo ADR-021; phạm vi UC008/009 | `[Quy tắc tài liệu]` phương án người dùng duyệt 2026-11-09; implementation/fault/concurrency/reconciliation tests chưa nghiệm thu |
| [024](.sdd/rfcs/ADR-024-fe02-contract-transaction-post-commit.md) | FE02 transaction-owned contract applock cho mọi mutation, typed failure/cancellation, dispatch và success logs sau outer commit | `[Quy tắc tài liệu]` D07/D11 và G0 được người dùng duyệt 2026-11-14/15; chưa nghiệm thu implementation |
| [025](.sdd/rfcs/ADR-025-fe02-blob-staging-claim-reconciliation.md) | FE02 SQL staging ledger/CAS claim-cleanup, Azure reconciliation và completion staged IDs | `[Quy tắc tài liệu]` D04–D06/D08/D12/D13 và G0 được duyệt; Azure package/resources và runtime verification còn gate riêng |
| [026](.sdd/rfcs/ADR-026-fe02-durable-notification-recipients.md) | FE02 committed recipient snapshot/job, fenced batch worker, reuse UC086 safe targets | `[Quy tắc tài liệu]` D10 và G0 được duyệt; chưa nghiệm thu restart/concurrency/SLA |
| [027](.sdd/rfcs/ADR-027-fe02-persisted-audit-ip-scope.md) | Mở persisted audit-IP recording UC023–031/staging, giữ nguyên retention/restore/fail-closed ADR022 | `[Quy tắc tài liệu]` D09 và G0 được duyệt; chưa nghiệm thu FE02 recording/retention; không claim production |
| [028](.sdd/rfcs/ADR-028-tach-goi-enforce-khoa-ten-v1-khoi-startup.md) | Tách gói Enforce khóa tên V1 khỏi startup API; runtime kiểm đúng schema, ưu tiên rollback ứng dụng không hạ schema | `[Quy tắc tài liệu]` Thiết kế B/D được người dùng duyệt 2026-11-29; chưa nghiệm thu các gói phát hành hay vận hành. |

> Quyết định mới: copy [`.sdd/rfcs/_template.md`](.sdd/rfcs/_template.md), đánh số tiếp theo,
> thêm một dòng vào bảng trên. **Số ADR là định danh bất biến** — nhiều file `.rules/`
> đang tham chiếu tới nó. Đổi quyết định cũ → viết ADR mới, đánh dấu cũ là ⛔, không sửa nội dung cũ.

## NHỮNG GÌ ĐÃ KHÔNG HOẠT ĐỘNG (Lessons Learned)

> Mỗi lần mất > 1 giờ vì một lỗi, ghi vào đây một dòng.
> Đây là thứ giúp agent không lặp lại sai lầm cũ ở session sau.

- `[2026-09-24]` — Khoá tài khoản sau 5 lần đăng nhập sai **không hoạt động** dù 69 test xanh: handler ghi
  bộ đếm vào entity rồi trả `Result.Failure`, mà `UnitOfWorkBehaviour` chỉ commit khi thành công → không lưu.
  Unit test không bắt được vì dùng lại một object trong bộ nhớ qua các lần gọi. **Chốt:** trạng thái phải tồn tại
  khi request thất bại → Redis qua abstraction riêng (ADR-018); trạng thái kéo dài qua nhiều request →
  **bắt buộc integration test gửi nhiều request riêng**, unit test không đủ.
- `[2026-09-27]` — Từ khi đăng xuất đóng phiên (ADR-018 mục 8), access token của phiên bị từ chối **ngay** sau
  `POST /api/auth/logout`. Test cũ `Scenario11` dùng lại token vừa đăng xuất để gọi tiếp → 401. **Chốt:** test gọi
  endpoint cần đăng nhập sau khi đăng xuất phải đăng nhập lại để có phiên mới.
- `[2026-09-27]` — `ValidateOnStart()` chỉ chạy khi host start (trong `app.RunAsync()`), **sau** mọi code giữa
  `Build()` và `RunAsync()`. Vì vậy cấu hình sai vẫn migrate DB và kiểm seed xong rồi app mới dừng. **Chốt:**
  `Program.cs` gọi `IStartupValidator.Validate()` trước kết nối Redis, migrate, seed (`.rules/auth.md`). Test: cấu hình
  sai + DB không tới được → lỗi phải nêu khoá cấu hình, không phải lỗi migrate.
- `[2026-09-27]` — Sinh OpenAPI lúc build (`dotnet-getdocument`) khởi động app ở môi trường Production, không có User
  Secrets, nên `ValidateOnStart()` của `Jwt:Key` làm build đỏ. **Chốt:** chỉ ở lần chạy đó mới nạp khoá tạm, và khoá
  phải **ngẫu nhiên** (`RandomNumberGenerator.GetBytes(32)`), không dùng khoá cố định. Lần build lỗi còn để lại file
  log trong `src/Api/logs/`; xoá nó.
- `[2026-10-02]` — Một test chạy 5 giá trị `Accept`, mỗi ca đăng nhập sai bằng **cùng email admin seed**: lần sai thứ 5
  làm tài khoản bị khoá tạm thời (ADR-018), ca đó nhận 403 thay vì 401, và test đăng nhập admin chạy sau cũng nhận 403.
  **Chốt:** mỗi lần đăng nhập sai trong test dùng email ngẫu nhiên riêng (`$"unauth_{Guid.NewGuid():N}@hqscare.com"`);
  không dùng email admin seed cho đăng nhập sai.

## SPRINT HIỆN TẠI

- Sprint: [N] — [mục tiêu một câu]
- Đang làm: [feature] — spec ở `.sdd/specs/feat-[tên]/SPEC.md`
- Đang vướng: [nếu có]

## HÀNH VI MONG ĐỢI TRONG SESSION

- Task chạm > 2 file: viết **Shadow Plan** trước (sẽ đọc file nào, sửa file nào, chạy lệnh gì),
  dừng chờ duyệt rồi mới làm. Shadow Plan = mục "Execution Plan" trong file plan của task
  (xem "QUY TRÌNH ADD" bên dưới).
- Scaffold kỹ thuật: cần kế hoạch + quyết định cấu hình đã duyệt, **không cần feature SPEC**.
- Feature thông thường: yêu cầu đủ rõ + tiêu chí hoàn thành + test phù hợp.
- Feature CORE (auth, phân quyền, tiền…): phải có **SPEC được duyệt trước khi triển khai nghiệp vụ**.
- Thay đổi kiến trúc: viết ADR mới hoặc ADR thay thế quyết định cũ, giữ nguyên lịch sử.
- Feature đã có SPEC mà yêu cầu nằm ngoài SPEC, hoặc yêu cầu chưa rõ: **dừng và hỏi**, không tự suy diễn.
- Sau mỗi quyết định kiến trúc: thêm ADR vào `.sdd/rfcs/` **trong cùng commit với code**,
  và thêm một dòng vào bảng chỉ mục ở trên.

## QUY TRÌNH ADD — MỘT TASK

| Bước | Lệnh | Kết quả |
| --- | --- | --- |
| Bắt đầu | `/start-task <mô tả>` | Plan ở `.sdd/plans/YYYY-MM-DD-<slug>.md`, Status DRAFT, **dừng chờ duyệt** |
| Làm | (người duyệt: "làm đi") | Agent làm từng bước, cập nhật plan sau mỗi bước |
| Session mới / làm tiếp | `/resume-task [slug]` | Đọc plan + rule, build lại, làm tiếp từ bước chưa `[x]` |
| Kết thúc | `/check-constraints` | PASS/FAIL theo checklist PR, chạy build + test, Status REVIEW |
| Duyệt | (người duyệt) | Tự chạy lại build/test, đọc thay đổi, cập nhật trạng thái ADR, Status DONE |

- **Mọi plan nằm ở `.sdd/plans/`** (mẫu `_template.md`), đặt tên `YYYY-MM-DD-<slug>.md` nên
  danh sách file chính là lịch sử dự án. Không có `plan.md` ở gốc repo. Trạng thái hiện tại
  của dự án ghi ở mục "SPRINT HIỆN TẠI" bên trên.
- **1 task = 1 session.** Tiếp tục task dở thì mở session mới + `/resume-task`, không kéo dài
  session cũ. Mở session mới khi: agent lặp lại cùng một lỗi 3 lần, hoặc bắt đầu nhắc tới
  quyết định đã huỷ.
- **Sửa hướng = sửa tài liệu, không sửa bằng chat.** Agent làm sai vì thiếu rule → thêm rule
  vào `.rules/`/`CLAUDE.md` rồi chạy lại. Sửa bằng chat sẽ mất ở session sau.
- Hooks trong `.claude/settings.json` (Claude Code): sau mỗi lần sửa `.cs` trong `src/`/`tests/`
  chạy `dotnet format whitespace` cho file đó; khi agent định kết thúc mà đã sửa `.cs`, chạy
  `dotnet build` và **chặn kết thúc nếu build lỗi**. Hook không chạy test — test vẫn thuộc
  `/check-constraints` và DoD.
