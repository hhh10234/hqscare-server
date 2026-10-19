# .rules/auth.md — Xác thực JWT & phân quyền

> Áp dụng khi: viết endpoint mới, viết Command/Query, cấu hình authentication,
> hoặc bất cứ khi nào code cần biết "người dùng hiện tại là ai".

## 🔴 LUẬT SỐ MỘT: danh tính actor không đến từ request (ADR-014)

Đây không phải quy ước phong cách — đây là lỗ hổng bảo mật nghiêm trọng nhất của API.

```csharp
// ❌ CẤM TUYỆT ĐỐI — bất kỳ user nào cũng gửi được userId của người khác
public sealed record CreateOrderCommand(Guid UserId, List<ItemDto> Items) : IRequest<Result<Guid>>;

// ✅ ĐÚNG — userId lấy từ token, client không can thiệp được
public sealed record CreateOrderCommand(List<ItemDto> Items) : IRequest<Result<Guid>>;

internal sealed class CreateOrderHandler(IOrderRepository repo, ICurrentUser currentUser)
    : IRequestHandler<CreateOrderCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateOrderCommand cmd, CancellationToken ct)
    {
        var userId = currentUser.Id;   // ← từ JWT, không từ body
        ...
    }
}
```

Nếu giá trị xác định **ai đang thao tác** (actor), nó phải đến từ JWT đã xác thực qua
`ICurrentUser`, không từ request. Áp dụng dù property tên `UserId`, `CustomerId`, `CreatedBy`,
`TenantId`, `OwnerId` hay được đổi tên để né kiểm tra.

**Actor khác target.** Nghiệp vụ chọn người nhận hoặc thao tác lên tài khoản đích có thể nhận
ID từ client, ví dụ `RecipientId`/`TargetUserId`, khi use case cho phép. Phải kiểm tra quyền
riêng đối với target; không dùng ID đó thay `currentUser.Id` hoặc actor audit.

Admin thao tác thay người khác cần role/policy bảo vệ, ví dụ `[Authorize(Roles = "Admin")]`,
nhưng không mặc định mọi nghiệp vụ có target đều cần Admin. Quyền cụ thể phải được mô tả
trong yêu cầu/SPEC tương ứng, không suy ra chỉ từ tên property.

`ArchitectureTests` khi scaffold cần kiểm tra contract actor/target; blacklist property chỉ
là cảnh báo cấu trúc, không chứng minh quyền truy cập. Cần test actor A không thể dùng target B
để mạo danh hoặc vượt quyền. Test phát hiện vi phạm thì sửa code, không bỏ hàng rào kiểm tra.

## `ICurrentUser`

```csharp
// Application/Common/Interfaces/ICurrentUser.cs
public interface ICurrentUser
{
    Guid Id { get; }                       // ném nếu chưa xác thực
    Guid? IdOrNull { get; }                // dùng cho endpoint public
    string Email { get; }
    IReadOnlyList<string> Roles { get; }
    bool IsInRole(string role);
}

// Infrastructure/Services/CurrentUser.cs — implement bằng IHttpContextAccessor
```

Interface ở Application, implement ở Infrastructure. Không vi phạm ADR-001 vì
`ICurrentUser` không cần EF Core.

Interceptor audit (`CreatedBy`, `ModifiedBy`) cũng lấy từ `ICurrentUser`, không từ request.

## ⚠️ Bẫy .NET: `User.FindFirst("sub")` trả về null

.NET tự động ánh xạ claim `sub` sang `ClaimTypes.NameIdentifier`. Tìm theo tên `"sub"`
sẽ không thấy gì, và `userId` âm thầm thành `Guid.Empty`.

```csharp
// Program.cs — tắt ánh xạ để claim giữ nguyên tên gốc
JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();
// hoặc trên JwtBearerOptions:
options.MapInboundClaims = false;
```

Không tắt thì phải đọc bằng `ClaimTypes.NameIdentifier`. Chọn một cách và giữ nhất quán.

## Cấu hình JwtBearer — mọi cờ validate đều phải bật

```csharp
options.TokenValidationParameters = new TokenValidationParameters
{
    ValidateIssuer           = true,
    ValidateAudience         = true,
    ValidateLifetime         = true,
    ValidateIssuerSigningKey = true,
    ValidIssuer              = cfg["Jwt:Issuer"],
    ValidAudience            = cfg["Jwt:Audience"],
    IssuerSigningKey         = /* khoá từ User Secrets, KHÔNG hardcode */,
    ClockSkew                = TimeSpan.Zero,   // mặc định là 5 PHÚT
};
```

- **CẤM đặt bất kỳ `Validate*` nào thành `false`** — kể cả "tạm thời để test".
  AI rất hay làm việc này cho "đơn giản"
- `ClockSkew` mặc định 5 phút nghĩa là token hết hạn vẫn dùng được thêm 5 phút.
  Đặt `TimeSpan.Zero`
- Khoá ký nằm ở User Secrets / biến môi trường. Không bao giờ trong `appsettings.json`

## Token

| | Access token | Refresh token |
| --- | --- | --- |
| Thời hạn | mặc định 15 phút — `Auth:Tokens:AccessTokenMinutes` (1–60) | mặc định 7 ngày — `Auth:Tokens:RefreshTokenDays` (1–30) |
| Lưu ở đâu (FE) | bộ nhớ | httpOnly cookie hoặc storage — xem repo FE |
| Xoay vòng | không | **có** — dùng một lần, cấp mới thì huỷ cũ |
| Lưu trong DB | không | có, **dạng đã hash** — không lưu plaintext |
| Thuật toán | **HS256** (đối xứng) | chuỗi ngẫu nhiên ≥ 32 byte, không phải JWT |

- **Thời hạn token chỉ đọc từ cấu hình `Auth:Tokens`** — không viết cứng `AddMinutes(15)`, `AddDays(7)` ở bất kỳ đâu.
  TTL các key Redis thu hồi (ADR-018) lấy từ **cùng** giá trị thời hạn refresh token: TTL ngắn hơn thì mốc thu hồi
  biến mất trước token, và token bị thu hồi dùng lại được.
- **Cấu hình sai → app dừng lúc khởi động** (`IValidateOptions` + `ValidateOnStart()`), thông báo nêu đúng khoá cấu
  hình. Không `Math.Max(1, …)` hay "≤ 0 thì dùng 500" để âm thầm sửa giá trị sai — sửa âm thầm che mất lỗi cấu hình.
- Hạn mức rate limit (`RateLimiting:Policies:*`) và `ForwardedHeaders:KnownProxies` theo cùng quy tắc: mỗi hạn mức
  ≥ 1, mỗi proxy là một địa chỉ IP, giá trị sai không được bỏ qua (ADR-018 mục 5). Limiter chỉ được tạo ở request
  đầu tiên vào endpoint, nên không kiểm lúc khởi động thì hạn mức 0 chỉ lộ ra thành lỗi 500 khi người dùng gọi.
- **Kiểm cấu hình trước mọi bước có tác dụng phụ lúc khởi động** (kết nối Redis, migrate, seed). `ValidateOnStart()`
  chỉ chạy khi host start (trong `app.RunAsync()`), tức **sau** mọi code nằm giữa `Build()` và `RunAsync()`. Vì vậy
  `Program.cs` gọi `app.Services.GetRequiredService<IStartupValidator>().Validate()` trước các bước đó. Thiếu dòng này
  thì cấu hình sai vẫn migrate DB rồi mới dừng.

- Payload JWT **chỉ được base64, không mã hoá** — ai cũng đọc được.
  Không đặt vào đó: số điện thoại, CCCD, địa chỉ, quyền chi tiết, bất cứ gì nhạy cảm
- Claim tối thiểu: `sub` (userId), `iat`, `exp`, `jti`, `sid` (phiên) và `iat_ms` (thời điểm cấp, mili-giây — ADR-018
  mục 8.3). Role nếu cần phân quyền
- Đăng xuất = huỷ refresh token trong DB **và đóng phiên** của access token đang gọi (`sid`): mọi access token của
  phiên đó bị từ chối ngay (ADR-018 mục 8.2). Thời hạn ngắn **không** thay cho thu hồi — xem mục "Thu hồi access token"
- Reuse detection: refresh token đã dùng mà bị gửi lại → **huỷ toàn bộ session của user đó**,
  đây là dấu hiệu token bị đánh cắp
- **Xoay vòng phải an toàn khi có request đồng thời.** Hai request làm mới cùng một token mà cả hai cùng được cấp token
  mới thì họ token tách làm hai nhánh, và reuse detection bị qua mặt (kẻ trộm gửi cùng lúc với người dùng thật sẽ giữ
  được phiên riêng). Entity refresh token phải có `rowversion` (`.rules/sqlserver.md`): request lưu sau thất bại ở UoW
  → 409 `Common.ConcurrencyConflict`, không cấp token, không ghi mốc thu hồi cả họ. Chứng minh bằng integration test
  **ép hai request cùng đọc token trước khi một bên lưu** — gửi song song rồi chờ may rủi thì test có thể xanh dù code
  sai. Phía FE: chỉ một lần làm mới tại một thời điểm trên mọi tab; gửi lại token cũ sau khi nó đã xoay vòng là reuse
- **Quản lý thu hồi & OTP (ADR-012):** Sử dụng abstraction nghiệp vụ chuyên biệt
  (`ITokenRevocationService`, `IOtpVerificationService`). Không gọi cache chung chung;
  **CẤM âm thầm fallback sang memory** cho trạng thái bảo mật (danh sách token thu hồi, OTP)
  rồi coi hành vi tương đương production. Khi Redis gặp sự cố, phải từ chối thao tác bảo mật.

### 🔴 Trạng thái bảo mật trên nhánh thất bại không đi qua UoW (ADR-018)

`UnitOfWorkBehaviour` **chỉ commit khi thành công** (ADR-009). Vì vậy mọi trạng thái phải tồn tại
**ngay cả khi request thất bại** — bộ đếm đăng nhập sai, khoá tạm thời, mốc thu hồi cả họ token —
**không được** ghi vào entity rồi trả `Result.Failure`: nó sẽ không bao giờ được lưu.

```csharp
// ❌ Không bao giờ được lưu — UoW bỏ qua commit vì kết quả là Failure
user.RecordLoginFailure(utcNow);
return Result.Failure<AuthResponseDto>(UserErrors.InvalidCredentials);

// ✅ Ghi ngay vào Redis, nguyên tử, độc lập với UoW
var lockoutEnd = await loginAttempts.RecordFailureAsync(normalizedEmail, ct);
```

| Trạng thái | Abstraction | Nơi lưu |
| --- | --- | --- |
| Bộ đếm sai + khoá tạm thời (theo email) | `ILoginAttemptService` | Redis, Lua script, TTL |
| Mốc thu hồi cả họ token — refresh **và access** (theo user) | `ITokenRevocationService` | Redis, TTL = thời hạn refresh token |
| Phiên đã đóng (theo user + phiên) | `ITokenRevocationService` | Redis, TTL = thời hạn refresh token |

Thứ tự bắt buộc trong login, khoá theo email kể cả email không tồn tại, và "khoá tạm thời không chặn
refresh": xem ADR-018 mục 2. **Unit test không chứng minh được việc lưu** — kịch bản nhiều request phải
là integration test (ADR-018 mục 7).

### 🔴 Thu hồi access token (ADR-018 mục 8)

Access token 15 phút **không** "đủ ngắn để khỏi thu hồi": trong 15 phút đó, admin bị khoá vẫn tự mở khoá lại được.
Mỗi request đã xác thực phải kiểm mốc thu hồi của user và phiên trong Redis.

- **Thao tác làm giảm quyền của một tài khoản phải ghi mốc** (`RevokeAllAsync`) ngay trong handler, trước khi UoW
  lưu: khoá, xoá mềm, đổi mật khẩu, reuse — và mọi tính năng sau này như đổi role, admin đặt lại mật khẩu.
- So thời điểm cấp bằng `iat_ms` (mili-giây), không bằng `iat` (giây): token cấp lại trong cùng giây với mốc sẽ bị
  chặn nhầm. Token thiếu `sid` hoặc `iat_ms` → từ chối.
- Xoay vòng refresh token **giữ nguyên** `SessionId`; chỉ đăng nhập mới tạo phiên mới.
- Bị thu hồi → **xác thực thất bại** (401), không phải 403. Endpoint `[AllowAnonymous]` vẫn chạy khi client lỡ gửi
  kèm token cũ, nên người vừa bị thu hồi vẫn đăng nhập lại được.
- Redis lỗi → để exception lan tới `GlobalExceptionHandler` → 500. **Không** bắt rồi `Fail`: thành 401, FE đăng xuất
  người dùng trong khi lỗi nằm ở server.

Kiểm tra nằm trong **lớp con của `JwtBearerHandler`**, không nằm trong event hay middleware:

```csharp
// ❌ Redis lỗi → JwtBearerHandler log Error kèm exception rồi ném lại → GlobalExceptionHandler log lần hai
options.Events = new JwtBearerEvents
{
    OnTokenValidated = async ctx => { if (await IsRevokedAsync(ctx)) ctx.Fail("Token revoked."); },
};

// ❌ Policy có AuthenticationSchemes tường minh xác thực lại và ghi đè context.User → vượt qua kiểm tra
app.Use(async (ctx, next) => { if (await IsRevokedAsync(ctx)) ctx.User = new ClaimsPrincipal(); await next(); });

// ✅ Kiểm sau khi base đã xác thực; exception Redis nằm ngoài try/catch của base nên chỉ log một lần
protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
{
    var result = await base.HandleAuthenticateAsync();
    if (!result.Succeeded)
    {
        return result;
    }

    // đọc sub, sid, iat_ms; một lần MGET; bị thu hồi → AuthenticateResult.Fail(...)
    return result;
}
```

## Băm mật khẩu

- PBKDF2-HMAC-SHA512 (định dạng ASP.NET Core Identity V3), **≥ 210 000 vòng** (OWASP 2023). Mặc định của Identity là
  100 000, nên phải đặt `PasswordHasherOptions.IterationCount`.
- Số vòng là hằng số trong code, không đọc từ cấu hình: cấu hình sai có thể âm thầm hạ nó xuống.
- `IPasswordHasher` trả **ba** trạng thái: sai / đúng / đúng nhưng cần băm lại (`SuccessRehashNeeded`). Gộp thành
  `bool` là mất tín hiệu băm lại.
- Đăng nhập đúng mà cần băm lại → băm lại bằng method domain riêng, **không** thu hồi token (khác đổi mật khẩu).
  - Ghi qua entity và `RowVersion` như mọi thay đổi khác, không dùng `ExecuteUpdate`. Thiếu kiểm tra này, một lần
    đăng nhập bằng mật khẩu cũ chạy song song với đổi mật khẩu có thể ghi đè mật khẩu mới.
  - Đổi lại, hai lần đăng nhập đúng cùng lúc trên tài khoản còn hash cũ có thể có một lần 409. Chấp nhận.
- Hash giả cho email không tồn tại (ADR-018 mục 2) sinh bằng chính `IPasswordHasher.HashPassword`, nên tự theo số
  vòng mới. Không viết cứng chuỗi hash.
- Sau khi tăng số vòng, tài khoản chưa đăng nhập lại vẫn giữ hash cũ. Trong thời gian đó, đăng nhập sai vào các tài
  khoản này xử lý nhanh hơn email không tồn tại.

## HS256 — quản lý khoá ký

HS256 là thuật toán **đối xứng**: cùng một khoá dùng để ký và để xác minh.
Hệ quả quan trọng nhất — **ai có khoá đều tạo được token hợp lệ cho bất kỳ user nào.**
Khoá không bao giờ được rời khỏi backend. Frontend tuyệt đối không nhìn thấy nó.

### Sinh khoá

Phải là chuỗi ngẫu nhiên thật, tối thiểu **32 byte (256 bit)**:

```powershell
# PowerShell
$b = New-Object byte[] 32
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
[Convert]::ToBase64String($b)
```

```bash
openssl rand -base64 32
```

**CẤM** dùng cụm từ tự nghĩ (`"MySuperSecretKey123"`). Khoá đoán được thì toàn bộ
hệ thống xác thực vô nghĩa — kẻ tấn công tự ký token với `sub` bất kỳ.

Khoá ngắn hơn 128 bit sẽ bị thư viện từ chối (`IDX10653`), nhưng 128 bit vẫn là quá ngắn.
Dùng đủ 32 byte.

### Lưu khoá

| Môi trường | Lưu ở đâu |
| --- | --- |
| Development | User Secrets (`dotnet user-secrets set "Jwt:Key" "..."`) |
| Staging / Production | Biến môi trường hoặc secret manager |
| **Không bao giờ** | `appsettings.json`, `appsettings.Development.json`, bất kỳ file nào vào git |

**Mỗi môi trường một khoá khác nhau.** Khoá dev lộ ra không được ảnh hưởng tới production.

### Cấu hình

```csharp
var key = Convert.FromBase64String(cfg["Jwt:Key"]
          ?? throw new InvalidOperationException("Jwt:Key is not configured."));

options.TokenValidationParameters = new TokenValidationParameters
{
    // ... các cờ Validate* ở mục trên
    IssuerSigningKey = new SymmetricSecurityKey(key),
};
```

Ném exception ngay lúc khởi động nếu thiếu khoá — đừng để ứng dụng chạy với khoá rỗng.

Ngoại lệ duy nhất là lần chạy sinh OpenAPI lúc build (`dotnet-getdocument` khởi động app ở môi trường Production,
không có User Secrets). Lần chạy đó được nạp khoá tạm, nhưng khoá **phải sinh ngẫu nhiên**
(`RandomNumberGenerator.GetBytes(32)`), không dùng khoá cố định hay toàn số 0. Lần chạy này chỉ được nhận diện qua tên
process hoặc đối số dòng lệnh. Nếu một lần chạy thật bị nhận nhầm, khoá ngẫu nhiên không ai biết, còn khoá cố định thì
ai cũng ký được token.

### Xoay khoá

Đổi khoá làm **mọi access token đang lưu hành trở nên vô hiệu** — người dùng bị đăng
xuất hàng loạt. Đây là điểm yếu của HS256 so với RS256.

Giảm ảnh hưởng: dùng `IssuerSigningKeys` (số nhiều) để chấp nhận cả khoá cũ và mới trong
thời gian chuyển tiếp bằng đúng thời hạn access token (15 phút), rồi mới gỡ khoá cũ.

### Khi nào phải chuyển sang RS256

HS256 đủ dùng khi **chỉ một service vừa ký vừa xác minh** — đúng với kiến trúc hiện tại
(một backend + một frontend).

Cần chuyển sang RS256 nếu về sau có thêm service thứ hai cần xác minh token: với HS256,
service đó phải có khoá, mà có khoá thì nó cũng **tự phát hành token được** — không còn
ranh giới tin cậy. Nếu tình huống này phát sinh, dừng lại và báo, đừng chia sẻ khoá.

## Xác thực ≠ Phân quyền

Có token hợp lệ chỉ chứng minh *bạn là ai*, không chứng minh *bạn được đụng vào tài nguyên này*.

```csharp
// ❌ Chỉ [Authorize] là CHƯA ĐỦ — user A đọc được đơn của user B
var order = await _repo.GetByIdAsync(query.OrderId, ct);
return Result.Success(order);

// ✅ Kiểm tra quyền sở hữu
var order = await _repo.GetByIdAsync(query.OrderId, ct);
if (order is null || order.CustomerId != currentUser.Id)
    return Result.Failure(OrderErrors.NotFound(query.OrderId));
```

**Trả `NotFound` chứ không phải `Forbidden`** cho tài nguyên thuộc sở hữu riêng.
Phân biệt hai mã này cho phép kẻ tấn công dò xem id nào tồn tại.
Chỉ dùng `Forbidden` khi sự tồn tại của tài nguyên vốn đã công khai.

Kiểm tra sở hữu là **quy tắc nghiệp vụ** → nằm ở handler (Application) hoặc trong
chính aggregate, không nằm ở controller.

## Endpoint

- **Mọi** endpoint thay đổi dữ liệu (POST/PUT/PATCH/DELETE) phải có `[Authorize]` (ngoại trừ các endpoint công khai như đăng ký, đăng nhập)
- Đặt `[Authorize]` tường minh ở cấp Controller/Endpoint cần bảo vệ (như `AccountController`, `UsersController`, hoặc `[Authorize]` trên action `Logout`); các endpoint public không đặt `[Authorize]`
- Phân quyền theo role: `[Authorize(Roles = "Admin")]`. Theo quyền chi tiết hơn: policy
- Endpoint đăng nhập / refresh / quên mật khẩu phải có rate limit — chống dò mật khẩu.
  Dùng `[EnableRateLimiting("auth-login" | "auth-refresh" | "auth-register")]`, hạn mức theo IP đọc từ
  `RateLimiting:Policies` (ADR-018). Endpoint xác thực mới → thêm policy, không dùng chung tuỳ tiện
- Deploy sau proxy: bắt buộc cấu hình `ForwardedHeaders` với `KnownProxies`, nếu không rate limit theo IP
  chặn nhầm mọi người dùng (ADR-018 mục 5)
  Chỉ tin proxy khai báo, kể cả `127.0.0.1` / `::1`: proxy chạy cùng máy cũng phải được khai báo tường minh;
  header từ nguồn không được tin bị bỏ qua, dùng IP kết nối cho security log và rate limit (CLEAN-03e).

## HSTS

- `app.UseHsts()` ở mọi môi trường **trừ Development**, đặt sau `UseExceptionHandler`, trước `UseHttpsRedirection`.
- Bắt đầu với max-age mặc định (30 ngày), tăng lên 365 ngày khi deploy đã ổn định. Không bật `Preload` hay
  `IncludeSubDomains` khi chưa chắc mọi subdomain đều chạy HTTPS: trình duyệt nhớ lựa chọn này rất lâu.
- Header chỉ gửi trên request HTTPS, và không gửi cho `localhost`, `127.0.0.1`, `[::1]`. Sau proxy kết thúc TLS, app
  phải xử lý `X-Forwarded-Proto` (`ForwardedHeaders` + `KnownProxies`). Thiếu thì app thấy HTTP và không bao giờ gửi
  header.
- Test: môi trường khác Development, `BaseAddress` là `https://` với host không phải localhost.

## Response

| Tình huống | Mã | Ghi chú |
| --- | --- | --- |
| Không có token / token sai | 401 | |
| Có token, không đủ quyền (tài nguyên công khai) | 403 | |
| Có token, tài nguyên riêng của người khác | **404** | không lộ sự tồn tại |
| Sai email hoặc sai mật khẩu | 401 | **cùng một thông báo** cho cả hai — `Error.Unauthorized` (ADR-018) |
| Email đang bị khoá tạm thời | 403 | `User.AccountLockedTemporarily`, không kiểm tra mật khẩu |
| Vượt rate limit | 429 | `Common.TooManyRequests` + `Retry-After` |
| Access token đã bị thu hồi, thuộc phiên đã đóng, hoặc thiếu `sid`/`iat_ms` | 401 | như token sai, không phải 403 (ADR-018 mục 8.4) |
| Không kiểm được thu hồi (Redis lỗi) | 500 | `Common.UnexpectedError`, **không** phải 401 |

Thông báo đăng nhập sai phải giống hệt nhau dù sai email hay sai mật khẩu —
khác nhau là lộ danh sách email đã đăng ký.

## Checklist trước khi báo xong

- [ ] Không lấy actor/actor audit từ request; actor chỉ từ JWT đã xác thực qua `ICurrentUser`
- [ ] ID target/recipient có yêu cầu nghiệp vụ rõ, kiểm tra quyền riêng và test không thay thế actor
- [ ] Handler cần định danh người dùng thì inject `ICurrentUser`
- [ ] Endpoint mutating có `[Authorize]`; endpoint public có `[AllowAnonymous]` + comment lý do
- [ ] Truy vấn tài nguyên thuộc sở hữu đã kiểm tra `ownerId == currentUser.Id`
- [ ] Không `Validate*` nào bị đặt `false`; `ClockSkew = TimeSpan.Zero`
- [ ] Khoá HS256 ≥ 32 byte ngẫu nhiên, không phải cụm từ tự nghĩ
- [ ] Khoá ký nằm ở User Secrets / biến môi trường, **không** trong file commit
- [ ] Ứng dụng ném exception lúc khởi động nếu thiếu `Jwt:Key`
- [ ] Refresh token lưu dạng hash, xoay vòng khi dùng
- [ ] Xoay vòng chịu được request đồng thời: có `rowversion`, integration test ép hai request cùng đọc token
- [ ] Payload JWT không chứa dữ liệu nhạy cảm
- [ ] Thông báo đăng nhập thất bại giống nhau cho mọi nguyên nhân
- [ ] Thao tác làm giảm quyền của tài khoản ghi mốc thu hồi trước khi UoW lưu (ADR-018 mục 8.1)
- [ ] Kiểm thu hồi access token trong lớp con `JwtBearerHandler`; không ném exception trong `JwtBearerEvents`
- [ ] Access token có `sid` và `iat_ms`; xoay vòng giữ `SessionId`
- [ ] Hash mật khẩu ≥ 210 000 vòng; đăng nhập đúng với hash cũ thì băm lại, không thu hồi token
- [ ] `UseHsts()` ở mọi môi trường trừ Development
- [ ] Thời hạn token và TTL Redis thu hồi cùng lấy từ `Auth:Tokens`; không viết cứng 15 phút / 7 ngày
- [ ] Options có validator + `ValidateOnStart()`; không có chỗ nào tự thay giá trị cấu hình sai
- [ ] Hạn mức rate limit và `KnownProxies` được kiểm lúc khởi động; proxy không phải địa chỉ IP làm app dừng, không bị bỏ qua
- [ ] `Program.cs` gọi `IStartupValidator.Validate()` trước kết nối Redis, migrate, seed
- [ ] Khoá tạm cho lần sinh OpenAPI lúc build là khoá ngẫu nhiên, không phải khoá cố định
