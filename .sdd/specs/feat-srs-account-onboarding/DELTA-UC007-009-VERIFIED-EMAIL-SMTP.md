# SPEC delta — Email đã xác minh, UC-007 đổi email có xác minh, UC-008 lý do, UC-009 reset-access qua SMTP

> Version: 1.0.0 | Ngày: 2026-11-25
> Status: **APPROVED — thiết kế.** Người dùng trả lời "Duyệt đề xuất" ngày 2026-11-25 cho
> `.sdd/reports/2026-11-25-uc005-009-spec-amendment-proposal.md` (repo HQSCare, chấp nhận các lựa chọn A1–A5, B1–B3 và mục UC-008),
> rồi chọn "Cho phép ghi SPEC" cùng ngày. Không phải nghiệm thu implementation, không cho phép commit/push/PR.
> SPEC gốc: [Account Onboarding v1.0.3](SPEC.md). Delta liên quan: [UC-005](DELTA-UC005-BASIC-PROFILE.md), [UC-006/007](DELTA-UC006-007-BASIC-OWNER.md).

## 1. Quan hệ và thứ tự ưu tiên

- Delta này **thay thế** hợp đồng đang chạy (ghi ở `API-CHANGELOG.md`, khối UC005–009) cho ba điểm: UC-009 trả mật khẩu tạm,
  UC-007 HTX đổi email trực tiếp, UC-008 kích hoạt lại không cần lý do. Các điểm này quay về SPEC gốc §3.3–§3.5, chi tiết hóa dưới đây.
- Delta này **thay thế** các câu "hoãn initial email verification", "không thêm cờ EmailVerified" của DELTA-UC006-007 §6 và changelog,
  trong phạm vi trạng thái email đã xác minh nêu ở mục 2.
- Các yêu cầu khác của SPEC gốc và hai delta trước giữ nguyên (actor JWT, rowVersion, atomic audit, gate đổi mật khẩu, G6 ADR-023).

## 2. Trạng thái email đã xác minh

- THE hệ thống SHALL lưu thời điểm xác minh email của tài khoản (`Users.EmailVerifiedAt`, UTC, nullable) bằng migration mới chỉ thêm cột.
  Dữ liệu cũ SHALL giữ null; migration SHALL NOT tự đánh dấu đã xác minh (SPEC gốc §6).
- WHEN email được đổi thành công qua mã xác minh (UC-005 tự đổi, UC-007 do HTX khởi tạo) THE hệ thống SHALL đặt `EmailVerifiedAt` = thời điểm confirm.
- WHEN người dùng đã đăng nhập yêu cầu xác minh email hiện tại THE hệ thống SHALL gửi mã 6 số tới chính email đó (cơ chế mã của UC-005:
  hash trong Redis, TTL, giới hạn lần sai, cooldown, bind actor + email + rowVersion) qua `POST /api/account/email-verification/request`;
  `POST /api/account/email-verification/confirm` với mã đúng SHALL đặt `EmailVerifiedAt` và ghi audit.
  Email đã xác minh → 409 `User.EmailAlreadyVerified`. Hai endpoint chịu gate đổi mật khẩu như các endpoint email hiện có.
- WHEN email thay đổi bằng bất kỳ đường nào THE hệ thống SHALL xóa trạng thái xác minh cũ trước khi đặt trạng thái của email mới.
- THE hệ thống SHALL trả `emailVerified: bool` trong `GET /api/account/me` và DTO list/detail chủ vườn.
- Tạo chủ vườn (UC-006) SHALL NOT tự gửi challenge; email mới tạo ở trạng thái chưa xác minh.

## 3. UC-007 — HTX đổi email chủ vườn phải qua xác minh

- `PUT /api/orchard-owners/{id}` SHALL chỉ ghi `fullName`, `phoneNumber` (bắt buộc `rowVersion`). Trường `email` bị gỡ khỏi request (BREAKING);
  nếu client vẫn gửi, giá trị SHALL NOT được áp dụng.
- WHEN HTX gọi `POST /api/orchard-owners/{id}/email-change` với `email`, `reason`, `rowVersion` THE hệ thống SHALL:
  - chỉ cho target là OrchardOwner (403 `User.CannotModifyNonOrchardOwner`), tồn tại (404), Active (409 `User.AccountInactive`), version đúng (409 `Common.ConcurrencyConflict`);
  - chuẩn hóa email trim/lowercase, kiểm định dạng/độ dài (`User.Email.*`), trùng → 409 `User.EmailAlreadyExists`;
  - bắt buộc `reason` không rỗng, ≤500 ký tự (`User.Reason.Required`, `User.Reason.TooLong`);
  - phát challenge mã 6 số tới **email mới**, thay challenge đang chờ (nếu có) của target; email hiện tại còn hiệu lực đến khi confirm;
  - SMTP lỗi → không kích hoạt mã, không báo thành công; ghi audit intent (actor HTX, reason, email mới chỉ trong SQL audit);
  - trả 200 body rỗng.
- WHEN chủ vườn (đã đăng nhập) gọi `POST /api/account/recovery-email/confirm` với email mới và mã đúng THE hệ thống SHALL đổi email,
  đặt `EmailVerifiedAt`, consume mã nguyên tử, ghi audit (actor chủ vườn, kèm ID người khởi tạo). Lỗi mã/hết hạn/sai binding theo hợp đồng UC-005 hiện có.

## 4. UC-008 — lý do bắt buộc cả hai chiều

- `PUT /api/orchard-owners/{id}/status` SHALL bắt buộc `reason` không rỗng sau trim, ≤500 ký tự, cho cả `isActive=true` và `isActive=false`
  (`User.Reason.Required`, `User.Reason.TooLong`). Các quy tắc khác của UC-008 giữ nguyên.

## 5. UC-009 — reset-access qua link SMTP

- `POST /api/orchard-owners/{id}/reset-access` giữ body `identityVerified=true`, `reason`, `rowVersion` và các lỗi hiện có; bổ sung:
  target chưa xác minh email → 409 `User.ContactEmailNotVerified`.
- THE hệ thống SHALL sinh token ngẫu nhiên ≥32 byte (base64url), chỉ lưu hash trong Redis với TTL **30 phút**, bind `UserId` + `rowVersion` tại thời điểm phát,
  dùng một lần; gửi link `{Frontend:BaseUrl}/auth/reset-access?token=…` tới email đã xác minh.
- IF gửi SMTP lỗi THEN THE hệ thống SHALL hủy token, không thu hồi phiên, không đổi khóa/cờ, trả 503 `User.AccessResetDeliveryFailed`.
- WHEN gửi thành công THE hệ thống SHALL (theo SPEC gốc §3.5 và G6 ADR-023) thu hồi phiên cũ, xóa lockout/bộ đếm, bật `MustChangePassword`,
  giữ Active, ghi audit không chứa token/link; trả HTX **200 body rỗng** (không link, token, mật khẩu, email).
- `POST /api/auth/access-reset/confirm` (anonymous, rate limit IP riêng) nhận `token`, `newPassword`:
  - token hợp lệ, chưa hết hạn, chưa dùng, binding còn đúng, tài khoản Active → lưu hash mật khẩu mới (theo policy, khác mật khẩu hiện tại), xóa lockout,
    thu hồi phiên, tắt `MustChangePassword`, ghi audit, consume nguyên tử; 200 body rỗng;
  - mọi trường hợp token không dùng được → 400 `User.InvalidAccessResetToken` (một mã chung); Inactive → từ chối, phải qua UC-008.
- Bỏ `ResetOrchardOwnerAccessResponseDto.temporaryPassword` và đường đăng nhập bằng mật khẩu tạm một lần (BREAKING). Cột temporary-state cũ giữ
  trong DB, không sửa migration đã commit.
- Cấu hình `Frontend:BaseUrl` SHALL bắt buộc, HTTPS ngoài môi trường local; thiếu/sai thì dừng khởi động (startup validator).
- Giới hạn đã chấp nhận: chủ vườn chưa xác minh email và không đăng nhập được thì không có đường reset trong phạm vi này (ngoài phạm vi, xử lý vận hành riêng).

## 6. Tiêu chí kiểm chứng (chưa nghiệm thu)

- [ ] Migration chỉ thêm `EmailVerifiedAt`, dữ liệu cũ null; xác minh email hiện tại, UC-005 và UC-007 confirm đặt verified; đổi email xóa verified cũ.
- [ ] UC-007: PUT không đổi email; HTX khởi tạo cho Active, Inactive 409, trùng 409, thiếu lý do 400; email cũ còn hiệu lực đến khi chủ confirm.
- [ ] UC-008: kích hoạt lại thiếu lý do 400; OpenAPI phản ánh `reason` bắt buộc.
- [ ] UC-009: chưa xác minh 409; SMTP lỗi 503 không side effect; gửi thành công 200 rỗng, phiên cũ 401, gate bật; link đặt mật khẩu mới một lần;
  link dùng lại/hết hạn/sai binding 400; không còn mật khẩu tạm trong response/log/audit.
- [ ] OpenAPI, `API-CHANGELOG.md` (BREAKING), FE sync; build 0 warning; NUnit gồm ArchitectureTests; evidence qua `run-evidence.ps1`; workbook report cập nhật.
