# ADR-011: Serilog với structured logging, TraceId xuyên suốt

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt |
| Ngày | [DATE] |
| Liên quan | [ADR-003](ADR-003-problem-details.md) · `.rules/logging.md` |
| Cơ chế kiểm tra dự kiến | `[Có template kiểm tra]` `.editorconfig` → `CA2254` mức **error** |

## Bối cảnh

Log nội suy chuỗi (`$"Đơn {id} bị huỷ"`) tạo ra một dòng text phải grep bằng regex.
Structured logging lưu mỗi giá trị thành một trường riêng, truy vấn được
"tất cả log của đơn X".

Ngoài ra, khi người dùng báo lỗi thì không có cách nào nối lời báo đó với dòng log
tương ứng ngoài việc đoán theo mốc thời gian.

## Quyết định

- **Template log phải tĩnh.** `CA2254` đặt mức **error** — nội suy chuỗi là build đỏ
- Placeholder PascalCase, mô tả đúng giá trị
- `IExceptionHandler` log exception **một lần duy nhất** kèm `TraceId`, và trả chính
  `TraceId` đó trong ProblemDetails. Frontend hiển thị mã này ở thông báo lỗi 500
- Mọi dòng log trong cùng request mang `TraceId` chuẩn W3C (32 hex, Serilog 3.1+ tự lấy từ `Activity.Current`) và
  output template của mọi sink phải in `{TraceId}`; ProblemDetails trả đúng chuỗi đó (sửa 2026-09-25: trước ghi
  "`Enrich.FromLogContext()` để mọi dòng log mang `TraceId`" — enricher này không đưa TraceId ra console)
- Cấu hình sink/mức log ở `appsettings.{Environment}.json`, không hardcode
- **Sự kiện bảo mật (thêm 2026-09-25)** — danh sách, mức, trường ở `.rules/logging.md` mục "Sự kiện bảo mật":
  - Người dùng chọn (2026-09-25): **ghi IP client đầy đủ, chỉ trong sự kiện bảo mật** — không đưa vào log thường.
    Lý do: lần ra một nguồn dò mật khẩu nhiều tài khoản, và khớp được với rate limit theo IP (ADR-018).
  - Hệ quả:
    - `UseForwardedHeaders` phải chạy đầu pipeline để IP đúng khi chạy sau proxy.
    - Log chứa IP là dữ liệu cá nhân, nên file log Staging/Production chỉ giữ **30 ngày**
      (`rollingInterval: Day` + `retainedFileCountLimit: 30`). Người duyệt đề xuất, người dùng chốt 2026-09-26.
  - Sự kiện thành công ghi sau khi UoW lưu thành công (ADR-009). Sự kiện từ chối ghi ngay tại nhánh quyết định.

## Hệ quả

- Người dùng báo "lỗi mã 0HN7..." → tra đúng dòng log trong vài giây
- **`LoggingBehaviour` log *tên* request, không log nội dung.**
  `LogInformation("{@Request}", request)` sẽ ghi **mật khẩu từ `LoginCommand`** ra file log
  dạng plaintext. Đây là lỗi thật, hay gặp, và không ai phát hiện cho tới khi mở file log
- Không vừa `LogError(ex, ...)` vừa `throw` — log hai lần cho một sự cố làm đếm lỗi sai
- `Result.Failure` do nghiệp vụ **không phải** mức Error — đó là luồng bình thường
- File sink bắt buộc có `rollingInterval: Day` + `retainedFileCountLimit`,
  thiếu là đầy ổ đĩa sau vài tháng. Thư mục log vào `.gitignore`
