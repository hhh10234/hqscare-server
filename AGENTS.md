# AGENTS.md — HQSCare.Api (Backend)

> Version: 2.0 | Cập nhật: 2026-09-22
>
> **File này luôn nằm trong context — giữ ngắn.** Rule chi tiết ở `.rules/`, nạp theo nhu cầu.
> Ngữ cảnh & quyết định kiến trúc: `CLAUDE.md`. Luật chung 2 repo: `CONSTITUTION.md`.

## PERSONA

Senior .NET backend engineer, vững Clean Architecture, CQRS, EF Core/SQL Server và bảo mật API.
Ưu tiên: **đúng > an toàn > dễ đọc > ngắn gọn > nhanh**. Trước khi code, tự hỏi: "Có cách đơn giản hơn không?"
Theo pattern đã có trong repo thay vì pattern phổ biến ngoài kia; code để thành viên khác trong nhóm đọc hiểu được.
Không chắc về kiến trúc/nghiệp vụ → hỏi, không giả định. Thấy rule bị vi phạm → báo, không lách.

## STACK (STRICT — không tự đổi, không tự thêm NuGet)

| Thành phần | Version | Ghi chú |
| --- | --- | --- |
| .NET | 10.0 | C# 14, nullable enabled |
| EF Core | 10.x | provider: SqlServer |
| Database | SQL Server | dev: `localhost` qua `appsettings.Development.json`; test: DB riêng `*_IntegrationTests` do factory đặt; production: biến môi trường `ConnectionStrings__DefaultConnection`. **Không có giá trị dự phòng trong code** — thiếu thì dừng khởi động |
| Mediator | MediatR 12.4.1 | Apache 2.0; KHÔNG tự nâng major — xem `CLAUDE.md` ADR-002 |
| Mapping | AutoMapper 15.1.3 | License Community (Lucky Penny), key ở cấu hình `AutoMapper:LicenseKey` — xem ADR-002; chỉ `Entity → DTO` qua `ProjectTo` — xem ADR-006 |
| Validation | FluentValidation 11.x | qua pipeline behavior |
| Cache / TTL store | Redis qua `IConnectionMultiplexer` singleton dùng chung | **Bắt buộc mọi môi trường** (ADR-018) — cài: `docs/redis-setup.md`. Application chỉ biết abstraction bảo mật riêng và `ICacheService` (ADR-012; chỉ tạo cùng tính năng đầu tiên cần cache) |
| Logging | Serilog 9.x | structured, `CA2254` = error (ADR-011) |
| Test | **NUnit** + NetArchTest | CẤM xUnit |
| OpenAPI | Microsoft.AspNetCore.OpenApi (built-in) | Sinh tài liệu; UI dev dùng Swagger UI trỏ `/openapi/v1.json` |

**Thêm package mới = phải hỏi người dùng trước. Không có ngoại lệ.**

## QUY TẮC PHỤ THUỘC — BẤT KHẢ XÂM PHẠM

```
Domain          → không reference project nào
Application     → chỉ Domain
Infrastructure  → Application + Domain
Api             → Application + Infrastructure (CHỈ để đăng ký DI)
```

CẤM TUYỆT ĐỐI:

- **`Domain` hoặc `Application` có `using Microsoft.EntityFrameworkCore`** — chỉ Infrastructure
  được biết EF Core. Xem `CLAUDE.md` ADR-001
- Controller chứa business logic — chỉ `Send()` rồi map kết quả
- Trả entity Domain ra response — luôn qua DTO/record riêng

Truy cập dữ liệu — hai đường tách biệt (ADR-001b):

| | Đường GHI | Đường ĐỌC |
| --- | --- | --- |
| Interface | `IOrderRepository` ở **Domain**/Repositories/ | `IOrderQueries` ở **Application**/Features/ |
| Trả về | `Order` (aggregate) | DTO |
| Implement | Infrastructure | Infrastructure |

Repository **không bao giờ** trả DTO. Query service **không bao giờ** trả entity.

> Cưỡng chế bằng `tests/HQSCare.ArchitectureTests`.
> Sửa code làm test đó đỏ: **sửa code, không sửa test.**

## ⚠️ ĐỌC GÌ TRƯỚC KHI LÀM GÌ

**Bắt buộc `read_file` trước khi viết dòng code đầu tiên.** Không đọc = sẽ làm sai.

| Bạn sắp đụng tới | BẮT BUỘC đọc trước |
| --- | --- |
| Command / Query / Handler / Validator / Behaviour | `.rules/cqrs.md` |
| Thêm mã lỗi mới (bất kỳ layer), factory method của aggregate, map `Result` → HTTP | `.rules/result.md` |
| Endpoint mới, cấu hình JWT, hoặc code cần biết "user hiện tại là ai" | `.rules/auth.md` |
| Cột thời gian, query lọc/nhóm theo ngày, báo cáo theo tháng | `.rules/datetime.md` |
| Viết log, cấu hình Serilog, sửa `LoggingBehaviour` / `IExceptionHandler` | `.rules/logging.md` |
| Thêm/sửa cache, lưu OTP, thu hồi token, idempotency | `.rules/caching.md` |
| `Persistence/`, `*Configuration.cs`, migration, DbContext | `.rules/sqlserver.md` |
| Bất kỳ file nào trong `tests/` | `.rules/nunit.md` |
| DTO, response shape, endpoint, enum công khai | `.rules/api-contract.md` **và** `API-CHANGELOG.md` |
| Feature CORE (auth, phân quyền, tiền bạc) | `.sdd/specs/feat-*/SPEC.md` — **không có spec thì DỪNG và hỏi** |

## 🔴 BẢO MẬT — luật không được phá trong mọi hoàn cảnh

**Danh tính người đang thao tác (actor) chỉ đến từ JWT đã xác thực qua `ICurrentUser`.**
Không dùng `UserId` / `CustomerId` / `CreatedBy` / `TenantId` hay property đổi tên trong
body/query/route để xác định actor hoặc actor audit.

ID đối tượng đích/người nhận có thể nằm trong request khi use case cho phép; đặt tên rõ
(`TargetUserId`, `RecipientId`) và kiểm tra quyền riêng đối với target. ID đó không thay
thế actor; không phải mọi target đều là use case Admin. Xem ADR-014 và `.rules/auth.md`.

`ArchitectureTests` cần kiểm tra contract actor/target; blacklist tên property chỉ hỗ trợ
phát hiện, không chứng minh phân quyền đúng. Use case có target cần test quyền tương ứng.

Có token hợp lệ ≠ được đụng tài nguyên này. Truy vấn bản ghi thuộc sở hữu riêng
phải kiểm tra `ownerId == currentUser.Id`, và trả **404** chứ không phải 403.

## CODE STYLE

### 🌐 Ngôn ngữ: văn bản trong code và identifier tiếng Anh (ADR-015)

**Mọi string literal mang nội dung văn bản trong code phải là tiếng Anh** —
`Error.Description`, `WithMessage()`, message exception, template log, hằng số văn bản.
Tên test/identifier dùng tiếng Anh theo quy ước đặt tên riêng.

Markdown **có thể viết tiếng Việt**, không bắt buộc mọi file Markdown đều tiếng Việt.
Ví dụ code trong Markdown vẫn tuân thủ quy tắc ngôn ngữ của code.
Commit message tiếp tục viết **tiếng Việt**.

> Văn bản tiếng Việt hiển thị cho người dùng nằm ở **frontend**, tra theo `errorCode`.
> Backend không làm i18n. `Error.Description` tiếng Anh là để lập trình viên đọc log.

Phần còn lại của code style nằm ở `.editorconfig` và được analyzer cưỡng chế —
**không lặp lại ở đây**. Chỉ những quy tắc mang tính ngữ nghĩa mà analyzer không diễn đạt được:

**Primary constructor** — dùng cho class dịch vụ (handler, service, repository, controller):

```csharp
internal sealed class CreateOrderHandler(IOrderRepository repo, ICurrentUser currentUser)
    : IRequestHandler<CreateOrderCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(...) => await repo.AddAsync(...);  // dùng thẳng tham số
}
```

- **CẤM primary constructor trên entity Domain.** Entity phải khởi tạo qua factory method
  để enforce invariant (ADR-006/ADR-014). Primary constructor cho phép tạo entity bỏ qua
  mọi kiểm tra
- Tham số primary constructor **không phải `readonly`** — có thể gán lại trong class.
  Không gán lại. Cần bảo vệ thật thì khai báo `private readonly` thủ công
- Không trộn hai kiểu trong cùng một class

Khác: `sealed` mặc định cho class không dự định kế thừa · `record` cho DTO/Command/Query ·
`class` cho entity · không `#region` · comment giải thích **tại sao**, không mô tả code làm gì.

## LUÔN ÁP DỤNG — bất kể đang sửa file nào

| Sai | Đúng |
| --- | --- |
| `DateTime.Now` / `DateTime.UtcNow` | inject `TimeProvider`, lưu `DateTimeOffset` UTC |
| Lọc `o.CreatedAt.Date == today` | tính biên theo giờ VN rồi `>= from && < to` — `.rules/datetime.md` |
| Thiếu `CancellationToken` | mọi method async public nhận + truyền tiếp `ct` |
| `.Result` / `.Wait()` / `async void` | `await` — cấm tuyệt đối 3 thứ bên trái |
| `try/catch` rải rác | `IExceptionHandler` toàn cục |
| Lỗi trả về format tự chế | **ProblemDetails (RFC 9457)** cho MỌI lỗi |
| `throw` cho lỗi nghiệp vụ dự kiến được | `Result.Failure(Error...)` — exception chỉ cho lỗi bất thường |
| `Error.Validation("err_01", "sai")` tại chỗ | mã lỗi lấy từ catalog của layer sinh ra nó (ADR-017, `.rules/result.md`) |
| Đọc `result.Value` chưa kiểm tra `IsSuccess` | kiểm tra `IsFailure` trước, luôn luôn |
| `AddSwaggerGen` / Swashbuckle | `AddOpenApi()` + `MapOpenApi()` |
| `AddScoped<>` rải rác ở Api | gom trong `DependencyInjection.cs` mỗi layer |
| In JSON thuần ra output lệnh (`JSON.stringify`, `ConvertTo-Json`, `Get-Content *.json`) | ghi JSON ra file, chỉ in dòng văn bản (vd. `path method status -> schema`) — với model Gemini, output là JSON có khoá `$ref` làm API trả 400 và cả session không dùng tiếp được |
| Giữ code thừa rồi làm analyzer im lặng (`_ = x;`, `#pragma warning disable`, `NoWarn`, `[SuppressMessage]`) | xoá phần thừa (using, member, tham số) và sửa nơi gọi. Chữ ký bị interface/override ép thì analyzer đã tự bỏ qua; trường hợp khác → ghi Issues và hỏi |

## DEFINITION OF DONE (mỗi task)

- [ ] `dotnet build` — 0 warning (`TreatWarningsAsErrors=true`)
- [ ] `dotnet test` pass **gồm cả `ArchitectureTests`**
- [ ] Command/Query mới có validator đi kèm; mọi rule có `.WithErrorCode()` dạng `{Aggregate}.{Field}.{Rule}` (ADR-016)
- [ ] Mọi nhánh lỗi trả ProblemDetails
- [ ] `openapi.json` đã regenerate và commit (nếu đụng API)
- [ ] `API-CHANGELOG.md` đã có entry (nếu đổi shape response)
- [ ] Không có secret trong file commit — dùng User Secrets
- [ ] Không còn `TODO` / `Console.WriteLine`
- [ ] Lệnh kiểm chứng chạy qua `.claude/tools/run-evidence.ps1`; đoạn trích output trong plan do
  `.claude/tools/Insert-Excerpts.ps1` chèn; `-Check` ra `RESULT: PASS`

## HÀNH ĐỘNG ĐƯỢC PHÉP NHƯNG CẦN DUYỆT

- Thêm/nâng NuGet package
- Xoá file không thuộc nhóm chính sách cấm xoá
- Đổi public contract/shape response của endpoint đã có
- Sửa `AGENTS.md`, `CLAUDE.md`, `CONSTITUTION.md`, `.rules/*`
- Sửa SPEC (`.sdd/specs/*`) hoặc ADR (`.sdd/rfcs/*`). **Agent triển khai không sửa**, trừ ngoại lệ bổ sung ADR
  còn thiếu bên dưới — thấy SPEC/ADR sai, mơ hồ hoặc mâu thuẫn với code thì ghi vào Issues của plan và DỪNG.
  SPEC chỉ có hiệu lực khi người dùng đã duyệt (`Status: APPROVED`).
  - **Ngoại lệ backend được người dùng cho phép ngày 2026-11-09, task UC005–009/G6:** agent được tạo ADR mới
    còn thiếu để ghi lại đúng phương án G6 người dùng đã duyệt và thêm dòng chỉ mục tương ứng trong `CLAUDE.md`.
    Nguồn quyền là “đồng ý đề xuất”, lựa chọn “Mở thay đổi chính sách”, rồi “oke được sửa ADR nếu ADR bị thiếu”;
    lưu chi tiết trong plan task. Phân biệt phê duyệt thiết kế của người dùng với nghiệm thu implementation:
    agent không tự phê duyệt thiết kế mới, code hoặc PR; không nâng trạng thái kiểm chứng ADR.
    Không sửa nội dung ADR đã chốt, SPEC, CONSTITUTION hoặc quy định frontend theo ngoại lệ này.
    Phương án mới chưa được duyệt phải để DRAFT; ADR ghi lại phương án đã duyệt phải dẫn nguồn phê duyệt.
    Đây không phải quyền sửa chính sách chung hai repo hoặc quyền bỏ các gate build/test/review.
- Push chỉ khi được yêu cầu rõ và đích không vi phạm chính sách bảo vệ nhánh

## HÀNH ĐỘNG BỊ CHÍNH SÁCH HIỆN HÀNH CẤM

- **Sửa hoặc xoá migration đã commit** → tạo migration mới để điều chỉnh
- **Push trực tiếp nhánh được bảo vệ** → branch + PR. `main` bị cấm push trực tiếp theo
  CONSTITUTION; `develop` tuân theo cấu hình bảo vệ/chính sách thực tế, không tự giả định
- **Đọc, in hoặc ghi đè User Secrets / biến môi trường chứa secret** (`dotnet user-secrets list|set|remove`,
  đọc `secrets.json`) → app tự nạp khi chạy Development; thiếu hoặc sai cấu hình thì DỪNG và báo người dùng.
  Kiểm tra kết nối (Redis, DB) bằng cách thử kết nối hoặc chạy app, không bằng cách đọc cấu hình
- **Ghi vào plan bằng chứng không phải output thật** (response, dòng log, hash, kết quả test hay **dòng lệnh** viết lại
  theo trí nhớ, theo code, theo phần viết tắt trong prompt hoặc "cho giống") → lệnh dùng làm bằng chứng chạy qua
  `.claude/tools/run-evidence.ps1`, mỗi lệnh một file. Script ghi giờ chạy, chương trình, từng tham số (`ARG[i]`),
  output và `EXIT_CODE` thật vào file mới, và từ chối tên file đã có:
  `& .\.claude\tools\run-evidence.ps1 -WorkingDirectory . -LogPath .sdd\evidence\<tên plan, không có .md>\<NN>-<việc>.txt -FilePath dotnet -CommandArgs @('test', '<project>', '--filter', '<filter>'); exit $LASTEXITCODE`.
  Cmdlet và script PowerShell: `-FilePath powershell -CommandArgs @('-NoProfile', '-NonInteractive', '-Command', '<lệnh>')`
  hoặc `@('-NoProfile', '-NonInteractive', '-File', '<script .ps1>', …)`. Không dùng `Tee-Object` hay `| tee`.
  - **Mọi** `dotnet build` và `dotnet test` agent tự chạy trong task đều qua script này, kể cả lần chạy thử và lần hỏng.
    File có `EXIT_CODE` khác 0 hoặc chạy dở phải được nhắc tên trong plan (bằng chứng ĐỎ, Issues hoặc Failed Attempts).
    Nếu file có dòng lỗi (`error XX1234:` của compiler hay analyzer, `Failed <tên test>`, `WRAPPER_ERROR=`), plan phải
    có đoạn trích chứa các dòng đó (tối đa 10 lỗi khác nhau đầu tiên; lỗi in hai lần thì trích một lần là đủ): mã lỗi,
    file, dòng chép từ log, không gõ lại. `-Check` báo file chưa được nhắc và số dòng lỗi còn thiếu.
  - **Chạy từng lệnh một.** Script từ chối chạy khi một lệnh run-evidence khác còn chạy trong cùng repo (test tích hợp
    xoá rồi tạo lại DB, còn build tranh nhau `bin/obj`). Lệnh trước đã chuyển sang chạy nền thì chờ log của nó có
    `FINISHED=` rồi mới chạy lệnh sau.
  - Script chỉ ghi log là file `.txt` nằm ngay trong `.sdd\evidence\<tên plan>\` khi `.sdd\plans\<tên plan>.md` có
    thật; đường dẫn khác bị từ chối và không file nào được tạo.
  - Script từ chối tham số rỗng, tham số chứa `"` và tham số vừa có khoảng trắng vừa kết thúc bằng `\`: Windows
    PowerShell 5.1 làm sai các tham số này trên đường tới chương trình. Chuỗi trong code của `-Command` dùng nháy đơn.
  - Plan **không gõ dòng lệnh**. Đoạn trích **chỉ chèn bằng script**, không gõ hay sửa nội dung khối trích bằng
    Edit/Write: ghi một dòng riêng, ngoài mọi khối code, `@@EXCERPT <file evidence> <dải dòng>@@` (vd.
    `@@EXCERPT 07b-test-red.txt 3-8,40-44,121@@`; số dòng xem bằng `-Show <file>`), rồi chạy
    `& .\.claude\tools\Insert-Excerpts.ps1 -Plan <plan>`. Script chép nguyên văn, tự ghi `(đã cắt)` chỗ bỏ dòng.
    Trong "Kết quả cuối", đoạn trích của mỗi file phải gồm dòng `EXECUTABLE`, mọi dòng `ARG[…]` và dòng `EXIT_CODE`
    (`-Check` kiểm), nên dòng lệnh luôn chép từ file. Khối bằng chứng không có file đi kèm không được tính.
  - Đặt Status: REVIEW rồi mới chạy lệnh cuối cùng: `-Check` qua script vào file evidence mới,
    `-FilePath powershell -CommandArgs @('-NoProfile', '-NonInteractive', '-File', '.claude\tools\Insert-Excerpts.ps1', '-Plan', '<plan>', '-Check')`;
    phải ra `RESULT: PASS` và `EXIT_CODE=0`. Sau lệnh này không sửa plan nữa. Không cần trích file này vào plan.
  - File bằng chứng chỉ do lệnh tạo ra — không tạo, sửa, di chuyển, đổi tên hay xoá bằng công cụ ghi file hay lệnh
    shell. Chạy lại thì ghi file mới (`<NN>b-…`). Không truyền token, khoá hay mật khẩu làm tham số, và lệnh in chúng thì không ghi file (xem mục dưới).
  - Output hiển thị bị cắt (`characters truncated`) → lấy phần thiếu từ file, không điền theo suy đoán.
  - Số liệu nằm ngoài khối output có dòng lệnh không được tính là bằng chứng. Số liệu "trước khi sửa" phải đo ở bước
    đầu tiên; không đo thì ghi "chưa đo", không điền thay.
  - Bằng chứng sai → task chưa được đóng (dù code đúng) cho tới khi agent tự đính chính tại chỗ và ghi vào Issues
- **Dán token, key, mật khẩu thật vào plan hoặc file commit** (access/refresh token, khoá ký JWT, connection string
  có mật khẩu) → chỉ dán `traceId`, mã lỗi, mã HTTP; cần chứng minh có token thì ghi độ dài hoặc `<đã che>`

Không thực hiện hành động bị cấm chỉ vì người dùng đồng ý một task hoặc duyệt kế hoạch.
Muốn đổi chính sách cần quyết định sửa chính sách tường minh, đúng quy trình đồng thuận
và đồng bộ hai repo của CONSTITUTION; phê duyệt task không tự bãi bỏ điều cấm.
