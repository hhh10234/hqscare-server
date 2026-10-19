# ADR-008: Định danh người dùng chỉ đến từ JWT, không bao giờ từ request

| | |
| --- | --- |
| Trạng thái | ⛔ Bị thay thế bởi [ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md); nội dung bên dưới giữ nguyên để lưu lịch sử |
| Ngày | [DATE] |
| Liên quan | [ADR-012](ADR-012-redis-cache-service.md) · `.rules/auth.md` · `CONSTITUTION.md` Điều 1 |
| Cưỡng chế bởi | `ArchitectureTests.CommandsAndQueries_ShouldNotAccept_UserIdentityFromRequest` |

## Bối cảnh

Nếu Command mang property `UserId` nhận từ request body, bất kỳ tài khoản đã đăng nhập
nào cũng gửi được `userId` của người khác và thao tác thay họ.

Đây là lỗ hổng đứng đầu OWASP API Security Top 10 (Broken Object Level Authorization),
và **rất khó phát hiện qua code review** vì code trông hoàn toàn bình thường:

```csharp
public sealed record CreateOrderCommand(Guid UserId, List<ItemDto> Items);  // ❌
```

## Quyết định

Command/Query **không được** có property mang định danh chủ thể: `UserId`, `CustomerId`,
`OwnerId`, `CreatedBy`, `TenantId`, `AccountId`.

Handler cần biết ai đang thao tác → inject `ICurrentUser`:
interface ở `Application/Common/Interfaces/`, implement ở `Infrastructure/Services/`
bằng `IHttpContextAccessor`.

**Ngoại lệ:** admin thao tác thay người khác → đặt tên `TargetUserId` và endpoint phải có
`[Authorize(Roles = "Admin")]`.

## Hệ quả

- Cưỡng chế bằng test quét reflection toàn bộ Command/Query trong Application.
  Danh sách tên cấm nằm ngay đầu `ArchitectureTests.cs`, thêm bớt theo domain
- **Xác thực không đủ — còn phải kiểm tra quyền sở hữu.** Truy vấn tài nguyên riêng
  phải so `ownerId == currentUser.Id` và trả **404** (không phải 403) khi không khớp:
  phân biệt hai mã này cho phép dò xem id nào tồn tại
- Interceptor audit (`CreatedBy`, `ModifiedBy`) cũng lấy từ `ICurrentUser`, không từ request
- **Tạo ra cái bẫy ở [ADR-012](ADR-012-redis-cache-service.md):** query như
  `GetMyOrdersQuery` không có tham số userId, nên cache key dễ bị sinh không có userId
  → người đăng nhập sau nhận dữ liệu của người trước
