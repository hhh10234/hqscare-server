# ADR-015: Văn bản trong code và identifier tiếng Anh, Markdown không bắt buộc một ngôn ngữ

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt phạm vi ngôn ngữ và hợp đồng validation |
| Ngày | 2026-09-22 |
| Liên quan | Thay thế [ADR-013](ADR-013-ngon-ngu-code-va-tai-lieu.md); [ADR-003](ADR-003-problem-details.md), [ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md), `.rules/nunit.md`, `.rules/logging.md`, `.rules/api-contract.md` |
| Cơ chế kiểm tra dự kiến | `[Quy tắc tài liệu]` Code review/checklist; chưa có analyzer/test kiểm tra ngôn ngữ tự động |

## Bối cảnh

ADR-013 chưa tách rõ string literal, identifier và Markdown. Người dùng xác nhận Markdown
có thể viết tiếng Việt, không bắt buộc mọi file Markdown phải tiếng Việt; ví dụ code trong
Markdown vẫn cần tuân thủ quy tắc code. Một số ví dụ response/log/test cũ chưa nhất quán.

## Quyết định

- **Mọi string literal mang nội dung văn bản trong code phải tiếng Anh**: Error.Description,
  message FluentValidation/exception, template log và hằng số văn bản. Backend không dịch
  các chuỗi đó theo người dùng.
- **Identifier và tên test dùng tiếng Anh** theo quy ước đặt tên riêng. Ví dụ NUnit:
  `MappingConfiguration_ShouldBeValid`.
- **Markdown có thể viết tiếng Việt**, không bắt buộc tất cả Markdown cùng một ngôn ngữ.
  Chọn ngôn ngữ theo người đọc; code mẫu và response mẫu bên trong vẫn tuân thủ quy tắc code.
- XML doc được đưa vào OpenAPI viết tiếng Anh. Commit message vẫn tiếng Việt theo quy ước
  hiện hành; quyết định này không đổi quy ước commit.
- Giữ backend không i18n: không resource file, không xử lý Accept-Language để dịch lỗi.
  Error.Code và mã lỗi từng field (`validationErrors[].code`) là khóa để FE dịch và quyết định hành vi;
  không parse title/message để nhận diện lỗi. Đổi/xóa mã vẫn là breaking change theo hợp đồng API.

## Hệ quả

- Không dùng câu “file .md phải tiếng Việt” làm điều kiện từ chối một tài liệu phù hợp người đọc.
- Ví dụ JSON/C# trong Markdown phải được review như ví dụ code, không viện lý do Markdown
  để trả thông báo backend tiếng Việt.
- Tên test tiếng Anh và message tiếng Anh là hai yêu cầu riêng; đổi tên test không tự sửa message.
- Không suy ra mọi ký tự non-ASCII trong file đều là lỗi: comment/văn bản tài liệu và dữ liệu
  được xử lý cần phân biệt với literal mang nội dung thông báo trong code.

## Hợp đồng validation theo field (kế thừa từ ADR-003)

Quyết định lựa chọn validation kế thừa từ ADR-013 đã được chốt:
- Giữ `errors: IDictionary<string, string[]>` để tương thích ValidationProblemDetails chuẩn.
- Bổ sung extension `validationErrors: IReadOnlyList<ValidationErrorItem>` gồm `{ field, code, message }`.
- `message` luôn bằng tiếng Anh từ backend.
- FE dùng `code` để tra bản dịch và có fallback khi gặp mã lạ; đây là thỏa thuận hợp đồng giữa hai repo,
  không tự động suy ra từ việc "backend viết tiếng Anh". Form nội bộ/admin có thể hiển thị thẳng message tiếng Anh.
- CẤM đưa input nhạy cảm vào thông tin lỗi; bao quát cả lỗi malformed JSON / model binding.
