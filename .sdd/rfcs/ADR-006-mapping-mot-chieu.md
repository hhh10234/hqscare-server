# ADR-006: Mapping chỉ đi MỘT CHIỀU — Entity → DTO

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt |
| Ngày | [DATE] |
| Liên quan | [ADR-001b](ADR-001b-tach-duong-doc-ghi.md) · [ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) · `.rules/cqrs.md` |
| Cơ chế kiểm tra dự kiến | `[Đã chạy đạt]` `MappingConfiguration_ShouldBeValid` gọi `AssertConfigurationIsValid()` (chỉ profile đã nạp, 2026-09-23) · `[Quy tắc tài liệu]` Cấm map DTO → Entity + PR checklist |

## Bối cảnh

AutoMapper tiện cho luồng đọc, nhưng dùng cho luồng ghi thì phá vỡ ranh giới bảo vệ
quan trọng nhất của Domain.

## Quyết định

AutoMapper **chỉ dùng cho luồng đọc**: `Entity → DTO`, qua `ProjectTo<T>()` trong lớp
`*Queries` ở Infrastructure.

**CẤM map `DTO → Entity`:**

```csharp
var order = Order.Create(customerId, items, clock.GetUtcNow());  // ✅ enforce invariant
var order = _mapper.Map<Order>(command);                          // ❌ CẤM
```

Lý do không phải phong cách mà là đúng/sai: AutoMapper gán thẳng vào property, bỏ qua
constructor và factory method — tức bỏ qua toàn bộ invariant của aggregate. Một `Order`
tạo bằng `Map` có thể ở trạng thái không hợp lệ mà Domain không hề biết.

Cập nhật cũng vậy: `order.ChangeShippingAddress(...)`, không `_mapper.Map(dto, order)`.

## Hệ quả

- Command handler phải gọi factory method hoặc method nghiệp vụ của entity —
  khớp với [ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) (factory Domain được trả `Result<T>`)
- `ProjectTo<T>()` phải gọi **trên `IQueryable`, trước `ToListAsync()`**.
  `_mapper.Map<List<Dto>>(await q.ToListAsync())` kéo toàn bộ cột về RAM — đúng cái bẫy
  over-fetch mà [ADR-001b](ADR-001b-tach-duong-doc-ghi.md) tránh
- `AssertConfigurationIsValid()` là test bắt buộc: biến lỗi mapping từ lỗi lúc chạy thành
  lỗi lúc chạy test. **Tuy nhiên, test này chỉ kiểm tra tính hợp lệ của các profile đã nạp.**
  Nó KHÔNG tự chứng minh:
  - Không có lệnh map `DTO → Entity` trong code
  - Không thiếu profile do lỗi discovery/quét assembly
  - Biểu thức trong `ProjectTo` dịch được sang SQL Server
  - Code không gọi mapping sai ranh giới kiến trúc
  Những nội dung trên cần `ArchitectureTests`, integration test trên database thật và review code
  bổ sung, không coi `AssertConfigurationIsValid()` là bảo đảm toàn bộ kiến trúc.
- DTO dưới ~5 field hoặc cần logic khi map → viết `.Select()` thủ công.
  Projection thủ công sai thì lỗi lúc **biên dịch**; AutoMapper sai thì lỗi lúc chạy
- Từ AutoMapper 15 ([ADR-002](ADR-002-pin-thu-vien-license-thuong-mai.md), sửa 2026-09-25): `AddAutoMapper` bắt buộc
  nhận cấu hình — đặt `LicenseKey` từ `AutoMapper:LicenseKey`; `MapperConfiguration` bắt buộc nhận `ILoggerFactory`
  (test dùng `NullLoggerFactory.Instance`).
