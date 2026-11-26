# .rules/result.md — Result pattern & xử lý lỗi

> Áp dụng khi: tạo `Error` mới, viết factory method của aggregate, map `Result` sang HTTP.
> Liên quan: `.rules/api-contract.md` (mã lỗi là một phần hợp đồng với repo FE).

## Kiểu dữ liệu

Đặt ở **`Domain/Common/`** — cả Domain và Application đều dùng.
Tự viết, không thêm thư viện Result bên ngoài. Quyết định hiện hành: ADR-014 kế thừa
Result/Error nội bộ của ADR-007 và làm rõ phạm vi sử dụng cùng cách tạo failure đúng kiểu.

```csharp
// Domain/Common/Error.cs
public enum ErrorType { None, Validation, Unauthorized, NotFound, Conflict, Forbidden, Failure, Unavailable }

public sealed record Error(string Code, string Description, ErrorType Type)
{
    public static readonly Error None = new(string.Empty, string.Empty, ErrorType.None);

    public static Error Validation(string code, string desc) => new(code, desc, ErrorType.Validation);
    public static Error Unauthorized(string code, string desc) => new(code, desc, ErrorType.Unauthorized); // 401 — ADR-018
    public static Error NotFound(string code, string desc)   => new(code, desc, ErrorType.NotFound);
    public static Error Conflict(string code, string desc)   => new(code, desc, ErrorType.Conflict);
    public static Error Forbidden(string code, string desc)  => new(code, desc, ErrorType.Forbidden);
    public static Error Failure(string code, string desc)    => new(code, desc, ErrorType.Failure);
}

// Domain/Common/Result.cs
public class Result
{
    protected Result(bool isSuccess, Error error)
    {
        if (isSuccess != (error == Error.None))
            throw new InvalidOperationException("Result state and Error do not match.");
        IsSuccess = isSuccess;
        Error = error;
    }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public Error Error { get; }

    public static Result Success() => new(true, Error.None);
    public static Result Failure(Error error) => new(false, error);
    public static Result<T> Success<T>(T value) => new(value, true, Error.None);
    public static Result<T> Failure<T>(Error error) => new(default, false, error);
}

public class Result<TValue> : Result
{
    private readonly TValue? _value;

    protected internal Result(TValue? value, bool isSuccess, Error error)
        : base(isSuccess, error) => _value = value;

    public TValue Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Cannot read Value of a failed Result.");
}
```

> **Addendum 2026-11-26 (người dùng duyệt R3a, plan `2026-11-26-uc009-reset-access-smtp`):** thêm `ErrorType.Unavailable`
> và `Error.Unavailable(code, desc)`, ánh xạ **503** ở `ResultExtensions` và `OpenApiErrorCatalogDiscovery`. Chỉ dùng khi adapter
> đã bắt lỗi kênh ngoài tại biên, handler đã hủy phần việc đã làm (ví dụ hủy token reset) và không có thay đổi nào được commit;
> lỗi bất thường khác vẫn là exception → 500. Lần dùng đầu: `User.AccessResetDeliveryFailed` (DELTA-UC007-009 §5).

## Result hay Exception — ranh giới

| Tình huống | Dùng gì |
| --- | --- |
| Không tìm thấy bản ghi | `Result.Failure(Error.NotFound(...))` |
| Dữ liệu người dùng nhập sai | `Result.Failure(Error.Validation(...))` |
| Sai thông tin xác thực (mật khẩu, refresh token) | `Result.Failure(Error.Unauthorized(...))` → 401 (ADR-018) |
| Vi phạm quy tắc nghiệp vụ (đơn đã giao, không huỷ được) | `Result.Failure(Error.Conflict(...))` |
| Không đủ quyền | `Result.Failure(Error.Forbidden(...))` |
| Kênh bắt buộc bên ngoài (SMTP) không nhận yêu cầu, **đã hoàn tác mọi side effect**, thử lại sau có thể được | `Result.Failure(Error.Unavailable(...))` → 503 (addendum 2026-11-26) |
| Mất kết nối DB, timeout, bug lập trình | **exception** — để bay lên `IExceptionHandler` |
| Vi phạm invariant nội bộ (lẽ ra không bao giờ xảy ra) | **exception** |

Nguyên tắc: lỗi **dự kiến được** và người dùng có thể xử lý → `Result`.
Lỗi **bất thường** → exception. Không dùng exception để điều khiển luồng nghiệp vụ.

## Error catalog — bắt buộc, không viết magic string

Mỗi aggregate một class lỗi tĩnh, đặt cạnh entity trong Domain.
**Description viết tiếng Anh** (ADR-013) — đây là mô tả cho lập trình viên đọc log,
không phải văn bản hiển thị cho người dùng:

```csharp
// Domain/Orders/OrderErrors.cs
public static class OrderErrors
{
    public static Error NotFound(Guid id) =>
        Error.NotFound("Order.NotFound", $"Order {id} was not found.");

    public static readonly Error EmptyCart =
        Error.Validation("Order.EmptyCart", "Cart is empty.");

    public static readonly Error AlreadyShipped =
        Error.Conflict("Order.AlreadyShipped", "Order has been shipped and cannot be cancelled.");
}
```

**CẤM** `Error.Validation("err_001", "something went wrong")` rải rác trong handler.
Mọi mã lỗi phải nằm trong catalog để tra cứu và để repo FE dựa vào.

Quy ước mã: `{Aggregate}.{TenLoi}` — PascalCase, không dấu, không đổi tuỳ tiện.

### Mã lỗi đặt ở đâu — theo layer sinh ra nó (ADR-017)

| Ai sinh ra mã | Vị trí | Kiểu | Đoạn |
| --- | --- | --- | --- |
| Domain, handler, adapter UoW — trả qua `Result` | `Domain/Errors/{Aggregate}Errors.cs` | `Error` | 2 |
| Validator FluentValidation | `Application/Common/Validation/{Aggregate}ValidationCodes.cs` | `const string` | 3 |
| `ValidationBehaviour` (`Common.ValidationFailed`, dự phòng `Common.Validation`) | `Application/Common/Validation/ValidationErrorCodes.cs` | `const string` | 2 |
| Middleware, model binding, exception handler ASP.NET | `Api/Errors/ApiErrorCodes.cs` | `const string` | 2 |

- Hậu tố tên lớp là hợp đồng với test: `*Errors` chỉ ở Domain, `*ValidationCodes` chỉ ở Application,
  `*ErrorCodes` ở Application/Api — không bao giờ ở Domain
- Mã ở Application/Api là `const string`, **không** tạo `Error`: chúng không đi qua `Result`
- Không chắc mã thuộc layer nào → hỏi, đừng mặc định đặt vào Domain

### Mã lỗi validation từng field (ADR-016)

Mã trong `validationErrors[].code` có **3 đoạn**: `{Aggregate}.{Field}.{Rule}` — ví dụ
`User.Email.Required`. Số đoạn là cách FE phân biệt: 2 đoạn = lỗi nghiệp vụ/lỗi tổng,
3 đoạn = lỗi của một field.

- `{Aggregate}` = entity mà field mô tả, không phải thư mục feature: `Email` trong `LoginCommand`
  vẫn là `User.Email.*`. Cùng một field → dùng lại cùng hằng số, không tạo bản sao ở catalog khác
- Khai báo `const string` trong `Application/Common/Validation/{Aggregate}ValidationCodes.cs`, tên
  hằng số `{Field}{Rule}`: `UserValidationCodes.EmailRequired`. Tham số dùng chung (phân trang,
  tìm kiếm) ở `CommonValidationCodes` với aggregate `Common` (ADR-017)
- `{Field}` = tên property C# PascalCase; property lồng/mảng nối liền, bỏ chỉ số:
  `Items[0].Quantity` → `ItemsQuantity`
- `{Rule}` lấy từ bảng dưới; chỉ đặt tên riêng khi không từ nào khớp
  (`User.Password.MissingUppercase`). Thêm rule chuẩn mới → thêm dòng vào bảng này

| Rule | Dùng cho |
| --- | --- |
| `Required` | `NotEmpty`, `NotNull` |
| `InvalidFormat` | `EmailAddress`, `Matches`, định dạng số điện thoại |
| `TooShort` / `TooLong` | `MinimumLength` / `MaximumLength` |
| `OutOfRange` | `GreaterThan`, `LessThan`, `InclusiveBetween` |
| `InvalidValue` | `IsInEnum`, giá trị ngoài tập cho phép |
| `Mismatch` | trường xác nhận không khớp |

Ngoại lệ duy nhất: mã model binding do Api sinh (`ApiErrorCodes.InvalidJsonFormat`,
`InvalidInputType`, `InvalidInput`) giữ 2 đoạn vì field chỉ biết lúc chạy.

> Người dùng Việt Nam thấy gì? Frontend tra `errorCode` trong bảng dịch của nó.
> `errorCode` vì vậy vừa là định danh lỗi vừa là **khoá dịch thuật** — xem ADR-013.

## 🔴 Mã lỗi là một phần HỢP ĐỒNG API

Repo FE dùng `errorCode` để hiện thông báo phù hợp cho từng tình huống.
**Đổi hoặc xoá một mã lỗi = breaking change**, phải ghi `API-CHANGELOG.md`
giống như đổi shape response. Xem `.rules/api-contract.md`.

Thêm mã mới thì không phải breaking — nhưng vẫn nên ghi để FE biết mà xử lý.

## Map Result sang HTTP — tập trung một chỗ

Viết **một** extension method dùng chung, không lặp lại `switch` trong từng controller:

```csharp
// Api/Extensions/ResultExtensions.cs
public static IActionResult ToActionResult(this Result result)
{
    if (result.IsSuccess) return new OkResult();

    var status = result.Error.Type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.NotFound   => StatusCodes.Status404NotFound,
        ErrorType.Forbidden  => StatusCodes.Status403Forbidden,
        ErrorType.Conflict   => StatusCodes.Status409Conflict,
        _                    => StatusCodes.Status500InternalServerError,
    };

    var problem = new ProblemDetails
    {
        Status = status,
        Title = result.Error.Description,
        Extensions = { ["errorCode"] = result.Error.Code },   // ← FE đọc field này
    };

    // Khi là lỗi validation: bổ sung errors chuẩn và extension validationErrors (ADR-003)
    if (result.Error is ValidationError valError)
    {
        problem.Extensions["errors"] = valError.Errors;                       // IDictionary<string, string[]>
        problem.Extensions["validationErrors"] = valError.ValidationErrors;   // IReadOnlyList<ValidationErrorItem>
    }

    return new ObjectResult(problem) { StatusCode = status };
}
```

Controller chỉ còn một dòng:

```csharp
[HttpPost("{id:guid}/cancel")]
public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    => (await _mediator.Send(new CancelOrderCommand(id), ct)).ToActionResult();
```

> **🔴 Ranh giới xử lý exception:** `GlobalExceptionHandler` ở tầng Api bắt exception bất thường
> và trả HTTP 500 (che giấu chi tiết). **CẤM `GlobalExceptionHandler` tham chiếu hay catch
> `DbUpdateConcurrencyException`** — EF Core chỉ nằm ở Infrastructure (ADR-001). Xung đột đồng thời
> được Infrastructure bắt trong adapter `IUnitOfWork`, trả `ErrorType.Conflict`, UoW behaviour
> giữ nguyên kết quả thất bại này và `ToActionResult()` ánh xạ thành HTTP 409.

## Factory method của aggregate trả Result

Kết hợp với ADR-006 (cấm map DTO → Entity): invariant được enforce ngay tại Domain.
Theo ADR-014, factory/nghiệp vụ nội bộ Domain **được** trả `Result<Entity>`. Lệnh cấm entity
chỉ áp dụng cho kết quả Command/Query ở Application và response API, không cho factory.

```csharp
// Domain/Orders/Order.cs
public static Result<Order> Create(Guid customerId, IReadOnlyList<OrderItem> items,
                                   DateTimeOffset now)
{
    if (items.Count == 0) return Result.Failure<Order>(OrderErrors.EmptyCart);
    return Result.Success(new Order(customerId, items, now));
}

public Result Cancel(DateTimeOffset now)
{
    if (Status == OrderStatus.Shipped) return Result.Failure(OrderErrors.AlreadyShipped);
    Status = OrderStatus.Cancelled;
    CancelledAt = now;
    return Result.Success();
}
```

Handler chỉ còn chuyển tiếp:

```csharp
var order = await _repo.GetByIdAsync(cmd.Id, ct);
if (order is null) return Result.Failure(OrderErrors.NotFound(cmd.Id));

return order.Cancel(_timeProvider.GetUtcNow());
```

Handler và repository không tự commit. `UnitOfWorkBehaviour` lưu khi command thành công,
kiểm tra kết quả lưu rồi mới trả response. Handler success **chưa** có nghĩa request success;
conflict lúc lưu phải trở thành failure đúng kiểu response (ADR-009, ADR-014).

## ❌ Lỗi thường gặp

```csharp
// ❌ Đọc Value mà không kiểm tra — ném exception lúc chạy
var order = result.Value;

// ✅
if (result.IsFailure) return result;
var order = result.Value;
```

```csharp
// ❌ Trộn hai kiểu — handler trả Result nhưng lại throw
if (order is null) throw new NotFoundException();
return Result.Success();

// ✅ nhất quán một kiểu trong cùng một luồng
if (order is null) return Result.Failure(OrderErrors.NotFound(id));
```

```csharp
// ❌ Kết quả handler chứa entity Domain — không phải kết quả factory nội bộ
Task<Result<Order>> Handle(...)

// ✅ Command trả Result<Guid> (id), Query trả Result<OrderDto>
Task<Result<Guid>> Handle(...)
```

## Tích hợp với ValidationBehaviour

`ValidationBehaviour` phải trả failure, không throw `ValidationException` cho input sai.
`where TResponse : Result` **chưa đủ** để tạo TResponse: Result thường không thể ép thành
Result<Guid>. Dùng cùng failure factory với `UnitOfWorkBehaviour` (ADR-014):

```csharp
// Application/Common/Interfaces/IResultFailureFactory.cs
public interface IResultFailureFactory<TResponse> where TResponse : Result
{
    TResponse Create(Error error);
}

// Application/Common/Models/ResultFailureFactory.cs
internal sealed class ResultFailureFactory : IResultFailureFactory<Result>
{
    public Result Create(Error error) => Result.Failure(error);
}

// Application/Common/Models/TypedResultFailureFactory.cs
internal sealed class TypedResultFailureFactory<TValue>
    : IResultFailureFactory<Result<TValue>>
{
    public Result<TValue> Create(Error error) => Result.Failure<TValue>(error);
}
```

Mỗi behaviour inject `IResultFailureFactory<TResponse>` và gọi `Create(error)` khi cần
failure; không `(TResponse)Result.Failure(error)`, không dynamic/reflection tạo failure.
DI phải đăng ký đúng closed response type: `IResultFailureFactory<Result<Guid>>` dùng
`TypedResultFailureFactory<Guid>`, không coi `ResultFailureFactory` dùng được cho mọi TResponse.
Không đăng ký open generic sai hình dạng khiến TValue bị suy thành Result<Guid>.

Khi scaffold, test resolution qua DI và cả hai loại Result/Result<Guid>, cho validation
failure và save conflict.

Hợp đồng validation lỗi theo field đã được chốt (ADR-003, ADR-015): giữ `errors` dạng dictionary
chuẩn RFC và bổ sung extension `validationErrors` dạng danh sách `{ field, code, message }`,
field dùng camelCase, message tiếng Anh. `ValidationBehaviour` gom các `ValidationFailure`
từ FluentValidation thành cấu trúc này và trả failure mà không throw `ValidationException`.

Abstraction lưu dữ liệu `IUnitOfWork.SaveChangesAsync(ct)` trả `Task<Result>`. Adapter ở
Infrastructure chuyển conflict đã biết thành Error catalog (Conflict); UoW behaviour dùng
factory tạo failure cùng TResponse. API (`ToActionResult()`) ánh xạ thành HTTP 409 mà không
cần biết EF Core. Exception bất thường và cancellation không bị đổi thành duplicate/success;
GlobalExceptionHandler ở Api bắt exception bất ngờ và trả HTTP 500.
Nếu gặp trường hợp chưa được mô tả, **dừng lại và hỏi**, không quay về throw cho lỗi input.

## Checklist trước khi báo xong

- [ ] Không có magic string mã lỗi — mọi `Error` đến từ class catalog
- [ ] Mã lỗi theo quy ước `{Aggregate}.{TenLoi}`
- [ ] Mã lỗi mới/đổi đã ghi `API-CHANGELOG.md`
- [ ] Không đọc `.Value` khi chưa kiểm tra `IsSuccess`
- [ ] Không trộn Result với throw trong cùng một luồng
- [ ] `Result<Entity>` chỉ trong Domain; kết quả Command/Query dùng ID/DTO, API không trả entity
- [ ] Handler/repository không commit; save conflict tạo failure đúng kiểu qua failure factory
- [ ] Controller dùng `ToActionResult()`, không tự viết `switch` riêng
- [ ] Mỗi nhánh `Result.Failure` có test riêng
