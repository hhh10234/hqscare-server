# .rules/logging.md — Serilog & structured logging

> Áp dụng khi: viết log, cấu hình Serilog, sửa `LoggingBehaviour` hoặc `IExceptionHandler`.

## 🔴 Structured logging — không nội suy chuỗi

```csharp
// ❌ SAI — mất hết giá trị của structured logging
_logger.LogInformation($"Order {orderId} cancelled by {userId}");

// ✅ ĐÚNG — template tĩnh, giá trị là tham số
_logger.LogInformation("Order {OrderId} cancelled by {UserId}", orderId, userId);
```

Template viết **tiếng Anh** (ADR-015) — log là thứ lập trình viên đọc, và thường
phải paste vào công cụ tìm kiếm hoặc chia sẻ với người ngoài nhóm.

Với cách đúng, Serilog lưu `OrderId` và `UserId` thành **trường riêng** — truy vấn được
"tất cả log của đơn X". Với nội suy chuỗi, bạn chỉ có một dòng text, phải grep bằng regex.

Tên placeholder viết **PascalCase**, mô tả đúng giá trị. Không `{0}`, không `{arg}`.

`.editorconfig` đặt `CA2254` mức error để chặn nội suy — vi phạm là build đỏ.

Cần xuất cả object thì dùng `{@Object}` (destructuring) — nhưng đọc kỹ mục PII dưới đây trước.

## 🔴 Không bao giờ log dữ liệu nhạy cảm

```csharp
// ❌ THẢM HOẠ — LoginCommand chứa Password, log ra file plaintext
_logger.LogInformation("Handling {@Request}", request);

// ✅ chỉ tên request
_logger.LogInformation("Handling {RequestName}", typeof(TRequest).Name);
```

Đây là lỗi thật hay gặp trong `LoggingBehaviour` của pipeline MediatR — dump nguyên
command object nghe rất tiện, cho tới khi ai đó mở file log và thấy mật khẩu người dùng.

Cấm log: mật khẩu · token (access/refresh) · khoá JWT · số thẻ · CCCD · địa chỉ đầy đủ.
Che khi bắt buộc phải log: số điện thoại `0912***456` · email `username@domain.com` → `use***@domain.com` (giữ tối
đa 3 ký tự đầu nhưng không quá nửa phần trước `@` — làm tròn xuống; tách ở dấu `@` cuối cùng; không có `@` → `***`).
Dùng **một helper che dùng chung**, không tự cắt chuỗi ở từng chỗ.

Nếu thật sự cần `{@Object}`, dùng `Destructure.ByTransforming<T>()` để loại field nhạy cảm
ngay tại cấu hình, đừng trông chờ người viết nhớ.

## Mức log — dùng đúng, đừng dùng hết ở Information

| Mức | Dùng khi | Ví dụ |
| --- | --- | --- |
| `Debug` | Chi tiết nội bộ, bắt đầu/kết thúc xử lý. **Tắt ở production** | `"Handling {RequestName}"` |
| `Information` | Sự kiện nghiệp vụ, vòng đời ứng dụng; HTTP request summary nếu cấu hình | `"Order {OrderId} created"` |
| `Warning` | Bất thường có thể xử lý | Xung đột đồng thời, vượt ngưỡng thời gian đã cấu hình |
| `Error` | Lỗi bất ngờ làm thao tác thất bại | Exception chưa lường trước |
| `Fatal` | Ứng dụng không chạy tiếp được | Không kết nối được DB lúc khởi động |

- **Không** log "Bắt đầu method X" / "Kết thúc method X" ở mức Information — đó là Debug,
  và thường là dấu hiệu bạn cần `LoggingBehaviour` thay vì rải log thủ công
- `Result.Failure` do nghiệp vụ (không tìm thấy, sai dữ liệu) **không phải** Error.
  Đó là luồng bình thường — mức Information hoặc không log

## 🔴 Sự kiện bảo mật — bắt buộc ghi (thêm 2026-09-25)

Sau một vụ dò mật khẩu hay lộ token, chỉ log trả lời được "ai, lúc nào, từ đâu". Các sự kiện dưới đây **bắt buộc**
ghi (ADR-011, mục sự kiện bảo mật):

| Sự kiện (`EventName`) | Khi nào | Mức | Trường |
| --- | --- | --- | --- |
| `LoginFailed` | Sai mật khẩu hoặc email không tồn tại, chưa tới ngưỡng khoá | Warning | `MaskedEmail`, `ClientIp` |
| `LoginLockedOut` | Lần sai làm tài khoản bắt đầu bị khoá tạm | Warning | `MaskedEmail`, `LockoutEnd`, `ClientIp` |
| `LoginRejectedLockedOut` | Đăng nhập trong lúc đang bị khoá tạm | Warning | `MaskedEmail`, `ClientIp` |
| `LoginRejectedInactive` | Đúng mật khẩu nhưng tài khoản đã bị vô hiệu hoá | Warning | `UserId`, `ClientIp` |
| `LoginSucceeded` | Đăng nhập thành công | Information | `UserId`, `ClientIp` |
| `RefreshTokenReused` | Token đã xoay vòng bị gửi lại → thu hồi cả họ | Warning | `UserId`, `ClientIp` |
| `UserRegistered` | Tạo tài khoản | Information | `UserId`, `ClientIp` |
| `PasswordChanged` | Đổi mật khẩu thành công | Information | `UserId`, `ClientIp` |
| `PasswordChangeRejected` | Sai mật khẩu hiện tại khi đổi | Warning | `UserId`, `ClientIp` |
| `UserStatusChanged` | Admin khoá hoặc mở tài khoản | Information | `ActorId`, `TargetUserId`, `IsActive`, `ClientIp` |
| `UserDeleted` | Admin xoá tài khoản | Information | `ActorId`, `TargetUserId`, `ClientIp` |
| `AccessDenied` | Người đã đăng nhập bị 403 ở middleware phân quyền | Warning | `UserId`, `Path`, `ClientIp` |
| `RateLimitRejected` | Rate limiter trả 429 | Warning | `Policy`, `Path`, `ClientIp` |

- **Một catalog.** Mọi sự kiện khai bằng `[LoggerMessage]` trong **một** static partial class, `EventId` cố định
  trong dải 9001–9099, `EventName` đúng tên ở bảng. Không viết `logger.LogWarning(...)` rời cho sự kiện bảo mật —
  tra cứu dựa vào `EventId`/`EventName`.
- **Định danh.** Biết user thì ghi `UserId` (GUID), không ghi email. Email chỉ có khi chưa xác định được user
  (đăng nhập sai, khoá) và luôn qua helper che ở mục trên.
- **`ClientIp` chỉ nằm trong sự kiện bảo mật** — không đẩy vào `LogContext`/enricher chung, không thêm vào request
  summary. Lấy từ `RemoteIpAddress` (đã qua `UseForwardedHeaders`), định dạng bằng **cùng helper** với khoá phân vùng
  rate limit để đối chiếu được với 429; không có thì `"unknown"`. `Path` không kèm query string.
- **Thời điểm ghi.**
  - Sự kiện *từ chối/thất bại* ghi ngay ở nhánh quyết định — trạng thái bảo mật nằm ở Redis, không chờ UoW (ADR-018).
  - Sự kiện *thành công* (`LoginSucceeded`, `UserRegistered`, `PasswordChanged`, `UserStatusChanged`, `UserDeleted`)
    chỉ ghi **sau khi UoW lưu thành công**. Handler không tự `SaveChanges` (ADR-009), nên ghi ngay trong handler là
    sai: lưu lỗi (409) thì log vẫn nói "đã đổi mật khẩu".
- **Cấm** trong sự kiện: mật khẩu, token (thô hay hash), JWT, nội dung request.
- **Test.** Mỗi sự kiện: ghi đúng một lần ở đúng nhánh, đúng `EventId`/mức/trường, không ghi ở nhánh khác. Sự kiện
  thành công không ghi khi UoW lưu thất bại. Không sự kiện nào chứa email thô, mật khẩu hay token dùng trong test.

## Không vừa log vừa ném

```csharp
// ❌ log hai lần cho một sự cố
catch (Exception ex)
{
    _logger.LogError(ex, "Failed to cancel order {OrderId}", orderId);
    throw;
}
```

Hoặc xử lý được thì log rồi nuốt, hoặc ném lên để `IExceptionHandler` log tập trung.
Làm cả hai tạo nhiễu và khiến đếm số lỗi sai.

**Ngoại lệ duy nhất: khối `catch` ngoài cùng của `Program.cs`** ghi `Log.Fatal` rồi `throw;`. Nếu không ném lại,
`Main` kết thúc bình thường và `WebApplicationFactory` chỉ thấy `ObjectDisposedException` thay vì lỗi khởi động thật.
Runtime sẽ in thêm `Unhandled exception` ra stderr và tự đặt mã thoát khác 0 (Windows: `0xE0434352`). Điều này được
chấp nhận ở ranh giới process. Không đặt `Environment.ExitCode` trong khối này: đã ném lại thì giá trị đó không được
dùng.

"Một lần" nghĩa là **exception và stack trace chỉ nằm ở đúng một dòng** — dòng do `IExceptionHandler` ghi, mức Error.
Dòng tổng kết request (`UseSerilogRequestLogging`) của response 5xx vẫn giữ mức **Error** như mặc định của Serilog: 500
không kèm exception (ví dụ `Result` lỗi loại `Failure` map ra 500) cũng phải thấy được ở mức Error. Nhưng dòng tổng kết
**không mang exception**. Muốn vậy, `UseSerilogRequestLogging` phải nằm **ngoài** `UseExceptionHandler` (gọi trước trong
`Program.cs`); đặt ngược lại thì exception đi xuyên qua request logging và bị ghi lần hai kèm stack trace.

## TraceId — nối log với người dùng báo lỗi

`IExceptionHandler` log exception **một lần** kèm `TraceId`, đồng thời trả `TraceId` đó
trong ProblemDetails. Dùng **TraceId chuẩn W3C — 32 ký tự hex**, đúng chuỗi Serilog in ra bằng `{TraceId}`:

```csharp
var traceId = Activity.Current?.TraceId.ToHexString() ?? httpContext.TraceIdentifier;
_logger.LogError(ex, "Unhandled exception. TraceId {TraceId}", traceId);

problemDetails.Extensions["traceId"] = traceId;
```

- **Mọi** nơi tạo ProblemDetails (exception handler, lỗi nghiệp vụ, 401/403, validation, 429) lấy `traceId` qua
  **một helper dùng chung** — không viết lại biểu thức ở từng chỗ.
- **Output template của mọi sink phải in `{TraceId}`** (Serilog 3.1+ tự lấy từ `Activity.Current`, không cần
  enricher). Thiếu nó thì ProblemDetails vẫn trả mã nhưng không tra được dòng log nào.
- Không trả cho client `Activity.Current?.Id` (chuỗi W3C đầy đủ `00-…-…-00`) hay `HttpContext.TraceIdentifier`
  (`0HN7…`) làm giá trị chính — cả hai khác chuỗi Serilog in ra (`TraceIdentifier` chỉ là dự phòng khi không có
  `Activity`).

Người dùng báo "lỗi mã `4bf92f35…`" → tìm đúng dòng log trong vài giây, không cần đoán
theo mốc thời gian. Frontend nên hiện `traceId` ở thông báo lỗi.

## Cấu hình

```csharp
// Program.cs — bootstrap logger bắt được cả lỗi lúc khởi động
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)   // cấu hình ở appsettings
    .Enrich.FromLogContext());

app.UseSerilogRequestLogging();   // một dòng gọn cho mỗi request, thay log mặc định ồn ào
```

- Cấu hình sink/mức log ở `appsettings.{Environment}.json`, **không hardcode trong code**
- Development: Console. Staging/Production: File rolling theo ngày
- File log **bắt buộc có giới hạn**: `rollingInterval: Day` + `retainedFileCountLimit`.
  Thiếu là đầy ổ đĩa sau vài tháng
- Log có `ClientIp` là dữ liệu cá nhân: số ngày giữ chốt ở ADR-011, không để mặc định của sink
- Thư mục log phải nằm trong `.gitignore`
- `Microsoft.AspNetCore` hạ xuống `Warning` để không bị ngập log framework

## `LoggingBehaviour` trong pipeline

```csharp
internal sealed class LoggingBehaviour<TRequest, TResponse>(
    ILogger<LoggingBehaviour<TRequest, TResponse>> logger,
    IOptions<RequestLoggingOptions> options)
    : IPipelineBehavior<TRequest, TResponse>
{
    public async Task<TResponse> Handle(TRequest request,
        RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var name = typeof(TRequest).Name;            // ← TÊN, không phải nội dung
        logger.LogDebug("Handling {RequestName}", typeof(TRequest).Name);

        var sw = Stopwatch.StartNew();
        var response = await next();
        sw.Stop();

        if (sw.ElapsedMilliseconds > options.Value.SlowRequestThresholdMilliseconds)
            logger.LogWarning("{RequestName} is slow: {Elapsed}ms", name, sw.ElapsedMilliseconds);

        return response;
    }
}
```

`RequestLoggingOptions.SlowRequestThresholdMilliseconds` trong mẫu là cấu hình cần bind
và validate số dương khi scaffold, không phải class đã tồn tại. Không hardcode ngưỡng 500ms.
Mẫu không yêu cầu hạ HTTP request summary của Serilog xuống Debug: summary khác chi tiết
bắt đầu/kết thúc từng bước nội bộ.

Log **tên** request ở Debug, không log nội dung. Đo thời gian để phát hiện query chậm sớm —
đây là cách rẻ nhất để bắt vấn đề hiệu năng mà `.rules/cqrs.md` cảnh báo.

## Checklist trước khi báo xong

- [ ] Không có log nào dùng nội suy chuỗi (`$"..."`)
- [ ] Placeholder PascalCase, mô tả đúng giá trị
- [ ] Không log mật khẩu, token, PII; `{@Object}` không dump command thô
- [ ] Không vừa `LogError` vừa `throw` cùng một exception
- [ ] `UseSerilogRequestLogging` nằm ngoài `UseExceptionHandler`: exception chỉ ở một dòng; tổng kết 5xx vẫn mức Error
- [ ] `Result.Failure` do nghiệp vụ không bị log ở mức Error
- [ ] File sink có `rollingInterval` và `retainedFileCountLimit`
- [ ] Thư mục log nằm trong `.gitignore`
- [ ] Sự kiện bảo mật đủ theo bảng, khai trong catalog `[LoggerMessage]`; sự kiện thành công ghi sau khi lưu
- [ ] Email trong log luôn qua helper che; `ClientIp` chỉ có trong sự kiện bảo mật
