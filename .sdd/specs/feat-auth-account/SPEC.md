# SPEC — Xác thực, Đăng nhập & Quản lý tài khoản (Auth & Account Management)

> Version: 0.9 | Owner: Hoàng Huy Hoàng | Ngày: 2026-09-22 · sửa 2026-09-27, 2026-09-29, 2026-10-01 (v0.7), 2026-10-20 (v0.8), 2026-10-21 (v0.9)
> Status: **APPROVED** — Bản v0.8 được người dùng phê duyệt 2026-10-20, gồm các thay đổi cấu trúc định danh và phân quyền theo Phụ lục 15.1; Delta v0.9 được Navigator phê duyệt ngày 2026-10-21 theo Duyệt lần ba kế hoạch T-20261021-auth-evolution-identity-transition.
>
> **Đồng bộ hồ sơ ngày 2026-10-22 theo yêu cầu người dùng:** cập nhật thân SPEC theo v0.8/v0.9 và 7 AC theo Duyệt nghiệm thu Auth Evolution ngày 2026-10-22. Không thay đổi contract/version nghiệp vụ, không chạy lại build/test hoặc apply DB. Các ghi chép phiên bản phía dưới và mục 7.1 là lịch sử; nội dung hiện hành ở mục 1–6, 7.2, 8–9. Các bảo đảm bảo mật đã duyệt tiếp tục áp dụng, không bị bỏ chỉ vì AC cũ được giữ trong lịch sử.
> v0.8 APPROVED — người dùng duyệt 2026-10-20. v0.7 APPROVED — người dùng duyệt 2026-10-02 16:04 +07:00, gồm cả các chi tiết ⚠️. v0.6 APPROVED —
> người dùng duyệt 2026-09-27 11:03 +07:00, gồm cả các chi tiết ⚠️. v0.5 APPROVED 2026-09-26 15:43 +07:00 và đã nghiệm
> thu đủ 11/11 AC ngày 2026-09-27.
>
> **v0.9 (2026-10-21 — Delta Contract theo Duyệt Navigator lần ba kế hoạch T-20261021-auth-evolution-identity-transition):**
>
> - **Writer hồ sơ được chỉ định cập nhật ngày 2026-10-21 (căn cứ Duyệt Navigator lần ba kế hoạch T-20261021-auth-evolution-identity-transition):**
>   - Đồng bộ mã lỗi contract khi gán Chủ vườn cho vườn đã có chủ (UC-006): Sử dụng mã lỗi chuẩn Domain Catalog `MemberOrchard.AlreadyHasOwner` (thay cho `Orchard.AlreadyHasOwner`).
>   - Làm rõ ma trận mã lỗi khi phát sinh trùng lặp tài khoản (UC-006):
>     + Nhánh kiểm tra trước (pre-check nghiệp vụ): Trả về HTTP 409 Conflict với mã lỗi `User.UsernameAlreadyExists` (khi trùng Username) hoặc `User.EmailAlreadyExists` (khi trùng Email).
>     + Nhánh tranh chấp đồng thời tại cơ sở dữ liệu (unique constraint race condition): Vi phạm Filtered Unique Index (`IX_Users_Username` hoặc `IX_Users_Email` hoặc `IX_MemberOrchards_OwnerId`) được Unit of Work bắt và chuyển thành HTTP 409 Conflict với mã lỗi `Common.UniqueConstraintViolation` theo Unit of Work hiện hữu.
>
> **v0.8 (soạn & APPROVED 2026-10-20): Bỏ đăng ký công khai; Username duy nhất đăng nhập; Email liên hệ/khôi phục; Vai trò CooperativeRepresentative và OrchardOwner; UC-006 Tạo tài khoản chủ vườn gắn MemberOrchards.OwnerId.**
>
> - **Người dùng duyệt 2026-10-20 (theo Phụ lục 15.1 kế hoạch T-20261020-domain-model-persistence):**
>   - Gỡ bỏ hoàn toàn đăng ký công khai `POST /api/auth/register` (GBR-02).
>   - Đổi vai trò hệ thống: `CooperativeRepresentative` và `OrchardOwner` thay thế `Admin` và `Customer`.
>   - Đăng nhập `POST /api/auth/login` bằng `username` duy nhất toàn hệ thống (không phân biệt hoa thường). Email giữ làm email liên hệ / khôi phục mật khẩu không trùng lặp (UC-003, UC-005, UC-006).
>   - Thêm use case `POST /api/users/orchard-owners` (UC-006): Đại diện HTX nhập username và mật khẩu ban đầu cho Chủ vườn, gán với `MemberOrchards.OwnerId`. Không gửi email kích hoạt.
>   - Token phản hồi: Trả `AuthResponseDto` trong JSON body (`AccessToken`, `RefreshToken`, `ExpiresAt`, `Role`); không dùng HttpOnly cookie. Claims: `sub`, `nameid`, `email`, `role`, `jti`, `sid`, `iat_ms`.
>   - Redis lockout / fail counter băm theo username chuẩn hóa (`ComputeUsernameHash`).
>   - Không xoá tài khoản: giữ nguyên `User.SoftDelete` cho vô hiệu hóa nội bộ / quản trị.
>
> **v0.7 (soạn 2026-10-01, APPROVED 2026-10-02 16:04): cấu hình rate limit và proxy sai dừng app; số điện thoại rỗng
> lưu thành `null`.**
>
> - Người duyệt đo trong sandbox (bản sao repo sau task C-4):
>   - `RateLimiting:Policies:Login:PermitLimit` = 0 hoặc `WindowSeconds` = 0: app vẫn khởi động; request đăng nhập đầu
>     tiên trả 500 `Common.UnexpectedError`.
>   - `ForwardedHeaders:KnownProxies` có phần tử không phải địa chỉ IP: phần tử đó bị bỏ qua, app vẫn chạy. Proxy thật
>     vì vậy không được tin, và mọi người dùng chung một hạn mức theo IP của proxy (ADR-018 §5).
>   - `phoneNumber` là `""` hoặc `"   "` khi đăng ký hay cập nhật hồ sơ: lưu và trả về `""`. Không gửi thì là `null`
>     (theo code, không đo).
> - **Người dùng chọn 2026-10-01:**
>   - Cấu hình rate limit và proxy sai → app dừng lúc khởi động, như các cấu hình ở v0.6.
>   - Số điện thoại rỗng hoặc toàn khoảng trắng → lưu `null`.
>
> ⚠️ do người soạn thêm (người dùng duyệt 2026-10-02 16:04):
>
> - `RateLimiting:Policies:{Login|RefreshToken|Register}:{PermitLimit,WindowSeconds}`: mỗi giá trị ≥ 1, không có cận
>   trên. Mặc định giữ nguyên (30/60, 60/60, 20/60 giây). Thông báo nêu đúng khoá cấu hình.
> - `RateLimiting:Policies:*` không phải số nguyên (`abc`, `1.5`, rỗng) cũng dừng app; thông báo của bộ đọc cấu hình đã
>   nêu đúng khoá (người soạn đo 2026-10-01).
> - `ForwardedHeaders:KnownProxies`: mỗi phần tử phải là một địa chỉ IP (IPv4 hoặc IPv6); phần tử rỗng cũng sai.
>   Thông báo nêu khoá và giá trị sai. Không khai báo → như cũ (không bật forwarded headers).
> - `KnownProxies` đặt thành **một giá trị đơn** thay cho danh sách (ví dụ biến môi trường
>   `ForwardedHeaders__KnownProxies=10.0.0.5` thay vì `ForwardedHeaders__KnownProxies__0=10.0.0.5`) cũng là cấu hình
>   sai. Người soạn đo 2026-10-01: bộ đọc cấu hình bỏ qua giá trị đơn này mà không báo gì, nên proxy thật không được
>   tin.
> - Dữ liệu cũ đang lưu `""` không chuyển đổi: chưa có môi trường thật.
>
> **v0.6 (2026-09-27): thời hạn token cấu hình được; thông báo khoá tạm thời theo cấu hình; cấu hình sai dừng app.**
>
> - Rà codebase (Task B): "15 phút" và "7 ngày" viết cứng ở 5 nơi (generator, 2 handler, TTL Redis, thông báo khoá);
>   thông báo khoá ghi cứng "15 minutes" trong khi thời gian khoá đọc từ cấu hình; một số cấu hình sai bị code âm thầm
>   thay bằng giá trị khác thay vì báo lỗi.
> - **Người dùng chọn 2026-09-27 khoảng 11:02 +07:00:**
>   - Thời hạn token đọc từ **cấu hình có kiểm tra** (không phải hằng số).
>   - Thông báo khoá tạm thời **ghi số phút theo cấu hình**.
>
> ⚠️ do người soạn thêm (người dùng duyệt 11:03):
>
> - Mục cấu hình `Auth:Tokens`: `AccessTokenMinutes` mặc định 15, cho phép **1–60**; `RefreshTokenDays` mặc định 7, cho
>   phép **1–30**.
> - TTL của key Redis mốc thu hồi và phiên đã đóng (ADR-018) **bằng thời hạn refresh token theo cấu hình** — không còn
>   con số riêng.
> - Thông báo khoá dùng giá trị cấu hình `Security:Lockout:LockoutMinutes`, không phải thời gian còn lại.
> - Cấu hình sai → **app dừng lúc khởi động**, thông báo nêu đúng khoá cấu hình: `Jwt` (như cũ), `Auth:Tokens`,
>   `Security:Lockout` (mọi giá trị ≥ 1), `RequestLogging:SlowRequestThresholdMilliseconds` ≥ 1. Không chỗ nào trong code
>   tự thay giá trị sai bằng giá trị khác.
>
> **v0.5 (2026-09-26, APPROVED 15:43): thu hồi access token ngay; băm mật khẩu mạnh hơn; HSTS.**
>
> - Người duyệt rà codebase: access token vẫn dùng được **tối đa 15 phút** sau khi tài khoản bị khoá, bị xoá mềm,
>   đổi mật khẩu hoặc bị phát hiện dùng lại refresh token. Điều này trái §2: tài khoản bị khoá/xoá "không được thực
>   hiện bất kỳ thao tác nào". Hệ quả nặng nhất: admin bị khoá còn tự mở khoá lại được trong 15 phút đó.
> - Băm mật khẩu đang dùng mặc định 100 000 vòng, dưới mức OWASP 2023 (210 000 cho PBKDF2-HMAC-SHA512).
> - Chưa có HSTS.
>
> ⚠️ do người soạn thêm:
>
> - **Cơ chế thu hồi:** dùng lại mốc thu hồi theo user trên Redis (ADR-018 §3) cho cả access token, kiểm ở mỗi
>   request đã xác thực.
> - **Thời điểm cấp token:** access token mang thời điểm cấp chính xác tới mili-giây, để token cấp ngay sau mốc (cùng
>   giây) không bị chặn nhầm. Claim `iat` chuẩn chỉ chính xác tới giây.
> - **Thời điểm ghi mốc:** ghi ngay trong xử lý, trước khi lưu DB. Lưu lỗi thì phiên vẫn bị thu hồi; chấp nhận vì an
>   toàn hơn.
> - **Đổi mật khẩu:** đăng xuất cả phiên hiện tại.
> - **Phiên:** định nghĩa phiên bằng `SessionId` lưu trên refresh token, access token mang claim `sid`. Chi tiết ở §3
>   (đăng xuất) và §5.
>
> **Người dùng chọn 2026-09-26 15:14 +07:00** (sau khi nghe giải thích từng điểm):
>
> - Đăng xuất **chặn cả phiên**: mọi access token của phiên đó bị từ chối ngay, phiên khác không ảnh hưởng. Cần thêm
>   cột `SessionId` bằng migration mới.
> - HSTS **30 ngày** (mặc định ASP.NET). Tăng lên 365 ngày khi đã deploy ổn định.
> - Giữ các điểm: đổi mật khẩu đăng xuất cả phiên hiện tại; ghi Redis trước khi lưu DB; Redis lỗi thì từ chối
>   request; băm 210 000 vòng.
> - **Hash cũ:** tài khoản chưa đăng nhập lại từ trước v0.5 vẫn giữ hash 100 000 vòng. Tới lúc đăng nhập lại, thời
>   gian xử lý đăng nhập sai của các tài khoản này khác với email không tồn tại.
>
> ⚠️ người soạn thêm sau khi rà code (2026-09-26, người dùng duyệt cùng v0.5 lúc 15:43):
>
> - **Redis lỗi lúc kiểm access token** → 500 `Common.UnexpectedError`, giống đăng nhập khi Redis lỗi (ADR-018 §4).
>   Không trả 401: 401 làm FE đăng xuất người dùng, trong khi lỗi nằm ở server.
> - **Access token cấp trước v0.5** không có `sid` và thời điểm cấp mili-giây → 401. FE làm mới token một lần như
>   khi token hết hạn. Refresh token cũ vẫn dùng được.
> - **Băm lại khi đăng nhập** ghi vào bảng `Users`, nên đi qua kiểm tra `RowVersion`. Hai lần đăng nhập đúng cùng lúc
>   trên tài khoản còn hash cũ thì một lần có thể nhận 409 `Common.ConcurrencyConflict`; mỗi tài khoản gặp tối đa một
>   lần. Không bỏ `RowVersion` để tránh 409: thiếu nó, một lần đăng nhập bằng mật khẩu cũ chạy song song với đổi
>   mật khẩu có thể ghi đè mật khẩu mới bằng mật khẩu cũ. Login đã khai 409 trong OpenAPI nên hợp đồng không đổi.
>
> **v0.4 (2026-09-25, APPROVED 11:55):** làm mới token đồng thời. Người duyệt tái hiện bằng test tạm (đã xoá): 2 request
> `refresh-token` cùng lúc với cùng một token → cả hai nhận 200, cả hai token con dùng tiếp được, 20/20 lần — họ token
> tách nhánh, reuse detection bị qua mặt. **Người dùng chọn: chặt + FE dùng chung một lần làm mới** — request lưu sau
> nhận 409 và không bị thu hồi phiên; gửi lại token cũ ở thời điểm sau vẫn là reuse (giữ nguyên quy tắc reuse ở §3).
> ⚠️ do người soạn thêm: mã lỗi `Common.ConcurrencyConflict` (tái dùng đường UoW sẵn có, ADR-014), cột `RowVersion`
> cho `RefreshTokens`, test phải ép đồng thời thay vì dựa vào may rủi thời gian.
>
> v0.3 **APPROVED** — người dùng duyệt 2026-09-24 08:04 +07:00, gồm cả các chi tiết ⚠️ do người soạn thêm
> (thiếu cấu hình `SeedAdmin` thì không seed và chỉ cảnh báo; mật khẩu seed yếu thì dừng khởi động;
> `User.CannotDeactivateSelf` trả 400; chỉ dọn token **đã hết hạn**; admin đã seed trước v0.3 không tự đổi mật khẩu)
> và quyết định **gửi lại refresh token đã đăng xuất = reuse**. v0.2 APPROVED 02:47 cùng ngày (bộ đếm hết hạn 15 phút,
> khoá cả email không tồn tại, khoá tạm thời không chặn refresh, `AccountLocked` chỉ báo khi đúng mật khẩu, không lộ
> email qua thời gian xử lý, Redis lỗi thì từ chối). v0.1 đã APPROVED trước đó.
>
> **v0.3 (2026-09-24):** seed admin lấy từ cấu hình (bỏ mật khẩu viết cứng); admin không tự vô hiệu hoá được chính
> mình; dọn refresh token hết hạn khi cấp token mới; làm rõ reuse detection áp dụng cả token đã đăng xuất.
> Bổ sung 2026-09-24 08:08 (người dùng duyệt): đăng xuất chỉ thu hồi refresh token thuộc về chính người đang đăng nhập.
> Sửa 2026-09-25 02:40 (người dùng quyết): xoá mềm user thành công trả **200 OK** (trước ghi 204) — khớp quy ước
> lệnh không trả dữ liệu → 200 và code hiện tại; không đổi API. 02:42 (người dùng đồng ý): đăng xuất cũng ghi rõ
> **200 OK** (trước ghi "200 OK / 204 NoContent").
>
> **v0.2 (2026-09-24, theo [ADR-018](../../rfcs/ADR-018-trang-thai-bao-mat-redis-rate-limit-401.md)):** trạng thái
> khoá tạm thời và mốc thu hồi refresh token chuyển sang Redis (v0.1 lưu ở bảng `Users` nhưng không bao giờ
> được lưu thật vì nhánh thất bại không commit); thêm rate limit; lỗi xác thực trả 401.

---

## 1. Bối cảnh & Mục tiêu

- **Mục tiêu**: Cung cấp nền tảng xác thực (Authentication), uỷ quyền (Authorization) dựa trên JWT Bearer token và quản lý người dùng cho hệ thống HQSCare.
- **Phạm vi**:
  - Đại diện HTX tạo tài khoản Chủ vườn gắn với vườn chưa có chủ (`CreateOrchardOwner`, UC-006); không có đăng ký công khai.
  - Đăng nhập (`Login`) cấp cặp Access Token (mặc định 15 phút) và Refresh Token (mặc định 7 ngày); từ v0.6 thời hạn
    đọc từ cấu hình `Auth:Tokens`.
  - Làm mới token (`RefreshToken`) với cơ chế xoay vòng (rotation) và phát hiện tái sử dụng trái phép (reuse detection) theo `.rules/auth.md`.
  - Đăng xuất (`Logout`) thu hồi Refresh Token và đóng phiên hiện tại (v0.5: mọi access token của phiên bị từ chối ngay).
  - Quản lý tài khoản cá nhân: Xem thông tin (`GetProfile` / `me`), cập nhật hồ sơ cá nhân (`UpdateProfile`), đổi mật khẩu (`ChangePassword`).
  - Đại diện HTX (`CooperativeRepresentative`) quản trị tài khoản: xem danh sách phân trang, xem chi tiết, khoá/mở khoá và xoá mềm (`Soft Delete`); giữ hành vi quản trị nội bộ hiện có, không mở thêm use case xoá tài khoản nghiệp vụ.
  - Khởi tạo tài khoản Đại diện HTX ban đầu qua cấu hình `SeedAdmin` khi ứng dụng khởi động.

---

## 2. Actor & Quyền

| Actor                              | Quyền hạn được phép                                                                                                                                                                                                                          |
| ---------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Khách (Anonymous)** | Đăng nhập (`POST /api/auth/login`), làm mới token (`POST /api/auth/refresh-token`); không được đăng ký công khai. |
| **Người dùng đã đăng nhập (`CooperativeRepresentative` hoặc `OrchardOwner`)** | Đăng xuất (`POST /api/auth/logout`), xem hồ sơ bản thân (`GET /api/account/me`), cập nhật hồ sơ (`PUT /api/account/me`), đổi mật khẩu (`POST /api/account/change-password`). |
| **Đại diện HTX (`CooperativeRepresentative`)** | Toàn bộ quyền người dùng đã đăng nhập + tạo tài khoản Chủ vườn (`POST /api/users/orchard-owners`), xem danh sách (`GET /api/users`), xem chi tiết (`GET /api/users/{id:guid}`), khoá/kích hoạt (`PUT /api/users/{id:guid}/status`), xoá mềm nội bộ (`DELETE /api/users/{id:guid}`). |
| **Chủ vườn (`OrchardOwner`)** | Các quyền tài khoản cá nhân; không được gọi route quản trị hoặc tạo tài khoản Chủ vườn. |

**Actor KHÔNG thuộc phạm vi**:

- Người dùng bị khoá (`Status = Inactive/Locked`) hoặc đã bị xoá mềm (`IsDeleted = true`) không được phép đăng nhập hay thực hiện bất kỳ thao tác nào.

---

## 3. Yêu cầu chức năng (EARS)

### Luôn đúng (Ubiquitous)

- THE hệ thống SHALL sử dụng danh tính người thao tác (actor) duy nhất từ JWT đã xác thực qua `ICurrentUser` đối với các endpoint yêu cầu đăng nhập.
- THE hệ thống SHALL áp dụng `Soft Delete` (bộ lọc toàn cục `HasQueryFilter(u => !u.IsDeleted)`) cho thực thể `User`.
- THE hệ thống SHALL băm mật khẩu bằng thuật toán chuyên dụng một chiều an toàn (`IPasswordHasher` sử dụng PBKDF2-HMAC-SHA512 với work factor cao hoặc BCrypt). Tuyệt đối không lưu plaintext hay MD5/SHA1.
  - v0.5 ⚠️: PBKDF2-HMAC-SHA512 (định dạng ASP.NET Core Identity V3), **tối thiểu 210 000 vòng** (OWASP 2023).
  - Đăng nhập đúng mà hash đang lưu có ít vòng hơn cấu hình → THE hệ thống SHALL băm lại mật khẩu theo cấu hình hiện
    tại. Việc băm lại không thu hồi phiên nào.
  - ⚠️ Băm lại đi qua `RowVersion` của `Users`: xung đột → 409 `Common.ConcurrencyConflict`, không ghi đè mật khẩu
    vừa đổi.
- THE hệ thống SHALL từ chối (HTTP 401) mọi access token được cấp **không sau** mốc thu hồi của user, hoặc thuộc
  **phiên đã đóng**. Mốc và dấu phiên đã đóng lưu trong Redis; mốc dùng chung với refresh token (ADR-018). Kiểm ở
  **mỗi** request đã xác thực. (v0.5)
  - ⚠️ Access token thiếu claim `sid` hoặc thiếu thời điểm cấp mili-giây (cấp trước v0.5) cũng bị từ chối (401).
- THE hệ thống SHALL lưu Refresh Token dưới dạng chuỗi ngẫu nhiên bảo mật an toàn (băm SHA-256 trước khi lưu DB) kèm thời hạn theo cấu hình (mặc định 7 ngày, v0.6).
- THE hệ thống SHALL lưu `PhoneNumber` là `null` khi giá trị gửi lên rỗng hoặc chỉ có khoảng trắng, cả lúc tạo tài khoản Chủ vườn (UC-006) lẫn lúc cập nhật hồ sơ.

### Theo sự kiện (Event-driven)

- WHEN Đại diện HTX gửi yêu cầu UC-006 hợp lệ, THE hệ thống SHALL tạo tài khoản `OrchardOwner` với username duy nhất, email liên hệ/khôi phục không trùng và mật khẩu ban đầu do Đại diện HTX nhập được băm an toàn; gán nguyên tử `MemberOrchards.OwnerId` trong cùng UoW và trả HTTP 201 Created. Không gửi email kích hoạt; lỗi lưu phải rollback cả User và liên kết vườn, không để User mồ côi.
- WHERE gọi `POST /api/auth/register`, THE hệ thống SHALL trả 404 Not Found; route và schema đăng ký công khai không xuất hiện trong OpenAPI.
- WHEN khách gửi username và mật khẩu chính xác, THE hệ thống SHALL chuẩn hóa username bằng trim/lowercase, cấp Access Token và Refresh Token (HTTP 200 OK) trong JSON body `AuthResponseDto`, không dùng HttpOnly cookie. Thời hạn theo `Auth:Tokens` (mặc định 15 phút/7 ngày). Access token có các claims `sub`, `nameid`, `email`, `role`, `jti`, `sid`, `iat_ms`; role hiện hành là `CooperativeRepresentative` hoặc `OrchardOwner`, không có `token_version`.
- WHEN người dùng gửi yêu cầu làm mới token hợp lệ, THE hệ thống SHALL huỷ Refresh Token hiện tại, cấp mới một cặp Access Token + Refresh Token mới (HTTP 200 OK).
- WHEN người dùng đăng xuất, THE hệ thống SHALL đánh dấu thu hồi/huỷ Refresh Token trong DB (HTTP 200 OK; sửa 2026-09-25, trước ghi "200 OK / 204 NoContent").
  - v0.5, người dùng chọn: đăng xuất **đóng phiên** của access token đang gọi (claim `sid`). Không dựa vào refresh
    token trong body, nên luôn là phiên của chính người gọi.
  - Mọi access token của phiên đó bị từ chối ngay (401). Mọi refresh token của phiên đó bị từ chối khi làm mới (401
    `Auth.InvalidRefreshToken`). Phiên khác của cùng user **không** bị ảnh hưởng.
  - Refresh token trong body vẫn xử lý như v0.3: thu hồi trong DB nếu thuộc về chính người gọi; không tồn tại hoặc
    của user khác thì bỏ qua và vẫn trả 200. Gửi lại refresh token đã đăng xuất vẫn là reuse (dòng Reuse Detection
    dưới).
- WHEN phiên đăng nhập bắt đầu (đăng nhập thành công), THE hệ thống SHALL tạo `SessionId` mới cho refresh token. Làm
  mới token SHALL giữ nguyên `SessionId` của token cũ. Access token mang `SessionId` trong claim `sid`. (v0.5 ⚠️)
- WHERE làm mới token bằng refresh token thuộc phiên đã đóng, THE hệ thống SHALL trả 401 `Auth.InvalidRefreshToken`
  và không ghi mốc thu hồi cả họ. Kiểm tra này đứng **sau** kiểm tra reuse, nên quy tắc reuse ở dưới giữ nguyên.
  (v0.5 ⚠️)
- WHEN người dùng đăng xuất bằng refresh token **không tồn tại hoặc thuộc về user khác** (không phải actor trong JWT qua `ICurrentUser`), THE hệ thống SHALL không thu hồi gì và trả về **đúng phản hồi thành công như đăng xuất hợp lệ** (HTTP 200) — không để lộ token có tồn tại hay thuộc về ai (v0.3, ADR-014: actor chỉ thao tác trên tài nguyên của mình).
- WHEN người dùng đổi mật khẩu thành công, THE hệ thống SHALL cập nhật mật khẩu mới đã băm và huỷ toàn bộ Refresh Token hiện có của người dùng đó để yêu cầu đăng nhập lại trên các thiết bị khác.
  - v0.5 ⚠️: đồng thời ghi mốc thu hồi. Mọi token đã cấp của user bị từ chối ngay, **kể cả phiên vừa đổi mật khẩu**
    (trước chỉ ghi "trên các thiết bị khác").
  - Người dùng đăng nhập lại bằng mật khẩu mới. FE chuyển về màn đăng nhập sau khi đổi thành công.
- WHEN Đại diện HTX yêu cầu xoá mềm tài khoản (`DELETE /api/users/{id:guid}`), THE hệ thống SHALL cập nhật `IsDeleted = true`, `DeletedAt = UtcNow`, `DeletedBy = currentUser.Id`, huỷ toàn bộ Refresh Token của tài khoản đó, và trả về HTTP 200 OK (sửa 2026-09-25, người dùng quyết; trước ghi 204).
  - v0.5: đồng thời ghi mốc thu hồi. Access token của tài khoản đó bị từ chối ngay.
- WHEN Đại diện HTX vô hiệu hoá tài khoản (`PUT /api/users/{id:guid}/status`, `isActive = false`), THE hệ thống SHALL huỷ
  toàn bộ Refresh Token và ghi mốc thu hồi. Mọi token đã cấp của tài khoản đó bị từ chối ngay, không chờ access token
  hết hạn. (v0.5)
  - Kích hoạt lại (`isActive = true`) không khôi phục token cũ; người dùng đăng nhập lại.

### Theo trạng thái (State-driven)

- WHILE một tài khoản đang ở trạng thái bị vô hiệu hoá bởi Đại diện HTX (`IsActive = false`) hoặc đã bị xoá (`IsDeleted = true`), THE hệ thống SHALL từ chối đăng nhập và từ chối cấp mới token.
- WHILE một username đang trong thời gian bị khoá tạm thời do đăng nhập sai quá số lần (key lockout còn tồn tại trong Redis), THE hệ thống SHALL từ chối đăng nhập **mà không kiểm tra mật khẩu** và trả về HTTP 403 với mã lỗi `User.AccountLockedTemporarily`. Khoá tạm thời KHÔNG chặn làm mới token của các phiên đang hợp lệ.
- WHILE ứng dụng khởi động và DB chưa có tài khoản `CooperativeRepresentative`, IF cấu hình có đủ `SeedAdmin:Email` và `SeedAdmin:Password`, THE hệ thống SHALL tạo tài khoản Đại diện HTX với username từ `SeedAdmin:Username` (mặc định `admin`). Không nhận diện/nâng quyền tài khoản cũ dựa vào email seed. **Không có email/mật khẩu seed viết cứng trong code**; không ghi thông tin bí mật vào SPEC.
- WHILE ứng dụng khởi động và thiếu `SeedAdmin:Email` hoặc `SeedAdmin:Password`, THE hệ thống SHALL không seed và ghi một cảnh báo (không ghi mật khẩu).
- WHERE `SeedAdmin:Password` không thoả chính sách mật khẩu tạo tài khoản (§3, validation), THE hệ thống SHALL dừng khởi động với thông báo rõ, không tạo tài khoản mật khẩu yếu.

### Xử lý lỗi & Edge Cases (Unwanted) ★

- WHERE Đại diện HTX tạo tài khoản Chủ vườn cho vườn đã có chủ (`MemberOrchards.OwnerId != null`), THE hệ thống SHALL trả về HTTP 409 Conflict với mã lỗi `MemberOrchard.AlreadyHasOwner` (GBR-12, delta v0.9).
- WHERE username hoặc email gửi lên khi tạo tài khoản Chủ vườn (UC-006) đã tồn tại ở bước kiểm tra trước (pre-check), THE hệ thống SHALL trả về HTTP 409 Conflict với mã lỗi `User.UsernameAlreadyExists` hoặc `User.EmailAlreadyExists` (delta v0.9). Trường hợp tranh chấp đồng thời tại cơ sở dữ liệu (unique constraint race condition), THE hệ thống SHALL trả về HTTP 409 Conflict với mã lỗi `Common.UniqueConstraintViolation` theo Unit of Work hiện hữu (delta v0.9).
- WHERE người dùng đăng nhập sai mật khẩu (hoặc username không tồn tại), THE hệ thống SHALL cập nhật bộ đếm lần sai theo username chuẩn hóa **một cách nguyên tử trong Redis** (TTL 15 phút từ lần sai đầu). Khi đạt ngưỡng 5 lần, khoá username trong 15 phút, xoá bộ đếm và trả HTTP 403 `User.AccountLockedTemporarily`. Xử lý đồng thời giữ phân biệt `Counted` / `LockedNow` / `AlreadyLocked`, không ghi lặp sự kiện vừa khoá khi đã bị khoá. Các con số 5 / 15 / 15 là mặc định của `Security:Lockout`.
  - Thông báo `User.AccountLockedTemporarily` ghi số phút khoá từ `LockoutMinutes`, không viết cứng; áp dụng cả khi đang bị khoá sẵn và lúc vừa chạm ngưỡng.
- WHERE thông tin đăng nhập không chính xác (chưa đạt ngưỡng khoá), THE hệ thống SHALL trả **HTTP 401** `User.InvalidCredentials` giống nhau dù username không tồn tại hay mật khẩu sai, không để lộ sự tồn tại của username qua thời gian xử lý.
- WHERE đăng nhập thành công, THE hệ thống SHALL xoá bộ đếm lần sai của username đó.
- WHERE tài khoản bị Đại diện HTX vô hiệu hoá khi đăng nhập **với mật khẩu đúng**, THE hệ thống SHALL trả HTTP 403 Forbidden `User.AccountLocked`.
- WHERE Refresh Token đã hết hạn, không tồn tại, hoặc được cấp trước mốc thu hồi cả họ của user, THE hệ thống SHALL trả về HTTP 401 Unauthorized với mã lỗi `Auth.InvalidRefreshToken`.
- WHERE Refresh Token đã từng bị huỷ/sử dụng lại được gửi lên (Reuse Detection), THE hệ thống SHALL phát hiện dấu hiệu đánh cắp token, **thu hồi toàn bộ Refresh Token của user sở hữu token đó bằng mốc thu hồi lưu trong Redis** (tồn tại qua các request sau), và trả về HTTP 401 Unauthorized với mã lỗi `Auth.RefreshTokenReused`. **Áp dụng cả với token bị thu hồi do đăng xuất** (quyết định của người dùng, v0.3): thiết bị hoặc tab cũ gửi lại token đã đăng xuất sẽ làm mọi phiên của user bị thu hồi — chấp nhận đánh đổi này để giữ quy tắc đơn giản, không phân biệt lý do thu hồi. Mốc này cũng làm access token đã cấp trước đó của user bị từ chối ngay (v0.5).
- WHERE hai request làm mới token dùng **cùng một** Refresh Token được xử lý đồng thời (cả hai đọc token khi nó chưa bị thu hồi), THE hệ thống SHALL chỉ cấp token mới cho **đúng một** request; request còn lại SHALL nhận HTTP 409 Conflict với mã lỗi `Common.ConcurrencyConflict` ⚠️, không được cấp token nào, và **không** ghi mốc thu hồi cả họ — phiên của người dùng giữ nguyên (v0.4). Request đến **sau** khi token đã xoay vòng xong vẫn xử lý theo reuse detection ở dòng trên.
- WHERE một IP vượt hạn mức request tới endpoint đăng nhập / làm mới token, THE hệ thống SHALL trả về HTTP 429 với mã lỗi `Common.TooManyRequests` và header `Retry-After`.
- WHERE Redis không kết nối được, THE hệ thống SHALL từ chối đăng nhập và làm mới token (không bỏ qua kiểm tra khoá / thu hồi).
  Từ v0.5 cũng từ chối **mọi request đã xác thực**, vì không kiểm được mốc thu hồi: trả 500 `Common.UnexpectedError`
  như đăng nhập, không trả 401 ⚠️.
- WHERE người dùng thường cố gắng truy cập hoặc chỉnh sửa tài nguyên của user khác, THE hệ thống SHALL kiểm tra `ownerId == currentUser.Id` và trả về HTTP 404 Not Found (hoặc 403 khi Chủ vườn gọi route quản trị của Đại diện HTX).
- WHERE Đại diện HTX cố gắng xoá chính tài khoản của mình (`id == currentUser.Id`), THE hệ thống SHALL trả về HTTP 400 Bad Request với mã lỗi `User.CannotDeleteSelf`.
- WHERE Đại diện HTX cố gắng **vô hiệu hoá** chính tài khoản của mình (`PUT /api/users/{id}/status`, `id == currentUser.Id`, `isActive = false`), THE hệ thống SHALL trả về HTTP 400 với mã lỗi `User.CannotDeactivateSelf` và không đổi trạng thái (v0.3). ⚠️ mã 400 cho khớp `CannotDeleteSelf`.
- WHERE request vi phạm validation (username bắt buộc, 3–50 ký tự `^[a-zA-Z0-9_.-]+$`; mật khẩu tạo tài khoản không đủ 8 ký tự, thiếu chữ hoa, số; email không đúng định dạng), THE hệ thống SHALL trả HTTP 400 kèm ProblemDetails có `errors` và `validationErrors` theo ADR-003. Quy tắc độ phức tạp mật khẩu áp dụng lúc tạo/đổi mật khẩu, không tự thêm vào kiểm mật khẩu đăng nhập.

---

## 4. Yêu cầu phi chức năng

- **Bảo mật**: Mọi secret key ký JWT tối thiểu 32 byte (HS256) lấy từ biến môi trường / User Secrets. Access token hết hạn theo cấu hình (mặc định 15 phút), ClockSkew = 0.
  - v0.6 ⚠️: thời hạn token cấu hình ở `Auth:Tokens` — `AccessTokenMinutes` 1–60 (mặc định 15), `RefreshTokenDays` 1–30
    (mặc định 7). TTL các key Redis của ADR-018 (mốc thu hồi, phiên đã đóng) bằng thời hạn refresh token theo cấu hình.
  - v0.6 ⚠️: cấu hình sai (ngoài giới hạn, thiếu, không phải số) → app **dừng lúc khởi động**, thông báo nêu đúng khoá
    cấu hình. Áp dụng cho `Jwt`, `Auth:Tokens`, `Security:Lockout` (mọi giá trị ≥ 1),
    `RequestLogging:SlowRequestThresholdMilliseconds` (≥ 1). Code không tự thay giá trị sai bằng giá trị khác.
  - v0.7 ⚠️: danh sách trên thêm `RateLimiting:Policies:{Login|RefreshToken}:{PermitLimit,WindowSeconds}`
    (≥ 1; policy `Register` đã bỏ từ v0.8) và `ForwardedHeaders:KnownProxies` (mỗi phần tử là một địa chỉ IP; phần tử sai không được bỏ qua).
  - v0.5, người dùng chọn: HSTS (`Strict-Transport-Security`) ở mọi môi trường trừ Development, max-age **30 ngày**
    (mặc định ASP.NET). Tăng lên 365 ngày khi đã deploy ổn định.
  - Băm 210 000 vòng vẫn phải giữ p95 đăng nhập < 500 ms (xem dòng thời gian phản hồi dưới).
- **Rate limit** (theo IP, cấu hình được): đăng nhập 30/phút, làm mới token 60/phút. Policy `Register` và các caller/validator của policy đó đã bỏ cùng endpoint đăng ký từ v0.8; không chuyển hạn mức Register sang UC-006. Giá trị sai của policy hiện hành → app dừng lúc khởi động.
- **Hạ tầng**: Redis bắt buộc ở mọi môi trường cho trạng thái khoá và mốc thu hồi token (`docs/redis-setup.md`).
- **Giới hạn dữ liệu token** (v0.3): mỗi lần cấp refresh token mới (đăng nhập, làm mới), THE hệ thống SHALL xoá các refresh token **đã hết hạn** (`ExpiresAt ≤ UtcNow`) của chính user đó. Token bị thu hồi nhưng **chưa hết hạn phải được giữ lại** — nếu xoá, gửi lại token đó sẽ thành "không tồn tại" thay vì bị phát hiện reuse. ⚠️ tiêu chí xoá là "đã hết hạn", không phải "đã thu hồi". Không dùng job chạy nền.
- **Frontend làm mới token** (v0.4, người dùng quyết): FE SHALL chỉ có **một** lần làm mới đang chạy tại một thời điểm trên mọi tab (single-flight), và lưu cặp token mới ở nơi mọi tab cùng đọc. Nhận 409 từ `refresh-token` thì **không** gửi lại token cũ mà chờ và dùng token do lần làm mới kia lưu. Gửi lại token cũ sau khi nó đã xoay vòng là reuse → mọi phiên của user bị thu hồi (§3). Yêu cầu này ghi vào `API-CHANGELOG.md` để repo FE làm theo.
- **Thời gian phản hồi**: p95 < 200ms cho các truy vấn đọc profile, p95 < 500ms cho đăng nhập (bao gồm chi phí băm mật khẩu). Ngưỡng đăng ký công khai cũ không còn là tiêu chí cho endpoint đã gỡ; không tự chuyển thành KPI mới cho UC-006. Đây là yêu cầu đã duyệt, không phải kết quả benchmark mới.
- **Audit**: Lưu đầy đủ thông tin `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`, `DeletedAt`, `DeletedBy` theo chuẩn UTC (ADR-010).

---

## 5. Dữ liệu & Thiết kế Schema

### 1. Bảng `Users`

- `Id`: `uniqueidentifier` (PK)
- `Username`: `varchar(50)`, NOT NULL, chuẩn hóa trim/lowercase; 3–50 ký tự `a-z`, `A-Z`, `0-9`, `_`, `.`, `-`; Filtered Unique Index `IX_Users_Username` (lọc `IsDeleted = 0`). Dùng để đăng nhập.
- `Email`: `nvarchar(256)`, Unique Index (lọc `IsDeleted = 0`); dùng liên hệ/khôi phục, không dùng đăng nhập.
- `PasswordHash`: `nvarchar(max)`
- `FullName`: `nvarchar(100)`
- `PhoneNumber`: `nvarchar(20)`, Nullable. Rỗng hoặc toàn khoảng trắng → lưu `null` (v0.7)
- `Role`: `nvarchar(50)`; giá trị hiện hành `CooperativeRepresentative`, `OrchardOwner`. Dữ liệu role `Admin`/`Customer` cũ được migration Phase1B chuyển đổi, không cấp role cũ cho tài khoản mới.
- `IsActive`: `bit` (Default: `1`)
- ~~`AccessFailedCount`~~, ~~`LockoutEnd`~~: bỏ ở v0.2 — trạng thái khoá tạm thời nằm trong Redis (ADR-018); xoá cột bằng migration mới
- `IsDeleted`: `bit` (Default: `0`)
- `DeletedAt`: `datetimeoffset`, Nullable
- `DeletedBy`: `uniqueidentifier`, Nullable
- `CreatedAt`: `datetimeoffset`
- `CreatedBy`: `uniqueidentifier`, Nullable
- `ModifiedAt`: `datetimeoffset`, Nullable
- `ModifiedBy`: `uniqueidentifier`, Nullable
- `RowVersion`: `rowversion` / `byte[]` (Optimistic Concurrency)

### 2. Bảng `RefreshTokens`

- `Id`: `uniqueidentifier` (PK)
- `UserId`: `uniqueidentifier` (FK -> `Users.Id`, Cascade Delete)
- `SessionId`: `uniqueidentifier`, bắt buộc (v0.5 ⚠️).
  - Tạo mới khi đăng nhập; giữ nguyên qua các lần xoay vòng.
  - Thêm bằng migration mới. Mỗi token đang có nhận một giá trị riêng, coi như một phiên riêng.
  - Không lộ ra DTO nào.
- `TokenHash`: `nvarchar(128)`, Unique Index
- `ExpiresAt`: `datetimeoffset`
- `CreatedAt`: `datetimeoffset`
- ~~`CreatedByIp`~~: bỏ (người dùng chọn 2026-09-29, Task C-1). Cột luôn NULL, không code nào ghi hay đọc. IP chỉ nằm
  trong log sự kiện bảo mật (ADR-011). Tính năng quản lý phiên nếu có sau này thì thiết kế đầy đủ trong SPEC của nó.
- `RevokedAt`: `datetimeoffset`, Nullable
- `ReplacedByTokenHash`: `nvarchar(128)`, Nullable
- `RowVersion`: `rowversion` / `byte[]` (Optimistic Concurrency — v0.4 ⚠️, thêm bằng migration mới; token không lộ ra
  DTO nào nên không trả `rowVersion` cho client)

---

## 6. Sơ đồ trạng thái tài khoản

```text
[Active] ──(Đại diện HTX vô hiệu hoá)──► [Inactive]
    ▲                                      │
    └──────(Đại diện HTX kích hoạt lại)──────┘

[Active hoặc Inactive] ──(Xoá mềm nội bộ)──► [Deleted]
                                          (Terminal; HasQueryFilter loại bỏ)
```

---

## 7. Tiêu chí nghiệm thu (Acceptance Criteria)

### 7.1. Lịch sử nghiệm thu đến v0.7

Các checkbox, tên test, role và định danh trong mục 7.1 được giữ nguyên như ghi nhận tại ngày nghiệm thu, **không phải hợp đồng đăng ký/email/Admin/Customer hiện hành**. Từ v0.8/v0.9, phần thay thế được mô tả tại mục 1–6, 7.2 và 9: đăng ký công khai đã bỏ; đăng nhập theo username; quyền quản trị thuộc Đại diện HTX; người dùng thường là Chủ vườn. Các bảo đảm không bị thay thế (thu hồi token, ownership, concurrency, mật khẩu, cấu hình, HSTS, chuẩn hóa số điện thoại) vẫn phải được giữ theo thân SPEC; tên test lịch sử không được coi là tên test live đã xác minh lại trong lượt đồng bộ hồ sơ này.

- [x] `Register`: Đăng ký tài khoản thành công với email mới, tạo user có `Role = "Customer"`, mật khẩu được băm an toàn, trả về HTTP 201 Created. ✅ _(duyệt 2026-09-25: `AuthControllerTests.Register_WithValidData_ReturnsCreatedAndCanLogin (201 + Customer) + Register_WhenCalled_StoresSecurePasswordHashInDatabase (Identity V3, HMAC-SHA512, ≥ 100 000 vòng, salt ngẫu nhiên; đã thử đỏ khi lưu mật khẩu dạng chữ thường)`)_
- [x] `Register Duplicate`: Đăng ký với email trùng trả về 409 Conflict với mã lỗi `User.EmailAlreadyExists`. ✅ _(duyệt 2026-09-24: `AuthControllerTests.Register_WithDuplicateEmail_ReturnsConflictWithEmailAlreadyExists (trùng y hệt + khác hoa/thường; đã thử đỏ khi bỏ kiểm tra trùng — API trả Common.UniqueConstraintViolation)`)_
- [x] `Login Success`: Đăng nhập với email và mật khẩu đúng trả về Access Token (15m) và Refresh Token (7d), đồng thời xoá bộ đếm lần sai trong Redis. ✅ _(duyệt 2026-09-25: `AuthSecurityIntegrationTests.Scenario9 (xoá bộ đếm; đã thử đỏ khi bỏ ResetAsync) + TokenLifecycleIntegrationTests.TokenLifetime_LoginAndRefreshToken_IssueTokensWithAccurateLifetimes (15m/7d, cả khi làm mới; đã thử đỏ khi token mới kế thừa hạn token cũ)`)_
- [x] `Login Invalid`: Đăng nhập với mật khẩu sai trả về **HTTP 401** với mã lỗi `User.InvalidCredentials`. ✅ _(duyệt 2026-09-24: `AuthSecurityIntegrationTests.Scenario8 + AuthControllerTests.Login_WithInvalidPassword_ReturnsUnauthorized`)_
- [x] `Login Lockout` (**integration test, mỗi lần một request riêng**): sai 5 lần → khoá 15 phút, trả 403 `User.AccountLockedTemporarily`; lần thứ 6 gửi đúng mật khẩu vẫn bị từ chối. ✅ _(duyệt 2026-09-24: `AuthSecurityIntegrationTests.Scenario1`)_
- [x] `Login Lockout Parallel`: 10 lần sai gửi song song → sau đó đăng nhập đúng vẫn bị 403. ✅ _(duyệt 2026-09-24: `AuthSecurityIntegrationTests.Scenario2, Scenario3 (5 song song; đã thử đỏ khi bộ đếm không nguyên tử)`)_
- [x] `Login Unknown Email`: email không tồn tại cho cùng hành vi 401 → 403 như email có thật. ✅ _(duyệt 2026-09-24: `AuthSecurityIntegrationTests.Scenario4`)_
- [x] `RefreshToken Success`: Gửi Refresh Token hợp lệ được cấp Access Token mới và Refresh Token mới (xoay vòng). ✅ _(duyệt 2026-09-24: `AuthSecurityIntegrationTests.Scenario5 bước 1`)_
- [x] `RefreshToken Reuse` (**integration test**): xoay vòng A → B, gửi lại A → 401 `Auth.RefreshTokenReused`; **sau đó gửi B cũng bị 401**. ✅ _(duyệt 2026-09-24: `AuthSecurityIntegrationTests.Scenario5 (đã thử đỏ khi bỏ ghi mốc thu hồi)`)_
- [x] `Lockout không chặn phiên cũ`: email đang bị khoá tạm thời vẫn làm mới được refresh token hợp lệ đã có. ✅ _(duyệt 2026-09-24: `AuthSecurityIntegrationTests.Scenario6`)_
- [x] `Rate Limit`: vượt hạn mức (cấu hình thấp trong test) trả 429 kèm `Retry-After`. ✅ _(duyệt 2026-09-24: `AuthSecurityIntegrationTests.Scenario7`)_
- [x] `Logout`: Đăng xuất thu hồi Refresh Token trong DB thành công. Gửi lại token đã đăng xuất → 401 `Auth.RefreshTokenReused`, và refresh token của **phiên khác** của cùng user (đăng nhập lần hai) cũng bị từ chối 401 (v0.3). ✅ _(duyệt 2026-09-24: `AuthSecurityIntegrationTests.Scenario10 (đã thử đỏ khi logout không thu hồi và khi bỏ ghi mốc thu hồi)`)_
- [x] `Logout Ownership` (v0.3, **integration test**): user A gọi logout với refresh token của user B → 200 giống đăng xuất bình thường; sau đó B vẫn làm mới được bằng chính token đó (200) — chứng minh token của B không bị thu hồi. ✅ _(duyệt 2026-09-25: `AuthSecurityIntegrationTests.Scenario11 (kèm ca token không tồn tại → 200; đã thử đỏ khi bỏ kiểm tra chủ sở hữu)`)_
- [x] `GetProfile (Me)`: User đăng nhập xem được profile của chính mình qua token, không truyền UserId qua body hay query. ✅ _(duyệt 2026-09-25: `AuthControllerTests.GetMyProfile_WithValidAdminToken_ReturnsProfile + AccountControllerTests.UpdateProfile_WhenValid_UpdatesProfile (GET /me của customer); openapi: /api/account/me không có tham số, body không có userId; đã thử đỏ khi /me trả hồ sơ admin cho mọi người; test riêng cho customer: AccountControllerTests.GetMyProfile_WhenCustomer_ReturnsOwnProfile (task 5)`)_
- [x] `UpdateProfile`: Cập nhật `FullName`, `PhoneNumber` thành công. ✅ _(duyệt 2026-09-25: `AccountControllerTests.UpdateProfile_WhenValid_UpdatesProfile (đọc lại qua GET /me; đã thử đỏ khi bỏ cập nhật)`)_
- [x] `ChangePassword`: Xác thực mật khẩu cũ trước khi đổi sang mật khẩu mới. ✅ _(duyệt 2026-09-25: `AccountControllerTests.ChangePassword_WhenValid_UpdatesPasswordAndAllowsLoginWithNewPassword + ChangePassword_WhenCurrentPasswordWrong_ReturnsBadRequest (đã thử đỏ khi bỏ kiểm mật khẩu cũ)`)_
- [x] `Admin Users List`: Admin xem được danh sách phân trang người dùng. User thường truy cập bị từ chối 403. ✅ _(duyệt 2026-09-25: `UsersControllerTests.GetUsers_WhenAdminRequestsWithPagination_ReturnsCorrectPagesAndMetadata (đã thử đỏ khi bỏ phân trang) + GetUsers_WhenCustomer_ReturnsForbidden (đã thử đỏ khi cho customer vào)`)_
- [x] `Admin Soft Delete`: Admin xoá mềm user thành công, user bị xoá không thể đăng nhập và không xuất hiện trong query thông thường. ✅ _(duyệt 2026-09-25: `UsersControllerTests.DeleteUser_WhenAdminDeletesUser_UserIsSoftDeletedAndCannotLogin (200; không còn trong tìm kiếm; GET {id} → 404 User.NotFound; bản ghi còn với IsDeleted, DeletedAt, DeletedBy = admin; không đăng nhập được — đã thử đỏ khi user đã xoá hiện lại trong danh sách và khi không ghi DeletedBy)`)_
- [x] `Seed Admin` (v0.3): DB chưa có Admin + có cấu hình `SeedAdmin` → tạo Admin đăng nhập được bằng thông tin cấu hình; thiếu cấu hình → không tạo, có cảnh báo; mật khẩu yếu → app dừng. Không còn email/mật khẩu admin nào trong mã C# (`src/**/*.cs`); giá trị dev chỉ nằm ở `appsettings.Development.json`, integration test dùng giá trị riêng do factory đặt. ✅ _(duyệt 2026-09-24: `SeedAdminIntegrationTests (16 ca: đủ cấu hình đăng nhập được; thiếu Email/Password cảnh báo và không chạm DB; mật khẩu yếu ném trước khi chạm DB, kể cả khi thiếu Email; host mật khẩu yếu không khởi động, có đối chứng) + RegisterCommandValidatorTests (14 ca) — đã thử đỏ 8 kiểu sửa hỏng; grep src/**/*.cs sạch`)_
- [x] `Cannot Deactivate Self` (v0.3): Admin vô hiệu hoá chính mình → 400 `User.CannotDeactivateSelf`, sau đó vẫn đăng nhập được. ✅ _(duyệt 2026-09-25: `UsersControllerTests.UpdateStatus_WhenAdminDeactivatesSelf_ReturnsBadRequestCannotDeactivateSelf (đã thử đỏ khi bỏ chặn)`)_
- [x] `Expired Token Cleanup` (v0.3, **integration test**): user có refresh token đã hết hạn → đăng nhập lại → token hết hạn bị xoá khỏi DB; token bị thu hồi nhưng chưa hết hạn vẫn còn và gửi lại vẫn nhận 401 `Auth.RefreshTokenReused`. ✅ _(duyệt 2026-09-25: `TokenLifecycleIntegrationTests.ExpiredTokenCleanup_WhenLoggingIn_… + ExpiredTokenCleanup_WhenRefreshingToken_… (cả 2 đường cấp token; đã thử đỏ khi bỏ dọn ở từng đường và khi dọn cả token đã thu hồi)`)_
- [x] `RefreshToken Concurrent` (v0.4, **integration test ép đồng thời**): hai request `refresh-token` với cùng một token bị ép cùng đọc token trước khi một bên lưu (không dựa vào may rủi thời gian) → đúng một 200 và một 409 `Common.ConcurrencyConflict`; token con của request thắng vẫn làm mới được (200) — chứng minh 409 không thu hồi phiên; sau đó gửi lại token gốc → 401 `Auth.RefreshTokenReused` (quy tắc reuse giữ nguyên). Test phải **đỏ trên code hiện tại** (cả hai nhận 200). ✅ _(duyệt 2026-09-25: `RefreshTokenConcurrencyIntegrationTests.RefreshToken_ConcurrentRequestsWithSameToken_OnlyOneSucceeds_OtherGets409_AndOriginalTokenReuseWorks` (barrier ép đồng thời; đã thử đỏ khi tắt kiểm concurrency, khi UoW nuốt xung đột, khi tắt barrier, khi ghi mốc thu hồi ở nhánh xoay vòng); đồng thời thật không barrier: 20/20 vòng 200 + 409, trước khi sửa 20/20 vòng hai 200)_

**v0.5 — 11/11 đã nghiệm thu 2026-09-27.** 9 AC thu hồi token và phiên thuộc task A-1 (plan
`2026-09-26-thu-hoi-access-token-ngay-va-phien-dang-nhap.md`; test trong `TokenRevocationIntegrationTests` trừ khi ghi
khác). `Password Hash Strength` và `HSTS` thuộc task A-2 (plan `2026-09-27-bam-mat-khau-210000-vong-va-hsts.md`).

- [x] `Deactivate Revokes Access` (**integration test**):
  - Customer đăng nhập, gọi `GET /api/account/me` → 200.
  - Admin khoá tài khoản đó → gọi lại bằng **cùng access token** → 401. Refresh bằng token cũ → 401
    `Auth.InvalidRefreshToken`.
  - Kích hoạt lại → token cũ vẫn 401. Đăng nhập lại → 200.
  - ✅ _(duyệt 2026-09-27: `DeactivateRevokesAccess_AC1` — đã thử đỏ khi bỏ ghi mốc ở nhánh khoá, và khi so theo giây)_
- [x] `Deactivated Admin Cannot Self-Reactivate` (**integration test**):
  - Admin thứ hai (tạo riêng cho test) bị admin khác khoá.
  - Admin thứ hai dùng access token cũ gọi `PUT /api/users/{chính mình}/status` với `isActive = true` → 401.
  - Tài khoản vẫn `IsActive = false`.
  - ✅ _(duyệt 2026-09-27: `DeactivatedAdminCannotSelfReactivate_AC2` — đã thử đỏ khi bỏ ghi mốc ở nhánh khoá)_
- [x] `Soft Delete Revokes Access` (**integration test**): user bị xoá mềm → access token cũ → 401.
  ✅ _(duyệt 2026-09-27: `SoftDeleteRevokesAccess_AC3` — đỏ trước khi cài: 404 thay vì 401)_
- [x] `ChangePassword Revokes Access` (**integration test**):
  - User có hai phiên đăng nhập. Đổi mật khẩu ở phiên một → access token của **cả hai phiên** → 401.
  - Đăng nhập bằng mật khẩu mới → token mới dùng được (200). Ca này phải có một lần đăng nhập lại **trong cùng giây**
    với lúc ghi mốc, để chứng minh mốc không chặn nhầm token cấp sau.
  - ✅ _(duyệt 2026-09-27: `ChangePasswordRevokesAccess_AC4` + `ChangePassword_SameSecondRelogin_AllowsNewToken_Test12`
    (FakeTimeProvider, cùng giây; token cấp đúng mili-giây của mốc → 401) — đã thử đỏ khi so theo giây, và khi đổi `≤`
    thành `<`. Nhánh thất bại không ghi mốc: unit + `ChangePassword_WhenCurrentPasswordInvalid_DoesNotRevokeAccessToken_Integration`)_
- [x] `Reuse Revokes Access` (**integration test**):
  - Phiên hai đang có access token hợp lệ. Phiên một gửi lại refresh token đã xoay vòng → 401
    `Auth.RefreshTokenReused`.
  - Access token của phiên hai → 401.
  - ✅ _(duyệt 2026-09-27: `ReuseRevokesAccess_AC5` — đỏ trước khi cài)_
- [x] `Revocation Check Fail-Closed` (**integration test**):
  - Không kiểm được mốc thu hồi (Redis lỗi) → request đã xác thực nhận 500 `Common.UnexpectedError`, không phải 200
    hay 401.
  - Exception chỉ xuất hiện ở **một** dòng log (ADR-011).
  - ✅ _(duyệt 2026-09-27: `RevocationCheckFailClosed_EmitsStrictlyOneExceptionLog_AC6` (đếm mọi sự kiện log, không lọc
    category) — đã thử đỏ khi log rồi ném lại (2 sự kiện mang exception), và khi bắt lỗi Redis thành 401)_
- [x] `Legacy Access Token Rejected` (**integration test**): access token đúng chữ ký, còn hạn, nhưng thiếu `sid` hoặc
  thiếu thời điểm cấp mili-giây → 401. Đối chứng: token do hệ thống cấp → 200.
  ✅ _(duyệt 2026-09-27: `LegacyAccessTokenRejected_MissingClaims_AC7` (thiếu/sai `sid`, thiếu/sai `iat_ms`) — đã thử đỏ
  khi thiếu `sid` vẫn cho qua)_
- [x] `Password Hash Strength`:
  - Hash mới có ≥ 210 000 vòng (đọc header Identity V3).
  - User có hash 100 000 vòng đăng nhập đúng → hash trong DB được nâng lên ≥ 210 000 vòng. Đăng nhập lần sau vẫn đúng,
    và không phiên nào bị thu hồi.
  - Đăng nhập sai không đổi hash.
  - ✅ _(duyệt 2026-09-27: `PasswordHashStrengthIntegrationTests` (3 test; phiên có trước lần băm lại vẫn dùng được:
    access 200, làm mới 200) + unit `LoginCommandTests` (không băm lại khi sai mật khẩu, email không tồn tại, tài
    khoản bị khoá) — đã thử đỏ khi hạ về 100 000 vòng, bỏ băm lại, băm lại qua ChangePassword, băm lại ở nhánh tài
    khoản bị khoá, map "cần băm lại" thành "đúng". Dev: 20 lần đăng nhập, p50 163 ms, p95 188 ms)_
- [x] `Logout Revokes Session` (**integration test**):
  - User đăng nhập hai lần (phiên 1, phiên 2). Đối chứng trước khi đăng xuất: access token phiên 1 → 200.
  - Phiên 1 đăng xuất → access token phiên 1 → 401 ngay.
  - Access token phiên 2 → 200, và phiên 2 làm mới được (200). Phải kiểm **trước** khi gửi lại token đã đăng xuất,
    vì việc gửi lại đó là reuse (v0.3).
  - ✅ _(duyệt 2026-09-27: `LogoutRevokesSession_AC8` + `RefreshToken_RotatedTokenSharesSessionId_…_ScenarioA` (xoay vòng
    giữ phiên) + `Logout_TwoUsersIsolation_…_ScenarioB` — đã thử đỏ khi kiểm phiên trước reuse (kèm
    `AuthSecurityIntegrationTests.Scenario10`), khi bỏ qua key phiên, và khi refresh cấp phiên mới)_
- [x] `Logout Closes Caller Session` (**integration test**):
  - User có hai phiên. Phiên 1 gọi đăng xuất kèm refresh token **không tồn tại** → 200 (như v0.3).
  - Access token phiên 1 vẫn bị từ chối (401), vì phiên đóng theo access token đang gọi.
  - Refresh token thật của phiên 1 (chưa bị thu hồi trong DB) → 401 `Auth.InvalidRefreshToken`, không phải
    `Auth.RefreshTokenReused`.
  - **Sau bước trên**, phiên 2 vẫn dùng được: access token → 200, làm mới → 200. Chứng minh phiên đóng không ghi mốc
    thu hồi cả họ.
  - ✅ _(duyệt 2026-09-27: `LogoutClosesCallerSession_WhenRefreshTokenDoesNotExist_AC9` — đã thử đỏ khi logout chỉ đóng
    phiên nếu token body là của chính mình, khi phiên đóng lại ghi mốc cả họ, và khi bỏ qua key phiên)_
- [x] `HSTS`:
  - Môi trường không phải Development, request HTTPS tới host không nằm trong danh sách loại trừ → có header
    `Strict-Transport-Security` với `max-age=2592000` (30 ngày).
  - Development → không có header này.
  - ✅ _(duyệt 2026-09-27: `HstsIntegrationTests` (Staging + HTTPS + host thật → đúng `max-age=2592000`; Development →
    không có; đối chứng HTTP → không có) — đã thử đỏ khi bật HSTS cả ở Development và khi bỏ HSTS)_

**v0.6 — 3/3 đã nghiệm thu 2026-09-27.** Task B (plan `2026-09-27-thoi-han-token-thong-bao-khoa-kiem-cau-hinh.md`).

- [x] `Token Lifetime Configurable` (**integration test**):
  - Cấu hình `AccessTokenMinutes` và `RefreshTokenDays` khác mặc định → token cấp khi đăng nhập **và** khi làm mới có
    đúng thời hạn đó (`exp` của access token, `ExpiresAt` của refresh token trong DB).
  - TTL của key Redis mốc thu hồi và phiên đã đóng bằng thời hạn refresh token đã cấu hình.
  - Không cấu hình → vẫn 15 phút / 7 ngày (test hiện có giữ nguyên).
  - ✅ _(duyệt 2026-09-27: `TokenLifetimeIntegrationTests` (30 phút / 10 ngày: `exp` và `ExpiresAt` khi đăng nhập và
    khi làm mới, TTL 2 key Redis trong khoảng [kỳ vọng − 120 giây, kỳ vọng]) — đã thử đỏ khi kẹp TTL Redis về 7 ngày,
    access token về 15 phút, refresh token về 7 ngày ở đăng nhập và ở làm mới)_
- [x] `Invalid Configuration Stops Startup` (**integration test**): mỗi giá trị sai sau → app không khởi động, thông báo
  nêu đúng khoá cấu hình: `AccessTokenMinutes` 0 và 61; `RefreshTokenDays` 0 và 31; `LockoutMinutes` 0;
  `MaxFailedAttempts` 0; `SlowRequestThresholdMilliseconds` 0; thiếu `Jwt:Key`. Đối chứng: cấu hình đúng → khởi động
  được.
  - ✅ _(duyệt 2026-09-27: `StartupConfigurationValidationIntegrationTests` (14 ca giá trị sai, thiếu `Jwt:Key`, đối
    chứng; thêm 4 ca cấu hình sai + DB không tới được → dừng ở bước kiểm cấu hình, trước migrate) — đã thử đỏ khi bỏ
    `ValidateOnStart` của từng nhóm, nới cận 60 thành 61, cho phép ngưỡng request chậm = 0, bỏ lệnh kiểm cấu hình
    tường minh hoặc dời nó xuống sau migrate)_
- [x] `Lockout Message Uses Configured Minutes` (**integration test**): `LockoutMinutes` = 2 → thông báo của 403
  `User.AccountLockedTemporarily` ghi 2 phút, ở cả nhánh vừa chạm ngưỡng lẫn nhánh đang bị khoá sẵn; mặc định → 15 phút.
  - ✅ _(duyệt 2026-09-27: `LockoutMessageIntegrationTests` (2 phút ở cả 2 nhánh; mặc định 15 phút) — đã thử đỏ khi
    viết cứng 15 phút ở từng nhánh)_
- [x] `Invalid Rate Limit Or Proxy Configuration Stops Startup` (v0.7, **integration test**): mỗi giá trị sai sau → app
  không khởi động, thông báo nêu đúng khoá cấu hình: `PermitLimit` 0 và `WindowSeconds` 0 của từng policy `Login`,
  `RefreshToken`, `Register`; `PermitLimit` = `abc`; `ForwardedHeaders:KnownProxies` có một phần tử không phải địa chỉ
  IP hoặc một phần tử rỗng (thông báo có cả giá trị sai); `KnownProxies` là giá trị đơn thay cho danh sách. Mỗi ca
  dừng ở bước kiểm cấu hình, trước migrate. Đối chứng: cấu hình đúng → khởi động được, hạn mức và forwarded headers
  chạy như cũ.
  - ✅ _(duyệt 2026-10-03, task C-5a: `StartupConfigurationValidationIntegrationTests` — 0 và -1 cho 6 khoá rate limit,
    `abc` cho `PermitLimit` của 3 policy, proxy `not-an-ip`, `""`, `10.0.0`, `010.0.0.1`, proxy giá trị đơn; mọi ca AC nêu
    đều có biến thể DB không tới được; đối chứng cấu hình đúng và proxy IPv4/IPv6 hợp lệ.
    `RateLimiting_EachPolicyEnforcesItsOwnConfiguredLimit` (mỗi policy đúng hạn mức của nó), `ForwardedHeadersPipelineTests`,
    `Scenario7`. Đã thử đỏ khi: cho hạn mức 0; bỏ `ValidateOnStart` của rate limit (chỉ các ca DB không tới được đỏ); tắt
    kiểm giá trị đơn; tắt kiểm IPv4 đủ 4 số; cho policy dùng hạn mức của policy khác; không bật forwarded headers)_
- [x] `Blank Phone Number Stored As Null` (v0.7, **integration test**): đăng ký và cập nhật hồ sơ với `phoneNumber`
  là `""` hoặc `"   "` → `GET /api/account/me` trả `phoneNumber: null`. Số hợp lệ vẫn lưu như cũ.
  - ✅ _(duyệt 2026-10-04, task C-5b: `Register_WithBlankPhoneNumber_StoresNullAndReturnsNullInProfile` và
    `UpdateProfile_WithBlankPhoneNumber_StoresNullAndReturnsNullInProfile` với `""`, `"   "` (đỏ trên code cũ);
    `UserTests` cho `Create`/`UpdateProfile`; số hợp lệ: `UpdateProfile_WhenValid_UpdatesProfile`. Đã thử đỏ khi:
    `Create` hoặc `UpdateProfile` quay về `phoneNumber?.Trim()`; `.When` của rule số điện thoại luôn đúng)_

### 7.2. Tiêu chí hiện hành v0.8/v0.9 — 7/7 đã nghiệm thu ngày 2026-10-22

**v0.8 — Chuyển đổi định danh & phân quyền HTX (APPROVED 2026-10-20, theo Phụ lục 15.1 kế hoạch T-20261020-domain-model-persistence; Delta v0.9 APPROVED bởi Navigator 2026-10-21).** Căn cứ tích 7 AC dưới đây: mục Definition of Done và Duyệt Navigator “Nghiệm thu delta R1–R4; task DONE” trong [plan Auth Evolution](../../plans/2026-10-21-auth-evolution-identity-transition.md). Build `34-build-repair.txt` 0 warning/0 error; full suites `35-test-suite-run1.txt` và `36-test-suite-run2.txt` mỗi lượt 653 pass, 0 fail/skip, exit0; các trích nguyên văn nằm trong plan. Đây là đồng bộ kết quả đã nghiệm thu, không phải lượt chạy mới; không xác nhận DB dev/thật đã apply hoặc API FE đã reload.

- [x] `Public Registration Removed` (**integration test**): `POST /api/auth/register` bị gỡ bỏ hoàn toàn (404 Not Found); route biến mất khỏi OpenAPI.
- [x] `Login With Unique Username` (**integration test**): `POST /api/auth/login` nhận `{ username, password }`, đăng nhập thành công trả về `AuthResponseDto` trong JSON body (`accessToken`, `refreshToken`, `expiresAt`, `role`).
- [x] `Create Orchard Owner Account (UC-006)` (**integration test**): `POST /api/users/orchard-owners` chỉ cho phép `CooperativeRepresentative`, nhận `{ username, email, fullName, phoneNumber?, initialPassword, orchardId }`, tạo User mới có `Role = Roles.OrchardOwner` và gán nguyên tử `MemberOrchards.OwnerId = newUser.Id`.
- [x] `Duplicate Username / Email Rejection` (**integration test**): Username trùng lặp trả 409 `User.UsernameAlreadyExists`; Email trùng lặp trả 409 `User.EmailAlreadyExists` ở nhánh pre-check. Nhánh tranh chấp đồng thời tại cơ sở dữ liệu (unique constraint race condition) trả 409 `Common.UniqueConstraintViolation` theo Unit of Work hiện hữu (delta v0.9).
- [x] `Orchard Already Has Owner Rejection` (**integration test**): Vườn đã có chủ vườn (`MemberOrchards.OwnerId != null`) trả 409 với mã lỗi `MemberOrchard.AlreadyHasOwner` theo Domain Catalog đã nghiệm thu (delta v0.9).
- [x] `Redis Lockout Key Hashed By Username` (**integration test**): Khóa tài khoản và đếm lần sai băm theo username chuẩn hóa (`ComputeUsernameHash`).
- [x] `JWT Claims Specification` (**unit test / integration test**): Access token chứa đúng 7 claims chuẩn (`sub`, `nameid`, `email`, `role`, `jti`, `sid`, `iat_ms`), không chứa claim suy diễn sai `token_version`.

> **Lưu ý chuyển đổi:** tài khoản đã seed trước v0.3 không tự đổi mật khẩu; migration Phase1B chỉ chuyển username/role theo plan đã duyệt, không thay mật khẩu. Cấu hình bí mật nằm ngoài SPEC/repo. Không tự xoá DB, đọc User Secrets hoặc reseed để đồng bộ hồ sơ.

---

## 8. Ngoài phạm vi (Out of Scope)

- KHÔNG triển khai gửi email kích hoạt tài khoản hay OTP qua SMS trong slice này (để giữ slice tinh gọn và tập trung; email sender sẽ làm ở feature chuyên biệt).
- KHÔNG làm đăng nhập mạng xã hội (Google / Facebook OAuth) trong slice này.
- KHÔNG làm 2FA trong slice này.

---

## 9. Chi tiết Thay đổi Kỹ thuật v0.8 (APPROVED 2026-10-20)

### 9.1. Hợp đồng API
1. **Gỡ bỏ:** `POST /api/auth/register` cùng các DTO/Command `RegisterCommand`, `RegisterCommandHandler`, `RegisterCommandValidator`.
2. **Cập nhật:** `POST /api/auth/login` nhận payload `{ "username": "string", "password": "string" }`, trả về `AuthResponseDto` trong body JSON:
   ```json
   {
     "accessToken": "string",
     "refreshToken": "string",
     "expiresAt": "datetimeoffset",
     "role": "string"
   }
   ```
3. **Bổ sung:** `POST /api/users/orchard-owners` (`[Authorize(Roles = Roles.CooperativeRepresentative)]`) với payload:
   ```json
   {
     "username": "string",
     "email": "string",
     "fullName": "string",
     "phoneNumber": "string?",
     "initialPassword": "string",
     "orchardId": "guid"
   }
   ```
   - Phản hồi lỗi theo ProblemDetails (RFC 9457):
     + HTTP 400 Bad Request: Lỗi validation dữ liệu đầu vào (`validationErrors`).
     + HTTP 401 Unauthorized: Chưa xác thực danh tính.
     + HTTP 403 Forbidden: Không có vai trò `CooperativeRepresentative`.
     + HTTP 404 Not Found: `MemberOrchard.NotFound` khi `orchardId` không tồn tại trong hệ thống.
     + HTTP 409 Conflict:
       * `MemberOrchard.AlreadyHasOwner`: Vườn thành viên đã được phân công chủ vườn (`MemberOrchards.OwnerId != null`) (delta v0.9).
       * `User.UsernameAlreadyExists`: Username gửi lên đã tồn tại ở bước pre-check (delta v0.9).
       * `User.EmailAlreadyExists`: Email gửi lên đã tồn tại ở bước pre-check (delta v0.9).
       * `Common.UniqueConstraintViolation`: Tranh chấp đồng thời vi phạm Filtered Unique Index tại cơ sở dữ liệu (`IX_Users_Username`, `IX_Users_Email`, hoặc `IX_MemberOrchards_OwnerId`) (delta v0.9).
       * `Common.ConcurrencyConflict`: Tranh chấp đồng thời cập nhật vườn qua concurrency token `RowVersion`.

### 9.2. Mô hình Dữ liệu & Persistence
- Cột `Username` (`varchar(50)`, NOT NULL) trên bảng `Users` kèm Filtered Unique Index: `CREATE UNIQUE INDEX IX_Users_Username ON Users(Username) WHERE [IsDeleted] = 0;`.
- Cột `Role` (`nvarchar(50)`, NOT NULL) nhận các giá trị chuẩn: `CooperativeRepresentative`, `OrchardOwner`.
- Bảng `MemberOrchards` có cột `OwnerId` (Guid, NULLABLE) là FK trỏ tới `Users(Id)` kèm Filtered Unique Index: `CREATE UNIQUE INDEX IX_MemberOrchards_OwnerId ON MemberOrchards(OwnerId) WHERE [OwnerId] IS NOT NULL;` (mỗi chủ vườn chỉ quản lý tối đa một vườn theo GBR-12).

### 9.3. Redis Security Keys & JWT Claims
- Key đếm sai: `{KeyPrefix}:auth:login-fail:{usernameHash}`
- Key khóa đăng nhập: `{KeyPrefix}:auth:lockout:{usernameHash}`
- Trong đó: `usernameHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(username.Trim().ToLowerInvariant())));`
- 7 Claims chuẩn trong Access Token: `sub`, `nameid`, `email`, `role`, `jti`, `sid`, `iat_ms`.

