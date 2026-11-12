# SPEC delta — UC-006/007 cơ bản

> Version: 1.0.0 | Ngày: 2026-11-03
> Status: **APPROVED cho phạm vi nghiệp vụ đã đề xuất; các quyết định hợp đồng và dependency chưa được duyệt được liệt kê riêng tại §8, không phải ngoại lệ đã có hiệu lực.**
> Nguồn phê duyệt: người dùng: “oke duyệt phạm vi đề xuất code và test theo phạm vi đó”.
> SPEC gốc: [Account Onboarding v1.0.3](SPEC.md).
> Plan: [UC-006](../../plans/2026-11-03-uc006-create-orchard-owner.md), [UC-007](../../plans/2026-11-03-uc007-update-orchard-owner.md).

## 1. Quan hệ và thứ tự ưu tiên

Delta riêng này ghi nhận phạm vi UC-006/007 cơ bản người dùng đã duyệt sau đề nghị “tìm hướng xử lý giống uc 05”. Không mở rộng hoặc sửa delta UC-005; không sửa nội dung lịch sử của SPEC gốc.

Chỉ những yêu cầu sau thay thế yêu cầu mâu thuẫn của SPEC gốc §3.2–3.3, §4–7 cho đợt cơ bản:

- Giữ nguyên SQL schema, migrations và base entity; không thêm cột/index.
- Phone kiểm trùng tại Application; chấp nhận giới hạn race giữa các user khác nhau.
- Must-change-password tiếp tục ở Redis, không thêm cột SQL.
- Hoãn initial email verification và change-email sang task riêng. Sau tạo, email chỉ đọc.

Các yêu cầu không bị thay thế vẫn có hiệu lực, gồm actor JWT, quyền representative, invariant liên kết vườn, required RowVersion, SQL concurrency, atomic audit, bảo mật credential, read projection/pagination và DoD.

Phê duyệt phạm vi không phải nghiệm thu code, duyệt các lựa chọn chưa chốt, miễn trừ chính sách test, hoặc cho phép commit/push. Không gọi toàn bộ UC-006/007 theo SPEC gốc hoàn tất.

## 2. Actor và quyền

- Chỉ `CooperativeRepresentative` SHALL tạo, xem directory/detail và cập nhật chủ vườn theo phạm vi này.
- Actor và actor audit SHALL lấy từ JWT đã xác thực qua `ICurrentUser`.
- Route ID SHALL chỉ là target, không thay actor; body không được giả mạo actor.
- Owner không có quyền quản trị owner khác; thiếu auth trả 401, sai role trả 403 theo ProblemDetails hiện hành.
- Target thiếu hoặc không thuộc loại OrchardOwner SHALL không bị cập nhật; contract lỗi chính xác nằm trong Shadow Plan, chưa thay bằng prototype theo suy đoán.

## 3. UC-006 cơ bản

- Request SHALL có username, full name, email, phone, mật khẩu tạm do đại diện nhập và ID vườn.
- Username/full name/phone SHALL trim trước validation; email SHALL trim và chuẩn hóa lowercase. Password SHALL NOT trim hoặc echo.
- Username SHALL không chứa `@`; áp dụng length/format/password policy hiện hành và mã validation catalog.
- Tài khoản SHALL có role `OrchardOwner`, trạng thái Active, gắn cố định đúng một vườn Active chưa có chủ.
- Vườn đã gắn chủ, kể cả chủ Inactive, SHALL không được tái gán. Vườn không tồn tại/Inactive SHALL bị từ chối.
- Username/email SHALL dùng pre-check và ràng buộc SQL hiện có; hai request tranh cùng vườn SHALL không cùng thành công.
- Phone SHALL bắt buộc; pre-check trên user chưa xóa. Không tuyên bố ràng buộc SQL unique phone.
- SQL user, liên kết vườn và creation ChangeHistory SHALL lưu cùng transaction của UoW hiện có.
- Response thành công SHALL là 201, có Location đọc lại được qua owner detail; không trả password/hash/token.
- Owner vừa tạo SHALL xuất hiện trong owner directory.

### Gate mật khẩu tạm

- Redis SHALL giữ cờ bắt đổi mật khẩu; kiểm server-side với allowlist hiện hành: GET hồ sơ cá nhân, POST đổi mật khẩu, refresh-token và logout.
- Request nghiệp vụ khác SHALL bị từ chối khi gate bật; không mở rộng allowlist để tránh kiểm tra.
- Wrong/same password SHALL không bỏ gate. Gate chỉ clear sau SQL commit đổi mật khẩu thành công theo delta UC-005 đã duyệt; phiên cũ bị thu hồi và người dùng đăng nhập lại.
- Redis không truy cập được SHALL không fallback memory hoặc mặc định gate false.
- Không thêm TTL khiến owner tự thoát gate mà chưa đổi mật khẩu.
- SQL và Redis không là transaction phân tán. Tác dụng Redis trước SQL có thể còn khi SQL fail; không mô tả là rollback đa kho.
- Redis restart có persistence và mất toàn bộ dữ liệu là hai tình huống khác nhau. Delta không bảo đảm phục hồi cờ sau mất dữ liệu Redis và không cho phép coi missing key là bằng chứng đã đổi mật khẩu. Thiếu bằng chứng/giải pháp vận hành cho dependency này SHALL được giữ là blocker nghiệm thu, không che bằng test happy-path.

## 4. UC-007 cơ bản

- Chỉ `fullName` và `phoneNumber` SHALL được ghi bởi thao tác cập nhật owner.
- Email, username, role, trạng thái và liên kết vườn SHALL giữ nguyên; không cập nhật password hoặc dữ liệu vận hành vườn.
- Full name/phone SHALL trim trước validation và so sánh thay đổi; phone owner SHALL bắt buộc, theo format/length hiện hành.
- Phone thay đổi SHALL pre-check user chưa xóa, loại chính target. Phone của target không bị coi là trùng.
- Client SHALL gửi RowVersion đã đọc; missing/null/empty SHALL trả 400 với `User.RowVersion.Required`; malformed base64/type SHALL theo contract model binding hiện hành.
- Infrastructure SHALL dùng client RowVersion làm OriginalValue cho EF. Version stale SHALL trả 409 `Common.ConcurrencyConflict`, kể cả no-op; SQL competing update sau load cũng SHALL không ghi đè.
- No-op sau chuẩn hóa với version hợp lệ SHALL không thêm audit hoặc UPDATE giả để tăng RowVersion.
- Khi dữ liệu đổi, chỉ trường thực đổi SHALL xuất hiện trong changedFields và JSON before/after; actor từ JWT, thời điểm UTC qua TimeProvider.
- User update và audit SHALL atomic trong SQL; audit failure SHALL rollback user update, không sửa/xóa lịch sử cũ.
- Thành công SHALL trả 200 không body; client GET lại lấy version mới.
- Unknown/readonly request fields SHALL không được áp dụng. Lựa chọn reject hay ignore và error shape cụ thể phải được chốt tại contract; không tự thay global JSON policy.

**Giới hạn phone đã chấp nhận:** pre-check không ngăn hai user khác nhau đồng thời nhận cùng số chưa tồn tại. RowVersion chỉ bảo vệ cùng bản ghi. Không thêm migration/index/lock để ngầm thay giới hạn này và không tuyên bố tính duy nhất tuyệt đối.

## 5. Read support và bảo mật

- Directory/detail SHALL chỉ trả OrchardOwner chưa xóa, có RowVersion base64, thông tin vườn liên kết và trạng thái hiệu lực Active/Inactive/Locked.
- Inactive SQL SHALL ưu tiên hơn lock tạm; Locked SHALL đọc từ Redis, không ghi thành SQL status; hết TTL SHALL phản ánh Active khi SQL vẫn Active.
- Read DTO SHALL projection tại SQL trước materialization; không nạp credential hoặc trả Domain entity/audit contact history.
- Danh sách owner và vườn khả dụng SHALL có pagination/giới hạn, page-size bound và stable sorting tại SQL trước materialization.
- JWT SHALL không có email, phone, address hoặc password. Dependency dùng claim SHALL được kiểm trước khi đổi, không thay actor bằng contact.
- Không gửi credential/contact audit vào application log, response lỗi hoặc evidence.

## 6. Email và ranh giới recovery

- Email do đại diện nhập SHALL NOT được gọi là verified hoặc tự dùng làm recovery contact.
- Đợt này không phát challenge xác minh, không gửi SMTP thật, không chứng nhận initial verification/change-email/reset-access.
- Hoãn verification không cho phép giữ đường recovery không an toàn rồi coi dependency đã giải quyết.
- Nếu route hiện hữu cho phép sử dụng email chưa xác minh hoặc tiết lộ credential, dependency SHALL BLOCKED trước bàn giao. Cách chặn fail-closed cần phạm vi/hợp đồng được duyệt riêng; không tự thiết kế lại UC-009 trong task UC-006/007.
- Không thêm verified flag SQL/Redis tùy tiện hoặc tự nâng dữ liệu cũ thành verified để làm test xanh.

## 7. Tiêu chí kiểm chứng — chưa nghiệm thu

- [ ] Normalization/validation sáu input, không trim password; username/email lookup không mơ hồ.
- [ ] Create đúng role/Active/link; orchards missing/Inactive/owned bị từ chối, gồm inactive owner.
- [ ] Same-orchard và SQL username/email race: một kết quả hợp lệ, không orphan SQL user/link/audit.
- [ ] Create gate/SQL fault boundaries được kiểm; không trả thành công khi bước bắt buộc fail.
- [ ] Follow Location lấy đúng owner; owner-only bounded directory/detail đủ version/orchard/effective status.
- [ ] Required/malformed/stale RowVersion, stale no-op và controlled competing update sau load.
- [ ] Update chỉ tên/phone; readonly/actor input không mutate; phone pre-check loại target.
- [ ] No-op không audit/version bump; changedFields chính xác, JSON special characters, persisted JWT actor.
- [ ] SQL audit failure rollback; historical records trước/sau giữ nguyên.
- [ ] Chuỗi first-login/gate/change-password/relogin/revocation; Redis unavailable không fallback.
- [ ] JWT mới không contact/credential; read projection không nạp hash/refresh tokens.
- [ ] Recovery dependency được giải quyết bằng quyết định riêng và kiểm chứng, không tuyên bố UC-009 hoàn tất.
- [ ] OpenAPI runtime/artifact/changelog khớp contract đã duyệt; không tăng expected theo actual.
- [ ] Build 0 warning/error; NUnit full suite gồm ArchitectureTests hai lượt xanh cùng candidate; đo coverage logic mới >=80% với mẫu số rõ ràng.
- [ ] Evidence đúng quy trình, reviewer mới DONE; không commit/push tự động.

## 8. Quyết định chưa được phê duyệt

Phê duyệt phạm vi ở đầu file không trả lời các lựa chọn đã để mở trong đề xuất:

1. Giữ route/login field prototype bằng ngoại lệ cụ thể, hay áp dụng route/`identifier` của SPEC gốc. Khi chưa duyệt ngoại lệ, SPEC gốc vẫn là yêu cầu; không coi prototype đạt chuẩn.
2. Bảng request/response/error, pagination parameters và readonly rejection của API mới phải duyệt trong Shadow Plan trước thay public contract.
3. Cách chặn recovery/reset-access không an toàn mà không tự mở rộng UC-009.
4. Quy trình/policy oracle khi full regression hiện đỏ; không được sửa ArchitectureTests theo quyền làm task chung.
5. Bằng chứng/ràng buộc vận hành Redis bảo vệ gate khi restart/mất dữ liệu, không được cam kết độ bền tương đương SQL.

Các mục này là gate triển khai/nghiệm thu, không phải câu hỏi đã được trả lời hoặc ngoại lệ đã duyệt. Các chi tiết đề xuất trong Shadow Plan mang trạng thái chờ duyệt; không nâng chúng thành APPROVED trong delta này.

## 9. Ngoài phạm vi

- UC-005 đang HOLD, UC-008/009 và UC-010 đầy đủ; không chứng nhận qua delta này.
- Email verification/change-email, SMTP recovery và contact address cá nhân.
- Thêm/sửa schema/index/migration/base entity, bảo đảm SQL unique phone hoặc transaction phân tán/outbox.
- Sửa policy/SPEC gốc/ADR, làm yếu assertions, thêm package/tool, gửi SMTP thật, reset DB ngoài test allowlist.
- Commit/push/PR hoặc nâng trạng thái kiểm chứng ADR.
