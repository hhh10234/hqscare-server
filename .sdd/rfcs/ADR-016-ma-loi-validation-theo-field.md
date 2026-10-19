# ADR-016: Mã lỗi validation từng field theo dạng `{Aggregate}.{Field}.{Rule}`

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt (quy ước do người dùng quyết định 2026-09-24) · ⛔ **mục 2 bị [ADR-017](ADR-017-vi-tri-ma-loi-theo-layer-sinh-ra.md) thay thế** — định dạng mã vẫn hiện hành |
| Ngày | 2026-09-24 |
| Liên quan | Giải quyết rủi ro mở của [ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) · bổ sung [ADR-003](ADR-003-problem-details.md), [ADR-015](ADR-015-ngon-ngu-code-va-tai-lieu.md) · `.rules/result.md` · `.rules/cqrs.md` · `.rules/api-contract.md` |
| Cơ chế kiểm tra dự kiến | `[Đã chạy đạt]` `ErrorCodeCatalogTests` + `ValidationRulesTests` + `ValidationBehaviourTests` + `Register_WithEmptyEmail_…` (người duyệt chạy lại 2026-09-24; `ValidationRulesTests` đã thử đỏ khi gỡ `WithErrorCode`) · §4 lỗi model binding (sửa đổi 2026-09-29): `[Đã chạy đạt]` `ModelBindingValidationIntegrationTests` (7 ca, mỗi dòng bảng §4 có ít nhất một) + `PropertyPathNormalizerTests` + `ValidationBehaviourTests` (người duyệt chạy lại và mutation 2026-09-30) · §4 sửa đổi 2026-10-01 (FluentValidation là nguồn duy nhất cho "bắt buộc"): `[Đã chạy đạt]` `ModelBindingValidationIntegrationTests`, `UsersControllerTests` (`isActive`), `ChangePasswordCommandValidatorTests` · test reflection mục 5: `[Đã chạy đạt]` `ValidationRulesTests` (3 fixture tự kiểm) (người duyệt chạy lại và mutation 2026-10-01, task C-4) |

## Bối cảnh

`validationErrors[].code` là khoá để FE dịch lỗi từng field (ADR-003, ADR-015), nhưng quy ước
cho mã này chưa được chốt (ADR-014 › Rủi ro còn mở). Rà code ngày 2026-09-24:

- Không validator nào gọi `.WithErrorCode(...)`. FluentValidation mặc định lấy **tên validator**
  (`NotEmptyValidator`, `EmailValidator`…) làm mã, nên FE nhận mã nội bộ của thư viện: đổi khi
  đổi rule, và hai field cùng dùng `NotEmpty` có cùng mã.
- Nhánh dự phòng `"Common.Validation"` trong `ValidationBehaviour` chỉ chạy khi mã rỗng,
  mà mã mặc định không bao giờ rỗng, nên nhánh này không có tác dụng.
- `.rules/cqrs.md` chỉ yêu cầu `WithErrorCode` cho form người dùng cuối, và ví dụ dùng mã 2 đoạn
  (`Category.IdRequired`), trùng dạng với mã lỗi nghiệp vụ `{Aggregate}.{TenLoi}`.

Đã cân nhắc: (a) 2 đoạn `{Aggregate}.{Field}{Rule}` — không tách được field/rule, lẫn với
mã lỗi nghiệp vụ; (b) 3 đoạn `{Aggregate}.{Field}.{Rule}` — FE phân biệt được bằng số đoạn,
tách được field và rule để dịch theo mẫu. Chọn (b).

## Quyết định

### 1. Định dạng

| Loại mã | Định dạng | Ví dụ | Xuất hiện ở |
| --- | --- | --- | --- |
| Lỗi nghiệp vụ / lỗi tổng (`Error.Code`) | `{Aggregate}.{TenLoi}` — **2 đoạn**, không đổi | `User.NotFound`, `Common.ValidationFailed` | `errorCode` |
| Lỗi validation từng field | `{Aggregate}.{Field}.{Rule}` — **3 đoạn** | `User.Email.Required` | `validationErrors[].code` |

Mỗi đoạn PascalCase, chỉ chữ cái/số ASCII, không dấu. Regex:
`^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*$`.

- **`{Aggregate}`**: entity mà **field đó mô tả**, không phải thư mục feature chứa Command/Query.
  `Email` của `LoginCommand` (nằm trong `Features/Auth`) vẫn là `User.Email.*`, nên các validator
  dùng chung một hằng số cho cùng một field. Field không thuộc entity nào của Domain dùng tên
  feature (`Auth.RefreshToken.Required`). Tham số dùng chung (phân trang, tìm kiếm) dùng `Common`:
  `Common.PageSize.OutOfRange`.
- **`{Field}`**: tên property C# (PascalCase), không phải tên camelCase trong JSON.
  Property lồng nhau/phần tử mảng: nối các tên property liền nhau, **bỏ chỉ số và dấu chấm**
  (`Items[0].Quantity` → `ItemsQuantity`). Đường dẫn chính xác đã có ở `validationErrors[].field`.
- **`{Rule}`**: ưu tiên từ vựng chuẩn dưới đây; chỉ đặt tên riêng khi không từ nào khớp
  (ví dụ `User.Password.MissingUppercase`).

| Rule | Dùng cho |
| --- | --- |
| `Required` | `NotEmpty`, `NotNull` |
| `InvalidFormat` | `EmailAddress`, `Matches`, định dạng số điện thoại |
| `TooShort` / `TooLong` | `MinimumLength` / `MaximumLength` |
| `OutOfRange` | `GreaterThan`, `LessThan`, `InclusiveBetween` |
| `InvalidValue` | `IsInEnum`, giá trị ngoài tập cho phép |
| `Mismatch` | trường xác nhận không khớp (`ConfirmPassword`) |

### 2. Nơi khai báo

> ⛔ Mục này đã bị [ADR-017](ADR-017-vi-tri-ma-loi-theo-layer-sinh-ra.md) thay thế: hằng số chuyển sang
> `Application/Common/Validation/{Aggregate}ValidationCodes.cs`. Giữ nội dung dưới làm lịch sử.

Hằng số `const string` trong catalog lỗi của aggregate ở Domain, lớp lồng `ValidationCodes`
(`WithErrorCode` nhận `string`, không nhận `Error`):

```csharp
// src/Domain/Errors/UserErrors.cs
public static class UserErrors
{
    public static readonly Error EmailAlreadyExists =
        Error.Conflict("User.EmailAlreadyExists", "A user with this email address already exists.");

    public static class ValidationCodes
    {
        public const string EmailRequired = "User.Email.Required";
        public const string EmailInvalidFormat = "User.Email.InvalidFormat";
        public const string PasswordTooShort = "User.Password.TooShort";
    }
}
```

Tên hằng số = `{Field}{Rule}`. Mã dùng chung đặt ở `CommonErrors.ValidationCodes`.

### 3. Bắt buộc cho mọi rule

Mọi rule trong mọi validator gọi `.WithErrorCode(...)` bằng hằng số từ catalog, kèm
`.WithMessage(...)` tiếng Anh (ADR-015). Bỏ ngoại lệ "form nội bộ/admin không cần mã".

```csharp
RuleFor(x => x.Email)
    .NotEmpty()
        .WithErrorCode(UserErrors.ValidationCodes.EmailRequired)
        .WithMessage("Email is required.")
    .EmailAddress()
        .WithErrorCode(UserErrors.ValidationCodes.EmailInvalidFormat)
        .WithMessage("Email format is invalid.");
```

`ValidationBehaviour` dùng mã dự phòng `Common.Validation` khi mã **không khớp regex 3 đoạn**
(không chỉ khi rỗng), để tên validator nội bộ của FluentValidation không bao giờ lọt ra FE.
Dự phòng chỉ là lưới an toàn; test ở mục 5 mới là chốt chặn.

### 4. Ngoại lệ: lỗi model binding

Lỗi do ASP.NET sinh trước khi tới validator (`Common.InvalidJsonFormat`, `Common.InvalidInputType`,
`Common.InvalidInput`) giữ **2 đoạn** trong `validationErrors[].code`: field chỉ biết lúc chạy,
và `field` đã chỉ rõ trường sai. FE xử lý mọi mã `Common.*` 2 đoạn trong `validationErrors`
như thông báo chung theo loại lỗi.

#### Sửa đổi 2026-09-29: hợp đồng chi tiết cho lỗi model binding

Chạy thật `POST` với body lỗi (2026-09-29) cho thấy lỗi model binding chưa theo quy tắc camelCase của
`.rules/api-contract.md`, và chưa có test nào cho các nhánh này:

- `field` giữ đường dẫn JSON thô (`$.email`, hoặc `$.Email` nếu client gửi PascalCase).
- Luôn kèm một lỗi thừa mang tên tham số action (`command`: "The command field is required.").
- JSON sai cú pháp ra `Common.InvalidInput` thay vì `Common.InvalidJsonFormat`.
- Message của lỗi sai kiểu lộ tên class nội bộ (`HQSCare.Application.Features…`).

Người dùng chọn chuẩn hoá đầy đủ:

| Nguồn lỗi | `field` | `validationErrors[].code` | `message` |
| --- | --- | --- | --- |
| Body JSON sai cú pháp | đường dẫn đã chuẩn hoá; lỗi ở gốc → `""` | `Common.InvalidJsonFormat` | giữ message của System.Text.Json (mô tả vị trí lỗi, không có tên kiểu .NET) |
| Giá trị sai kiểu: trong body JSON, hoặc giá trị query/route không chuyển được | đường dẫn đã chuẩn hoá (`email`, `pageNumber`) | `Common.InvalidInputType` | cố định: `The value has an invalid type.` |
| Thiếu body (body rỗng, hoặc JSON `null`) | `""` | `Common.InvalidInput` | message của ASP.NET (`A non-empty request body is required.`) |
| Property bắt buộc thiếu hoặc `null` trong body (sửa đổi 2026-10-01) | đường dẫn đã chuẩn hoá | mã của validator, 3 đoạn (`{Aggregate}.{Field}.Required`) | message của validator |
| Còn lại (ví dụ giá trị query rỗng: `?pageNumber=`) | đường dẫn đã chuẩn hoá | `Common.InvalidInput` | message của ASP.NET (`The value '' is invalid.`) |

- **Đính chính 2026-09-29 22:31 (review C-2 vòng 1):** bản đầu ghi lỗi "tham số body bắt buộc" là lỗi duy nhất khi
  body là JSON `null`, và khi đó đổi field thành `""`. Chạy thật cho thấy JSON `null` và body rỗng luôn có thêm lỗi
  thiếu body (field `""`); body sai cú pháp hoặc sai kiểu có lỗi key `$…`. Chưa tìm thấy request nào sinh lỗi mang tên
  tham số mà không kèm lỗi khác, và đổi nhánh "lỗi duy nhất" không làm test nào đỏ. Vì vậy lỗi này luôn bị bỏ.

- **Sửa đổi 2026-10-01 (task C-4; người dùng quyết định 2026-09-30): FluentValidation là nguồn duy nhất cho "bắt
  buộc".** Đo trên bản sao repo sau C-3:
  - Bật `SuppressImplicitRequiredAttributeForNonNullableReferenceTypes`, để ASP.NET không tự thêm `[Required]` cho
    property kiểu tham chiếu non-nullable. Login thiếu `email` ra `User.Email.Required` ("Email is required.") thay cho
    `Common.InvalidInput` ("The Email field is required."). `openapi.json` không đổi.
  - Lỗi "tham số body bắt buộc" (key là tên tham số `[FromBody]`, ví dụ `command`) chỉ do `[Required]` ngầm sinh ra.
    Khi tắt phần lọc trong factory: có tuỳ chọn thì không lỗi nào mang tên tham số; không có tuỳ chọn thì body JSON
    `null`, sai cú pháp, sai kiểu đều kèm lỗi này. Vì vậy dòng của nó bỏ khỏi bảng, phần lọc trong factory cũng bỏ.
  - Cả 10 property chuỗi non-nullable của các command đều có `NotEmpty` làm rule đầu, nên `null` không tới handler.
  - Property kiểu giá trị bắt buộc (hiện có `isActive`) khai nullable ở request và command (`bool?`), kèm rule
    `NotNull` mã `User.IsActive.Required`. Lý do: `bool` thiếu field thành `false` mà không báo lỗi; trước C-4,
    `PUT /api/users/{id}/status` với body `{}` chạy handler với `IsActive = false` dù schema đã ghi `isActive`
    required. Schema của property thành `boolean | null` (vẫn required). Không dùng `[JsonRequired]`: thiếu field ra
    `Common.InvalidJsonFormat` ở field `""`, message có tên kiểu .NET. Người dùng xác nhận cách này ngày 2026-10-04.

- **Chuẩn hoá đường dẫn:**
  - Bỏ tiền tố gốc JSON (`$` hoặc `$.`), rồi camelCase từng đoạn, giữ chỉ số mảng: `$.Items[0].Name` →
    `items[0].name`.
  - Dùng **cùng một helper** với lỗi FluentValidation trong `ValidationBehaviour`, để FE map mọi lỗi vào form
    control theo cùng một khoá.
- `errorCode` cấp gốc vẫn là `Common.ValidationFailed`.
- `field` bằng `""` là lỗi của cả body; FE hiện như thông báo chung của form.
- Mỗi dòng trong bảng có ít nhất một integration test.

### 5. Kiểm tra

- Test reflection trên assembly Domain: mọi `Error` trong catalog có `Code` khớp regex 2 đoạn;
  mọi `const string` trong `*.ValidationCodes` khớp regex 3 đoạn; **không mã nào trùng**.
- Test duyệt mọi `AbstractValidator<T>` trong Application qua `CreateDescriptor()`: mọi rule
  component có `ErrorCode` khớp regex 3 đoạn. (Đối chiếu API descriptor của FluentValidation
  bản đã pin khi viết test.)
- Test reflection trên Application (thêm 2026-10-01, cùng sửa đổi §4): mọi property kiểu tham chiếu non-nullable của
  mọi command/query có rule `NotEmpty` hoặc `NotNull` trong validator của nó. Logic phát hiện được kiểm trên fixture
  trong project test: một command thiếu rule bị báo đúng property, một command đủ rule không bị báo.

## Hệ quả

- Mỗi rule thêm một hằng số và một dòng `WithErrorCode` — tốn công hơn, nhưng FE có mã ổn định
  và phân biệt được từng field/rule.
- FE tách được `{Field}` và `{Rule}` để dịch theo mẫu (ví dụ "{Field} là bắt buộc") thay vì
  dịch từng mã.
- Mã validation là hợp đồng API: đổi/xoá mã là 💥 BREAKING (`API-CHANGELOG.md`).
- **Triển khai quy ước này là breaking change** so với response hiện tại (đang trả tên validator
  của FluentValidation). Repo FE chưa dùng mã này nên tác động thấp, nhưng vẫn ghi changelog.
- Đổi tên property C# (refactor) không bắt buộc đổi mã; mã đã phát hành giữ nguyên để không phá FE.

## ⚠️ Rủi ro còn mở

- ~~Chưa triển khai~~ → đã triển khai 2026-09-24, xem `.sdd/plans/2026-09-24-adr-016-validation-codes.md`.
- `AuthErrors.Unauthorized` dùng `ErrorType.Failure` vì `ErrorType` chưa có loại 401. Hiện chỉ dùng
  lấy `.Code` trong middleware nên không sai; nếu handler trả `Result.Failure(AuthErrors.Unauthorized)`
  thì API sẽ map thành 500. Cần quyết định riêng nếu có use case đó.
  → Xử lý bởi ADR-017: mã HTTP thành `const string` ở Api, không còn là `Error`.
- Từ vựng `{Rule}` sẽ phình nếu không giữ kỷ luật; thêm rule chuẩn mới thì ghi vào bảng ở
  `.rules/result.md` › "Mã lỗi validation".
