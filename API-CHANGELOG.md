# API-CHANGELOG

> Nhật ký thay đổi hợp đồng API. Đây là kênh liên lạc giữa repo BE và repo FE —
> hai repo không có commit chung nào, nên **file này là nơi duy nhất** để bên kia biết có gì đổi.
>
> **Quy tắc:** mọi thay đổi làm `openapi.json` khác đi đều phải ghi vào đây, trong cùng commit.
>
> Đánh dấu:
> - 💥 **BREAKING** — FE sẽ hỏng nếu không sửa. Phải báo ngay.
> - ➕ **ADDED** — thêm mới, FE không hỏng.
> - 🔧 **CHANGED** — đổi nhưng tương thích ngược.

---

## [Chưa phát hành]

- 🔧 **CHANGED** ForwardedHeaders chỉ tin proxy khai báo trong `ForwardedHeaders:KnownProxies` theo ADR-018 mục 5 và Task CLEAN-03e (SHA-256 `src/Api/openapi.json`: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`):
  - **Trước đây**: khi đã cấu hình `KnownProxies`, request đến từ `127.0.0.1` dù không khai báo vẫn được tin; `X-Forwarded-For` của nó được dùng làm IP client trong security log và làm khoá rate limit theo IP.
  - **Hành vi mới**: chỉ các IP trong `KnownProxies` được tin. Header từ nguồn khác, kể cả loopback, bị bỏ qua; IP kết nối được dùng.
  - **Triển khai**: proxy chạy cùng máy (IIS, Nginx trên localhost) phải khai báo `127.0.0.1` hoặc `::1` trong `KnownProxies`; nếu không, mọi request mang IP loopback và dùng chung một hạn mức.
  - Schema OpenAPI (`src/Api/openapi.json`) giữ nguyên.

- 💥 **BREAKING** Chặn tràn số offset phân trang `GET /api/users` (GetUsersPaged) theo Task CLEAN-01:
  - **Từ chối HTTP 400 Bad Request khi offset vượt quá `int.MaxValue`**: Trước đây, `GetUsersPagedQueryValidator` chỉ kiểm tra `PageNumber >= 1` và `PageSize` trong khoảng `1..100`. Khi client gửi tham số `pageNumber` lớn (ví dụ `pageNumber=42949674` với `pageSize=100`, offset toán học là `4,294,967,300`), theo phân tích số học và code thì phép nhân 32-bit `(pageNumber - 1) * pageSize` bị tràn số thành giá trị nhỏ `4`; kiểm chứng probe runtime đã đo được request nhận HTTP 200 OK thay vì bị từ chối lỗi (trong khi chưa đo body dữ liệu cụ thể hay literal `OFFSET 4` trong SQL).
  - **Hành vi mới**: Khi `pageNumber` và `pageSize` thoả mãn `((long)pageNumber - 1) * pageSize > int.MaxValue`, request bị từ chối ngay tại tầng Application validator với HTTP 400 Bad Request ProblemDetails (`Content-Type: application/problem+json`), mã lỗi gốc `errorCode: "Common.ValidationFailed"`, và mảng `validationErrors` chứa phần tử `{ field: "pageNumber", code: "Common.PageNumber.OutOfRange", message: "Page number is too large for the specified page size." }`.
  - **Phòng thủ đa tầng tại Repository**: `UserRepository.GetPagedListAsync` bổ sung kiểm tra tham số (`pageNumber < 1`, `pageSize < 1`, `checked(((long)pageNumber - 1) * pageSize) > int.MaxValue`) và ném `ArgumentOutOfRangeException(nameof(pageNumber))` khi được gọi trực tiếp với offset vượt giới hạn `int.MaxValue`, bảo vệ database trước các lời gọi trực tiếp từ code nội bộ.
  - **Schema OpenAPI (`src/Api/openapi.json`)**: Giữ nguyên không đổi (SHA-256: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`). Frontend không cần đổi kiểu dữ liệu TypeScript nhưng cần xử lý mã lỗi validation `Common.PageNumber.OutOfRange` trên trường `pageNumber` khi người dùng nhập số trang quá lớn.

- 🔧 **CHANGED** Số điện thoại rỗng hoặc toàn khoảng trắng lưu `null` theo SPEC feat-auth-account v0.7 (§3, §5) và Task C-5b (SHA-256 `src/Api/openapi.json`: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`):
  - **Lưu `null` khi số điện thoại rỗng**: Khi người dùng đăng ký tài khoản (`POST /api/auth/register`) hoặc cập nhật hồ sơ cá nhân (`PUT /api/account/me`) với trường `phoneNumber` là chuỗi rỗng `""` hoặc chỉ chứa khoảng trắng `"   "`, giá trị được chuẩn hoá và lưu vào cơ sở dữ liệu là `null`. Khi truy vấn thông tin (`GET /api/account/me`), trường `phoneNumber` trả về giá trị `null` thay vì chuỗi rỗng `""` như trước.
  - Số điện thoại hợp lệ lưu như cũ.
  - Schema OpenAPI (`src/Api/openapi.json`) giữ nguyên (SHA-256: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`).

- 🔧 **CHANGED** Đồng bộ `type` của lỗi 415 về RFC 9457 theo Task C-5a (SHA-256 `src/Api/openapi.json`: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`):
  - Thuộc tính `type` trong response body ProblemDetails khi gặp lỗi HTTP 415 Unsupported Media Type đã được đồng bộ chuẩn hoá thành `"https://datatracker.ietf.org/doc/html/rfc9457"` (trước đó là link RFC 9110 do ASP.NET Core MVC tự sinh: `https://tools.ietf.org/html/rfc9110#section-15.5.16`). Đảm bảo toàn bộ 100% các mã lỗi HTTP (4xx và 5xx) đều có cùng giá trị `type` duy nhất là RFC 9457, độc lập với header `Accept` của client.
  - Schema OpenAPI (`src/Api/openapi.json`) giữ nguyên (SHA-256: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`).

- 🔧 **CHANGED** Kiểm tra cấu hình Rate Limiting và Known Proxies khi khởi động theo SPEC feat-auth-account v0.7 và Task C-5a:
  - **Rate Limiting Policies**: Đọc qua options với `IValidateOptions` và `ValidateOnStart()` cho các policy xác thực (`RateLimiting:Policies:Login:PermitLimit`, `RateLimiting:Policies:Login:WindowSeconds`, `RateLimiting:Policies:RefreshToken:PermitLimit`, `RateLimiting:Policies:RefreshToken:WindowSeconds`, `RateLimiting:Policies:Register:PermitLimit`, `RateLimiting:Policies:Register:WindowSeconds`). Mọi giá trị phải là số nguyên `>= 1` (mặc định giữ nguyên: 30/60 cho Login, 60/60 cho RefreshToken, 20/60 cho Register). Cấu hình nhỏ hơn 1 hoặc sai kiểu chuỗi (không thể chuyển đổi sang int) sẽ khiến ứng dụng dừng ngay lập tức tại bước kiểm tra khởi động trước khi migrate database, và thông báo lỗi nêu đích danh khoá cấu hình bị sai.
  - **Forwarded Headers Known Proxies**: Khai báo danh sách qua `ForwardedHeaders:KnownProxies`. Mỗi phần tử trong danh sách bắt buộc phải là một địa chỉ IP hợp lệ (IPv4 chuẩn 4 phần hoặc IPv6). Phần tử rỗng, địa chỉ IP sai định dạng (ví dụ `not-an-ip`, `10.0.0`, octal `010.0.0.1`) khiến ứng dụng dừng ngay lúc khởi động kèm thông báo chỉ rõ khoá và giá trị sai trong dấu nháy đơn (`'val'`). Nếu cấu hình giá trị đơn (scalar) thay vì danh sách, ứng dụng dừng và hướng dẫn cú pháp dạng mảng (ví dụ qua biến môi trường: `ForwardedHeaders__KnownProxies__0`). Khi không cấu hình proxy, middleware `UseForwardedHeaders` không được kích hoạt như trước.

- 💥 **BREAKING** FluentValidation là nguồn duy nhất cho "bắt buộc", sửa ChangePassword, bắt buộc `isActive` theo Task C-4 (SHA-256 `src/Api/openapi.json`: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`):
  - **Tắt `[Required]` ngầm của ASP.NET Core MVC**: Bật cấu hình `options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true`. Khi request body JSON thiếu property chuỗi bắt buộc (ví dụ: `POST /api/auth/login` thiếu trường `email`), lỗi validation do FluentValidation trực tiếp xử lý và trả về mã lỗi 3 đoạn theo field (ví dụ: `field: "email"`, `code: "User.Email.Required"`, `message: "Email is required."`), thay vì mã 2 đoạn `Common.InvalidInput` của ASP.NET Core `[Required]`. Dọn dẹp hoàn toàn cơ chế lọc tên tham số action body (`bodyParamNames`, `IsBodyParamEntry`) trong `InvalidModelStateResponseFactory`. Các tham số query/route khi gửi giá trị rỗng (ví dụ `GET /api/users?pageNumber=`) tiếp tục trả về mã `Common.InvalidInput` (`"The value '' is invalid."`).
  - **Cô lập kiểm tra ChangePassword**: `ChangePasswordCommandValidator` tách riêng rule `NotEqual(x => x.CurrentPassword)` với điều kiện `.When(x => !string.IsNullOrEmpty(x.NewPassword))`. Khi `newPassword` thiếu hoặc rỗng, validation chỉ trả về các lỗi bắt buộc và chính sách mật khẩu, không còn kèm mã lỗi `User.NewPassword.SameAsCurrent` gây hiểu nhầm (khi thiếu `newPassword` chỉ trả `User.NewPassword.Required`; khi `newPassword` là chuỗi rỗng trả `User.NewPassword.Required` và 5 lỗi chính sách mật khẩu). Khi `newPassword` có giá trị và trùng với `currentPassword`, tiếp tục trả mã lỗi `User.NewPassword.SameAsCurrent`.
  - **Bắt buộc trường `isActive` (`PUT /api/users/{id}/status`)**: Chuyển `isActive` trong `UpdateUserStatusRequest` và `UpdateUserStatusCommand` sang kiểu `bool?` nullable và bổ sung rule `NotNull()` trong validator với mã `User.IsActive.Required` (`"Active status is required."`). Khi gửi request với body rỗng `{}` hoặc `{"isActive": null}`, API từ chối với HTTP 400 ProblemDetails và trạng thái hoạt động của user trong database được bảo vệ giữ nguyên (không bị vô hiệu hóa ngầm như trước). Gửi chuỗi không hợp lệ `{"isActive": "true"}` trả về HTTP 400 `Common.InvalidInputType`.
  - **Thay đổi Schema `openapi.json`**: Thuộc tính `UpdateUserStatusRequest.properties.isActive` đổi schema kiểu dữ liệu từ `"type": "boolean"` sang `"type": ["null", "boolean"]`, và vẫn nằm trong danh sách `required: ["isActive"]`. Mã băm SHA-256 mới của `src/Api/openapi.json`: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A` (mã băm trước đó: `74CF22C08F3BF2FC6B75F1657CA78DFA2166030CA6FAE5808C32EE0CFEAA085F`).
  - **Đồng bộ phía Frontend**: Chạy `npm run api:sync` để cập nhật client TypeScript từ `openapi.json` mới; FE cần cập nhật xử lý mã lỗi validation khi thiếu field sang mã 3 đoạn (`User.*.Required`) thay vì `Common.InvalidInput`.

- 💥 **BREAKING** Hợp đồng lỗi và OpenAPI cho Frontend theo Task C-3 (SHA-256 `src/Api/openapi.json`: `74CF22C08F3BF2FC6B75F1657CA78DFA2166030CA6FAE5808C32EE0CFEAA085F`):
  - **operationId mới**: Toàn bộ 11 operation trong API được gắn `operationId` duy nhất theo định dạng `{Controller}_{Action}` (ví dụ: `Auth_Login`, `Auth_Register`, `Users_GetUsers`, `Account_GetMyProfile`) sinh tự động qua transformer `OpenApiOperationIdTransformer`. Thay đổi này làm đổi tên các hàm client API do FE sinh ra (đây là giả định dựa trên cơ chế sinh code client từ openapi.json của các công cụ như `ng-openapi-gen`; FE cần kiểm tra lại tên hàm thực tế sau khi sinh).
  - **Số nguyên chỉ nhận JSON number (Strict)**: Đồng bộ cấu hình `JsonNumberHandling.Strict` cho cả MVC (`AddJsonOptions`) và bộ sinh tài liệu OpenAPI (`ConfigureHttpJsonOptions`). Body JSON gửi số nguyên dạng chuỗi (ví dụ `{"n":"1"}`) sẽ bị từ chối bằng HTTP 400 `Common.InvalidInputType`. Loại bỏ hoàn toàn kiểu `string` khỏi các schema số nguyên trong `openapi.json` (`PaginationMetadata`, `ProblemDetails.status`, tham số query `PageNumber`, `PageSize`). Query string và route params vẫn nhận chuỗi số bình thường.

- ➕ **ADDED** Hợp đồng lỗi và OpenAPI cho Frontend theo Task C-3:
  - **Schema lỗi trong openapi.json**: Bổ sung đầy đủ 4 thuộc tính mở rộng vào schema `ProblemDetails`: `errorCode` (string), `traceId` (string), `errors` (object: string → string[]), `validationErrors` (array: `{ field, code, message }`). Mọi response lỗi 4xx/5xx khai báo media type duy nhất `application/problem+json` trỏ tới `#/components/schemas/ProblemDetails`.
  - **Lỗi framework ngoài controller bất kể Accept**: Bổ sung handler cho `UseStatusCodePages` và `CustomizeProblemDetails` để chuẩn hóa các lỗi framework ngoài controller: Route không tồn tại (404) trả về `Common.EndpointNotFound`, sai method HTTP (405) trả về `Common.MethodNotAllowed`, media type không hỗ trợ (415) trả về `Common.UnsupportedMediaType`. Tất cả đều trả Content-Type `application/problem+json`, `traceId` 32 ký tự hex W3C bất kể giá trị header `Accept` của client (kể cả khi không gửi `Accept`, gửi `text/plain`, `text/html`, `application/json` hay `application/problem+json`), có fallback `Common.UnexpectedError` (5xx) và `Common.InvalidInput` (4xx).
  - **CORS expose Retry-After**: Cấu hình CORS `FrontendPolicy` bổ sung `WithExposedHeaders("Retry-After")` trong khi vẫn duy trì `AllowCredentials`, cho phép client JavaScript/Angular đọc được header `Retry-After` khi nhận phản hồi HTTP 429 Too Many Requests.

- 🔧 **CHANGED** Hợp đồng lỗi và OpenAPI cho Frontend theo Task C-3:
  - **Media type trong openapi.json**: Khai báo `requestBody` và response 2xx có nội dung duy nhất `application/json` (loại bỏ `text/json`, `application/*+json`, `text/plain` khỏi hợp đồng tài liệu). Hành vi runtime giữ nguyên: vẫn chấp nhận `text/json` và `application/*+json` cho request body và trả về `application/json`.
  - **Đồng bộ phía Frontend**: Chạy `npm run api:sync` để tái tạo client TypeScript từ `openapi.json` (SHA-256: `74CF22C08F3BF2FC6B75F1657CA78DFA2166030CA6FAE5808C32EE0CFEAA085F`).

- 💥 **BREAKING** Chuẩn hoá định dạng đường dẫn thuộc tính và phân loại lỗi model binding theo ADR-016 §4:
  - Chuẩn hoá `field` trong `validationErrors` và key trong `errors` sang camelCase chuẩn bằng `PropertyPathNormalizer` (bỏ tiền tố JSON `$` / `$.`, camelCase từng phân đoạn, giữ nguyên chỉ số mảng: `$.Items[0].Name` → `items[0].name`, `$.Email` → `email`). Lỗi ở cấp toàn bộ body trả về `field: ""` thay vì `field: "$"`.
  - Luôn loại bỏ lỗi dư thừa mang tên tham số action `[FromBody]` (như `command: "The command field is required."` hoặc `request`), không đưa vào response; khi thiếu body hoặc body là JSON `null`, gán trường `field: ""` mang thông báo thiếu body.
  - Phân loại chính xác mã lỗi model binding trong `validationErrors[].code`:
    - JSON sai cú pháp: mã `Common.InvalidJsonFormat`, `field: ""`, giữ nguyên thông báo vị trí lỗi từ bộ phân tích JSON (không chứa tên kiểu .NET).
    - Giá trị sai kiểu (trong body JSON hoặc query string/route): mã `Common.InvalidInputType`, thông báo chuẩn hoá cố định `"The value has an invalid type."` (không còn làm lộ tên class .NET nội bộ).
    - Thiếu body hoặc JSON `null`: mã `Common.InvalidInput`, `field: ""`.
    - Còn lại (ví dụ body thiếu hẳn một property bắt buộc: `[Required]` ngầm của kiểu tham chiếu non-nullable): mã `Common.InvalidInput`, đường dẫn đã chuẩn hoá.
  - Hợp đồng `ProblemDetails` giữ nguyên cấu trúc, schema OpenAPI không đổi (`src/Api/openapi.json` giữ nguyên).
  - FE cần: Ánh xạ lỗi vào form theo tên trường camelCase thống nhất giữa lỗi model binding và FluentValidation; xử lý các mã lỗi 2 đoạn `Common.InvalidJsonFormat`, `Common.InvalidInputType`, `Common.InvalidInput` như thông báo chung hoặc thông báo trường.
- 🔧 **CHANGED** Thông báo khóa tài khoản tạm thời (`User.AccountLockedTemporarily` - HTTP 403 Forbidden) theo SPEC feat-auth-account v0.6 (§7):
  - Nội dung thông báo `title` trong ProblemDetails ghi số phút tương ứng với giá trị cấu hình `Security:Lockout:LockoutMinutes` (mặc định 15 phút, ví dụ: "Account is temporarily locked due to too many failed login attempts. Please try again after {minutes} minutes.") cho cả hai nhánh: khi vừa chạm ngưỡng khóa đăng nhập và khi gửi yêu cầu trong thời gian tài khoản đang bị khóa.
  - Mã lỗi định danh không đổi: `errorCode: "User.AccountLockedTemporarily"`.
- 🔧 **CHANGED** Thời hạn token cấu hình được qua `Auth:Tokens` theo SPEC feat-auth-account v0.6 (§7) (mặc định không đổi):
  - `Auth:Tokens:AccessTokenMinutes`: cấu hình thời hạn của access token (mặc định 15 phút, cho phép từ 1 đến 60 phút).
  - `Auth:Tokens:RefreshTokenDays`: cấu hình thời hạn của refresh token và thời gian sống (TTL) tương ứng của các key thu hồi token trên Redis (mặc định 7 ngày, cho phép từ 1 đến 30 ngày).
  - Hợp đồng `AuthResponseDto`, schema OpenAPI và giá trị mặc định được giữ nguyên.
- 🔧 **CHANGED** Kiểm tra cấu hình nghiêm ngặt khi ứng dụng khởi động (`ValidateOnStart`) theo SPEC feat-auth-account v0.6 §4, §7:
  - Ứng dụng dừng khởi động ngay lập tức nếu thiếu hoặc sai bất kỳ cấu hình nào sau đây: `Jwt:Key` (bắt buộc, base64 >= 32 byte), `Jwt:Issuer`, `Jwt:Audience`, `Auth:Tokens:AccessTokenMinutes` (1–60), `Auth:Tokens:RefreshTokenDays` (1–30), `Security:Lockout:MaxFailedAttempts` (>= 1), `Security:Lockout:FailureWindowMinutes` (>= 1), `Security:Lockout:LockoutMinutes` (>= 1), `RequestLogging:SlowRequestThresholdMilliseconds` (>= 1).
  - Thông báo dừng khởi động luôn chỉ rõ tên key cấu hình cụ thể bị sai; loại bỏ các giá trị tự động sửa lỗi (silent fallbacks).
- 🔧 **CHANGED** Thu hồi access token ngay lập tức và theo dõi phiên đăng nhập theo ADR-018 §8 và SPEC feat-auth-account v0.5:
  - Access token cấp mới bổ sung các claim `sid` (Session ID của phiên đăng nhập) và `iat_ms` (thời điểm cấp tính theo Unix milliseconds).
  - Thu hồi hiệu lực ngay lập tức: Access token bị từ chối bằng HTTP 401 Unauthorized ngay khi:
    - Người dùng đăng xuất qua `POST /api/auth/logout`: Thu hồi access token và refresh token của chính phiên đăng nhập đang gọi; các phiên đăng nhập khác của cùng tài khoản trên thiết bị khác vẫn hoạt động bình thường.
    - Đổi mật khẩu thành công qua `POST /api/account/change-password`: Thu hồi toàn bộ access token và refresh token trên mọi phiên đăng nhập của tài khoản; đổi mật khẩu xong FE về màn đăng nhập.
    - Quản trị viên vô hiệu hóa tài khoản (`PUT /api/users/{id}/status` với `isActive = false`) hoặc xóa mềm tài khoản (`DELETE /api/users/{id}`): Thu hồi toàn bộ access token và refresh token trên mọi phiên của tài khoản bị tác động.
    - Phát hiện refresh token cũ bị gửi lại (Token Reuse Detection) trên `POST /api/auth/refresh-token`: Thu hồi toàn bộ phiên đăng nhập của tài khoản.
  - Redis lỗi → endpoint cần đăng nhập trả 500 `Common.UnexpectedError`.
  - Tương thích ngược: Access token cũ lưu hành trước phiên bản này (thiếu claim `sid` hoặc `iat_ms`) sẽ nhận HTTP 401 Unauthorized. Phía Frontend chỉ cần thực hiện làm mới token qua `POST /api/auth/refresh-token` một lần để nhận cặp token mới.
  - Schema OpenAPI, route, HTTP method và shape response DTO không thay đổi (giữ nguyên hợp đồng `openapi.json`).
- ➕ **ADDED** Khai báo đầy đủ response lỗi OpenAPI (`[ProducesResponseType(typeof(ProblemDetails), ...)]`) cho các action theo ADR-003, ADR-014, ADR-018 và `.rules/api-contract.md`:
  - `POST /api/auth/login`: bổ sung HTTP 409 Conflict (nhánh dọn refresh token hết hạn có thể xung đột lưu qua UoW).
  - `POST /api/auth/logout`: bổ sung HTTP 400 Bad Request, 401 Unauthorized, 409 Conflict.
  - `GET /api/account/me`: bổ sung HTTP 401 Unauthorized.
  - `PUT /api/account/me`: bổ sung HTTP 401 Unauthorized, 404 Not Found, 409 Conflict.
  - `POST /api/account/change-password`: bổ sung HTTP 401 Unauthorized, 404 Not Found, 409 Conflict.
  - `GET /api/users`: bổ sung HTTP 401 Unauthorized.
  - `GET /api/users/{id}`: bổ sung HTTP 400 Bad Request, 401 Unauthorized, 403 Forbidden.
  - `PUT /api/users/{id}/status`: bổ sung HTTP 401 Unauthorized, 403 Forbidden, 409 Conflict.
  - `DELETE /api/users/{id}`: bổ sung HTTP 401 Unauthorized, 403 Forbidden, 409 Conflict.
  - Toàn bộ body lỗi khai báo chuẩn `ProblemDetails`. Thay đổi chỉ bổ sung metadata tài liệu OpenAPI, giữ nguyên mã/body thành công, route, HTTP method và toàn bộ hành vi xử lý của mọi action.
  - Phía Frontend: Chạy `npm run api:sync` để đồng bộ hợp đồng TypeScript types mới nhất từ `openapi.json`.
- ➕ **ADDED** Response HTTP 409 Conflict trên `POST /api/auth/refresh-token`:
  - Trả về ProblemDetails với `errorCode: "Common.ConcurrencyConflict"` khi có hai hoặc nhiều yêu cầu làm mới gửi đồng thời với cùng một refresh token (nhánh lưu sau nhận 409 qua optimistic concurrency).
  - Yêu cầu phía Frontend (SPEC auth §4): FE chỉ được có một lần làm mới đang chạy tại một thời điểm trên mọi tab (single-flight), lưu cặp token mới ở nơi mọi tab cùng đọc. Nhận 409 từ `refresh-token` thì không gửi lại token cũ mà chờ và dùng token do lần làm mới kia lưu. Gửi lại token cũ sau khi nó đã xoay vòng là reuse → mọi phiên của user bị thu hồi (§3).
- 🔧 **CHANGED** `traceId` trong ProblemDetails: Chuẩn hóa định dạng giá trị `traceId` trả về sang chuẩn W3C 32 ký tự hex (`Activity.Current.TraceId`, ví dụ `4bf92f3577b34da6a3ce929d0e0e4736`) thay vì chuỗi W3C Id đầy đủ (`00-…-…-00`). Schema OpenAPI không đổi (`traceId: string`).
- ➕ **ADDED** `User.CannotDeactivateSelf` (HTTP 400 Bad Request) trên `PUT /api/users/{id}/status`:
  - Chặn quản trị viên tự vô hiệu hóa tài khoản của chính mình (`id == currentUser.Id && !isActive`).
  - Trả về ProblemDetails với `errorCode: "User.CannotDeactivateSelf"`.

<!--
Ví dụ định dạng — xoá khi bắt đầu ghi thật:

### 2026-03-20
- 💥 **BREAKING** `GET /api/orders` — đổi `orderList` → `items` để thống nhất shape phân trang
  - FE cần: chạy `npm run api:sync`, sửa chỗ đọc `res.orderList`
  - Commit: abc1234
- ➕ **ADDED** `POST /api/orders/{id}/cancel` — huỷ đơn, trả 409 nếu đơn đã giao
- 🔧 **CHANGED** `OrderDto.note` — nới max length 200 → 500
-->

### 2026-09-24

- 💥 **BREAKING** `POST /api/auth/login`, `POST /api/auth/refresh-token` — Chuyển HTTP Status Code của 3 mã lỗi xác thực từ 400 (Bad Request) sang 401 (Unauthorized) theo ADR-018:
  - `User.InvalidCredentials` (khi email hoặc mật khẩu không đúng): trả 401 thay vì 400.
  - `Auth.InvalidRefreshToken` (khi refresh token không hợp lệ hoặc đã bị thu hồi): trả 401 thay vì 400.
  - `Auth.RefreshTokenReused` (khi phát hiện refresh token đã thu hồi bị gửi lại): trả 401 thay vì 400.
  - FE cần: Cập nhật HTTP interceptor / auth guard để xử lý mã 401 cho các trường hợp xác thực thất bại hoặc phiên hết hạn. Chuỗi mã lỗi trong trường `errorCode` của ProblemDetails được giữ nguyên.
- ➕ **ADDED** HTTP 429 Too Many Requests và mã lỗi `Common.TooManyRequests` — Áp dụng Rate Limiting bảo vệ các endpoint xác thực theo IP client (ADR-018):
  - `POST /api/auth/login` (mặc định 30 req / 60 giây)
  - `POST /api/auth/refresh-token` (mặc định 60 req / 60 giây)
  - `POST /api/auth/register` (mặc định 20 req / 60 giây)
  - Khi vượt hạn mức, API trả về HTTP 429 ProblemDetails (`type: https://datatracker.ietf.org/doc/html/rfc9457`, `errorCode: "Common.TooManyRequests"`) kèm header `Retry-After` (số giây cần chờ).
  - FE cần: Hiển thị thông báo phù hợp khi gặp lỗi 429 và có thể đọc header `Retry-After` để hiển thị thời gian chờ.
- 💥 **BREAKING** `validationErrors[].code` — Chuẩn hóa mã lỗi validation từng field sang định dạng 3 đoạn `{Aggregate}.{Field}.{Rule}` theo ADR-016 (trước đây trả về tên validator nội bộ của FluentValidation như `NotEmptyValidator`, `EmailValidator`).
  - FE cần: Cập nhật bảng dịch i18n tra cứu theo mã lỗi 3 đoạn mới. Các mã model binding do ASP.NET sinh (`Common.InvalidJsonFormat`, `Common.InvalidInputType`, `Common.InvalidInput`) vẫn giữ 2 đoạn.
  - Danh mục 26 mã lỗi validation mới được hỗ trợ:
    - `User.Email.Required`
    - `User.Email.InvalidFormat`
    - `User.Email.TooLong`
    - `User.Password.Required`
    - `User.Password.TooShort`
    - `User.Password.MissingUppercase`
    - `User.Password.MissingLowercase`
    - `User.Password.MissingDigit`
    - `User.Password.MissingSpecialChar`
    - `User.FullName.Required`
    - `User.FullName.TooLong`
    - `User.PhoneNumber.TooLong`
    - `User.PhoneNumber.InvalidFormat`
    - `User.CurrentPassword.Required`
    - `User.NewPassword.Required`
    - `User.NewPassword.TooShort`
    - `User.NewPassword.MissingUppercase`
    - `User.NewPassword.MissingLowercase`
    - `User.NewPassword.MissingDigit`
    - `User.NewPassword.MissingSpecialChar`
    - `User.NewPassword.SameAsCurrent`
    - `Auth.RefreshToken.Required`
    - `User.Id.Required`
    - `Common.PageNumber.OutOfRange`
    - `Common.PageSize.OutOfRange`
    - `Common.SearchTerm.TooLong`

### 2026-09-22

- ➕ **ADDED** `POST /api/auth/register` — Đăng ký tài khoản người dùng mới (vai trò mặc định Customer - tạm thời), trả về `201 Created` kèm id người dùng.
- ➕ **ADDED** `POST /api/auth/login` — Đăng nhập hệ thống, trả về `200 OK` kèm `AuthResponseDto` (`accessToken`, `refreshToken`, `expiresAt`, `role`). Khóa tài khoản 15 phút nếu nhập sai liên tiếp 5 lần.
- ➕ **ADDED** `POST /api/auth/refresh-token` — Làm mới cặp token với cơ chế xoay vòng (token rotation) và phát hiện token bị đánh cắp (reuse detection).
- ➕ **ADDED** `POST /api/auth/logout` — Đăng xuất, thu hồi refresh token của phiên hiện tại.
- ➕ **ADDED** `GET /api/account/me` — Lấy thông tin hồ sơ người dùng hiện tại từ JWT (`UserProfileDto`).
- ➕ **ADDED** `PUT /api/account/me` — Cập nhật thông tin cá nhân (`FullName`, `PhoneNumber`).
- ➕ **ADDED** `POST /api/account/change-password` — Đổi mật khẩu tài khoản và thu hồi toàn bộ refresh token khác của tài khoản đó.
- ➕ **ADDED** `GET /api/users` — [Admin] Xem danh sách người dùng phân trang `PaginatedList<UserDto>`.
- ➕ **ADDED** `GET /api/users/{id}` — [Admin] Xem thông tin chi tiết một người dùng.
- ➕ **ADDED** `PUT /api/users/{id}/status` — [Admin] Khóa hoặc kích hoạt lại tài khoản người dùng (`IsActive`).
- ➕ **ADDED** `DELETE /api/users/{id}` — [Admin] Xóa mềm người dùng (`Soft Delete`), cấm Admin tự xóa chính mình.
- 🔧 **CHANGED** `PaginatedList<T>`: Gom các trường thông tin phân trang (`pageNumber`, `pageSize`, `totalCount`, `totalPages`, `hasPreviousPage`, `hasNextPage`) vào object lồng `metadata` thay vì để phẳng ở root level (`{ items, metadata }`). FE đọc thông tin phân trang từ `res.metadata`.
- 🔧 **CHANGED** `OpenAPI`: Bổ sung `OpenApiOperationSecurityTransformer` tự động gắn `SecurityRequirement` (JWT Bearer) cho toàn bộ các endpoint yêu cầu `[Authorize]`, giúp Swagger UI hiển thị ổ khóa và gửi kèm Header Authorization chuẩn xác.

---

## Quy ước dành cho AI agent

Khi bạn sửa bất kỳ thứ gì thuộc các mục sau, **bắt buộc** thêm entry vào phần "Chưa phát hành":

- Tên hoặc kiểu của property trong DTO/response
- Thêm/xoá/đổi route endpoint
- Đổi mã lỗi hoặc điều kiện trả lỗi
- Đổi enum (thêm giá trị, đổi tên giá trị)
- Đổi field bắt buộc/không bắt buộc trong request

Không chắc thay đổi có breaking không → ghi vào, đánh dấu 💥, để người dùng quyết định.
Ghi thừa thì tốn 30 giây. Ghi thiếu thì FE hỏng lúc demo.
