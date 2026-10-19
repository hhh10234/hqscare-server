# ADR-012: Redis qua `ICacheService`, invalidation bằng domain event

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt · sửa đổi 2026-09-29: cách triển khai (mục cuối) |
| Ngày | [DATE] |
| Liên quan | [ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) · [ADR-009](ADR-009-unit-of-work-behaviour.md) · `.rules/caching.md` |
| Cơ chế kiểm tra dự kiến | `[Quy tắc tài liệu]` PR checklist; chưa có test tự động — xem "Rủi ro còn mở" |

## Bối cảnh

Redis thêm một container, một connection string và một điểm hỏng. Phần lớn lợi ích thường
được nhắc (cache, session, rate limit) chỉ xuất hiện khi chạy nhiều instance — đồ án chạy
một instance thì `IMemoryCache` tốt hơn cho việc cache đơn giản.

Tuy nhiên, thay đổi `IDistributedCache` sang `IMemoryCache` không tự động thay thế được:
`GETDEL`, xoá theo prefix, atomic counter, distributed lock, hay idempotency.

## Quyết định

Application không biết Redis — chỉ biết `ICacheService` ở `Application/Common/Interfaces/`,
implement ở `Infrastructure/Caching/` bọc `IDistributedCache`. ⛔ **Sửa đổi 2026-09-29:** cách triển khai xem mục
cuối.

Có thể thay provider cho phần cache dữ liệu cơ bản trong phạm vi đã hỗ trợ. Các tính năng
phụ thuộc Redis hoặc trạng thái phân tán cần implementation tương đương, hoặc phải được vô
hiệu hoá rõ ràng trong môi trường đó. **CẤM âm thầm fallback sang memory cho trạng thái
bảo mật rồi coi hành vi vẫn tương đương production.**

**Tách biệt hai phạm vi rõ rệt:**

| Phạm vi | Ví dụ | Cách xử lý & khi gặp sự cố |
| --- | --- | --- |
| Cache DTO (tăng tốc) | danh mục, danh sách, thống kê | Dùng Redis hoặc memory cho local/dev; Redis hỏng thì bắt lỗi, rơi về DB — ⛔ **"memory cho local/dev" bị [ADR-018](ADR-018-trang-thai-bao-mat-redis-rate-limit-401.md) thay thế: Redis bắt buộc mọi môi trường** |
| Trạng thái bảo mật & nguyên tử | OTP, revocation token, rate limit, idempotency | Dùng abstraction nghiệp vụ riêng (vd `IOtpVerificationService`, `ITokenRevocationService`), đòi hỏi tính nguyên tử/nhất quán cao; lỗi thì **từ chối thao tác** |

Phân biệt hai nhóm là bắt buộc: cho qua khi không kiểm tra được danh sách token thu hồi
là mở cửa cho token bị đánh cắp. Abstraction OTP phải mô tả kiểm tra mã, đếm lần thử và
tiêu thụ mã đúng cách, không chỉ cung cấp lệnh `GetAndRemoveAsync` thô.

**Invalidation qua domain event**, tận dụng `DispatchDomainEventsInterceptor` đã có
([ADR-009](ADR-009-unit-of-work-behaviour.md)) — không quên được, và chỉ chạy sau khi
giao dịch commit thành công. Luôn đặt TTL kể cả đã có invalidation.

## Hệ quả

- Cache chỉ chứa **DTO**, không chứa entity Domain (navigation property gây vòng lặp
  khi serialize)
- OTP và bảo mật không dùng chung cache key tuỳ tiện; các thao tác bảo mật cần đảm bảo
  tính nguyên tử (atomic) và giới hạn số lần thử
- Đổi provider cache DTO ở `Program.cs` không làm thay đổi các quy chuẩn bảo mật

## ⚠️ Rủi ro còn mở

**Cache key thiếu `userId`** — chưa có test tự động chặn.

Query như `GetMyOrdersQuery` không có tham số userId (theo
[ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) nó lấy từ JWT), nên AI rất dễ sinh cache key
dùng chung kiểu `orders:my:page:1` → **người đăng nhập sau nhận dữ liệu của người trước.**

Đây là lỗ hổng bảo mật, không phải lỗi hiệu năng. Triệu chứng không hiện khi test một
tài khoản — cần hai tài khoản đăng nhập liên tiếp mới thấy.

Hiện chỉ được chặn bằng rule văn xuôi và PR checklist. Nếu về sau cache dùng nhiều,
nên viết test tự động quét cache key của query có lọc theo người dùng.

## Sửa đổi 2026-09-29: cách triển khai

Bản triển khai đầu tiên bọc `IDistributedCache` và dùng thêm `GETDEL` trên cùng key. Bản đó hỏng vì ba lý do:

- **Sai kiểu dữ liệu.** `RedisCache` lưu mỗi entry dạng hash, nên `GETDEL` trên key đó lỗi `WRONGTYPE`.
- **Không có tiền tố key.** Key của các môi trường và các lần chạy test ghi đè lên nhau.
- **Thừa kết nối.** `AddStackExchangeRedisCache` tự mở kết nối Redis thứ hai.

Nó chưa được tính năng nào dùng, nên không ai phát hiện. Khi triển khai lại:

- Dùng `IConnectionMultiplexer` singleton dùng chung. Giá trị là chuỗi JSON kèm TTL; mọi key có tiền tố `Redis:KeyPrefix`;
  xoá theo prefix bằng `SCAN` trong phạm vi tiền tố.
- Không trộn `IDistributedCache` với lệnh Redis thô trên cùng key. Nếu vẫn dùng `IDistributedCache` thì chỉ dùng
  Get/Set/Remove của nó, đặt `InstanceName` bằng tiền tố key, và đặt `ConnectionMultiplexerFactory` trả về connection
  dùng chung.
- `ICacheService` không có `GetAndRemove`. OTP và token một lần dùng abstraction riêng (mục Quyết định).
- Chỉ thêm `ICacheService` cùng tính năng đầu tiên thật sự cần cache, kèm integration test trên Redis thật. Test phải có
  ca hai người dùng liên tiếp cho query phụ thuộc người dùng (mục Rủi ro còn mở).
