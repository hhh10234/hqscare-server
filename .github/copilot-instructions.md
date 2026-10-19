# Copilot Instructions

Nguồn sự thật duy nhất là **`AGENTS.md` ở thư mục gốc**. Đọc file đó trước.

Ngữ cảnh dự án, ADR, lessons learned: **`CLAUDE.md`**.
Luật chung cả 2 repo: **`CONSTITUTION.md`**.

## Đọc gì trước khi làm gì

> Bản sao của bảng "ĐỌC GÌ TRƯỚC KHI LÀM GÌ" trong `AGENTS.md` (Copilot không luôn tự nạp
> `AGENTS.md`). Sửa bảng gốc thì sửa luôn bảng này.

| Sắp đụng tới | Đọc trước |
| --- | --- |
| Command / Query / Handler / Validator / Behaviour | `.rules/cqrs.md` |
| Thêm mã lỗi mới (bất kỳ layer), factory method của aggregate, map `Result` → HTTP | `.rules/result.md` |
| Endpoint mới, cấu hình JWT, code cần biết "user hiện tại là ai" | `.rules/auth.md` |
| Cột thời gian, query lọc/nhóm theo ngày, báo cáo theo tháng | `.rules/datetime.md` |
| Viết log, cấu hình Serilog, `LoggingBehaviour` / `IExceptionHandler` | `.rules/logging.md` |
| Thêm/sửa cache, OTP, thu hồi token, idempotency | `.rules/caching.md` |
| `Persistence/`, `*Configuration.cs`, migration, DbContext | `.rules/sqlserver.md` |
| File trong `tests/` | `.rules/nunit.md` |
| DTO, response, endpoint, enum công khai | `.rules/api-contract.md` + `API-CHANGELOG.md` |
| Feature CORE (auth, phân quyền, tiền) | `.sdd/specs/feat-*/SPEC.md` — không có spec thì dừng và hỏi |

## Luôn áp dụng

- **String literal văn bản trong code và identifier/test viết tiếng Anh** (ADR-015).
  Markdown có thể tiếng Việt, không bắt buộc; ví dụ code trong Markdown vẫn tuân thủ rule code
- Không `DateTime.Now` / `DateTime.UtcNow` — dùng `TimeProvider`, lưu `DateTimeOffset` UTC
- Không `.Result` / `.Wait()` / `async void`
- Mọi method async public nhận và truyền `CancellationToken`
- Mọi lỗi trả ProblemDetails (RFC 9457)
- **`Domain` và `Application` không được `using Microsoft.EntityFrameworkCore`** — chỉ Infrastructure
- Đường GHI: `IOrderRepository` ở Domain, trả entity · Đường ĐỌC: `IOrderQueries` ở Application, trả DTO
- Cấm `GetAllAsync()` không tham số, cấm lọc/phân trang sau `ToListAsync()`
- Handler MediatR: `internal sealed`, không gọi `IMediator` sang handler khác
- Test dùng **NUnit** (`[Test]`), không phải xUnit (`[Fact]`)
- Không thêm NuGet package mà chưa hỏi

Không thêm rule mới vào file này — viết vào `AGENTS.md` hoặc `.rules/` để mọi tool cùng đọc được.
