# ADR-003: Mọi lỗi trả về ProblemDetails (RFC 9457)

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt |
| Ngày | [DATE] |
| Liên quan | [ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) · [ADR-015](ADR-015-ngon-ngu-code-va-tai-lieu.md) · [ADR-011](ADR-011-serilog-structured-logging.md) · `.rules/api-contract.md` |
| Cơ chế kiểm tra dự kiến | Khai báo lỗi trong openapi.json: `[Đã chạy đạt]` `ControllerResponseMetadataTests` (2026-09-25; phần ✅ của bảng mã lỗi trong `.rules/api-contract.md`, 404/409 kiểm khi review) và `OpenApiContractIntegrationTests` (2026-09-30: lỗi chỉ khai `application/problem+json`, schema có `errorCode`, `traceId`, `errors`, `validationErrors`) · Body lỗi lúc chạy: `[Đã chạy đạt]` `ErrorContractGuardTests`, `FrameworkErrorHandlingIntegrationTests` (404/405/415 với mọi `Accept`), `ExceptionHandlerLoggingTests` (500) — `application/problem+json`, có `errorCode` và `traceId` (2026-09-30, task C-3) · `type` thống nhất ở mọi lỗi (sửa đổi 2026-10-01): `[Đã chạy đạt]` `FrameworkErrorHandlingIntegrationTests` (404/405/415) + `ErrorContractGuardTests` (400, 401, 403, 404, 409, 429, 500), mỗi đường lỗi với 5 giá trị `Accept`; đã thử đỏ khi trả lại `??=` (2026-10-03, task C-5a) |

## Bối cảnh

Không có format lỗi thống nhất thì mỗi endpoint trả một kiểu, và frontend phải viết
`catchError` riêng cho từng lời gọi. Với hai repo tách rời, sự thiếu nhất quán này
lan nhanh và rất khó gom lại về sau.

Một `errorCode` chung ở cấp response không thể biểu diễn nhiều lỗi khác nhau trên nhiều
field, và `WithErrorCode(...)` của FluentValidation không tự xuất hiện trong response nếu
không có bước ánh xạ sang hợp đồng HTTP.

## Quyết định

Một format lỗi duy nhất cho toàn API: **ProblemDetails theo RFC 9457**.

> Đính chính và chuẩn hóa ngày 2026-09-22: văn bản response tiếng Anh (ADR-015);
> giữ `errors` chứa message chuỗi để tương thích cấu trúc chuẩn ValidationProblemDetails,
> đồng thời thêm extension `validationErrors` chứa thông tin có cấu trúc.

```json
{
  "type": "https://datatracker.ietf.org/doc/html/rfc9457",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errorCode": "Common.ValidationFailed",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
  "errors": {
    "name": [
      "Name is required."
    ]
  },
  "validationErrors": [
    {
      "field": "name",
      "code": "Category.NameRequired",
      "message": "Name is required."
    }
  ]
}
```

Quy tắc cấu trúc lỗi:
- `errors` giữ dạng `IDictionary<string, string[]>` chuẩn RFC/ASP.NET
- `validationErrors` là mảng đối tượng: `{ field, code, message }`
- Một field có thể có nhiều lỗi (xuất hiện nhiều mục trong `validationErrors`)
- Tên `field` dùng định dạng JSON contract (**camelCase**), kể cả đường dẫn lồng nhau
  hay phần tử mảng (vd: `items[0].price`)
- `message` do backend tạo luôn bằng **tiếng Anh** (ADR-015)
- Nếu chọn localize ở FE, FE dùng `code` để tra bản dịch và có cơ chế fallback khi gặp mã
  chưa biết. Đây là đề xuất hợp đồng giữa 2 repo, không tự suy ra từ việc backend viết tiếng Anh
- **CẤM** đưa giá trị input nhạy cảm (mật khẩu, token, số thẻ, CCCD) vào thông tin lỗi
- Bao quát cả lỗi cú pháp JSON không hợp lệ (malformed JSON) và lỗi model binding (sai kiểu dữ liệu)
  với mã lỗi phù hợp (vd: `Common.InvalidJsonFormat`, `Common.InvalidInputType`) thay vì để framework
  trả format tuỳ ý

Các trường khác:
- `type` luôn là `https://datatracker.ietf.org/doc/html/rfc9457` ở **mọi** lỗi, kể cả lỗi do framework sinh (404,
  405, 415). Với lỗi framework, ASP.NET tự điền link RFC 9110 theo mã HTTP, nên chỗ tuỳ biến chung
  (`CustomizeProblemDetails`) phải gán đè, không chỉ điền khi trống (sửa đổi 2026-10-01: trước đó 415 trả link
  RFC 9110)
- `errorCode` ở cấp gốc: định danh nhóm lỗi hoặc mã lỗi đơn (ADR-014)
- `traceId` để tra log ([ADR-011](ADR-011-serilog-structured-logging.md))
- Không bao giờ để stack trace lọt ra response

## Hệ quả

- Frontend parse tập trung ở **một** interceptor, không `catchError` rải rác
- Mọi action phải khai báo `[ProducesResponseType<ProblemDetails>]` cho nhánh lỗi,
  nếu không `openapi.json` thiếu schema và FE không sinh được type
- `errorCode` và mã lỗi từng field (`validationErrors[].code`) trở thành một phần hợp đồng API —
  đổi/xoá là breaking change, phải ghi vào `API-CHANGELOG.md`
