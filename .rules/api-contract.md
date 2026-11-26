# .rules/api-contract.md — Hợp đồng API với repo Frontend

> Áp dụng khi đụng DTO, response shape, endpoint, hoặc enum công khai.
> **Repo FE (Angular) sinh TypeScript type từ `openapi.json` của repo này.**
> Hai repo không có commit chung — file này và `API-CHANGELOG.md` là kênh liên lạc duy nhất.

## Định dạng cố định

| Khía cạnh | Quy ước |
| --- | --- |
| Tên property | **camelCase** (mặc định System.Text.Json) — không đổi sang PascalCase |
| Enum | serialize thành **string** (`JsonStringEnumConverter`), không phải int |
| Ngày giờ | ISO 8601 có offset — `DateTimeOffset`, không `DateTime` |
| Số (tiền, số lượng, phân trang, `status`…) | JSON number cả hai chiều; schema OpenAPI chỉ `integer`/`number`, không kèm `string`. Body gửi số dạng chuỗi (`"1"`) bị từ chối: 400 `Common.InvalidInputType` (`NumberHandling = Strict`). Query/route không đi qua JSON: `?pageNumber=1` vẫn nhận |
| Cấu hình JSON | Viết **một chỗ**, áp cho cả `JsonOptions` của MVC (`AddJsonOptions`: controller đọc/ghi body) và `Microsoft.AspNetCore.Http.Json.JsonOptions` (`ConfigureHttpJsonOptions`: bộ sinh OpenAPI đọc cái này). Sửa một bên thì tài liệu và runtime lệch nhau mà build vẫn xanh |
| `rowVersion` | `byte[]` → base64 string. **Bắt buộc có ở DTO của entity dùng optimistic concurrency** |
| `null` vs thiếu field | Giữ nhất quán. Không lúc có lúc không |

Về `rowVersion`: response trả ra, request cập nhật phải gửi lại đúng giá trị đó.
Thiếu một trong hai chiều thì cơ chế chống ghi đè **không hoạt động** dù cột vẫn tồn tại
trong DB. Xem `.rules/sqlserver.md`.

## Mã trạng thái khi thành công

| Loại kết quả | Mã | Controller trả bằng |
| --- | --- | --- |
| Lệnh tạo tài nguyên mới (vd. đăng ký) | **201 Created** + header `Location` | `HandleCreatedResult(result, location)` |
| Truy vấn, hoặc lệnh trả dữ liệu (`Result<T>`) | **200 OK** + body | `HandleResult(result)` |
| Lệnh không trả dữ liệu (`Result`) — xoá, đăng xuất, đổi mật khẩu, đổi trạng thái… | **200 OK**, body rỗng | `HandleResult(result)` |
| Ngoại lệ chỉ cho `POST /api/auth/password-reset/request` (SPEC Auth/Account v0.10, mục 10): tiếp nhận yêu cầu gửi mã bất đồng bộ | **202 Accepted**, body rỗng | Trả 202 tường minh; không dùng `HandleResult(result)` nếu helper đó trả 200 |

- **Không dùng 204 No Content.** Mặc định lệnh thành công theo bảng trên trả 200; riêng yêu cầu khôi phục mật khẩu trả 202 để xác nhận đã tiếp nhận, **không** xác nhận đã gửi email. SPEC ghi đúng mã theo bảng này
  (SPEC auth từng ghi 204 cho xoá user trong khi code trả 200 — sửa 2026-09-25).
- **Không trả message cho lệnh thành công.** FE tự hiển thị thông báo tiếng Việt theo hành động (cùng chỗ với
  bảng dịch `errorCode`); message backend sinh ra chỉ bằng tiếng Anh (ADR-015). Chỉ trả body khi client cần
  dữ liệu do server sinh ra: id mới, `rowVersion` mới, trạng thái mới. Với lệnh cố ý trả phản hồi giống nhau
  cho mọi trường hợp (vd. đăng xuất bằng token không tồn tại hoặc của người khác — SPEC auth §3), body rỗng
  giúp không lộ thông tin.
- `[ProducesResponseType]` khai báo đúng mã ở bảng trên: `Status201Created` kèm kiểu body,
  `Status200OK` kèm kiểu body khi có, không kèm kiểu khi body rỗng; riêng `/api/auth/password-reset/request`
  khai báo `Status202Accepted` không có body.

## Shape lỗi — ProblemDetails (RFC 9457)

Mọi lỗi đều trả về ProblemDetails theo RFC 9457 (ADR-003):

- Content-Type `application/problem+json`; body luôn có `errorCode` và `traceId` (32 ký tự hex, khớp log).
- Trong `openapi.json`, mọi response 4xx/5xx khai media type `application/problem+json`, schema `ProblemDetails` có
  thêm `errorCode`, `traceId`, `errors`, `validationErrors` (hai cái sau chỉ có ở lỗi 400 validation).
- Lỗi do framework sinh ngoài controller cũng theo hợp đồng này: route không tồn tại 404 `Common.EndpointNotFound`,
  sai method 405 `Common.MethodNotAllowed`, media type không hỗ trợ 415 `Common.UnsupportedMediaType`.
- `type` luôn là `https://datatracker.ietf.org/doc/html/rfc9457` ở mọi lỗi, kể cả 404/405/415 do framework sinh:
  `CustomizeProblemDetails` gán đè link RFC 9110 mà ASP.NET tự điền (ADR-003, sửa đổi 2026-10-01).

### 1. Lỗi validation (HTTP 400)

Khi request có lỗi validation hoặc model binding, trả về HTTP 400 với cả `errors` chuẩn
và extension `validationErrors` có cấu trúc:

```json
{
  "type": "https://datatracker.ietf.org/doc/html/rfc9457",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errorCode": "Common.ValidationFailed",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
  "errors": {
    "email": ["Email format is invalid."],
    "items[0].quantity": ["Quantity must be greater than zero."]
  },
  "validationErrors": [
    {
      "field": "email",
      "code": "User.Email.InvalidFormat",
      "message": "Email format is invalid."
    },
    {
      "field": "items[0].quantity",
      "code": "Order.ItemsQuantity.OutOfRange",
      "message": "Quantity must be greater than zero."
    }
  ]
}
```

Quy tắc:
- `errors` giữ định dạng `IDictionary<string, string[]>` để tương thích hoàn toàn với ASP.NET
  `ValidationProblemDetails` và các thư viện HTTP client chuẩn
- `validationErrors` là mảng danh sách đối tượng: `{ field, code, message }`
- `code` có dạng **`{Aggregate}.{Field}.{Rule}`** — 3 đoạn (ADR-016). Ngoại lệ: lỗi model binding
  (`Common.InvalidJsonFormat`, `Common.InvalidInputType`, `Common.InvalidInput`) giữ 2 đoạn
- Một field có thể có nhiều lỗi (xuất hiện nhiều phần tử trong `validationErrors`)
- Tên `field` luôn dùng **camelCase** khớp hợp đồng JSON, bao gồm cả đường dẫn lồng nhau
  và phần tử mảng (ví dụ: `items[0].quantity`)
- `message` do backend sinh ra luôn viết bằng **tiếng Anh** (ADR-015)
- Nếu frontend chọn localize, FE dùng `code` để tra bảng dịch tiếng Việt và có fallback
  khi gặp mã chưa biết. Đây là hợp đồng giao tiếp giữa 2 repo, không tự suy ra từ việc code viết tiếng Anh
- **CẤM** đưa giá trị input nhạy cảm (mật khẩu, mã OTP, số thẻ, CCCD) vào `message` hay `code`
- **Bao quát cả lỗi JSON cú pháp không hợp lệ và model binding** (bảng đầy đủ: ADR-016 §4, sửa đổi 2026-09-29 và
  2026-10-01):
  - `errorCode` cấp gốc vẫn là `Common.ValidationFailed`; mã riêng nằm ở `validationErrors[].code`
  - Malformed JSON (sai cú pháp JSON) → `Common.InvalidJsonFormat`, message mô tả lỗi cú pháp mà không làm lộ
    stack trace
  - Sai kiểu dữ liệu (gửi chuỗi vào trường số nguyên, giá trị query không chuyển được) → `Common.InvalidInputType`,
    message cố định không chứa tên kiểu .NET, `field` chỉ rõ trường sai kiểu
  - `field` theo cùng quy tắc camelCase với lỗi FluentValidation: bỏ tiền tố `$.` (`$.Email` → `email`); không
    trả lỗi thừa mang tên tham số action (`command`)
  - "Bắt buộc" chỉ do FluentValidation quyết định (tắt `[Required]` ngầm của ASP.NET): body thiếu property bắt buộc
    hoặc gửi `null` → lỗi của validator, mã 3 đoạn (`User.Email.Required`). Property kiểu giá trị bắt buộc (vd. `bool`)
    khai nullable ở request/command kèm rule `NotNull`, vì kiểu giá trị thiếu field sẽ âm thầm nhận giá trị mặc định

### 2. Lỗi nghiệp vụ đơn lẻ (404, 409, 403, 500)

Mọi response lỗi nghiệp vụ mang `errorCode` lấy từ `Error.Code` (ADR-014):

```json
{
  "status": 409,
  "title": "Order has been shipped and cannot be cancelled.",
  "errorCode": "Order.AlreadyShipped",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736"
}
```

FE dựa vào `errorCode` để hiển thị thông báo tiếng Việt và quyết định hành vi —
**không** parse `title` (tiếng Anh, dành cho lập trình viên, có thể đổi bất cứ lúc nào).
`errorCode` vì vậy vừa là định danh lỗi vừa là **khoá dịch thuật** ở phía FE.

- Thêm mã mới → ➕ ADDED, không phá FE
- **Đổi tên hoặc xoá mã → 💥 BREAKING**, ghi `API-CHANGELOG.md` như đổi shape response
- Quy ước: `{Aggregate}.{TenLoi}` — không dấu, PascalCase (mã validation từng field: 3 đoạn, xem mục 1)
- Toàn bộ mã FE có thể nhận nằm ở **3 chỗ** (ADR-017) — đổi/xoá mã ở bất kỳ chỗ nào là 💥 BREAKING:

  | Thư mục | Mã | Xuất hiện ở |
  | --- | --- | --- |
  | `src/Domain/Errors/*Errors.cs` | Lỗi nghiệp vụ, 2 đoạn | `errorCode` |
  | `src/Application/Common/Validation/*ValidationCodes.cs`, `ValidationErrorCodes.cs` | Validation 3 đoạn; `Common.ValidationFailed`, `Common.Validation` | `validationErrors[].code`, `errorCode` |
  | `src/Api/Errors/ApiErrorCodes.cs` | Lỗi pipeline HTTP (JSON sai, 401, 403, route không tồn tại 404, 405, 415, 429, 500), 2 đoạn | `errorCode`, `validationErrors[].code` |
- Sai thông tin xác thực (mật khẩu, refresh token) trả **401** qua `ErrorType.Unauthorized`; vượt rate limit trả
  **429** `Common.TooManyRequests` kèm `Retry-After` (ADR-018). Endpoint có rate limit phải khai báo
  `[ProducesResponseType(429)]`
- Không bao giờ để stack trace lọt ra response
- Không tự chế format lỗi khác cho một endpoint riêng lẻ

## Shape phân trang — một kiểu duy nhất toàn hệ thống

```json
{
  "items": [],
  "metadata": {
    "pageNumber": 1,
    "pageSize": 20,
    "totalCount": 137,
    "totalPages": 7,
    "hasPreviousPage": false,
    "hasNextPage": true
  }
}
```

Không đặt tên khác (`data`, `results`, `orderList`) cho từng endpoint. Toàn bộ thông tin phân trang được gom vào object `metadata`.

## Media type, operationId, header CORS

| Khía cạnh | Quy ước |
| --- | --- |
| Request body | Tài liệu chỉ khai `application/json`. Runtime vẫn nhận `text/json` và `application/*+json`; không thêm 415 |
| Response thành công có body | `application/json` |
| Response lỗi | `application/problem+json` (mục "Shape lỗi") |
| operationId | `{Controller}_{Action}` (vd. `Auth_Login`, `Users_GetById`), sinh tự động từ tên controller/action, không trùng. Đổi tên action là đổi tên hàm client của FE: ghi `API-CHANGELOG.md` |
| Header FE cần đọc | Khai trong `WithExposedHeaders` của policy CORS (vd. `Retry-After` của 429). Không khai thì trình duyệt giấu header dù response có |

Sửa media type trong tài liệu bằng transformer của `Microsoft.AspNetCore.OpenApi`, **không** bằng `[Produces]`/`[Consumes]`:
hai attribute này đổi cả runtime. Đặt cả hai lên controller gốc thì response lỗi đi qua `ObjectResult` (400/401/404/409)
đổi sang `application/json`, request `text/json` bị 415, mà tài liệu vẫn còn `application/*+json` và lỗi vẫn khai
`application/json`.

### Ngoại lệ media FE-02 có phạm vi — duyệt 2026-11-15

Nguồn quyền: G0 của plan `2026-11-14-fe02-contract-fulfillment-implementation`, người dùng “duyệt quyết định cho cả 2 bước”; thiết kế D04/D13. Chỉ các cặp method/route sau khác bảng JSON mặc định:

- `POST /api/contract-document-uploads`: request `multipart/form-data` với một file và metadata bị giới hạn; success201 receipt JSON + Location.
- `GET /api/output-contracts/{id}/attachments/{attachmentId}/content`: success200 `application/octet-stream`, schema binary; attachment disposition, nosniff, private/no-store. Không public Blob redirect.

Mọi lỗi trước stream vẫn `application/problem+json`, errorCode/traceId; lỗi sau response headers không thể gửi ProblemDetails mới, phải kết thúc stream và log safe TraceId. Không mở exception theo cả controller/prefix/media wildcard. Transformer và contract validator phải xét chính xác method/route; các JSON endpoints cũ vẫn theo bảng trên. Multipart runtime binding chỉ trên upload action, không gắn Produces/Consumes chung controller làm đổi media lỗi hoặc JSON runtime cũ. Guards phải có cả positive exact-route và negative route/method-neighbor tests. Size/error/proxy limits theo SPEC API FE02 amendment v0.3; không đổi CONSTITUTION hay endpoint cũ.

## 🔴 Quy trình bắt buộc khi đổi hợp đồng

Bất kỳ thay đổi nào ở các mục sau đều là **breaking change**:

- Đổi tên hoặc kiểu của property trong DTO/response
- Thêm/xoá/đổi route endpoint
- Đổi mã lỗi hoặc điều kiện trả lỗi
- Đổi mã trạng thái thành công (vd. 200 ↔ 204)
- Thêm/đổi giá trị enum
- Đổi field bắt buộc ↔ không bắt buộc trong request

Phải làm đủ **ba việc trong cùng một commit**:

1. Thêm entry vào `API-CHANGELOG.md` (đánh dấu 💥 BREAKING / ➕ ADDED / 🔧 CHANGED)
2. Chạy `dotnet build` để regenerate `openapi.json`, **commit file đó**
3. Báo người dùng để họ sync repo FE (`npm run api:sync`)

Không chắc có breaking không → **ghi vào, đánh dấu 💥**, để người dùng quyết định.
Ghi thừa tốn 30 giây. Ghi thiếu thì FE hỏng lúc demo mà không ai biết vì sao.

## 🔴 OpenAPI — schema thiếu kiểu thì FE nhận `unknown`

Repo FE sinh TypeScript **từ `openapi.json`**. Nếu tài liệu sinh ra không mô tả đủ kiểu
dữ liệu, FE không có gì để sinh — toàn bộ lợi ích của ADR-004 mất sạch, mà build vẫn xanh
ở cả hai repo.

```csharp
// ❌ openapi.json không biết endpoint này trả về cái gì → FE nhận unknown
[HttpGet("{id:guid}")]
public async Task<IActionResult> GetById(Guid id, CancellationToken ct) => ...

// ✅ Khai báo đầy đủ MỌI nhánh response
[HttpGet("{id:guid}")]
[ProducesResponseType<OrderDetailDto>(StatusCodes.Status200OK)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public async Task<IActionResult> GetById(Guid id, CancellationToken ct) => ...
```

Quy tắc: **mọi action phải có `[ProducesResponseType]` cho mọi mã trạng thái nó có thể trả về**,
kể cả nhánh lỗi. Thiếu nhánh lỗi thì FE không biết shape `ProblemDetails` để xử lý.

Cụ thể (thêm 2026-09-25) — mã lỗi bắt buộc khai, kiểu body luôn là `ProblemDetails`:

| Điều kiện của action | Phải khai | Test tự kiểm? |
| --- | --- | --- |
| Có `[Authorize]` (ở class hoặc method), không có `[AllowAnonymous]` | 401 | ✅ |
| `[Authorize(Roles = …)]` hoặc `Policy = …` | 403 | ✅ |
| Nhận `[FromBody]` hoặc `[FromQuery]` là model (kể cả tham số kiểu phức hợp không gắn attribute — `[ApiController]` tự suy là body), hoặc command/query có validator | 400 | ✅ (body/query) |
| Có `[EnableRateLimiting]` | 429 | ✅ |
| Handler có nhánh trả `NotFound` (tìm theo id, `currentUser.Id`) | 404 | ❌ review |
| Lệnh lưu qua UoW mà sửa/xoá entity có `rowversion` (kể cả xoá/thu hồi refresh token) | 409 | ❌ review |
| Lỗi 500 | **không khai** — mọi action đều có thể, do `GlobalExceptionHandler` | — |

Phần "✅" được `ArchitectureTests` kiểm bằng reflection trên controller; phần "❌" kiểm khi review theo handler.
Logic suy mã của test phải được kiểm trên controller mẫu đặt trong project test, để các nhánh mà controller thật
chưa có (`[AllowAnonymous]` đè `[Authorize]`, `Policy`, `[FromQuery]` kiểu scalar, `ProducesResponseType<T>`…) vẫn
được chứng minh là bắt đúng — test quét controller thật xanh chưa nói lên điều đó.

Bật XML doc để mô tả đi kèm vào tài liệu:

```xml
<GenerateDocumentationFile>true</GenerateDocumentationFile>
<NoWarn>$(NoWarn);CS1591</NoWarn>
```

### Công cụ

.NET 10 dùng `Microsoft.AspNetCore.OpenApi` — **không phải Swashbuckle**:

```csharp
builder.Services.AddOpenApi();       // sinh tài liệu
app.MapOpenApi();                    // phục vụ tại /openapi/v1.json
```

Gói này **chỉ sinh tài liệu, không có giao diện**. Giao diện xem tài liệu trong Development
dùng **Swagger UI** (qua middleware `UseSwaggerUI(c => c.SwaggerEndpoint("/openapi/v1.json", "HQSCare API"))`
phục vụ static assets) và **chỉ bật ở môi trường Development**. Không gọi `AddSwaggerGen()`.
Tài liệu schema gốc vẫn do `Microsoft.AspNetCore.OpenApi` quản lý.

AI rất hay viết `AddSwaggerGen()`, `AddSecurityDefinition()`, `SwaggerDoc()` — **đó là API
của Swashbuckle, không tồn tại ở đây**. Với `Microsoft.AspNetCore.OpenApi`, muốn thêm
security scheme cho nút Authorize thì viết `IOpenApiDocumentTransformer`, không phải
`AddSecurityDefinition`.

### Tài liệu phải khớp code

`openapi.json` sinh lúc build và **được commit**. Nó là artifact, không phải file tạm:

- Sửa endpoint mà quên build lại → FE sync về bản cũ → lệch âm thầm
- Vì vậy DoD có mục "đã regenerate và commit `openapi.json`"
- Khi scaffold **phải triển khai** ba cổng kiểm chứng dưới đây; hiện repo chưa có API/CI,
  các dòng này là yêu cầu nghiệm thu, **không phải cơ chế đã chạy**

1. **BE CI — drift:** sinh schema từ code đang kiểm tra; generation lỗi hoặc thiếu file phải
   fail. So output với `src/Api/openapi.json` đã commit, drift phải fail. Không để diff nhầm
   đường dẫn hoặc file chưa tracked khiến job xanh giả
2. **Compatibility:** so schema mới với baseline của nhánh đích/phiên bản contract đã xác định,
   báo thay đổi có khả năng breaking. Không lấy schema mới làm baseline. Công cụ diff cần
   nghiên cứu/duyệt riêng; không tự thêm package ở bước viết tài liệu
3. **FE:** sync đúng version contract, regenerate types rồi build/test. Nếu schema vẫn cũ,
   FE có thể build xanh dù backend đã đổi; compiler cũng không phát hiện hết thay đổi ý nghĩa
   nghiệp vụ ngay cả khi schema mới, nên cần test hành vi

Nghiệm thu CI khi scaffold: contract không đổi phải pass; cố ý để schema commit cũ phải
fail; generation lỗi/thiếu output phải fail; thay đổi breaking phải xuất hiện trong báo cáo
compatibility. Nhánh dự án đầu tiên chưa có baseline phải được thiết lập tường minh,
không âm thầm bỏ qua kiểm tra cho các lần sau.

## Thiết kế DTO

- DTO riêng cho request và response, không dùng chung một class
- Không bao giờ trả entity Domain trực tiếp — lộ field nội bộ, lộ navigation property
- Response DTO là `record` với `init` property
- Không để `IEnumerable<T>` trong DTO — dùng `IReadOnlyList<T>` để serializer biết chắc số lượng

## Checklist trước khi báo xong

- [ ] Property camelCase, enum là string, số là JSON number; cấu hình JSON sửa ở chỗ dùng chung
- [ ] Tài liệu: request `application/json`, lỗi `application/problem+json`, mọi operation có `operationId`
- [ ] Mã thành công đúng bảng: tạo mới 201 + `Location`, còn lại 200 — không 204, không trả message thành công
- [ ] Mọi nhánh lỗi trả ProblemDetails
- [ ] Danh sách có phân trang dùng đúng shape chuẩn
- [ ] `openapi.json` đã regenerate và commit
- [ ] `API-CHANGELOG.md` có entry nếu shape đổi
- [ ] Đã nói rõ với người dùng nếu có 💥 BREAKING
