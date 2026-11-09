# SPEC — UC-005: Hồ sơ cơ bản và delta gate đổi mật khẩu

> Version: 1.0.0 | Owner: Người duyệt dự án | Ngày: 2026-11-02
> Status: **APPROVED — người dùng duyệt toàn bộ delta qua chat ngày 2026-11-02 và cho phép ghi thành tài liệu riêng, cập nhật tham chiếu trong SPEC gốc; giữ nguyên phạm vi UC khác.**
> SPEC gốc: [Account Onboarding v1.0.3](SPEC.md).
> Phạm vi: UC-005 cơ bản và thời điểm bỏ cờ bắt đổi mật khẩu trong luồng `/api/account/change-password`.

## Quan hệ và thứ tự ưu tiên

Delta này ưu tiên hơn các đoạn mâu thuẫn của SPEC gốc §1, §3.3, §4–7 **chỉ trong phạm vi UC-005 cơ bản và delta gate nêu trên**. Nội dung SPEC gốc được giữ nguyên để bảo toàn lịch sử; không coi các yêu cầu cũ là đã triển khai hoặc đã nghiệm thu.

- Tách nghiệm thu hồ sơ cơ bản; đổi email có xác minh được hoãn sang task riêng, không bị xóa khỏi UC-005 đầy đủ.
- Không có contact address cá nhân trong đợt này; địa chỉ vườn liên kết chỉ đọc.
- Giữ cờ bắt đổi mật khẩu ở Redis, không thêm cột SQL cho phạm vi này.
- Phone chỉ được kiểm trùng tại Application; chấp nhận giới hạn race liên-user, không tuyên bố SQL bảo đảm duy nhất tuyệt đối.
- Giữ schema, migration và base entity hiện có cho đợt này.
- Không thay đổi hoặc chứng nhận UC-006–010; không hủy yêu cầu migration, email verification hoặc bảo đảm dữ liệu của các UC đó. Nếu khi triển khai UC khác xuất hiện xung đột với delta, phải đối soát riêng, không suy rộng ngoại lệ của delta.

Phê duyệt SPEC là phê duyệt yêu cầu, **không phải nghiệm thu code/test, miễn trừ DoD hoặc cho phép commit/push/PR**.

## 1. Bối cảnh & Mục tiêu

Chủ vườn và đại diện hợp tác xã cần xem, cập nhật hồ sơ của chính mình mà không thay đổi các thuộc tính định danh, quyền hoặc liên kết vườn.

Đợt này nghiệm thu riêng:

1. Xem hồ sơ qua `GET /api/account/me`.
2. Cập nhật họ tên và số điện thoại qua `PUT /api/account/me`.
3. Kiểm soát ghi đè bằng `rowVersion`, lưu lịch sử thay đổi cùng transaction.
4. Bỏ cờ bắt đổi mật khẩu chỉ sau khi dữ liệu đổi mật khẩu đã lưu thành công.

**Điều chỉnh phạm vi so với SPEC v1.0.3:**

- **Đổi email có xác minh được hoãn sang task riêng**, không bị loại khỏi UC-005 đầy đủ.
- **Không tạo contact address cá nhân.** Địa chỉ hiển thị là địa chỉ của vườn liên kết và chỉ đọc.
- **Không thay schema, migration hoặc base entity** trong đợt này.
- **Cờ bắt đổi mật khẩu tiếp tục lưu ở Redis.**
- Việc nghiệm thu delta này **không đồng nghĩa toàn bộ UC-005 hoặc UC-006–010 hoàn tất**.

## 2. Actor & Quyền

| Actor | Được làm gì |
| --- | --- |
| `CooperativeRepresentative` | Xem hồ sơ của chính mình; cập nhật họ tên và số điện thoại. Số điện thoại có thể để trống. |
| `OrchardOwner` | Xem hồ sơ của chính mình và thông tin vườn liên kết; cập nhật họ tên và số điện thoại. Số điện thoại bắt buộc. |

- Actor SHALL được xác định từ JWT đã xác thực qua `ICurrentUser`.
- Body, query hoặc route SHALL NOT được dùng để thay thế actor.
- Endpoint hồ sơ cá nhân SHALL NOT được dùng để chỉnh hồ sơ của user khác.

Actor ngoài phạm vi: `Worker` và các phiên tác vụ tạm của Worker. Delta này không thiết kế thêm luồng hồ sơ cho Worker.

## 3. Yêu cầu chức năng (EARS)

### Luôn đúng (Ubiquitous)

- THE hệ thống SHALL chỉ cho cập nhật `fullName` và `phoneNumber` qua endpoint hồ sơ cá nhân.
- THE hệ thống SHALL giữ nguyên `username`, `email`, `role` và liên kết vườn khi cập nhật hồ sơ.
- THE hệ thống SHALL lấy địa chỉ hiển thị từ vườn liên kết, không lưu bản sao địa chỉ cá nhân vào `Users`.
- THE hệ thống SHALL dùng Redis làm nguồn trạng thái `mustChangePassword` trong phạm vi này.
- THE hệ thống SHALL NOT trả password hash, refresh token hoặc credential khác trong hồ sơ.
- THE hệ thống SHALL NOT thêm schema/migration để hoàn thiện delta này.

### Theo sự kiện (Event-driven)

**Xem hồ sơ**

- WHEN actor gọi GET hợp lệ, THE hệ thống SHALL trả: `id`, `username`, `email`, `fullName`, `phoneNumber`, `role`, `rowVersion`, `mustChangePassword`, `orchardId`, `orchardName`, `orchardAddress`.
- WHEN không có vườn liên kết được truy vấn trả về, THE hệ thống SHALL trả các trường vườn là `null`; GET SHALL NOT tự tạo hoặc gán vườn.
- WHEN đọc hồ sơ, THE hệ thống SHALL projection các trường DTO trực tiếp trong truy vấn SQL, không materialize toàn bộ User và credential để map trong bộ nhớ.

**Cập nhật hồ sơ**

- WHEN nhận PUT hợp lệ, THE hệ thống SHALL trim tên và số điện thoại trước khi xác định thay đổi.
- WHEN phone là `null`, rỗng hoặc chỉ có khoảng trắng, THE hệ thống SHALL chuẩn hóa thành `null`, sau đó áp dụng điều kiện bắt buộc theo role.
- WHEN phone thay đổi thành giá trị khác `null`, THE hệ thống SHALL kiểm tra trùng trên user chưa xóa, loại trừ chính actor.
- WHEN dữ liệu thực sự thay đổi, THE hệ thống SHALL lưu hồ sơ và ChangeHistory trong cùng transaction.
- WHEN PUT thành công, THE hệ thống SHALL trả **200 không có body**; client GET lại để lấy hồ sơ và `rowVersion` mới.

**No-op**

- WHEN tên và phone sau chuẩn hóa không đổi và version còn hợp lệ, THE hệ thống SHALL trả thành công mà không tạo ChangeHistory hoặc UPDATE chỉ để tăng `rowVersion`.
- WHEN version đã cũ, THE hệ thống SHALL từ chối trước khi chấp nhận no-op.

### Theo trạng thái (State-driven)

- WHILE cờ bắt đổi mật khẩu đang bật, THE hệ thống SHALL chỉ cho phép các endpoint trong allowlist hiện hành: GET hồ sơ, POST đổi mật khẩu, refresh token và logout.
- WHILE cờ đang bật, PUT hồ sơ SHALL bị từ chối với **403 `Auth.Forbidden`**.
- WHEN đổi mật khẩu hợp lệ, THE hệ thống SHALL thu hồi phiên cũ trước bước lưu SQL và chỉ bỏ cờ sau khi SQL lưu thành công.
- WHEN đổi mật khẩu hoàn tất, người dùng SHALL đăng nhập lại để lấy phiên mới.

### Xử lý lỗi & edge case (Unwanted)

| Điều kiện | Kết quả bắt buộc |
| --- | --- |
| Chưa xác thực hoặc token bị thu hồi | 401 ProblemDetails theo contract xác thực hiện hành |
| Actor không còn bản ghi hồ sơ | 404 `User.NotFound` |
| Họ tên thiếu/rỗng/quá dài hoặc phone sai định dạng | 400 `Common.ValidationFailed`, kèm lỗi field |
| Chủ vườn gửi phone `null`/rỗng/whitespace | 400; field `phoneNumber`, code `User.PhoneNumber.Required` |
| Đại diện để trống phone | Được phép, lưu `null` nếu có thay đổi |
| Phone đã thuộc user chưa xóa khác tại thời điểm kiểm tra | 409 `User.PhoneNumberAlreadyExists` |
| `rowVersion` thiếu/null/rỗng | 400; field `rowVersion`, code `User.RowVersion.Required` |
| `rowVersion` sai kiểu hoặc không giải mã được base64 | 400 theo contract model binding; không cố định cùng mã lỗi với trường hợp thiếu |
| Version cũ hoặc SQL phát hiện xung đột sau khi load | 409 `Common.ConcurrencyConflict`; không lưu một phần hồ sơ/audit |
| Body có field ngoài hợp đồng như email/role/target user/address | Không được áp dụng các giá trị đó hoặc dùng chúng xác định actor; không bắt buộc đổi global policy để từ chối mọi field dư |
| Lưu profile hoặc audit thất bại | Không lưu một phần transaction |
| Đổi mật khẩu sai mật khẩu hiện tại | 400 `User.InvalidCurrentPassword`; giữ cờ |
| Mật khẩu mới trùng mật khẩu hiện tại | 400 validation theo contract hiện hành; giữ cờ |
| SQL save thất bại hoặc bị hủy trước commit | Không chạy clear gate; event thất bại không được rò sang lần save sau |
| Redis clear thất bại sau SQL commit | Không báo 200 giả, không tuyên bố SQL đã rollback; lỗi đi qua xử lý tập trung |
| Redis không truy cập được khi kiểm gate | Không fallback sang memory hoặc mặc định cờ bằng false |

**Giới hạn phone đã chấp nhận:** pre-check không bảo đảm duy nhất khi hai user khác nhau đồng thời cập nhật cùng số chưa tồn tại. `rowVersion` chỉ bảo vệ ghi đè trên cùng bản ghi, không giải quyết race liên-user này.

**Giới hạn lỗi mạng Redis:** nếu Redis đã nhận lệnh xóa nhưng ứng dụng không nhận được phản hồi, trạng thái key có thể chưa xác định. Không cam kết key chắc chắn còn sau mọi lỗi clear.

## 4. Yêu cầu phi chức năng

- Build SHALL đạt 0 warning/error.
- Test SHALL dùng NUnit; có unit, integration SQL/Redis và ArchitectureTests phù hợp.
- Full regression cuối SHALL chạy tuần tự hai lượt, không thay bằng filtered suite.
- Coverage logic mới SHALL đạt ít nhất 80% bằng số đo thật; chưa đo hoặc thiếu công cụ được duyệt thì chưa đạt điều kiện hoàn tất.
- Audit SHALL ghi actor từ JWT, thời gian UTC qua `TimeProvider`, và chỉ các trường tên/phone thực sự đổi.
- Giá trị audit SHALL được serialize JSON; không ghi password/hash/token.
- Không đưa nội dung liên hệ của audit vào application log.
- Mọi lỗi SHALL theo ProblemDetails và contract lỗi hiện hành.
- Chưa cam kết p95 hoặc tải đồng thời cụ thể; các NFR này cần đợt đo riêng.

## 5. Dữ liệu

| Thành phần | Quy định |
| --- | --- |
| `Users` | Dùng các trường hiện có; chỉ cập nhật `FullName`, `PhoneNumber` |
| `Users.RowVersion` | Dùng token SQL hiện có; Infrastructure nhận client version làm giá trị gốc để phát hiện conflict |
| `MemberOrchards` | Đọc ID, tên, địa chỉ theo liên kết owner; không sửa qua PUT hồ sơ |
| `ChangeHistories` | Dùng bảng hiện có; lưu field thực sự đổi cùng before/after dạng JSON |
| Redis | Giữ cờ bắt đổi mật khẩu qua abstraction hiện có; không thêm cột SQL tương ứng |

**Request PUT**

| Field | Hợp đồng |
| --- | --- |
| `fullName` | Bắt buộc, theo giới hạn validation hiện hành |
| `phoneNumber` | Nullable ở schema chung; bắt buộc riêng với OrchardOwner |
| `rowVersion` | Bắt buộc, chuỗi base64 không-null của token đã đọc |

`rowVersion` trong response SHALL là chuỗi base64 không-null. Các trường vườn và `mustChangePassword` là dữ liệu đọc, không phải trường cập nhật.

## 6. Sơ đồ trạng thái

Không thêm sơ đồ nhiều trạng thái cho delta này.

**Bất biến:**

1. Không bỏ gate do profile update, validation failure hoặc SQL save failure.
2. Thu hồi phiên trước SQL save có thể vẫn có hiệu lực dù SQL save thất bại.
3. SQL commit và Redis clear không phải transaction phân tán.
4. Delta không bảo đảm delivery sau process crash và không bổ sung outbox/recovery framework.

## 7. Tiêu chí nghiệm thu

Các checkbox sau là **yêu cầu phải kiểm chứng**, chưa đánh dấu đạt:

- [ ] GET trả đúng actor và các trường hồ sơ; không lộ credential.
- [ ] GET trả đúng thông tin vườn hoặc null khi không có liên kết.
- [ ] Truy vấn profile không nạp password hash/refresh token.
- [ ] Owner thiếu phone bị từ chối đúng root/field/code.
- [ ] Representative được bỏ phone; dữ liệu được chuẩn hóa về null.
- [ ] Phone đã tồn tại bị từ chối; phone của chính mình không bị coi là trùng.
- [ ] PUT không thay email, username, role, orchard, địa chỉ hoặc user khác.
- [ ] Missing/null/empty và malformed RowVersion có HTTP error contract phù hợp.
- [ ] Stale version bị từ chối kể cả request là no-op.
- [ ] Race được điều phối **sau load, trước save** trả 409 và không tạo audit mồ côi.
- [ ] No-op sau chuẩn hóa không tạo audit hoặc tăng RowVersion.
- [ ] Thay đổi tên/phone lưu đúng JSON before/after và actor.
- [ ] Audit insert failure làm profile cùng rollback.
- [ ] Gate bật: GET được phép, PUT nhận 403.
- [ ] Wrong/same password không bỏ gate.
- [ ] Clear gate được quan sát sau commit bằng context SQL độc lập.
- [ ] Save failure/cancellation không clear gate hoặc làm rò event.
- [ ] Redis clear lỗi sau commit không trả 200 giả; SQL đã commit được xác nhận.
- [ ] Token cũ bị thu hồi; phiên đăng nhập mới có hành vi phù hợp trạng thái gate.
- [ ] OpenAPI runtime/artifact khớp required, nullability, encoding và lỗi endpoint.
- [ ] Full regression, coverage và evidence đáp ứng mục 4.
- [ ] Candidate UC-005 độc lập được build/test, không lấy kết quả dirty tree thay thế.

## 8. Ngoài phạm vi (Out of Scope)

- **Đổi email có xác minh:** hoãn task riêng; email hiện tại chỉ đọc.
- **Contact address cá nhân:** không tạo trong đợt này; địa chỉ vườn chỉ đọc.
- **UC-006–010:** không triển khai hoặc chứng nhận qua delta này.
- **Schema/migration/base entity mới:** không thay đổi.
- **Phone uniqueness tuyệt đối giữa request liên-user:** chưa bảo đảm; không tự thêm index/lock.
- Không thay allowlist, thiết kế lại login/reset-access hoặc thêm cơ chế recovery.
- Không tự thêm NuGet/tool hoặc nâng trạng thái ADR.
- Không commit/push/mở PR khi chưa có yêu cầu tường minh tương ứng.

## 9. Câu hỏi chưa giải quyết

Không còn câu hỏi lựa chọn nghiệp vụ trong delta. Người dùng đã duyệt ngày 2026-11-02:

- Nghiệm thu hồ sơ cơ bản riêng, hoãn email xác minh.
- Địa chỉ chỉ đọc từ vườn, không có contact address cá nhân.
- Giữ gate trong Redis, không thêm cột SQL.
- Chấp nhận giới hạn phone pre-check không chống được race liên-user.
- Các tiêu chí failure/concurrency còn thiếu vẫn phải hoàn thành trước nghiệm thu.

## Ghi nhận phê duyệt và trạng thái triển khai

- Bản đề xuất v0.1 được người dùng duyệt qua chat ngày 2026-11-02; tài liệu được ghi thành v1.0.0 APPROVED theo quyền tường minh đó.
- Phạm vi ưu tiên áp dụng được giới hạn tại mục Quan hệ và thứ tự ưu tiên, không thay yêu cầu UC khác.
- Tiêu chí nghiệm thu vẫn để trống. Không dùng trạng thái APPROVED của SPEC làm chứng nhận implementation hoặc test đã đạt.
- Chưa ghi nhận một lượt AI review độc lập hoặc người duyệt thứ hai ngoài phiên soạn/duyệt này; không tuyên bố các bước đó đã thực hiện.
- Plan triển khai: [UC-005 basic profile review delta](../../plans/2026-10-31-uc005-basic-profile-review-delta.md).
