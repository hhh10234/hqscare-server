# .rules/sqlserver.md — EF Core + SQL Server

> Áp dụng khi đụng `Persistence/`, `*Configuration.cs`, `DbContext`, hoặc migration.

## 🔴 Hai bẫy im lặng — sai là không có lỗi nào báo

### Cột tiền phải có precision

```csharp
builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
```

Thiếu dòng này, SQL Server làm tròn ngầm. Không exception, không warning.
Bạn chỉ phát hiện khi tổng tiền lệch vài đồng — thường là lúc demo.

Áp dụng cho **mọi** cột `decimal`: giá, thuế, giảm giá, phí, thành tiền.

### Cột tiếng Việt phải là nvarchar

```csharp
builder.Property(x => x.FullName).HasMaxLength(200);          // ✅ mặc định nvarchar
builder.Property(x => x.FullName).IsUnicode(false);           // ❌ mất dấu
```

EF mặc định `nvarchar` nên chỉ hỏng khi ai đó "tối ưu" bằng `IsUnicode(false)`.
Cấm dùng cho tên người, địa chỉ, mô tả, ghi chú — bất kỳ thứ gì người dùng nhập.

## Cấu hình entity

- Mỗi entity một file `IEntityTypeConfiguration<T>` trong `Persistence/Configurations/`
- **Không** cấu hình inline trong `OnModelCreating` — chỉ gọi `ApplyConfigurationsFromAssembly`
- `DateTimeOffset` → cột `datetimeoffset`. Không map sang `datetime`
- Concurrency: `rowversion` (`[Timestamp]`) cho entity có nguy cơ sửa đồng thời
- Soft delete: `IsDeleted` + global query filter `HasQueryFilter(x => !x.IsDeleted)` trên entity có soft delete (đồng nhất với `ISoftDeletable.cs` và `UserConfiguration.cs`). Bảng có soft delete phải đánh filtered index `WHERE [IsDeleted] = 0`. Khi cần đọc cả bản ghi đã xoá: `.IgnoreQueryFilters()`. Đối với các thực thể nông nghiệp mới, ưu tiên quản lý theo máy trạng thái (Lifecycle Status per GBR-11) thay vì soft delete chung chung.
- Xoá mềm **chỉ qua method domain** của aggregate (vd. `User.SoftDelete`), vì method đó giữ bất biến (khoá tài
  khoản, thu hồi token). Setter của `ISoftDeletable` là private. Interceptor **chặn** (`throw`) mọi entity
  `ISoftDeletable` ở trạng thái `Deleted` (tức bị gọi `Remove`), không tự đổi thành xoá mềm, vì đổi ngầm sẽ bỏ qua
  các bất biến đó

### Ngoại lệ hẹp OutputCommitment — FE-02, duyệt 2026-11-15

G0 plan `2026-11-14-fe02-contract-fulfillment-implementation` được người dùng duyệt bằng “duyệt quyết định cho cả 2 bước”, ghi đúng D01 đã chọn: **chỉ OutputCommitment** dùng `DeletedAt` nullable datetimeoffset UTC, không thêm IsDeleted hoặc implement ISoftDeletable chỉ để khớp rule chung. Withdraw qua method Domain giữ quantity dương và record/history; POST nộp lại tạo ID mới, không reactivate. Index `UX_OutputCommitments_ActivePair` unique `(MemberOrchardId, SupplyRequestItemId)` filter `[DeletedAt] IS NULL`, tạo bằng migration mới.

Không global query filter che history: active collections/totals lọc DeletedAt==null tường minh tại query; scoped GET đúng ID cũ vẫn đọc được detail withdrawn, kiểm quyền không khác record active. Không Remove/hard-delete commitment, không dùng quantity0 để rút; cần guard/test không cho tracked Deleted commit qua UoW. Ngoại lệ không đổi User/ISoftDeletable interceptor hay mở soft-delete toàn repo. Dùng amendment FE02 v0.3 cho response token/withdrawn contract.

## Xung đột đồng thời (optimistic concurrency)

Không có cơ chế này thì hai người cùng sửa một bản ghi → người lưu sau **âm thầm ghi đè**
người lưu trước. Không lỗi, không cảnh báo, dữ liệu mất.

### Cấu hình

```csharp
// Entity
public byte[] RowVersion { get; private set; } = [];

// Configuration
builder.Property(x => x.RowVersion).IsRowVersion();
```

EF sẽ thêm `WHERE RowVersion = @giá_trị_lúc_đọc` vào câu UPDATE. Không khớp → 0 dòng bị
ảnh hưởng → ném `DbUpdateConcurrencyException`.

Bắt buộc cho: entity nhiều người cùng sửa, entity liên quan tiền/tồn kho, entity có
quy trình duyệt nhiều bước. Không cần cho: bảng tra cứu, dữ liệu chỉ một người sở hữu.

### 🔴 Mắt xích dễ quên: FE phải gửi lại `rowVersion`

Cơ chế chỉ hoạt động khi client gửi lại giá trị nó đọc được lúc đầu. Nghĩa là:

- DTO trả về **phải có** `rowVersion` (mảng byte → base64 string trong JSON)
- Request cập nhật **phải nhận** lại `rowVersion` đó
- Application truyền `rowVersion` gốc qua abstraction đường ghi, cùng ID tài nguyên;
  ví dụ repository nhận `originalRowVersion` khi lấy aggregate để cập nhật
- Chỉ implementation trong Infrastructure gán EF OriginalValue trước khi lưu:
  `context.Entry(order).Property(x => x.RowVersion).OriginalValue = originalRowVersion;`
- Handler **không** gọi `context.Entry` và không biết EF Core (ADR-001, ADR-014)

Không gửi/gán lại version gốc từ client thì EF chỉ so version ở lần backend vừa đọc DB,
không phát hiện đầy đủ việc dữ liệu đã thay đổi từ lúc client mở màn hình.
Không thay version gốc bằng version mới nhất vừa đọc từ DB.

`rowVersion` là dữ liệu kiểm soát phiên bản client được phép gửi, **không phải** danh tính
actor. Nhận rowVersion không thay thế kiểm tra quyền truy cập tài nguyên.

`rowVersion` là một phần hợp đồng API → xem `.rules/api-contract.md`.

### Xử lý khi xung đột

Infrastructure nhận diện `DbUpdateConcurrencyException` trong adapter `IUnitOfWork`,
trả `Result.Failure(CommonErrors.ConcurrencyConflict)`; catalog ở Domain mang
`errorCode = "Common.ConcurrencyConflict"`, `ErrorType.Conflict` và description tiếng Anh
`"The record was modified by another user."` (ADR-014).

`UnitOfWorkBehaviour` chuyển failure lưu thành đúng kiểu `Result`/`Result<T>` của command;
API map Conflict sang **409** qua extension chung (`ToActionResult()`). API/Application không bắt exception EF.
Đặc biệt, `GlobalExceptionHandler` ở tầng Api **tuyệt đối không tham chiếu hay bắt `DbUpdateConcurrencyException`**
(vi phạm ranh giới kiến trúc ADR-001). Frontend dịch theo `errorCode` — ADR-015.

Unique violation cũng chỉ được chuyển thành Conflict khi Infrastructure nhận diện được
mã lỗi SQL Server **và** constraint/index tương ứng với lỗi nghiệp vụ đã biết. Không bắt
mọi `DbUpdateException` rồi trả duplicate. Timeout, mất kết nối, constraint không nhận diện
và lỗi bất thường vẫn là exception cho xử lý tập trung; cancellation không thành conflict.

Không `try/catch` ở từng handler. Handler và repository không tự lưu; adapter UoW mới gọi
EF `SaveChangesAsync`. Không tự động retry concurrency — ghi đè tự động chính là thứ
cơ chế này sinh ra để ngăn.

## Index

- **Mọi FK phải có index** — EF Core không tự tạo cho mọi trường hợp
- Query `WHERE a = ? AND b > ?` → composite index `(a, b)`, cột chọn lọc cao đứng trước
- Cột dùng để sort/paginate phải nằm trong index

## Migration

```bash
dotnet ef migrations add <Tên> -p src/Infrastructure -s src/Api -o Persistence/Migrations
dotnet ef database update      -p src/Infrastructure -s src/Api
```

- **CẤM sửa hoặc xoá migration đã commit.** Sai thì tạo migration mới đè lên
- CẤM `EnsureCreated()` — chỉ `Migrate()`
- Migration có `DROP COLUMN` / `ALTER COLUMN` đổi kiểu → **dừng lại, báo người dùng** trước khi tạo
- Đọc file migration sinh ra trước khi apply. EF đôi khi sinh lệnh mất dữ liệu mà không cảnh báo rõ

## Hiệu năng

Theo ADR-001, **toàn bộ code EF Core nằm trong `Persistence/Repositories/`** — các mục
dưới đây áp dụng cho lớp implement `IOrderRepository` và `IOrderQueries` ở đó, không
phải cho handler trong Application.

- Query đọc: luôn `AsNoTracking()`
- Lớp `*Queries` phải `.Select()` projection thẳng sang DTO — không load entity rồi map tay
- Không truy vấn trong vòng lặp (N+1). Cần dữ liệu liên quan → `Include` hoặc projection.
  Cần nhiều id → viết method nhận `IReadOnlyList<Guid>`
- Phân trang: `Skip/Take` phải đi kèm `OrderBy` ổn định, nếu không kết quả sẽ nhảy giữa các trang
- Không trả `IQueryable<T>` ra khỏi Infrastructure

Kiểm chứng SQL ở Development qua logging tích hợp của EF Core với
`Microsoft.Extensions.Logging`, đi qua provider Serilog đã đăng ký. Ví dụ cấu hình
`appsettings.Development.json` khi Serilog đọc cấu hình:

```json
{
  "Serilog": {
    "MinimumLevel": {
      "Override": {
        "Microsoft.EntityFrameworkCore.Database.Command": "Information"
      }
    }
  }
}
```

Không bật `EnableSensitiveDataLogging()` mặc định: giá trị tham số SQL có thể chứa dữ liệu
nhạy cảm. Không đưa cấu hình SQL chi tiết này sang production theo mặc định.
Serilog xuất qua Console sink là hợp lệ; code ứng dụng tự gọi `Console.WriteLine` bỏ qua
logging pipeline mới là điều bị cấm.

Kiểm tra chỉ lấy cột cần, giới hạn kết quả tại DB. `OFFSET/FETCH` chỉ là dấu hiệu của
phân trang offset, không phải yêu cầu cho GetById, EXISTS, COUNT, Top N hoặc keyset pagination.

## Checklist trước khi báo xong

- [ ] Mọi cột decimal có độ chính xác tường minh: `.HasPrecision(18, 2)` cho tiền tệ VND (chi phí, giá bán, doanh thu); `.HasPrecision(18, 4)` cho số lượng vật tư, số lượng nông sản, hệ số quy đổi đơn vị và đơn giá vốn bình quân gia quyền (ADR-019).
- [ ] Không có `.IsUnicode(false)` trên cột người dùng nhập
- [ ] FK mới có index
- [ ] Đã đọc migration sinh ra, không có lệnh mất dữ liệu ngoài ý muốn
- [ ] Không sửa migration cũ
