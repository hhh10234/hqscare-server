# .rules/cqrs.md — CQRS + MediatR + truy cập dữ liệu

> Áp dụng khi viết/sửa bất kỳ thứ gì trong `src/Application/` hoặc
> `src/Infrastructure/Persistence/Repositories/`.
> Rule nền tảng ở `AGENTS.md` — file này bổ sung, không thay thế.

## Cấu trúc feature (vertical slice)

```
Domain/Repositories/
  IOrderRepository.cs              // đường GHI — trả aggregate

Application/Features/Orders/
  IOrderQueries.cs                 // đường ĐỌC — trả DTO
  Commands/CreateOrder/
    CreateOrderCommand.cs          // record, IRequest<Result<Guid>>
    CreateOrderHandler.cs          // internal sealed
    CreateOrderValidator.cs
  Queries/GetOrderById/
    GetOrderByIdQuery.cs
    GetOrderByIdHandler.cs
    OrderDetailDto.cs
  EventHandlers/
    OrderCreatedEventHandler.cs

Infrastructure/Persistence/Repositories/
  OrderRepository.cs               // implement IOrderRepository
  OrderQueries.cs                  // implement IOrderQueries — EF Core nằm ở đây
```

Một thư mục = một use case. Không gom nhiều command vào một file.

## 🔴 Application KHÔNG ĐƯỢC dùng EF Core

Theo ADR-001. Nghĩa là trong `src/Application/` **không có** những thứ sau:

`DbSet<T>` · `AsNoTracking()` · `Include()` · `FirstOrDefaultAsync()` · `ToListAsync()`
· EF `DbContext.SaveChangesAsync()` · bất kỳ `using Microsoft.EntityFrameworkCore` nào

`UnitOfWorkBehaviour` được gọi `IUnitOfWork.SaveChangesAsync(ct)` — đây là abstraction
Application trung lập EF, không phải gọi DbContext trực tiếp.

Toàn bộ LINQ-to-EF nằm ở `Infrastructure/Persistence/Repositories/`.
`ArchitectureTests` có test chặn — nếu nó đỏ thì sửa code, không sửa test.

## Hai đường truy cập dữ liệu

| | Đường GHI (Command) | Đường ĐỌC (Query) |
| --- | --- | --- |
| Interface | `IOrderRepository` | `IOrderQueries` |
| Khai báo ở | **Domain**/Repositories/ | **Application**/Features/Orders/ |
| Trả về | `Order` — aggregate đầy đủ | DTO |
| Implement ở | Infrastructure | Infrastructure |

Repository **không bao giờ** trả DTO (Domain không được biết DTO).
Query service **không bao giờ** trả entity (mất projection → over-fetch).

```csharp
// Domain/Repositories/IOrderRepository.cs
public interface IOrderRepository
{
    Task<Order?> GetByIdAsync(Guid id, CancellationToken ct);
    Task AddAsync(Order order, CancellationToken ct);
    Task<bool> ExistsByCodeAsync(string code, CancellationToken ct);
}

// Application/Features/Orders/IOrderQueries.cs
public interface IOrderQueries
{
    Task<OrderDetailDto?> GetDetailAsync(Guid id, CancellationToken ct);
    Task<PaginatedList<OrderSummaryDto>> SearchAsync(
        OrderStatus? status, string? keyword, int page, int size, CancellationToken ct);
}
```

## 🔴 Repository & Query Service — CẤM TUYỆT ĐỐI

Đây là chỗ dễ làm chậm hệ thống nhất, và sai thì **không có lỗi nào báo** —
chỉ là trang load 8 giây thay vì 80ms.

- **CẤM `GetAllAsync()` không tham số kéo toàn bộ tập dữ liệu không giới hạn.** Truy vấn
  danh sách có thể tăng không giới hạn phải giới hạn kết quả theo thiết kế; không bắt
  method lấy một bản ghi, tồn tại hoặc tổng hợp phải phân trang
- **CẤM trả `IQueryable<T>` ra khỏi Infrastructure** — rò rỉ EF Core ngược lên, và
  gây lazy execution ngoài tầm kiểm soát
- **CẤM lọc / sort / phân trang sau khi đã `ToListAsync()`** — phải nằm trong câu truy vấn
- **CẤM gọi repository trong vòng lặp.** Cần nhiều bản ghi → viết method nhận
  `IReadOnlyList<Guid>`, trả về một lần
- Query service phải `.Select()` projection thẳng sang DTO — không load entity rồi map tay

```csharp
// ❌ SAI — kéo cả bảng về RAM
var all = await _repo.GetAllAsync(ct);
return all.Where(o => o.Status == status).Skip(..).Take(..).Select(..).ToList();

// ✅ ĐÚNG — Infrastructure, projection đẩy xuống SQL
public Task<PaginatedList<OrderSummaryDto>> SearchAsync(
    OrderStatus? status, string? keyword, int page, int size, CancellationToken ct)
    => db.Orders.AsNoTracking()
         .Where(o => status == null || o.Status == status)
         .Where(o => keyword == null || o.Code.Contains(keyword))
         .OrderByDescending(o => o.CreatedAt)
         .ThenBy(o => o.Id)
         .Select(o => new OrderSummaryDto(o.Id, o.Code, o.TotalAmount, o.Status))
         .ToPaginatedListAsync(page, size, ct);
```

### Giới hạn theo loại truy vấn

| Loại | Yêu cầu |
| --- | --- |
| GetByIdAsync | Một bản ghi; không cần phân trang |
| ExistsByCodeAsync | Truy vấn tồn tại tại DB; không cần phân trang |
| CountAsync / tổng hợp | Tính tại DB; không kéo danh sách về để đếm |
| Search / danh sách thông thường | Phân trang, validate page và giới hạn page size |
| Top N / danh sách nhỏ | Giới hạn cố định hoặc cận trên rõ ràng |
| Export lớn | Batch hoặc streaming theo thiết kế được duyệt riêng |

Filter, sort, projection và pagination/giới hạn phải ở database trước khi materialize.
Sắp xếp phân trang phải ổn định, dùng ID làm khóa phụ khi trường sort chính có thể trùng.

Bật category `Microsoft.EntityFrameworkCore.Database.Command` ở mức Information **chỉ
trong Development** qua cấu hình Serilog; EF Core dùng `Microsoft.Extensions.Logging`
tích hợp, không gọi `Console.WriteLine`. Mẫu cấu hình ở `.rules/sqlserver.md`.
Không bật `EnableSensitiveDataLogging()` mặc định. Console sink của Serilog vẫn hợp lệ.

Xem SQL để kiểm tra projection/giới hạn; chỉ đòi `OFFSET/FETCH` nếu dùng phân trang offset,
không áp máy móc cho GetById/EXISTS/COUNT/Top N hoặc keyset pagination.

## Mapping (AutoMapper) — ADR-006

### Chỉ một chiều: Entity → DTO

```csharp
// ✅ ĐÚNG — ProjectTo trên IQueryable, SQL chỉ lấy cột cần
public Task<PaginatedList<OrderSummaryDto>> SearchAsync(
    OrderStatus? status, string? keyword, int page, int size, CancellationToken ct)
    => db.Orders.AsNoTracking()
         .Where(o => status == null || o.Status == status)
         .Where(o => keyword == null || o.Code.Contains(keyword))
         .OrderByDescending(o => o.CreatedAt)
         .ThenBy(o => o.Id)
         .ProjectTo<OrderSummaryDto>(_mapper.ConfigurationProvider)
         .ToPaginatedListAsync(page, size, ct);

// ❌ SAI — kéo toàn bộ cột về RAM rồi mới map
var entities = await db.Orders.Where(...).ToListAsync(ct);
return _mapper.Map<List<OrderSummaryDto>>(entities);
```

`ProjectTo` phải gọi **trước** `ToListAsync()`. Map sau khi materialize thì AutoMapper
không thể đẩy projection xuống SQL — mất hết lợi ích của ADR-001b.

### CẤM map DTO → Entity

```csharp
var order = _mapper.Map<Order>(command);                    // ❌ CẤM TUYỆT ĐỐI
var customerId = currentUser.Id;                          // ✅ actor từ JWT đã xác thực
var result = Order.Create(customerId, items, now);         // ✅ factory bảo vệ invariant
```

AutoMapper gán thẳng vào property, bỏ qua constructor và factory — tức bỏ qua toàn bộ
invariant của aggregate. Command phải gọi factory method hoặc method nghiệp vụ của entity.

Cập nhật cũng vậy: `order.ChangeShippingAddress(...)`, không phải `_mapper.Map(dto, order)`.

### Quy ước Profile

- Profile đặt ở `Application/Features/{Aggregate}/{Aggregate}MappingProfile.cs` —
  cùng chỗ với DTO, không gom hết vào một file khổng lồ
- Một Profile cho một aggregate, không phải một Profile cho một DTO
- `ForMember` với biểu thức phức tạp có thể **không dịch được sang SQL** trong ngữ cảnh
  `ProjectTo` → lỗi lúc chạy. Nếu cần logic, viết `.Select()` thủ công thay vì ép AutoMapper
- Bắt buộc có test `AssertConfigurationIsValid()` — xem `.rules/nunit.md`

### Khi nào KHÔNG dùng AutoMapper

DTO có ít hơn ~5 field, hoặc cần logic khi map → viết `.Select(o => new Dto(...))` thủ công.
Projection thủ công sai thì **lỗi lúc biên dịch**; AutoMapper sai thì lỗi lúc chạy hoặc
âm thầm trả `null`.

## Quy tắc handler

- Command/Query là `record`, không phải `class`
- Handler `internal sealed`, một handler một file, tên kết thúc bằng `Handler`
- **Command** đổi state → trả `Result` / `Result<TId>`. Không bao giờ trả entity
- **Query handler mỏng** — chỉ gọi `IOrderQueries` rồi trả kết quả. Không chứa logic truy vấn
- Validation nằm ở `ValidationBehaviour` pipeline.
  Không viết `if (x is null) throw` ở đầu handler
- Domain event: `INotification`, dispatch trong interceptor của `SaveChangesAsync`

## ❌ CẤM: handler gọi handler khác

```csharp
// SAI — coupling ngầm + transaction lồng nhau
await _mediator.Send(new ReserveStockCommand(...), ct);   // ❌
```

Logic dùng chung → tách thành domain service, inject vào cả hai handler.
`ArchitectureTests` có test chặn việc này.

## Pipeline behaviours — thứ tự đăng ký

```
UnhandledException → Logging → Performance → Validation → UnitOfWork → (Handler)
```

Validation đứng sát handler để những gì đi qua nó chắc chắn hợp lệ.
`UnitOfWork` bọc ngoài handler để commit sau khi handler chạy xong.

## Lưu dữ liệu — `UnitOfWorkBehaviour` tự commit (ADR-009)

**Handler KHÔNG gọi `SaveChangesAsync()`.** Behaviour gọi hộ, và chỉ gọi khi `Result`
thành công:

```csharp
// Application/Common/Interfaces/IUnitOfWork.cs
public interface IUnitOfWork
{
    Task<Result> SaveChangesAsync(CancellationToken ct);
}

internal sealed class UnitOfWorkBehaviour<TRequest, TResponse>(
    IUnitOfWork uow, IResultFailureFactory<TResponse> failureFactory)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : ICommand<TResponse>
    where TResponse : Result
{
    public async Task<TResponse> Handle(TRequest request,
        RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var response = await next();
        if (response.IsFailure) return response;

        var saveResult = await uow.SaveChangesAsync(ct);
        if (saveResult.IsFailure) return failureFactory.Create(saveResult.Error);

        return response;
    }
}
```

Handler chỉ còn lo nghiệp vụ:

```csharp
var order = await repo.GetByIdAsync(cmd.Id, ct);
if (order is null) return Result.Failure(OrderErrors.NotFound(cmd.Id));

var result = order.Cancel(clock.GetUtcNow());
return result;                                  // không SaveChanges ở đây
```

**Lý do:** quên gọi `SaveChangesAsync` là bug im lặng — logic chạy đúng, test có thể vẫn
xanh (nếu đọc lại từ change tracker), nhưng dữ liệu không xuống DB. Behaviour làm cho
việc quên trở nên bất khả thi.

Đánh dấu Command/Query bằng marker interface để behaviour phân biệt:

```csharp
public interface ICommand<TResponse> : IRequest<TResponse> where TResponse : Result;
public interface IQuery<TResponse>   : IRequest<TResponse> where TResponse : Result;
```

- `IUnitOfWork` khai báo ở `Application/Common/Interfaces/`, trả `Task<Result>` trung lập EF.
  Infrastructure implement bằng adapter bọc `ApplicationDbContext` (ADR-014); không đổi
  chữ ký EF `DbContext.SaveChangesAsync` vốn trả `Task<int>`
- Handler và repository **không tự commit**. Handler success chưa là request success:
  UoW phải đợi lưu thành công mới giữ response; lưu conflict trả failure đúng kiểu response
- `IResultFailureFactory<TResponse>` được mô tả trong `.rules/result.md`: có implementation
  có kiểu cho cả Result và Result<T>; không ép Result thường sang TResponse
- Mẫu delegate `next()` ở trên cần đối chiếu API MediatR đã pin khi scaffold; luôn truyền
  cancellation xuyên handler/repository/UoW và vào `next(ct)` nếu phiên bản đó hỗ trợ
- Một `SaveChangesAsync` của EF Core đã là **một transaction** cho mọi thay đổi đang track
  → không cần `BeginTransaction` thủ công
- Cần nhiều lần lưu trong một use case (hiếm) → **dừng lại và hỏi**, đừng tự mở transaction

## Validation — cái gì kiểm ở đâu

| Kiểm cái gì | Ở đâu | Kết quả |
| --- | --- | --- |
| Bắt buộc, độ dài, định dạng, khoảng giá trị, enum hợp lệ | FluentValidation | 400 Validation |
| Quy tắc nghiệp vụ phụ thuộc trạng thái hiện tại | Domain / handler | 409 Conflict |
| Không tìm thấy bản ghi | handler | 404 NotFound |
| Không đủ quyền / không phải chủ sở hữu | handler | 404 (xem `.rules/auth.md`) |

**Không nhét kiểm tra cần truy vấn DB vào validator.** Ví dụ "email đã tồn tại":

- Validator trả 400 trong khi đúng ra phải là 409
- Có race: kiểm xong mới insert, giữa hai bước người khác chen vào
- Chốt chặn thật là **unique constraint ở DB**. Infrastructure nhận diện unique violation
  đã biết khi UoW lưu (mã SQL Server + constraint/index có mapping), trả failure trung lập EF
- `UnitOfWorkBehaviour` dùng failure factory đổi failure lưu thành đúng TResponse; API map 409
- Handler đã trả về trước khi lưu nên **không thể bắt lỗi commit đó**. Không bắt mọi
  `DbUpdateException` rồi coi là duplicate; lỗi bất thường/cancellation phải giữ đúng bản chất

Quy ước validator:

```csharp
internal sealed class DeleteCategoryCommandValidator : AbstractValidator<DeleteCategoryCommand>
{
    public DeleteCategoryCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(CategoryValidationCodes.IdRequired)  // "Category.Id.Required" — FE dịch theo mã này
            .WithMessage("Category id is required.");                  // tiếng Anh, cho lập trình viên
    }
}
```

- `internal sealed`, đặt cạnh Command, tên `{Command}Validator`
- **`NotEmpty()` chứ không `NotNull()`** cho value type: `Guid`, `int`, `DateTimeOffset`.
  `NotNull()` trên `Guid` không nullable **luôn luôn đúng** — rule vô tác dụng, `Guid.Empty` lọt qua
- **Thông báo lỗi viết tiếng Anh** (ADR-015). Văn bản tiếng Việt hiển thị cho người dùng
  nằm ở frontend
- **Mọi rule** có `.WithErrorCode(...)` lấy hằng số từ `Application/Common/Validation/{Aggregate}ValidationCodes`,
  mã dạng `{Aggregate}.{Field}.{Rule}` (ADR-016, ADR-017; chi tiết ở `.rules/result.md`). Không có ngoại lệ
  cho form nội bộ/admin. Thiếu `WithErrorCode` thì FE nhận tên validator nội bộ của FluentValidation
  (`NotEmptyValidator`) — không ổn định và trùng giữa các field
- **Hợp đồng HTTP ProblemDetails cho lỗi validation (ADR-003, ADR-015)**:
  - `ValidationBehaviour` gom lỗi thành cấu trúc chuẩn: giữ `errors` dạng `IDictionary<string, string[]>`
    và bổ sung extension `validationErrors` dạng danh sách `{ field, code, message }`
  - Tên field dùng **camelCase** theo contract JSON (kể cả path lồng nhau `items[0].price`)
  - Không đưa dữ liệu nhạy cảm vào message/code
  - Lỗi malformed JSON và model binding sai kiểu dữ liệu cũng trả 400 ProblemDetails, mã ở
    `validationErrors[].code` (`Common.InvalidJsonFormat`, `Common.InvalidInputType`); chi tiết ở `.rules/api-contract.md`
  - `ValidationBehaviour` chạy các validator **lần lượt**, không song song (`Task.WhenAll`): validator async có thể
    dùng chung `DbContext` scoped, mà `DbContext` không cho hai thao tác chạy cùng lúc

## Result pattern

- Lỗi nghiệp vụ dự kiến được (không tìm thấy, vi phạm rule, xung đột trạng thái)
  → trả `Result.Failure(...)`
- Lỗi bất thường (mất kết nối, bug) → cho exception bay lên `IExceptionHandler`
- **Không** dùng exception để điều khiển luồng nghiệp vụ
- Kết quả Command/Query không bọc entity Domain — Command trả Result/ID, Query trả DTO.
  Factory/nghiệp vụ nội bộ Domain được trả `Result<Entity>` (ADR-014); API không trả entity

**Chi tiết đầy đủ ở `.rules/result.md`** — đọc file đó trước khi tạo `Error` mới,
viết factory method của aggregate, hoặc map `Result` sang HTTP.

## Checklist trước khi báo xong

- [ ] Không có `using Microsoft.EntityFrameworkCore` nào trong `src/Application/`
- [ ] Repository trả entity, query service trả DTO — không lẫn lộn
- [ ] Danh sách có thể tăng không giới hạn có pagination/giới hạn phù hợp; page size có cận trên
- [ ] GetById/Exists/Count không bị ép phân trang; tổng hợp thực hiện tại DB
- [ ] Không lọc/sort sau `ToListAsync()`
- [ ] Không gọi repository trong vòng lặp
- [ ] Command/Query là `record`; handler `internal sealed`, tên kết thúc `Handler`
- [ ] Có validator tương ứng
- [ ] Handler không inject `IMediator`
- [ ] Mọi method async nhận và truyền `CancellationToken`
- [ ] Đã xem SQL qua logging pipeline: chỉ lấy cột cần, giới hạn đúng thiết kế;
  `OFFSET/FETCH` khi dùng offset pagination, không áp cho mọi method đọc
