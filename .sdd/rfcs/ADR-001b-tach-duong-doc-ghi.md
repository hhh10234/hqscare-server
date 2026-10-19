# ADR-001b: Tách đường ĐỌC khỏi đường GHI

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt |
| Ngày | [DATE] |
| Liên quan | [ADR-001](ADR-001-ef-core-chi-o-infrastructure.md) · `.rules/cqrs.md` |
| Cơ chế kiểm tra dự kiến | `[Đã chạy đạt]` `ArchitectureTests.Domain_Repositories_Should_Be_Interfaces` + `Domain_Should_Not_HaveDependencyOn_OtherProjects` (gián tiếp, 2026-09-23); "repository không trả DTO" vẫn là `[Quy tắc tài liệu]` |

## Bối cảnh

Hệ quả trực tiếp của ADR-001. Repository đặt ở Domain thì **không thể trả DTO** —
DTO là khái niệm của Application, Domain mà biết DTO là ngược chiều phụ thuộc.

Nhưng luồng đọc trả entity thì mất projection: kéo thừa cột, thừa dòng, và mất luôn
khả năng đẩy filter xuống SQL.

## Quyết định

Hai abstraction riêng biệt, cả hai cùng implement ở Infrastructure:

| | Đường GHI (Command) | Đường ĐỌC (Query) |
| --- | --- | --- |
| Interface | `IOrderRepository` | `IOrderQueries` |
| Khai báo ở | **Domain**/Repositories/ | **Application**/Features/Orders/ |
| Trả về | `Order` — aggregate đầy đủ | DTO của Application |
| Implement ở | Infrastructure | Infrastructure |
| Vì sao | cần đủ aggregate để enforce invariant trước khi lưu | chỉ lấy đúng cột cần, projection xuống SQL |

`IOrderQueries` nằm ở Application nhưng **không** làm Application phụ thuộc EF Core —
nó chỉ khai báo chữ ký method và DTO. Toàn bộ LINQ/EF nằm trong lớp implement.

## Hệ quả

- Quy tắc "repository không trả DTO" **tự được cưỡng chế** bởi test
  `Domain_ShouldNotDependOn_OtherLayers`: DTO nằm ở Application, nên repository ở Domain
  mà trả DTO thì Domain phải reference Application → test đỏ
- Mỗi aggregate có hai interface thay vì một — nhiều file hơn, đổi lại ranh giới rõ ràng
- **Rủi ro đã biết:** người viết (kể cả AI) rất hay thêm `GetAllAsync()` rồi lọc bằng
  LINQ trong handler → kéo cả bảng về RAM. Đây là cái bẫy chính của phương án này
