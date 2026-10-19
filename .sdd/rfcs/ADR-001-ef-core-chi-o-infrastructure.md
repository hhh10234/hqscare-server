# ADR-001: Không layer nào ngoài Infrastructure được biết EF Core

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt |
| Ngày | [DATE] |
| Liên quan | [ADR-001b](ADR-001b-tach-duong-doc-ghi.md) · `.rules/cqrs.md` · `.rules/sqlserver.md` |
| Cơ chế kiểm tra dự kiến | `[Đã chạy đạt]` `ArchitectureTests.Domain_And_Application_Should_Not_Reference_EntityFrameworkCore` (2026-09-23) |

## Bối cảnh

Clean Architecture yêu cầu layer trong không biết gì về hạ tầng. Nhưng CQRS lại muốn
query handler viết `.AsNoTracking().Select(...)` — đều là extension method của EF Core.
Hai bên mâu thuẫn, phải chọn.

Hai phương án được cân nhắc:

- **A** — Application được reference `Microsoft.EntityFrameworkCore`, viết projection
  trực tiếp trong handler. Ít code, nhưng Application biết ORM
- **B** — Application chỉ biết interface, toàn bộ EF Core ở Infrastructure.
  Sạch hơn, nhưng mỗi query mới phải sửa 3 chỗ

## Quyết định

**Chọn B.**

- Repository interface khai báo ở `Domain/Repositories/`
- Implement ở `Infrastructure/Persistence/Repositories/`
- `Domain` và `Application` **đều không** reference `Microsoft.EntityFrameworkCore`
- Chỉ Infrastructure biết dự án chạy trên EF Core + SQL Server

**Lý do:** đổi ORM chỉ phải sửa một layer; Application test được không cần database.

## Hệ quả

- Mỗi query mới phải sửa 3 chỗ thay vì 1 — chi phí đã chấp nhận
- Kéo theo [ADR-001b](ADR-001b-tach-duong-doc-ghi.md): repository ở Domain không trả DTO
  được, nên phải tách đường đọc và đường ghi
- Nguy cơ over-fetch cao hơn phương án A vì người viết dễ thêm `GetAllAsync()` rồi lọc
  bằng LINQ trong handler. Các quy tắc chặn nằm ở `.rules/cqrs.md` mục
  "Repository & Query Service"
- Bật log SQL ở Development để kiểm chứng câu truy vấn sinh ra
