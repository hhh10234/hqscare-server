# ADR-013: Code tiếng Anh, tài liệu tiếng Việt

| | |
| --- | --- |
| Trạng thái | ⛔ Bị thay thế bởi [ADR-015](ADR-015-ngon-ngu-code-va-tai-lieu.md); nội dung bên dưới giữ nguyên để lưu lịch sử |
| Ngày | [DATE] |
| Liên quan | [ADR-003](ADR-003-problem-details.md) · [ADR-007](ADR-007-result-pattern.md) · `.rules/result.md` |
| Cưỡng chế bởi | Code review · PR checklist (chưa có test tự động) |

## Bối cảnh

Dự án phục vụ người dùng Việt Nam nhưng code là thứ sẽ được đọc bởi công cụ, thư viện
và lập trình viên trong bối cảnh kỹ thuật vốn đã toàn tiếng Anh. Trộn hai ngôn ngữ
trong cùng một file gây khó đọc, và chuỗi tiếng Việt trong code dễ vỡ khi qua các tầng
mã hoá, log, hay terminal không hỗ trợ UTF-8.

## Quyết định

**Mọi chuỗi trong code là tiếng Anh. File `.md` được viết tiếng Việt.**

| Nơi xuất hiện | Ngôn ngữ |
| --- | --- |
| `Error.Description` trong catalog | 🇬🇧 English |
| `WithMessage()` của FluentValidation | 🇬🇧 English |
| Message của exception | 🇬🇧 English |
| Template log Serilog | 🇬🇧 English |
| Hằng số, enum, tên biến, tên file | 🇬🇧 English |
| `.md`: AGENTS, CLAUDE, `.rules/`, ADR, SPEC | 🇻🇳 Tiếng Việt |
| `API-CHANGELOG.md`, commit message | 🇻🇳 Tiếng Việt |

## Hệ quả

### Người dùng cuối không bao giờ thấy chuỗi từ backend

Đây là hệ quả quan trọng nhất. `Error.Description` tiếng Anh **không phải** thứ hiển thị
cho người dùng — nó dành cho lập trình viên đọc log và debug.

Văn bản tiếng Việt hiển thị cho người dùng nằm ở **frontend**, tra theo `errorCode`:

```
Backend  →  { "errorCode": "Order.AlreadyShipped",
              "title": "Order has been shipped and cannot be cancelled." }

Frontend →  bảng dịch: "Order.AlreadyShipped" → "Đơn đã giao, không thể huỷ."
```

Điều này làm `errorCode` ([ADR-007](ADR-007-result-pattern.md)) quan trọng hơn hẳn:
nó không chỉ là định danh lỗi, nó là **khoá dịch thuật**. Đổi mã lỗi giờ không chỉ phá
logic FE mà còn làm mất luôn câu thông báo — vẫn là breaking change, nhưng hậu quả rộng hơn.

Backend **không** làm i18n: không resource file, không đọc `Accept-Language`.
Trách nhiệm hiển thị thuộc về frontend.

### Lỗi validation — điểm chưa đóng

FluentValidation sinh ra nhiều thông báo ngắn và đa dạng (`errors` theo từng field trong
ProblemDetails). Có hai cách xử lý, **nhóm phải chọn**:

| Cách | Ưu | Nhược |
| --- | --- | --- |
| FE hiện thẳng message tiếng Anh | Không phải maintain bảng dịch | Người dùng thấy "Email is required" — kém chuyên nghiệp khi demo |
| Mỗi rule có `WithErrorCode("Email.Required")`, FE dịch | Giao diện thuần Việt | Thêm một mã cho mỗi rule validation |

Khuyến nghị: dùng `WithErrorCode()` cho các form người dùng cuối nhìn thấy, để message
tiếng Anh làm fallback. Form nội bộ/admin thì hiện thẳng tiếng Anh cũng chấp nhận được.

**Nhóm chọn:** [ĐIỀN] — ngày chốt: [DATE]

> ✅ **Đã đóng — không điền ô trên.** Quyết định thực tế nằm ở [ADR-016](ADR-016-ma-loi-validation-theo-field.md)
> (2026-09-24): chọn cách 2 — mọi rule có `WithErrorCode` dạng `{Aggregate}.{Field}.{Rule}`, FE dịch theo mã;
> **bỏ** ngoại lệ "form nội bộ/admin hiện thẳng tiếng Anh". Nền tảng "backend không i18n" ở ADR-015.

### Khác

- XML doc comment đi vào `openapi.json` → tiếng Anh, vì nó là tài liệu API
- Chưa có test tự động chặn chuỗi tiếng Việt lọt vào code. Có thể thêm sau:
  quét file `.cs` tìm ký tự ngoài ASCII trong string literal
