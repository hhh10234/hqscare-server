# .rules/caching.md — Redis & caching

> Áp dụng khi: thêm/sửa cache, lưu OTP, thu hồi refresh token, xử lý idempotency.

## Kiến trúc

Application **không** biết Redis. Nó chỉ biết `ICacheService`:

```csharp
// Application/Common/Interfaces/ICacheService.cs
public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken ct);
    Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct);
    Task RemoveAsync(string key, CancellationToken ct);
    Task RemoveByPrefixAsync(string prefix, CancellationToken ct);
}
```

Không có `GetAndRemove`: OTP, token một lần và idempotency dùng abstraction nghiệp vụ riêng (bảng dưới), không dùng
cache chung.

Implement ở `Infrastructure/Caching/` trên **`IConnectionMultiplexer` singleton dùng chung**: giá trị lưu dạng chuỗi
JSON kèm TTL, key có tiền tố `Redis:KeyPrefix`, xoá theo prefix bằng `SCAN` trong phạm vi tiền tố đó.

**Không trộn `IDistributedCache` với lệnh Redis thô trên cùng key.** `RedisCache` lưu mỗi entry dạng **hash**, nên
`GET`/`GETDEL` trên key đó lỗi `WRONGTYPE`. Nếu vẫn dùng `IDistributedCache`:
- chỉ dùng Get/Set/Remove của nó;
- đặt `InstanceName` bằng tiền tố key;
- đặt `ConnectionMultiplexerFactory` trả về connection dùng chung — mặc định nó tự mở kết nối thứ hai.

Chỉ thêm `ICacheService` cùng tính năng đầu tiên thật sự cần cache, kèm integration test trên Redis thật. Code chưa ai
dùng thì không ai phát hiện lỗi của nó.

**Đăng ký `IConnectionMultiplexer` dạng singleton.** Tạo connection mới mỗi lần gọi là
lỗi hiệu năng nghiêm trọng — AI hay viết `ConnectionMultiplexer.Connect()` ngay trong method.

### 🔴 Phân tách hai phạm vi (ADR-012)

Đổi đăng ký `IDistributedCache` chỉ thay thế được các thao tác cache chuỗi/byte cơ bản;
nó **không tự động thay thế**: `GETDEL`, xoá theo prefix, atomic counter, khoá phân tán,
idempotency, hay trạng thái chia sẻ giữa nhiều instance.

| Phạm vi | Đặc tính | Cách xử lý |
| --- | --- | --- |
| **Cache DTO** (tăng tốc) | Mất dữ liệu chỉ làm chậm, không vi phạm bảo mật | Redis ở mọi môi trường (ADR-018 bỏ `AddDistributedMemoryCache()`); Redis lỗi thì rơi về DB |
| **Trạng thái bảo mật & nguyên tử** | Sai lệch dẫn tới bypass bảo mật hoặc race condition | Bắt buộc dùng abstraction theo nghiệp vụ riêng (`ILoginAttemptService`, `ITokenRevocationService`, `IOtpVerificationService`, `IIdempotencyService`) với cam kết tính nguyên tử/nhất quán |

> **Redis bắt buộc ở mọi môi trường (ADR-018).** Thiếu hoặc không kết nối được lúc khởi động → app dừng.
> Cài đặt: `docs/redis-setup.md`. Mọi key có tiền tố `Redis:KeyPrefix`; key **không chứa thông tin cá nhân**
> (email → SHA-256 hex của email đã chuẩn hoá). Thao tác nhiều bước trên cùng trạng thái → **một Lua script**.

> **Quy tắc (ADR-012):** Có thể thay provider cho phần cache dữ liệu cơ bản trong phạm vi đã hỗ trợ.
> Các tính năng phụ thuộc Redis hoặc trạng thái phân tán cần implementation tương đương,
> hoặc phải được vô hiệu hoá rõ ràng trong môi trường đó.
> **CẤM âm thầm fallback sang memory cho trạng thái bảo mật rồi coi hành vi vẫn tương đương production.**

## 🔴 Cache key phải chứa `userId` nếu dữ liệu phụ thuộc người dùng

```csharp
// ❌ LỖ HỔNG BẢO MẬT — user A thấy đơn hàng của user B
var key = "orders:my";

// ✅
var key = $"{Prefix}:orders:user:{currentUser.Id}";
```

Đây là lỗi AI rất dễ mắc: nó thấy query tên `GetMyOrdersQuery` không có tham số userId
(vì actor ID lấy từ JWT qua ICurrentUser theo ADR-014) nên sinh cache key không có userId. Kết quả là
người đăng nhập sau nhận dữ liệu của người trước.

**Quy tắc:** dữ liệu nào lọc theo `currentUser.Id` thì cache key **bắt buộc** chứa id đó.

## Quy ước đặt key

```
{app}:{env}:{loại}:{định danh}

shop:dev:category:list
shop:dev:order:user:3f9a...:page:1
shop:dev:otp:email:user@example.com
```

- Có tiền tố môi trường — dev và staging dùng chung Redis thì không giẫm lên nhau
- Có cấu trúc phân cấp để `RemoveByPrefixAsync("shop:dev:category:")` xoá được cả nhóm
- Khai báo tiền tố ở **một hằng số dùng chung**, không nối chuỗi rải rác

## 🔴 Vô hiệu hoá cache — phần khó nhất

Viết cache thì dễ, xoá đúng lúc mới khó. AI gần như luôn quên bước này.
Triệu chứng: sửa danh mục xong, danh sách vẫn hiện tên cũ cho tới khi hết TTL.

**Cách dùng trong dự án này: qua domain event.** Tận dụng hạ tầng đã có
(`DispatchDomainEventsInterceptor`), invalidation tự chạy sau khi lưu thành công:

```csharp
// Event được bọc trong DomainEventNotification<T> khi dispatch, nên handler đăng ký theo kiểu bọc đó.
// Handler viết INotificationHandler<CategoryChangedEvent> sẽ không bao giờ được gọi.
internal sealed class CategoryChangedEventHandler(ICacheService cache)
    : INotificationHandler<DomainEventNotification<CategoryChangedEvent>>
{
    public Task Handle(DomainEventNotification<CategoryChangedEvent> notification, CancellationToken ct)
        => cache.RemoveByPrefixAsync($"{Prefix}:category:", ct);
}

// Nơi phát event truyền thời điểm từ TimeProvider (DomainEvent không tự lấy giờ hệ thống):
// category.AddDomainEvent(new CategoryChangedEvent(category.Id, timeProvider.GetUtcNow()));
```

Ưu điểm so với gọi `RemoveAsync` thủ công trong từng command handler: không quên được,
và chỉ chạy khi giao dịch đã commit — không xoá cache rồi rollback.

**Luôn đặt TTL**, kể cả khi đã có invalidation. TTL là lưới an toàn cho trường hợp
invalidation sót; không có TTL thì dữ liệu sai nằm lại vĩnh viễn.

| Loại dữ liệu | TTL gợi ý |
| --- | --- |
| Danh mục, dữ liệu tra cứu | 30–60 phút |
| Danh sách có phân trang | 1–5 phút |
| Thống kê / dashboard | 5–15 phút |
| OTP, token một lần | đúng thời hạn nghiệp vụ |

## Cái gì KHÔNG cache

- **Tồn kho, số dư, giá đang áp dụng** — sai lệch ở đây là sai tiền, sai đơn
- Dữ liệu chỉ một người xem và ít xem lại — tỉ lệ trúng cache thấp, không bù được chi phí
- Query nhẹ có index tốt — round-trip Redis có khi còn chậm hơn chính query đó
- **Kết quả của Command** — chỉ cache đường đọc

## Redis hỏng thì ứng dụng vẫn phải chạy

Thêm Redis là thêm một điểm hỏng. Cache **không phải nguồn sự thật** — mất cache chỉ làm
chậm, không được làm sập:

```csharp
try { cached = await cache.GetAsync<T>(key, ct); }
catch (RedisException ex)
{
    logger.LogWarning(ex, "Cache read failed for {Key}, falling back to database", key);
    cached = null;        // rơi về truy vấn DB
}
```

**Ngoại lệ:** OTP và danh sách token thu hồi **là** nguồn sự thật. Redis hỏng thì phải
từ chối thao tác, **không được cho qua**. Cho qua khi không kiểm tra được token thu hồi
là mở cửa cho token bị đánh cắp.

## Ngoài caching DTO — các trạng thái bảo mật & nguyên tử

Điểm mạnh riêng của Redis ở đây là **TTL tự hết hạn** và **thao tác nguyên tử**.
Tuy nhiên, các tính năng này không gọi trực tiếp qua `ICacheService` chung chung mà phải dùng
**abstraction theo nghiệp vụ riêng** (`IOtpVerificationService`, `ITokenRevocationService`, `IIdempotencyService`)
để bảo đảm tính nguyên tử, toàn vẹn và không thể âm thầm fallback sang memory không an toàn.

### OTP / link xác thực email (`IOtpVerificationService`)

Xác minh OTP không chỉ là đọc một key mà phải mô tả một quy trình nghiệp vụ đầy đủ:
1. **Kiểm tra và đếm lần thử thất bại** (rate limiting / brute force defense bằng atomic counter và TTL).
2. **Xác minh mã** khớp với dữ liệu đã lưu.
3. **Tiêu thụ mã nguyên tử** (`GETDEL` hoặc Redis Lua script) ngay khi khớp — không để hai request
   đồng thời cùng xác thực thành công.
4. **Hết hạn** tự động theo TTL nghiệp vụ.

```csharp
// ❌ hai bước rời rạc — race condition: hai request đồng thời cùng xác thực thành công
var otp = await cache.GetAsync<string>(key, ct);
if (otp == input) await cache.RemoveAsync(key, ct);

// ✅ Dùng abstraction nghiệp vụ (IOtpVerificationService) với thao tác nguyên tử
var result = await otpVerifier.VerifyAndConsumeAsync(email, inputOtp, ct);
```

### Đếm đăng nhập sai và khoá tạm thời (`ILoginAttemptService`, ADR-018)

Key `{prefix}:auth:login-fail:{emailHash}` (bộ đếm, TTL cửa sổ) và `{prefix}:auth:lockout:{emailHash}`
(TTL thời gian khoá). Tăng bộ đếm + đặt TTL + tạo khoá khi chạm ngưỡng nằm trong **một Lua script** —
tách thành `INCR` rồi `EXPIRE` rời nhau thì request song song hoặc app chết giữa chừng sẽ để lại
bộ đếm không bao giờ hết hạn.

### Danh sách refresh token bị thu hồi (`ITokenRevocationService`)

> Hiện thực theo ADR-018: một **mốc thu hồi cả họ** cho mỗi user
> (`{prefix}:auth:refresh-revoked-before:{userId}`), token có `CreatedAt` ≤ mốc bị coi là đã thu hồi.
> Thu hồi từng token vẫn ở cột `RevokedAt` trong DB.

Khớp với `.rules/auth.md` mục reuse detection. Khai báo abstraction chuyên biệt để kiểm tra
token có trong blacklist hay không. TTL đặt bằng đúng thời hạn của refresh token —
token hết hạn thì bản ghi tự biến mất trong Redis, không cần worker dọn dẹp.

### Idempotency key (`IIdempotencyService`)

Chặn double-click tạo đơn/thanh toán. Lưu `idempotency:{key}` bằng thao tác nguyên tử `SETNX`
(chỉ ghi nếu chưa tồn tại), TTL vài phút. Ghi được → xử lý; đã tồn tại → trả kết quả cũ.

## Serialize

System.Text.Json, **cùng cấu hình với API** (enum thành string, camelCase) để tránh
dữ liệu cache và dữ liệu API lệch định dạng.

- `DateTimeOffset` round-trip an toàn qua JSON — giữ nguyên offset
- Không cache entity Domain — chỉ cache **DTO**. Entity có navigation property,
  serialize dễ vòng lặp vô hạn hoặc kéo theo cả đồ thị object
- Đổi shape DTO → cache cũ deserialize lỗi. Đưa version vào key khi shape thay đổi:
  `shop:dev:v2:category:list`

## Checklist trước khi báo xong

- [ ] Cache key chứa `userId` nếu dữ liệu phụ thuộc người dùng
- [ ] Key có tiền tố app + môi trường, lấy từ hằng số dùng chung
- [ ] Mọi `SetAsync` đều có TTL
- [ ] Có đường invalidation (domain event) cho dữ liệu sẽ thay đổi
- [ ] Cache chỉ chứa DTO, không chứa entity Domain
- [ ] Lỗi Redis ở cache DTO được bắt và rơi về DB (trừ OTP / token thu hồi không được fallback)
- [ ] `IConnectionMultiplexer` đăng ký singleton
- [ ] Cache dùng connection chung; không gọi lệnh chuỗi thô (`GET`/`GETDEL`) trên key do `IDistributedCache` ghi
- [ ] Không cache tồn kho, số dư, giá đang áp dụng
- [ ] OTP / token revocation / idempotency dùng abstraction nghiệp vụ riêng (`IOtpVerificationService`...), xử lý nguyên tử và đếm lần thử thất bại
