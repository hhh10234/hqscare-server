# ADR-017: Mã lỗi nằm ở layer sinh ra nó

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt (người dùng duyệt 2026-09-24) |
| Ngày | 2026-09-24 |
| Liên quan | Thay thế [ADR-016](ADR-016-ma-loi-validation-theo-field.md) **mục 2** (nơi khai báo) · thay câu "mã lỗi tập trung trong catalog Domain" của [ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) mục 1 · giữ nguyên định dạng mã của ADR-016 · `.rules/result.md` |
| Cơ chế kiểm tra dự kiến | `[Đã chạy đạt]` `ArchitectureTests.ErrorCodeCatalogTests` (4 test) + 4 test vị trí trong `ArchitectureTests` (người duyệt chạy lại 2026-09-24; đã thử đỏ bằng file mồi: `*ValidationCodes` ở Domain, lỗi 3 đoạn trong `*Errors`, mã trùng giữa Domain và Api) |

## Bối cảnh

ADR-014 và ADR-016 đặt **mọi** mã lỗi ở catalog Domain để có một chỗ duy nhất cho FE tra cứu.
Sau khi triển khai ADR-016 (26 mã validation), rà lại theo nơi thật sự sinh ra mã:

| Nhóm | Ví dụ | Ai sinh ra | Domain có dùng? |
| --- | --- | --- | --- |
| Lỗi nghiệp vụ trả qua `Result` | `User.NotFound`, `User.EmailAlreadyExists`, `Common.ConcurrencyConflict` | Handler, Domain, adapter UoW | Có (Domain được trả `Result`) |
| Mã validation từng field | `User.CurrentPassword.Required`, `Common.PageSize.OutOfRange` | Validator FluentValidation, `ValidationBehaviour` | Không — nhiều field chỉ tồn tại trong request (`CurrentPassword`, `PageSize`) |
| Mã của pipeline HTTP | `Common.InvalidJsonFormat`, `Common.UnexpectedError`, `Auth.Unauthorized`, `Auth.Forbidden` | Model binding, `GlobalExceptionHandler`, middleware phân quyền | Không |

Để nhóm 2 và 3 ở Domain khiến Domain biết tham số request và chi tiết HTTP. Nhóm 3 còn buộc
`Auth.Unauthorized` phải là `Error` với `ErrorType.Failure` (không có loại 401): nếu handler trả nó
qua `Result`, API map thành 500.

Chuyển lúc này rẻ: mới 10 validator, và **giá trị chuỗi không đổi** nên không phải breaking change
với FE, `openapi.json` không đổi.

## Quyết định

### 1. Mã nằm ở layer sinh ra nó

| Layer | Vị trí | Kiểu | Định dạng | Nội dung |
| --- | --- | --- | --- | --- |
| Domain | `src/Domain/Errors/{Aggregate}Errors.cs` | `Error` (`static readonly` / method) | 2 đoạn | Lỗi nghiệp vụ trả qua `Result`, gồm `CommonErrors.ConcurrencyConflict`, `UniqueConstraintViolation` |
| Application | `src/Application/Common/Validation/{Aggregate}ValidationCodes.cs` | `const string` | **3 đoạn** | Mã validation từng field (ADR-016) |
| Application | `src/Application/Common/Validation/ValidationErrorCodes.cs` | `const string` | 2 đoạn | `ValidationFailed = "Common.ValidationFailed"`, `UnknownRule = "Common.Validation"` (dự phòng của `ValidationBehaviour`) |
| Api | `src/Api/Errors/ApiErrorCodes.cs` | `const string` | 2 đoạn | `InvalidJsonFormat`, `InvalidInputType`, `InvalidInput`, `UnexpectedError`, `Unauthorized`, `Forbidden` |

Quy tắc chọn chỗ, theo thứ tự:
1. Mã trả qua `Result` từ Domain/handler/adapter → Domain.
2. Mã do validator hoặc `ValidationBehaviour` sinh → Application.
3. Mã do middleware, model binding, exception handler của ASP.NET sinh → Api.

Hằng số ở Application và Api là `const string`, **không phải `Error`**: chúng không bao giờ đi qua
`Result`, nên không có `ErrorType` để map sai.

### 2. Quy ước tên lớp (để test nhận diện)

| Hậu tố | Chứa | Định dạng bắt buộc |
| --- | --- | --- |
| `*Errors` (chỉ ở Domain) | `Error` | 2 đoạn |
| `*ErrorCodes` (Application, Api) | `const string` | 2 đoạn |
| `*ValidationCodes` (chỉ ở Application) | `const string` | 3 đoạn |

```csharp
// src/Application/Common/Validation/UserValidationCodes.cs
public static class UserValidationCodes
{
    public const string EmailRequired = "User.Email.Required";
    // ...
}

// validator
RuleFor(x => x.Email).NotEmpty()
    .WithErrorCode(UserValidationCodes.EmailRequired)
    .WithMessage("Email is required.");
```

### 3. `ValidationError` chuyển sang Application

`ValidationError` và `ValidationErrorItem` chuyển từ `Domain/Common` sang
`Application/Common/Validation/`. Chúng mang hình dạng HTTP 400 (RFC 9457 `errors` +
`validationErrors`), do `ValidationBehaviour` tạo và Api đọc; Domain không tạo chúng.
`ValidationError` vẫn kế thừa `Error` của Domain.

### 4. Kiểm tra

- Test catalog (chuyển về `HQSCare.ArchitectureTests`, vì phải quét cả Domain, Application, Api):
  định dạng theo bảng mục 2; **không mã nào trùng giữa cả ba assembly**.
- ArchitectureTests vị trí: không type `*ValidationCodes` nào ngoài Application; không type
  `*ErrorCodes` nào trong Domain; Domain không còn `ValidationError`.
- Giữ `ValidationRulesTests` (descriptor) và `ValidationBehaviourTests` của ADR-016.

## Hệ quả

- FE tra mã ở **3 thư mục** thay vì 1. Bảng mục 1 là bản đồ; `.rules/api-contract.md` giữ bảng này.
- Mã không bị hiểu nhầm là lỗi nghiệp vụ: không ai trả được `Result.Failure` với mã HTTP.
- Rủi ro `Auth.Unauthorized` bị map 500 (ghi ở ADR-016) được loại bỏ.
- Đổi namespace ở validator, behaviour, middleware và test; không đổi giá trị mã → không cần entry
  BREAKING trong `API-CHANGELOG.md`.
- Thêm mã mới phải chọn đúng layer theo quy tắc mục 1; test ở mục 4 bắt sai hậu tố/vị trí,
  nhưng không bắt được việc đặt mã nghiệp vụ nhầm sang Api — đó vẫn là việc review.

## ⚠️ Rủi ro còn mở

- Test uniqueness chỉ thấy mã khai báo trong catalog; chuỗi literal viết tay ngoài catalog vẫn lọt.
  Giữ quy tắc "CẤM magic string" và review.
- Test `*ErrorCodes` chỉ quét Application và Api. Nếu Infrastructure bắt đầu sinh mã riêng, thêm assembly
  đó vào test trước khi thêm mã.
