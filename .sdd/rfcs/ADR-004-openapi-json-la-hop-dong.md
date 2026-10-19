# ADR-004: `openapi.json` là hợp đồng giữa hai repo

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt |
| Ngày | [DATE] |
| Liên quan | `.rules/api-contract.md` · `API-CHANGELOG.md` |
| Cơ chế kiểm tra dự kiến | `[Có template kiểm tra]` Mục tiêu khi scaffold: CI BE kiểm tra drift và compatibility, FE sync/build/test; hiện chưa triển khai |

## Bối cảnh

Backend và frontend nằm ở hai repo khác nhau, **không có commit chung nào**. Khi agent
ở repo BE đổi tên một field, agent ở repo FE không có cách nào biết. Interface TypeScript
viết tay vẫn compile sạch, lỗi chỉ nổ lúc chạy thật — thường là lúc demo.

## Quyết định

`openapi.json` do backend sinh lúc build là **nguồn sự thật duy nhất** cho hợp đồng API.

- BE: `Microsoft.Extensions.ApiDescription.Server` sinh file lúc build, **commit file đó**
- FE: `npm run api:sync` sinh `schema.d.ts` từ file này
- FE **cấm viết tay** interface cho dữ liệu đến từ API

## Hệ quả

> Đính chính ngày 2026-09-22 theo yêu cầu người dùng: không coi FE build là bảo đảm tự động
> phát hiện backend đổi khi schema chưa regenerate. Quyết định hợp đồng giữ nguyên.

- Backend đã đổi nhưng schema commit còn cũ → FE dùng type cũ vẫn có thể build xanh;
  lỗi chỉ xuất hiện khi gọi API thật. Ngay cả schema mới cũng không giúp compiler phát hiện
  mọi thay đổi ý nghĩa nghiệp vụ — cần test hành vi
- `src/Api/openapi.json` là artifact được commit. Khi scaffold phải triển khai CI BE sinh
  schema từ code đang kiểm tra rồi so với file commit, fail nếu drift; generation lỗi hoặc
  thiếu output cũng fail, không chỉ diff một đường dẫn có thể không tồn tại
- Kiểm tra compatibility so schema mới với baseline ở nhánh đích, báo thay đổi có khả năng
  breaking; không dùng schema mới làm baseline. Công cụ cụ thể cần được chọn/duyệt khi scaffold
- FE sync đúng version contract, regenerate types rồi build/test. Ba cổng kiểm tra này hiện
  **chưa triển khai** trong repo chỉ có tài liệu, không được đánh dấu đã đạt bằng việc sửa ADR
- Mọi action phải có `[ProducesResponseType<T>]` cho **mọi** mã trạng thái. Thiếu thì
  schema rỗng kiểu, FE sinh ra `unknown`, mà build vẫn xanh ở cả hai bên — mất sạch
  lợi ích của quyết định này
- Thay đổi hợp đồng phải ghi `API-CHANGELOG.md` trong cùng commit
