# ADR-018: Trạng thái bảo mật trên Redis, rate limit endpoint xác thực, và 401 cho lỗi xác thực

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt (người dùng chọn 2026-09-24: Redis cho trạng thái bảo mật, rate limit theo IP, thêm 401) · sửa đổi 2026-09-26: **mục 8** (thu hồi access token ngay, phiên đăng nhập) theo SPEC v0.5, người dùng duyệt 15:43 · sửa đổi 2026-09-27: **mục 2, 3, 8.2** (thông báo khoá theo `LockoutMinutes`, TTL Redis theo thời hạn refresh token cấu hình được, cấu hình sai dừng app) theo SPEC v0.6, người dùng duyệt 11:03 · sửa đổi 2026-10-01: **mục 5** (cấu hình rate limit và proxy sai dừng app) theo SPEC v0.7, người dùng duyệt 2026-10-02 16:04 |
| Ngày | 2026-09-24 · sửa 2026-09-26, 2026-09-27, 2026-10-01 |
| Liên quan | Bổ sung [ADR-009](ADR-009-unit-of-work-behaviour.md) (trạng thái bảo mật không đi qua UoW) · thay câu "memory cho local/dev" của [ADR-012](ADR-012-redis-cache-service.md) · [ADR-011](ADR-011-serilog-structured-logging.md) (exception chỉ log một lần — mục 8.4) · [ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) · [ADR-017](ADR-017-vi-tri-ma-loi-theo-layer-sinh-ra.md) · SPEC `feat-auth-account` v0.2, v0.5, v0.6, v0.7 · `.rules/auth.md` · `.rules/caching.md` · `docs/redis-setup.md` |
| Cơ chế kiểm tra dự kiến | `[Đã chạy đạt]` `AuthSecurityIntegrationTests` Scenario1–8 trên Redis thật (người duyệt chạy lại 2026-09-24; đã thử đỏ: bộ đếm không nguyên tử → Scenario2, 3; bỏ ghi mốc thu hồi → Scenario5) · build không cần Redis, app dừng khi thiếu Redis, không lộ mật khẩu — kiểm chứng tay · mục 8: `[Đã chạy đạt]` `TokenRevocationIntegrationTests` (9 AC v0.5 + mọi dòng bảng 8.5 + 3 nhánh thất bại không ghi mốc) và unit test 6 handler; người duyệt chạy lại 2026-09-27 (272/272 × 2). Đã thử đỏ 26 kiểu sửa hỏng: kiểm phiên trước reuse; log exception 2 lần; bắt lỗi Redis thành 401; so theo giây; `<` thay `≤`; `nbf` không lấy từ TimeProvider; ghi mốc ở nhánh thất bại… DB dev sau migration: `SessionId` riêng cho từng dòng, không `Guid.Empty` (kiểm chứng tay) · mục 2, 3, 8.2 (v0.6): `[Đã chạy đạt]` `TokenLifetimeIntegrationTests`, `LockoutMessageIntegrationTests`, `StartupConfigurationValidationIntegrationTests`; người duyệt chạy lại 2026-09-27 (326/326 × 2). Đã thử đỏ 15 kiểu sửa hỏng: TTL Redis kẹp 7 ngày; thông báo viết cứng 15 phút; bỏ `ValidateOnStart`; kiểm cấu hình sau migrate… · mục 5, cấu hình sai dừng app (v0.7): `[Đã chạy đạt]` `StartupConfigurationValidationIntegrationTests` (rate limit 0, -1, `abc`; proxy sai, rỗng, IPv4 thiếu số hoặc bát phân, giá trị đơn; có biến thể DB không tới được) + `RateLimiting_EachPolicyEnforcesItsOwnConfiguredLimit`; người duyệt chạy lại 2026-10-02 (477/477 × 2), 10 đột biến đỏ (2026-10-03, task C-5a) |

## Bối cảnh

Rà codebase 2026-09-24, thăm dò bằng HTTP thật: đăng ký user → sai mật khẩu 5 lần → đăng nhập
đúng trả **200**. Khoá tài khoản không hoạt động.

Nguyên nhân: handler ghi `AccessFailedCount` vào entity rồi trả `Result.Failure`, nhưng
`UnitOfWorkBehaviour` (ADR-009) chỉ commit khi thành công. Reuse detection của refresh token
(thu hồi mọi token rồi trả Failure) mắc cùng lỗi. Unit test không bắt được vì dùng lại một object
`User` trong bộ nhớ qua các lần gọi; không integration test nào đi qua nhiều request.

Cùng lúc: endpoint đăng nhập không có rate limit (vi phạm `.rules/auth.md`), và lỗi xác thực trả
400 trong khi SPEC và `.rules/auth.md` yêu cầu 401 (`ErrorType` không có loại 401).

Phương án đã cân nhắc cho trạng thái bảo mật:

| | Commit cả khi thất bại (marker) | Service tự `UPDATE` nguyên tử trên DB | **Redis (chọn)** |
| --- | --- | --- | --- |
| Request song song | ❌ trùng `RowVersion` → 409, lần thử không được đếm → lách khoá | ✅ | ✅ Lua script nguyên tử |
| Khớp `.rules/caching.md` | ❌ | ✅ | ✅ |
| Hết hạn tự động | ❌ | ❌ | ✅ TTL |

Chọn Redis: đúng hướng rule đã có (trạng thái bảo mật → abstraction nghiệp vụ riêng, nguyên tử, TTL),
và không làm nhiễu entity `User` bằng trạng thái tạm thời.

## Quyết định

### 1. Redis bắt buộc ở mọi môi trường

- Dev, test, production đều cần Redis. **Bỏ nhánh `AddDistributedMemoryCache()`** — kể cả cache DTO
  cũng dùng Redis (thay câu "memory cho local/dev" của ADR-012). Cache DTO lỗi Redis vẫn được rơi về DB.
- `ConnectionStrings:Redis` thiếu hoặc không kết nối được lúc khởi động → **app dừng với thông báo rõ**,
  không chạy tiếp ở chế độ thiếu bảo vệ. Cài đặt: `docs/redis-setup.md`.
  Phải kết nối **ngay lúc khởi động** (trước `app.Run`), không phải lúc request đầu tiên cần tới: singleton
  đăng ký bằng factory chỉ được tạo khi có người resolve.
- `appsettings.json` (chung cho mọi môi trường) để trống `ConnectionStrings:Redis`; chỉ
  `appsettings.Development.json` có `localhost:6379`. Production thiếu biến môi trường thì phải dừng, không được
  âm thầm kết nối `localhost`.
- Mọi key có tiền tố `Redis:KeyPrefix` (mặc định `hqscare:{EnvironmentName}`). Integration test đặt tiền tố
  riêng cho mỗi lần chạy để không đụng dữ liệu dev.
- Key **không chứa thông tin cá nhân**: email trong key thay bằng SHA-256 của email đã chuẩn hoá
  (`Trim().ToLowerInvariant()`), hex chữ HOA (`Convert.ToHexString`) — `docs/redis-setup.md` tính theo đúng dạng này.

### 2. Khoá tài khoản do đăng nhập sai — `ILoginAttemptService`

Interface ở `Application/Common/Interfaces/`, implementation Redis ở `Infrastructure/Security/`.

| Key | Giá trị | TTL |
| --- | --- | --- |
| `{prefix}:auth:login-fail:{emailHash}` | số lần sai | `FailureWindow`, đặt ở lần sai đầu tiên |
| `{prefix}:auth:lockout:{emailHash}` | thời điểm hết khoá (unix ms) | `LockoutDuration` |

- `RecordFailureAsync` là **một Lua script**: tăng bộ đếm, đặt TTL nếu là lần đầu; chạm ngưỡng thì tạo
  key lockout, xoá bộ đếm, trả thời điểm hết khoá. Không tách thành nhiều lệnh rời.
- Áp dụng cho **cả email không tồn tại** — hành vi giống hệt tài khoản có thật, không lộ email đã đăng ký.
- Ngưỡng đọc từ cấu hình `Security:Lockout` (`MaxFailedAttempts` = 5, `FailureWindowMinutes` = 15,
  `LockoutMinutes` = 15). Giá trị < 1 → app dừng lúc khởi động (SPEC v0.6). Thông báo của
  `User.AccountLockedTemporarily` ghi đúng `LockoutMinutes` đang cấu hình, không viết cứng.
- **Thứ tự bắt buộc trong login:**
  1. Email đang bị khoá → 403 `User.AccountLockedTemporarily` (không kiểm tra mật khẩu).
  2. Tải user; kiểm tra mật khẩu. **Không có user vẫn băm mật khẩu với một hash giả cố định** để thời
     gian phản hồi không lộ email tồn tại. Hash giả phải là **hash thật do `IPasswordHasher.HashPassword` sinh
     ra** (sinh một lần, dùng lại) — chuỗi không đúng định dạng làm `VerifyHashedPassword` trả về ngay, thời
     gian vẫn lộ.
  3. Sai (hoặc không có user) → `RecordFailureAsync`; vừa chạm ngưỡng → 403 `AccountLockedTemporarily`,
     chưa → 401 `User.InvalidCredentials`.
  4. Đúng mật khẩu nhưng `IsActive = false` → 403 `User.AccountLocked` (chỉ lộ trạng thái khi đã đúng mật khẩu).
  5. Thành công → `ResetAsync` (xoá bộ đếm), cấp token; phần ghi DB đi qua UoW như cũ.
- **Khoá tạm thời không chặn refresh token.** Kẻ tấn công gõ sai mật khẩu của nạn nhân không được làm
  văng các phiên đang đăng nhập hợp lệ của nạn nhân. Refresh chỉ chặn `IsActive = false`/đã xoá.
- Bỏ `User.AccessFailedCount`, `LockoutEnd`, `RecordLoginFailure`, `RecordLoginSuccess`, `IsLockedOut`;
  **migration mới** xoá hai cột (không sửa migration cũ).

### 3. Thu hồi cả họ refresh token khi phát hiện dùng lại — `ITokenRevocationService`

| Key | Giá trị | TTL |
| --- | --- | --- |
| `{prefix}:auth:refresh-revoked-before:{userId}` | mốc thời gian (unix ms) | bằng thời hạn refresh token (cấu hình `Auth:Tokens:RefreshTokenDays`, mặc định 7 ngày) |

- Phát hiện token đã thu hồi trong DB bị gửi lại → ghi mốc = thời điểm hiện tại → 401 `Auth.RefreshTokenReused`.
- Mọi refresh token có `CreatedAt` **≤ mốc** bị coi là đã thu hồi → 401 `Auth.InvalidRefreshToken`.
- Mốc chỉ được tăng, không giảm (ghi bằng script so sánh). Hết TTL thì mọi token cũ cũng đã hết hạn.
- Mốc lấy từ `TimeProvider` của app — **cùng nguồn giờ** với `RefreshToken.CreatedAt` trong DB — không dùng
  lệnh `TIME` của Redis; so sánh hai đồng hồ khác nhau sẽ lệch.
- DB vẫn giữ `RevokedAt` cho từng token (xoay vòng, đăng xuất, đổi mật khẩu, khoá, xoá mềm — đều ở
  nhánh thành công, đi qua UoW). Redis giữ **mốc thu hồi cả họ**: ghi ở nhánh thất bại (reuse) và, từ 2026-09-26,
  ở các nhánh thành công làm giảm quyền (mục 8.1).

### 4. Redis lỗi → từ chối, không bỏ qua

Lỗi Redis trong hai service trên ném exception, `GlobalExceptionHandler` trả 500 `Common.UnexpectedError`.
Không `try/catch` nuốt lỗi, không cho đăng nhập khi không kiểm tra được trạng thái khoá.
Từ 2026-09-26 áp dụng cả cho kiểm tra access token ở mỗi request (mục 8.4).

### 5. Rate limit endpoint xác thực

Rate limiter có sẵn của ASP.NET Core (không thêm package), fixed window, **tính theo IP client**:

| Policy | Endpoint | Mặc định |
| --- | --- | --- |
| `auth-login` | `POST /api/auth/login` | 30 request / 60 giây |
| `auth-refresh` | `POST /api/auth/refresh-token` | 60 request / 60 giây |
| `auth-register` | `POST /api/auth/register` | 20 request / 60 giây |

- Số liệu ở `RateLimiting:Policies:{Login|RefreshToken|Register}:{PermitLimit,WindowSeconds}` — nới được
  trước buổi demo mà không sửa code. Mỗi giá trị ≥ 1; sai → app dừng lúc khởi động, thông báo nêu đúng khoá
  (`IValidateOptions` + `ValidateOnStart()`; sửa đổi 2026-10-01, SPEC v0.7). Không kiểm thì giá trị 0 vẫn khởi động
  được, vì limiter chỉ được tạo ở request đầu tiên vào endpoint, và request đó trả 500.
- Vượt ngưỡng → **429** ProblemDetails, `errorCode: "Common.TooManyRequests"` (`ApiErrorCodes`, ADR-017),
  header `Retry-After`.
- Bộ đếm trong bộ nhớ từng instance — đúng khi chạy một instance. Nhiều instance cần limiter dùng Redis
  (thêm package → hỏi trước).
- **Điều kiện khi deploy sau proxy** (IIS, Nginx, ngrok, Cloudflare): cấu hình `ForwardedHeaders` chỉ tin
  proxy khai báo trong `ForwardedHeaders:KnownProxies`. Thiếu → mọi request mang IP của proxy, cả hệ thống
  chung một hạn mức. Cấm tin `X-Forwarded-For` từ bất kỳ nguồn nào.
  Mỗi phần tử của `KnownProxies` phải là một địa chỉ IP; phần tử sai → app dừng lúc khởi động, thông báo nêu khoá
  và giá trị sai (sửa đổi 2026-10-01, SPEC v0.7). Bỏ qua phần tử sai thì proxy thật không được tin, hậu quả như
  thiếu cấu hình. IPv4 phải viết đủ 4 số thập phân: `IPAddress.TryParse` nhận cả `10.1` (thành 10.0.0.1) và
  `010.0.0.1` (thành 8.0.0.1, hiểu là bát phân) (người duyệt đo 2026-10-02), nên kiểm thêm `ip.ToString() == giá trị`;
  IPv6 nhận mọi dạng `TryParse` được.

### 6. 401 cho lỗi xác thực

- Thêm `ErrorType.Unauthorized` và `Error.Unauthorized(code, desc)`; `ToActionResult()` map sang **401**.
- Chuyển sang `Unauthorized`: `User.InvalidCredentials`, `Auth.InvalidRefreshToken`, `Auth.RefreshTokenReused`.
- Giữ 403: `User.AccountLockedTemporarily`, `User.AccountLocked`.
- Đổi status code là 💥 BREAKING — ghi `API-CHANGELOG.md`; cập nhật `[ProducesResponseType]` (401, 429).

### 7. Kiểm tra bắt buộc (integration test, Redis thật)

| Kịch bản | Kỳ vọng |
| --- | --- |
| 5 lần sai **ở 5 request riêng** → lần 6 đúng mật khẩu | 403 `AccountLockedTemporarily` |
| 10 lần sai **gửi song song** | sau đó đăng nhập đúng vẫn bị 403 (mọi lần thử được đếm) |
| **Đúng `MaxFailedAttempts` (5) lần sai gửi song song** | sau đó đăng nhập đúng bị 403. Đây mới là test bắt được đếm thiếu: gửi 10 thì dù mất vài lần đếm vẫn chạm ngưỡng 5, test vẫn xanh |
| Redis tắt, khởi động app | app dừng với thông báo rõ (kiểm chứng tay, dán output vào plan) |
| Email không tồn tại, sai 5 lần | cùng hành vi 401 → 403 như email có thật |
| Xoay vòng token A → B, gửi lại A | 401 `RefreshTokenReused`; **sau đó gửi B cũng 401** (chứng minh mốc đã lưu) |
| Tài khoản bị khoá tạm thời vẫn refresh được phiên cũ | 200 |
| Vượt hạn mức với cấu hình thấp | 429 + `Retry-After` |
| Sai thông tin đăng nhập | 401 |

Test sai mật khẩu **không dùng tài khoản admin seed** — dùng tài khoản tạo riêng cho test.

### 8. Thu hồi access token ngay và phiên đăng nhập (sửa đổi 2026-09-26, SPEC v0.5)

Rà code 2026-09-26: access token còn dùng được tới 15 phút sau khi tài khoản bị khoá, bị xoá mềm, đổi mật khẩu hoặc
bị phát hiện dùng lại refresh token. Admin bị khoá còn tự mở khoá lại được trong khoảng đó, trái SPEC §2.

#### 8.1 Mốc thu hồi theo user áp dụng cho cả access token

- Dùng lại key ở mục 3 (`refresh-revoked-before:{userId}`). Không đổi tên key: đổi tên làm mất các mốc đang có lúc
  deploy.
- Access token có thời điểm cấp **≤ mốc** bị từ chối — cùng phép so với refresh token ở mục 3.
- Nơi ghi mốc:

| Thao tác | Nhánh | Ghi chú |
| --- | --- | --- |
| Gửi lại refresh token đã thu hồi (reuse) | thất bại | như mục 3 |
| Đổi mật khẩu | thành công | phiên đang gọi cũng bị đăng xuất (SPEC v0.5) |
| Admin vô hiệu hoá (`isActive = false`) | thành công | kích hoạt lại không ghi và không xoá mốc: token cũ vẫn bị từ chối |
| Admin xoá mềm | thành công | |

- **Quy tắc chung:** thao tác nào làm giảm quyền của một tài khoản phải ghi mốc, kể cả tính năng sau này (đổi role,
  admin đặt lại mật khẩu). Thiếu → token cũ giữ quyền cũ tới 15 phút.
- **Ghi trước khi UoW lưu** (người dùng chọn): handler gọi `RevokeAllAsync` sau khi thao tác domain thành công, trước
  khi trả `Result.Success`, dùng cùng `utcNow` với thao tác domain.
  - UoW lưu lỗi (409, lỗi DB) thì mốc vẫn còn: token bị thu hồi dù thay đổi không được lưu. Chấp nhận — người dùng
    đăng nhập lại.
  - Thứ tự ngược lại hỏng nặng hơn: lưu DB xong mà ghi Redis lỗi thì tài khoản đã khoá nhưng token vẫn sống.
  - Ghi Redis lỗi → exception → UoW không lưu → 500 (mục 4). Thao tác không xảy ra, người dùng thử lại.

#### 8.2 Phiên

- `RefreshToken.SessionId` (`uniqueidentifier`, bắt buộc): đăng nhập tạo mới; xoay vòng **giữ nguyên** `SessionId`
  của token cũ. Không lộ ra DTO. `RefreshToken.Create` từ chối `Guid.Empty`.
- Access token mang claim `sid` = `SessionId` của refresh token cấp cùng lúc.
- **Migration mới**, mỗi token đang có nhận **một giá trị riêng**.
  - ⚠️ Bẫy: migration EF tự sinh cho cột Guid bắt buộc dùng `defaultValue: Guid.Empty`. Khi đó mọi token cũ của mọi
    user chung một phiên, và một người đăng xuất đóng phiên của tất cả. Phải sửa migration để mỗi dòng có giá trị
    riêng, rồi kiểm bằng truy vấn (bảng 8.5).
  - Code mới luôn tự gán `SessionId`. Không để EF coi cột là do DB sinh: quên gán thì phải lỗi, không được âm thầm
    thành phiên mới.
- **Đăng xuất đóng phiên của access token đang gọi** (claim `sid`), không theo refresh token trong body — body có thể
  là token không tồn tại hoặc của người khác (SPEC v0.3). Refresh token trong body vẫn xử lý như v0.3.

| Key | Giá trị | TTL |
| --- | --- | --- |
| `{prefix}:auth:session-revoked:{userId}:{sessionId}` | thời điểm đóng (unix ms) | bằng thời hạn refresh token (cấu hình, mặc định 7 ngày) |

- Key có cả `userId`: nếu `SessionId` bị trùng giữa hai user, đóng phiên của người này không ảnh hưởng người kia.
- TTL đủ dài: phiên đã đóng thì không xoay vòng được nữa, nên refresh token cuối của phiên hết hạn chậm nhất sau đúng
  một thời hạn refresh token kể từ lúc đóng. Access token còn hết hạn sớm hơn.
- TTL lấy từ **cùng một** giá trị cấu hình với thời hạn refresh token (SPEC v0.6), không phải một con số riêng: TTL
  ngắn hơn thời hạn token thì mốc biến mất trước token, và token bị thu hồi dùng lại được.
- Ghi trước khi UoW lưu, như 8.1.
- **Làm mới token — thứ tự kiểm tra:**
  1. Token không tồn tại → 401 `Auth.InvalidRefreshToken`.
  2. `CreatedAt ≤` mốc của user → 401 `Auth.InvalidRefreshToken` (như cũ).
  3. Token đã thu hồi trong DB → reuse: ghi mốc cả họ → 401 `Auth.RefreshTokenReused` (như cũ).
  4. **Phiên đã đóng → 401 `Auth.InvalidRefreshToken`, không ghi mốc cả họ** (mới).
  5. Hết hạn, tài khoản bị khoá: như cũ.

  Bước 4 đứng sau bước 3, nên gửi lại refresh token đã đăng xuất vẫn là reuse (SPEC v0.3). Token của phiên đã đóng
  nhưng chưa bị thu hồi trong DB (lúc đăng xuất body chứa token khác) chỉ bị từ chối, không kéo theo phiên khác.

#### 8.3 Thời điểm cấp access token

- Claim riêng `iat_ms`: Unix milliseconds, số nguyên. `iat` chuẩn chỉ tới giây; so bằng giây thì token cấp lại trong
  cùng giây với mốc (đổi mật khẩu rồi đăng nhập lại ngay) bị chặn nhầm.
- `JwtTokenGenerator` lấy **một** giá trị `TimeProvider.GetUtcNow()` cho `iat`, `nbf`, `exp` và `iat_ms`. Trước sửa
  đổi này `iat`/`nbf` do `JwtSecurityTokenHandler` tự lấy từ đồng hồ hệ thống, nên test dùng `FakeTimeProvider` thấy
  hai đồng hồ khác nhau.

#### 8.4 Kiểm tra ở mỗi request đã xác thực

Chỉ chạy khi token đã hợp lệ (chữ ký, issuer, audience, hạn):

1. Thiếu hoặc sai định dạng `sub`, `sid` hoặc `iat_ms` → từ chối. Token cấp trước sửa đổi này rơi vào đây; FE làm mới
   token một lần như khi token hết hạn.
2. Đọc mốc của user và key phiên trong **một** lần gọi Redis (`MGET`).
3. `iat_ms ≤ mốc`, hoặc key phiên tồn tại → từ chối.

- Từ chối = **xác thực thất bại** (`AuthenticateResult.Fail`), không phải 403.
  - Endpoint cần đăng nhập → 401 `Auth.Unauthorized` qua `ProblemDetailsAuthorizationMiddlewareResultHandler` sẵn có.
  - Endpoint `[AllowAnonymous]` (đăng nhập, đăng ký, làm mới) vẫn chạy khi FE lỡ gửi kèm token cũ, nên người vừa bị
    thu hồi vẫn đăng nhập lại được.
- **Redis lỗi → exception lan ra → `GlobalExceptionHandler` → 500 `Common.UnexpectedError`**, log một lần (mục 4,
  ADR-011).
  - Không bắt rồi `Fail`: thành 401, FE đăng xuất người dùng trong khi lỗi nằm ở server.
  - Hệ quả: Redis lỗi thì mọi request mang access token hợp lệ đều 500, kể cả endpoint `[AllowAnonymous]`. Chấp nhận,
    vì đăng nhập và làm mới cũng đã 500.

**Vị trí: lớp con của `JwtBearerHandler`**, override `HandleAuthenticateAsync`: gọi `base` trước, chỉ kiểm khi base
thành công. Scheme `Bearer` dùng handler này thay cho `JwtBearerHandler`. Đã cân nhắc:

| Vị trí | Vấn đề |
| --- | --- |
| `JwtBearerEvents.OnTokenValidated` | `JwtBearerHandler` bắt mọi exception từ event, **log mức Error kèm exception** (EventId 3 `ProcessingMessageFailed`) rồi ném lại → `GlobalExceptionHandler` log lần hai. Trái ADR-011. Đã đối chiếu mã nguồn ASP.NET Core `release/10.0` |
| Middleware sau `UseAuthentication`, đổi `context.User` thành ẩn danh | Policy có `AuthenticationSchemes` tường minh làm `PolicyEvaluator` xác thực lại (lấy kết quả thành công đã cache) và **ghi đè `context.User`** → vượt qua kiểm tra |
| **Lớp con `JwtBearerHandler` (chọn)** | Kết quả thất bại được cache ở tầng xác thực, mọi policy và scheme thấy như nhau. Exception Redis nằm ngoài try/catch của base nên lan thẳng tới `GlobalExceptionHandler` |

#### 8.5 Kiểm tra bắt buộc (integration test, Redis thật)

Bổ sung cho các AC v0.5 ở SPEC §7:

| Kịch bản | Kỳ vọng |
| --- | --- |
| Cùng một access token trước và sau khi admin khoá tài khoản | 200 → 401 |
| Đổi mật khẩu rồi đăng nhập lại **cùng giây** với mốc (`FakeTimeProvider` qua factory, lệch vài mili-giây) | token mới 200. So bằng `iat` (giây) thì test này đỏ |
| Đăng nhập → làm mới → đăng xuất bằng access token **mới** | access token **cũ** (trước khi làm mới) cũng 401 — chứng minh xoay vòng giữ `SessionId` |
| Hai user; user A đăng xuất | access token của user B vẫn 200 |
| Redis lỗi khi kiểm access token | 500 `Common.UnexpectedError`; đúng **một** sự kiện log mang exception, không có sự kiện Error nào từ `JwtBearerHandler` |
| Token đúng chữ ký, còn hạn, thiếu `sid` hoặc `iat_ms` | 401 |
| Sau migration, trên DB dev (kiểm chứng tay, dán output vào plan) | số giá trị `SessionId` khác nhau = số dòng `RefreshTokens`; không dòng nào `Guid.Empty` |

## Hệ quả

- Mọi thành viên và máy chạy test phải có Redis (`docs/redis-setup.md`). Quên bật Redis → app không khởi động.
- Trạng thái khoá không còn trong bảng `Users` — xem bằng `redis-cli`, không xem bằng SQL.
- Hai nơi giữ trạng thái thu hồi: DB cho từng token, Redis cho mốc cả họ. Refresh phải kiểm tra cả hai.
- Status code đổi 400 → 401 cho 3 mã; FE chưa dùng nên tác động thấp.
- Mục 8:
  - Mỗi request đã xác thực thêm một lần gọi Redis (`MGET` hai key).
  - Redis thành điểm lỗi của mọi endpoint cần đăng nhập, không chỉ đăng nhập và làm mới.
  - Lúc deploy, mọi access token đang lưu hành bị 401 một lần; FE làm mới token.

## ⚠️ Rủi ro còn mở

- **Redis mất dữ liệu (khởi động lại, không bật persistence) thì mất mốc thu hồi và dấu phiên đã đóng** → họ token
  bị đánh cắp và access token của phiên đã đóng hợp lệ lại tới khi hết hạn. Dev chấp nhận; production phải bật AOF
  (`appendonly yes`).
- ~~Access token cấp trước thời điểm phát hiện dùng lại vẫn hợp lệ tối đa 15 phút~~ → đã xử lý ở mục 8 (2026-09-26).
- Đăng nhập hoặc làm mới đang chạy dở đúng lúc admin khoá tài khoản: handler đã đọc `IsActive = true` trước khi mốc
  được ghi, rồi cấp access token sau mốc → token đó sống tới 15 phút. Cửa sổ cỡ thời gian xử lý đăng nhập (chủ yếu là
  băm mật khẩu). Đóng hẳn phải đọc DB ở mỗi request — không làm.
- Nhiều instance lệch đồng hồ: mốc và `iat_ms` do các máy khác nhau ghi, lệch bao nhiêu thì cửa sổ lọt hoặc chặn nhầm
  quanh mốc bấy nhiêu. Hiện chạy một instance.
- Rate limit theo IP chặn nhầm người dùng chung IP (wifi trường, mạng di động) nếu đặt ngưỡng thấp.
