# .rules/datetime.md — Thời gian & múi giờ

> Áp dụng khi: khai báo cột thời gian, viết query lọc/nhóm theo ngày, làm báo cáo,
> hoặc bất cứ khi nào code đụng tới "hôm nay", "tháng này".
>
> Dự án phục vụ người dùng Việt Nam (**UTC+7**) nhưng lưu trữ theo **UTC**.
> Ranh giới giữa hai thứ này là nguồn bug âm thầm nhất trong toàn hệ thống.

## Quy ước lưu trữ

| Khái niệm | Kiểu C# | Cột SQL Server |
| --- | --- | --- |
| Mốc thời gian (tạo lúc nào, sửa lúc nào) | `DateTimeOffset` | `datetimeoffset` |
| Ngày thuần (ngày sinh, ngày lễ, hạn nộp) | `DateOnly` | `date` |
| Giờ thuần (giờ mở cửa) | `TimeOnly` | `time` |
| Khoảng thời gian | `TimeSpan` | `time` hoặc `bigint` (giây) |

**CẤM:**

- `DateTime` cho mốc thời gian — không mang offset, không phân biệt được UTC hay local
- Lưu thời gian dạng `bigint` Unix timestamp — mất hàm ngày tháng của SQL Server,
  index không dùng được khi query phải tính toán, không đọc được khi debug
- Lưu dạng chuỗi

## Lấy thời gian hiện tại

```csharp
// ❌ giờ local của MÁY CHỦ — sai ngay khi deploy lên container/cloud chạy UTC
var now = DateTime.Now;

// ❌ không inject được, không test được
var now = DateTimeOffset.UtcNow;

// ✅ inject TimeProvider — test đặt được thời gian cố định
internal sealed class CancelOrderHandler(IOrderRepository repo, TimeProvider clock)
{
    public async Task<Result> Handle(...)
    {
        var now = clock.GetUtcNow();   // luôn UTC
        ...
    }
}
```

Đăng ký: `services.AddSingleton(TimeProvider.System);`
Trong test: `new FakeTimeProvider(new DateTimeOffset(2026, 3, 15, 10, 0, 0, TimeSpan.Zero))`

## 🔴 Bẫy lớn nhất: ranh giới "ngày" lệch 7 tiếng

"Hôm nay" với người dùng Việt Nam là **00:00–23:59 giờ UTC+7**, tức là
**17:00 hôm trước đến 16:59 hôm nay theo giờ UTC**.

```csharp
// ❌ SAI — lấy theo ngày UTC, thiếu mất đơn từ 00:00–07:00 giờ VN
.Where(o => o.CreatedAt.Date == DateTime.UtcNow.Date)

// ✅ ĐÚNG — tính biên theo giờ VN rồi đổi sang UTC để so sánh
var vn = TimeZoneInfo.FindSystemTimeZoneById(VietnamTimeZoneId);
var todayVn = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), vn).Date;
var from = new DateTimeOffset(todayVn, vn.GetUtcOffset(todayVn));
var to   = from.AddDays(1);

.Where(o => o.CreatedAt >= from && o.CreatedAt < to)
```

Lưu ý hai điều trong đoạn đúng:

- So sánh `>= from && < to`, **không** `BETWEEN` và không `<= to` — tránh lọt/trùng ở ranh giới
- Không gọi hàm trên cột (`o.CreatedAt.Date`) — làm vậy **vô hiệu hoá index**,
  SQL Server phải quét toàn bảng

Triệu chứng khi sai: báo cáo doanh thu hôm nay thiếu đơn đặt lúc sáng sớm, hoặc thừa
đơn của hôm qua. Sai lệch nhỏ nên rất lâu mới có người phát hiện.

## Múi giờ Việt Nam

```csharp
// Windows: "SE Asia Standard Time" · Linux/container: "Asia/Ho_Chi_Minh"
// .NET 8+ với ICU nhận cả hai trên mọi nền tảng, nhưng khai báo tập trung một chỗ
public const string VietnamTimeZoneId = "Asia/Ho_Chi_Minh";
```

Khai báo hằng số một chỗ, **không rải chuỗi múi giờ khắp code**. Deploy lên Linux mà
hardcode tên Windows là lỗi lúc chạy, không phải lúc biên dịch.

Việt Nam không có giờ mùa hè, nên offset luôn +7. Nhưng vẫn dùng `TimeZoneInfo` thay vì
cộng 7 tiếng thủ công — cộng tay sẽ sai nếu sau này hệ thống phục vụ thêm múi giờ khác.

## Nhóm theo tháng / quý trong báo cáo

```csharp
// ❌ nhóm theo tháng UTC — đơn ngày 1 lúc 00:30 giờ VN rơi vào tháng trước
.GroupBy(o => new { o.CreatedAt.Year, o.CreatedAt.Month })

// ✅ đổi sang giờ VN trong SQL rồi mới nhóm
// EF Core dịch được AT TIME ZONE từ EF Core 8 trên SQL Server
.GroupBy(o => new
{
    Year  = EF.Functions.AtTimeZone(o.CreatedAt, "SE Asia Standard Time").Year,
    Month = EF.Functions.AtTimeZone(o.CreatedAt, "SE Asia Standard Time").Month,
})
```

Nếu báo cáo chạy chậm vì không dùng được index: cân nhắc thêm **cột tính sẵn**
`CreatedDateVn AS CAST(CreatedAt AT TIME ZONE 'UTC' AT TIME ZONE 'SE Asia Standard Time' AS date) PERSISTED`
rồi đánh index trên cột đó. Quyết định này phải ghi vào `CLAUDE.md`.

## Gửi ra API

- Response luôn ISO 8601 **có offset**: `2026-03-15T10:30:00+00:00`
- **Không** tự đổi sang giờ VN ở backend — để frontend hiển thị theo múi giờ trình duyệt.
  Backend đổi sẵn thì frontend không biết giá trị đang ở múi giờ nào
- Ngoại lệ: báo cáo xuất Excel/PDF — đổi sang giờ VN **ngay tại chỗ sinh file**,
  và ghi rõ múi giờ trong tiêu đề báo cáo
- Client gửi lên: nhận `DateTimeOffset`, **không** giả định client gửi UTC

## Checklist trước khi báo xong

- [ ] Không có `DateTime.Now` / `DateTime.UtcNow` — dùng `TimeProvider`
- [ ] Cột mốc thời gian là `DateTimeOffset` → `datetimeoffset`
- [ ] Ngày thuần dùng `DateOnly`, không phải `DateTimeOffset` lúc 00:00
- [ ] Query lọc theo "hôm nay/tháng này" đã tính biên theo giờ VN
- [ ] Không gọi hàm trên cột thời gian trong `WHERE` (giữ index dùng được)
- [ ] So sánh khoảng dùng `>= from && < to`
- [ ] Chuỗi múi giờ lấy từ hằng số dùng chung
- [ ] Test có `FakeTimeProvider`, không phụ thuộc giờ thật của máy chạy test
