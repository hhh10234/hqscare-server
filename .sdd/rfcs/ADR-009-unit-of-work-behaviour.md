# ADR-009: `UnitOfWorkBehaviour` tự commit, handler không gọi `SaveChanges`

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt |
| Ngày | [DATE] |
| Liên quan | [ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) · [ADR-012](ADR-012-redis-cache-service.md) · `.rules/cqrs.md` |
| Cơ chế kiểm tra dự kiến | `[Quy tắc tài liệu]` Marker interface `ICommand<TResponse>` / `IQuery<TResponse>` + failure factory + UoW behaviour |

> ⚠️ **Hệ quả đã gây lỗi (2026-09-24):** "chỉ commit khi thành công" nghĩa là **mọi thay đổi entity trên nhánh
> thất bại bị bỏ**. Trạng thái phải tồn tại cả khi request thất bại (đếm đăng nhập sai, thu hồi token) không
> được ghi vào entity — dùng abstraction Redis riêng theo [ADR-018](ADR-018-trang-thai-bao-mat-redis-rate-limit-401.md).

## Bối cảnh

Ai gọi `SaveChangesAsync()`? Hai phương án:

- **A** — handler tự gọi ở cuối. Tường minh, nhưng **quên là bug im lặng**:
  nghiệp vụ chạy đúng, test có thể vẫn xanh (nếu đọc lại từ change tracker),
  nhưng dữ liệu không xuống DB
- **B** — behaviour trong pipeline gọi hộ. Ngầm, nhưng không quên được

Đây là loại lỗi AI hay mắc: viết đúng logic rồi quên dòng cuối.

## Quyết định

**Chọn B.** `UnitOfWorkBehaviour` gọi `SaveChangesAsync()` sau khi command handler chạy
xong, và **chỉ khi `Result.IsSuccess`**.

> **Ví dụ lịch sử, không dùng nguyên trạng để triển khai.** [ADR-014 §3–4](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) bổ sung/thay phần implementation: `IUnitOfWork` trả `Task<Result>` qua adapter Infrastructure riêng; `UnitOfWorkBehaviour` phải kiểm kết quả lưu và dùng failure factory trả failure đúng kiểu trước khi trả response. `ApplicationDbContext` không implement trực tiếp abstraction này. Nguyên tắc handler không tự lưu và chỉ commit command thành công vẫn giữ nguyên. Code dưới được giữ để bảo toàn lịch sử quyết định.

```csharp
internal sealed class UnitOfWorkBehaviour<TRequest, TResponse>(IUnitOfWork uow)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : ICommand<TResponse>      // ← chỉ Command, Query không commit
    where TResponse : Result
{
    public async Task<TResponse> Handle(TRequest request,
        RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var response = await next();
        if (response.IsSuccess) await uow.SaveChangesAsync(ct);
        return response;
    }
}
```

Thứ tự pipeline: `UnhandledException → Logging → Performance → Validation → UnitOfWork → Handler`

## Hệ quả

- Phải có marker interface `ICommand<T>` / `IQuery<T>` để behaviour phân biệt
> Phần implement trực tiếp dưới đây là lịch sử; áp dụng [ADR-014 §3](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md).

- `IUnitOfWork` ở `Application/Common/Interfaces/`, implement bởi `ApplicationDbContext`
- Một `SaveChangesAsync` của EF Core đã là **một transaction** cho mọi thay đổi đang track
  → không tự mở `BeginTransaction`. Cần nhiều lần lưu trong một use case (hiếm) →
  dừng lại và hỏi
- Domain event dispatch trong interceptor của `SaveChangesAsync` nên chạy **sau** khi
  commit thành công — đây là nền tảng cho invalidation cache ở
  [ADR-012](ADR-012-redis-cache-service.md)
- Đọc handler không thấy việc lưu. Đánh đổi đã chấp nhận: ngầm nhưng không quên được
