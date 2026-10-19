# ADR-007: Result pattern cho lỗi nghiệp vụ, exception cho lỗi bất thường

| | |
| --- | --- |
| Trạng thái | ⛔ Bị thay thế bởi [ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md); nội dung bên dưới giữ nguyên để lưu lịch sử |
| Ngày | [DATE] |
| Liên quan | [ADR-003](ADR-003-problem-details.md) · [ADR-006](ADR-006-mapping-mot-chieu.md) · [ADR-009](ADR-009-unit-of-work-behaviour.md) · `.rules/result.md` |
| Cưỡng chế bởi | PR checklist · ràng buộc generic `where TResponse : Result` |

## Bối cảnh

Dùng exception cho mọi loại lỗi làm mất phân biệt giữa "người dùng nhập sai" (bình thường,
dự kiến được) và "database sập" (sự cố). Kết quả: log ngập Error, không đếm được lỗi thật,
và chi phí ném exception cho luồng bình thường là không cần thiết.

## Quyết định

`Result` / `Result<T>` / `Error` **tự viết**, đặt ở `Domain/Common/` để cả Domain và
Application cùng dùng. Không thêm thư viện ngoài.

| Loại lỗi | Dùng gì |
| --- | --- |
| Không tìm thấy, sai dữ liệu, vi phạm rule nghiệp vụ, thiếu quyền | `Result.Failure(...)` |
| Mất kết nối, bug, vi phạm invariant nội bộ | exception → `IExceptionHandler` |

`Error` mang `Code` + `Description` + `Type`. `Type` quyết định HTTP status, map tập trung
trong một extension method `ToActionResult()`.

Mã lỗi lấy từ **class catalog** trong Domain (`OrderErrors.AlreadyShipped`), không viết
magic string tại chỗ. Quy ước: `{Aggregate}.{TenLoi}`.

Factory method của aggregate trả `Result<T>` — đây là chỗ invariant được enforce.

## Hệ quả

- **`Error.Code` trở thành một phần hợp đồng API**: FE đọc `ProblemDetails.errorCode`
  để hiển thị thông báo tương ứng. Đổi hoặc xoá mã lỗi là **breaking change**,
  phải ghi `API-CHANGELOG.md` như đổi shape response
- `ValidationBehaviour` phải trả `Result.Failure` thay vì throw, cần ràng buộc generic
  `where TResponse : Result`. Ràng buộc này đôi khi gây khó — gặp thì dừng lại hỏi,
  **không lặng lẽ quay về throw** (trộn hai kiểu xử lý lỗi là thứ khó gỡ nhất về sau)
- `Result<T>` không bao giờ bọc entity Domain — Command trả `Result<Guid>`,
  Query trả `Result<Dto>`
- Đọc `.Value` khi chưa kiểm tra `IsSuccess` ném exception lúc chạy
