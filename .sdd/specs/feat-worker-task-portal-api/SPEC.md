# SPEC — Cổng Nhân Công Thời Vụ, Thư Mời & Truy Xuất Lịch Sử Hoàn Thành (Worker Portal API — `UC-056`, `UC-059 – UC-062`)

> **Version:** 1.0.0  
> **Owner:** hhh10234  
> **Issue:** #57  
> **Ngày:** 2026-11-25  
> **Status:** APPROVED DESIGN (Issue #57 — Worker Portal SPEC CORE v1.0.0; source, migration, NUnit và runtime vẫn ở trạng thái Not Run / UNVERIFIED)  
> **Phạm vi tài liệu:** Đặc tả kỹ thuật lõi (**SPEC CORE**) phía Backend cho phân hệ Worker Portal (`UC-056`, `UC-059`, `UC-060`, `UC-061`, `UC-062`). Hợp nhất hợp đồng API, bảo mật, giao dịch và read model đã chốt thiết kế — **không** chứng nhận mã nguồn, migration SQL, `openapi.json`, test report hoặc runtime đã triển khai/chạy đạt.

---

## 1. Bối cảnh, Mục tiêu & Quyết định đã khóa

### 1.1. Bối cảnh & Mục tiêu nghiệp vụ
Phân hệ Worker Portal cho phép Chủ vườn (`OrchardOwner`) phát hành/thu hồi thư mời truy cập công việc qua liên kết/QR (`UC-056`) và cho phép nhân công thời vụ không có tài khoản `Users` tham gia thi công đúng một công việc được mời (`UC-059`), xem thông tin công việc không chứa chi phí (`UC-060`), ghi nhận cập nhật tiến độ kèm cờ sự cố không biến động tồn kho (`UC-061`), tải ảnh thực địa và báo cáo hoàn thành (`UC-062`), đồng thời đọc đầy đủ lịch sử báo cáo hoàn thành (`Current` và `History`) theo cơ chế projection có giới hạn và neo nhất quán `X-History-RowVersion`.

Tài liệu kế thừa Domain & Persistence đã duyệt tại `feat-care-task/SPEC.md` (`v1.2.2`), đồng bộ ranh giới hạ tầng ảnh tại `feat-care-task-execution-verification-api/SPEC.md` (`v1.0.0`, Issue #50), và tuân thủ nguyên văn các chính sách đã được đồng bộ hai repo BE–FE tại `D:\HQSCare_Server\CONSTITUTION.md` (`v1.2` bổ sung R1–R3), `ADR-022` (BE) và `ADR-FE-009` (FE).

### 1.2. Tổng hợp các quyết định đã khóa (User & Group Locked Decisions, `2026-11-23 .. 2026-11-25`)
Mọi phần triển khai và kiểm thử sau này **BẮT BUỘC** tuân thủ đúng các quyết định đã chốt dưới đây, không mở cơ chế song song:

1. **Quyền mở đề xuất & Chủ sở hữu thực hiện:** `"Cho phép tất cả"` (hoàn thiện đồng bộ đề xuất tương thích & `SPEC CORE` cho Worker Portal); **Assignee:** `hhh10234`.
2. **Phương án Numeric & Pagination (`Phương án A — LOCKED`):**
   - Giữ nguyên **8 trường numeric công khai mới** thuộc nhóm Completion History & Subresources là kiểu `Int64` (`integer` / `format: int64` trong OpenAPI, truyền JSON `number` theo `JsonNumberHandling.Strict`) kèm cận trên an toàn toán học JavaScript **`<= 9,007,199,254,740,991` (`2^53 - 1`, `Number.MAX_SAFE_INTEGER`)** được kiểm tại Application/Domain/Projection.
   - **Không sửa** `PaginationMetadata.cs` (`Int32`) và `PaginatedList<T>.cs` hiện hữu dùng chung toàn hệ thống; định nghĩa cặp model tách biệt `WorkerPortalPaginationMetadata` và `WorkerPortalPaginatedList<T>` với đúng shape JSON công khai duy nhất `{ items, metadata }` theo `CONSTITUTION.md` Điều 3.
3. **Đồng bộ chính sách `R1–R3` (`Nhóm đã đồng thuận` & `ACCEPTED POLICY DOCUMENT SYNC R1–R3 BE–FE`):**
   - **R1:** Chỉ duy nhất endpoint `POST /api/worker-portal/bootstrap` là public auth exchange hẹp (`// PUBLIC ENDPOINT`), xác minh invitation capability để phát `WorkerJoin` JWT; không tạo `Worker`, `CareTaskWorker` hay thay đổi dữ liệu nghiệp vụ; `Join` và mọi mutation tiếp theo bắt buộc xác thực JWT đúng purpose và task scope.
   - **R2:** `ICurrentUser` giữ `Id`/`IdOrNull` mang nghĩa `User ID` (trả `null`/`throw` cho Worker) và phân biệt `ActorContext` (`User`, `WorkerJoin`, `WorkerTask`, `WorkerRecovery`) từ principal đã xác thực; audit dùng `ActorType.WorkerToken`, `ChangedBy = null`, `WorkerId` nằm ở thực thể nghiệp vụ; cấm tạo `Users` giả hoặc nhét `WorkerId`/`sid` vào `User` FK.
   - **R3:** Trạng thái bảo mật Worker (`WorkerTaskSecurityState`, session, attempt, issuance outcome, rejoin request/grant, admission reservation) dùng **SQL làm authority** (ngoại lệ phạm vi hẹp đối với `ADR-018`) để commit nguyên tử cùng `CareTask`/`CareTaskWorker`/projection/audit dưới **outer coordinator** và một `UnitOfWork` `SaveChanges`, dispatch sau confirmed commit và xử lý `CommitUnknown` qua fresh lookup dưới khóa; Redis giữ nguyên cho Owner revocation và distributed rate limiter/lease.
4. **Kiến trúc xác thực `P1` & Rejoin do Chủ vườn xác nhận (`Owner-assisted Rejoin`):**
   - Áp dụng **P1** (tách `bootstrap` phát `WorkerJoin` khỏi `join` nghiệp vụ; loại bỏ phương án P2).
   - Khi mất phiên hoặc số điện thoại `(MemberOrchardId, PhoneNumber)` trùng với `Worker` đã có trong vườn, không tự cấp phiên cũ qua tên/số điện thoại, không dùng SMS/OTP, không cập nhật đè `Worker.Name`/`PhoneNumber` cũ: bắt buộc đi qua luồng yêu cầu nối lại (`WorkerRejoinRequest`) do Chủ vườn đối chiếu thủ công và duyệt bằng `selectedWorkerId`.
   - Sau `Complete -> Rework`, generation bảo mật cũ đóng vĩnh viễn và phiên cũ **không** được hồi sinh; ảnh staging chưa `Complete` của phiên cũ **không** tự chuyển sang phiên mới.
5. **Thời hạn phiên & request cố định (UTC từ `TimeProvider`, không sliding/refresh):**
   - `WorkerJoin` JWT: **5 phút** từ thời điểm phát hành.
   - `WorkerTask` JWT & `WorkerPortalSession`: **8 giờ absolute** từ thời điểm commit `Join` hoặc `Redeem`; hết hạn hoặc bị revoke thì phải qua luồng nối lại mới, chấp nhận trade-off thời gian sống của bearer token tới khi bị vô hiệu hóa.
   - `WorkerRecovery` request & JWT: **15 phút** cố định từ commit tạo request; `Approve`/`Poll` không gia hạn TTL.
   - `Invitation`: Không áp TTL 24h; hiệu lực theo trạng thái mở của `CareTask` (`Scheduled` | `InProgress`), `ExecutionMethod.Worker`, `IsInvitationActive == true` và `InvitationGeneration` hiện hành; revoke/đóng/rework vô hiệu hóa generation cũ ngay tại commit.
6. **Phân bổ Admission Rejoin `2 + 1`:**
   - Tối đa **3** outstanding recovery slots cho mỗi `CareTask`: **2 public** slots (`Pending`/`Approved` còn hạn chưa gắn seat reserved) + **1 Owner-reserved** seat (gồm reservation hold còn hạn hoặc request `Pending`/`Approved` còn hạn trên seat reserved). Không hàng đợi (`queue = 0`). Public **không** được chiếm seat reserved kể cả khi đang trống.
7. **Lưu giữ & Redact PII bản sao Recovery (`<= 7 ngày`):**
   - Bản sao `requestedName` / `requestedPhone` trên `WorkerRejoinRequest` có hạn giữ tối đa **7 ngày** từ `effectiveTerminalAt` (`piiDeleteDueAt = effectiveTerminalAt + 7 ngày`); mục tiêu vận hành đề xuất chạy sớm tại `+24 giờ` (cảnh báo khi trễ mục tiêu, vi phạm `7 ngày` là sự cố PII).
   - `CanonicalName` / `CanonicalPhoneNumber` của Join attempt intent chỉ lưu phục vụ so idempotency trong đúng lifetime `WorkerJoin` (**5 phút**) và bị redact ngay sau khi `WorkerJoin` hết hạn.
   - Không xóa `Worker` master, `CareTaskWorker`, `ProgressUpdate`, `CompletionPayload`, `ChangeHistory` hợp lệ hoặc `Attachment` đã tham chiếu.
8. **Baseline pilot & Bảng Rate Limiting `C2`:**
   - Chấp nhận baseline pilot làm ngưỡng mục tiêu (`10` task đồng thời × `5` thiết bị = `50` thiết bị; tối đa `4` task × `5` = `20` thiết bị chung 1 NAT/Wi-Fi) và toàn bộ bảng fixed-window 60 giây `C2` (`QueueLimit = 0`, fail-closed `429` + `Retry-After`, outage `503`). *(Lưu ý: `C3` bounds là candidate baseline có điều kiện chờ đo lường/hạ tầng thực tế).*
9. **Chính sách Restore Fallback:**
   - Khi khôi phục DB/backup mà thiếu nguồn đối chiếu revocation hoặc deadline PII đầy đủ: (a) cấp fence `restoreEpoch` mới trước khi mở lại phục vụ, **vô hiệu hóa toàn bộ** token/session/attempt/request/grant/receipt/reservation và invitation tiền-restore; (b) **redact toàn bộ** bản sao recovery PII và Join intent tiền-restore trước khi reopen. Giữ nguyên `Worker`, `CareTaskWorker`, `ProgressUpdate`, `CompletionPayload` và ảnh đã tham chiếu.
10. **Hiển thị ảnh Owner-origin (`E3.O`) & Đọc đầy đủ lịch sử (`E3.L`):**
    - `E3.O` ("Cho xem ảnh referenced"): `WorkerTask` hợp lệ được phép xem ảnh do Chủ vườn tải lên (`ActorType.User`) **đã tham chiếu** trong `Current` hoặc `History` của đúng task được giao (kể cả dữ liệu legacy khi đủ bằng chứng tham chiếu/provenance); **cấm** đọc ảnh staging của Chủ vườn hoặc ảnh ngoài task.
    - `E3.L` ("Thiết kế đọc đầy đủ"): Đọc toàn văn `CompletionNotes` / `ReworkReason` và toàn bộ ảnh hợp lệ của `Current`/`History` (bao gồm dữ liệu legacy vượt `10` ảnh hoặc `500` ký tự) qua mô hình projection transactional và 4 endpoint subresource (`photos`, `text-chunks` tối đa `2048` Unicode scalar values/chunk). Giữ nguyên giới hạn ghi ở `Complete` (`1..10` ảnh, `completionNotes <= 500`).

---

## 2. Actor, Authentication Schemes, Phân quyền & Cách ly Đa Vườn

### 2.1. Danh sách Actor & Authentication Schemes
| Actor / Scheme | Mục đích & Route áp dụng | Nguồn xác thực (`ICurrentUser.ActorContext`) | Thuộc tính `ICurrentUser` & Ràng buộc |
| --- | --- | --- | --- |
| **`OrchardOwner`** (`Bearer` User JWT hiện hữu) | 7 endpoints quản lý thư mời, hàng đợi & duyệt/từ chối/giữ chỗ nối lại trên `CareTasksController` | `ActorContext.User(userId, sid)` | `[Authorize(Roles = Roles.OrchardOwner)]`; `Id` = `UserId`; kiểm tra sở hữu `MemberOrchard.OwnerId == currentUser.Id`, foreign/missing trả `404 CareTask.NotFound`. |
| **Anonymous Public Exchange** (`// PUBLIC ENDPOINT`) | Duy nhất `POST /api/worker-portal/bootstrap` | Không có User/Worker principal | Bắt buộc `[AllowAnonymous]` kèm comment `// PUBLIC ENDPOINT` giải trình đúng `CONSTITUTION.md` Điều 1 & `ADR-022`. Chỉ kiểm invitation token, rate limit và phát `WorkerJoin`. |
| **`WorkerJoin`** (JWT Scheme riêng) | `POST /api/worker-portal/tasks/{id}/join`, `POST /api/worker-portal/tasks/{id}/rejoin-requests` | `ActorContext.WorkerJoin(bootstrapSid, taskId, generation)` | TTL `5m`. `Id` throws, `IdOrNull = null`. Không có quyền đọc detail/ảnh/progress/complete hoặc gọi Owner/Recovery endpoints. |
| **`WorkerRecovery`** (JWT Scheme riêng) | `GET /api/worker-portal/tasks/{id}/rejoin-requests/{requestId}`, `POST .../rejoin-requests/{requestId}/redeem` | `ActorContext.WorkerRecovery(sid, requestId, taskId, generation)` | TTL `15m`. `Id` throws, `IdOrNull = null`. Chỉ truy vấn trạng thái và chuộc phiên của đúng `requestId` & `taskId` được gắn trong token. |
| **`WorkerTask`** (JWT Scheme riêng) | Tất cả 13 endpoints đọc/tác nghiệp task, tiến độ, ảnh, hoàn thành, `current-completion`, `completion-history` và 4 subresources | `ActorContext.WorkerTask(workerId, sid, taskId, generation)` | TTL `8h` absolute. `Id` throws, `IdOrNull = null`. Phải khớp `taskId` trên route với `taskId` trong token và trạng thái SQL hiện hành. |

**Actor KHÔNG thuộc phạm vi:** `Admin`, `CooperativeRepresentative`, `OrchardOwner` truy cập trực tiếp `/api/worker-portal/*`, `Worker` truy cập `/api/care-tasks/*`, các endpoint tài chính/giá vốn/tồn kho (`UC-074`, `UC-057`, `UC-058`).

### 2.2. Yêu cầu chuẩn Token JWT Worker & Vòng đời Khóa (`EARS`)
- **SEC-WP-01:** THE hệ thống SHALL đăng ký 3 authentication scheme độc lập (`WorkerJoin`, `WorkerRecovery`, `WorkerTask`) với `Issuer` riêng khỏi Owner JWT, `Audience` riêng cho từng purpose, danh sách ký `HS256` cố định (`alg=none` bị từ chối), `ClockSkew = TimeSpan.Zero`, entropy khóa ký tối thiểu `32` random bytes, và ánh xạ `kid` chỉ qua cấu hình tin cậy nội bộ (cấm `jku`, `x5u`, tự chọn scheme theo payload chưa xác thực).
- **SEC-WP-02:** THE hệ thống SHALL gắn các claims bắt buộc vào mọi JWT Worker: `sub` (server session/attempt id, không phải `UserId` hay số điện thoại), `sid`, `taskId`, `generation`, `purpose`, `restoreEpoch`, `jti`, `iat`, `nbf`, `exp`; `WorkerTask` bổ sung `workerId`; `WorkerRecovery` bổ sung `requestId`.
- **SEC-WP-03:** WHERE request không mang JWT, mang JWT sai chữ ký/issuer/audience/hết `exp` hoặc dùng sai scheme trên endpoint đích, THE hệ thống SHALL trả về `401 Unauthorized` với `errorCode = "Auth.Unauthorized"` và header `WWW-Authenticate: Bearer`. Không đánh dấu lỗi auth thành `403` và không rò dữ liệu lỗi `WorkerPortal.CredentialRejected`.
- **SEC-WP-04:** WHERE JWT đúng scheme/chữ ký/hạn nhưng đối chiếu SQL authority (`WorkerTaskSecurityState`, `WorkerPortalSession`, `WorkerRejoinRequest`, `CareTask`, `CareTaskWorker`, `WorkerSecurityRoot`) cho thấy session/grant đã thu hồi/hết hạn, sai `InvitationGeneration`, sai `RestoreEpoch`, task đã đóng (`Completed`/`Verified`/`Cancelled`) hoặc đổi sang `Personal`, THE hệ thống SHALL trả về `401 Unauthorized` với `errorCode = "WorkerPortal.CredentialRejected"`.
- **SEC-WP-05:** WHERE principal xác thực hợp lệ theo một Worker scheme nhưng thiếu policy/purpose của endpoint gọi (ví dụ dùng `WorkerJoin` gọi `GET /tasks/{id}` hoặc `WorkerRecovery` gọi `/progress-updates`), THE hệ thống SHALL trả về `403 Forbidden` với `errorCode = "Auth.Forbidden"`.
- **SEC-WP-06:** WHERE principal `WorkerJoin`/`WorkerRecovery`/`WorkerTask` hợp lệ gọi route có `{id}` khác `taskId` được gắn trong claim hoặc task không tồn tại, THE hệ thống SHALL trả về `404 Not Found` với `errorCode = "CareTask.NotFound"` (mã hóa che giấu tài nguyên ngoại lai theo `CONSTITUTION.md` Điều 1).
- **SEC-WP-07:** THE hệ thống SHALL bỏ qua kiểm tra `User.PasswordChanged` đối với các Worker principal (vì `IdOrNull == null`) trong `AuthorizationMiddlewareResultHandler`, đồng thời giữ nguyên toàn vẹn cổng này cho `User` JWT.
- **SEC-WP-08:** THE hệ thống SHALL sử dụng purpose-separated ASP.NET Core Data Protection với persistent shared key ring giữa các node và mã hóa tĩnh cho `InvitationProtectedToken`; khi giải mã thất bại hoặc key bị mất/compromise, hệ thống SHALL fail-closed (`503 WorkerPortal.SecurityStateUnavailable`) và KHÔNG tự sinh lại link khác khi `GET`.
- **SEC-WP-09:** THE hệ thống SHALL giữ ít nhất một retiring signing key per purpose tới hạn cuối lớn nhất giữa: (a) `MAX(exp)` của các token đã persist theo `kid` đó, và (b) hạn cuối mà một token đầu vào còn hiệu lực được phép replay để materialization token kết quả ký bằng `kid` đó; **nhưng** đối với `kid` nằm trong danh mục thu hồi khẩn cấp (*emergency rejected-key catalog*), hệ thống SHALL reject ngay cả validation và replay mà không chờ TTL.

---

## 3. Hợp đồng API (Routes, HTTP Wire Contract, DTOs & Validation)

### 3.1. Quy tắc Route & Wire Chung
- **WIRE-01 (No Inline Route Constraints):** Mọi route mới trên `CareTasksController` và toàn bộ route trên `WorkerPortalController` **KHÔNG** dùng inline `:guid` hoặc `:long` route constraint (ví dụ dùng `{id}`, `{requestId}`, `{photoId}`, `{historyOrdinal}`) để các giá trị sai định dạng đi qua model binding và trả về `400 Bad Request` (`Common.ValidationFailed` + `Common.InvalidInputType`), tuyệt đối không bị ASP.NET Routing rớt thành generic `404`.
- **WIRE-02 (Media Type, JSON & Timestamp):** Body request/response dùng `application/json` (trừ upload multipart và download binary ảnh), camelCase, `JsonNumberHandling.Strict` (cấm số dạng chuỗi trong body JSON), enum **bắt buộc truyền chuỗi** tên thành viên hợp lệ (cấm số nguyên cho `IssueFlag`), ngày dùng `yyyy-MM-dd` (`DateOnly` múi giờ Việt Nam `UTC+7`), timestamp dùng UTC `DateTimeOffset` ISO-8601. Mọi lỗi trả `application/problem+json` (RFC 9457) với `{ type, title, status, detail, errorCode, traceId }` (kèm `errors` và `validationErrors` khi `400`).
- **WIRE-03 (Strict Unknown/Duplicate JSON & Body Guard cho DTO Worker):** Mọi JSON endpoint dưới `/api/worker-portal/...` SHALL áp giới hạn payload thân request tối đa `16 KiB`, độ sâu JSON tối đa `16`, tối đa `20` validation error items trả về; từ chối JSON chứa key trùng lặp (kể cả khác hoa/thường -> `400 WorkerPortal.DuplicateField`) hoặc property lạ ngoài contract (`400 WorkerPortal.UnknownField`, tuyệt đối không echo giá trị nhạy cảm), cũng như root JSON `null` (`400 Common.InvalidInput`). `POST .../photos` dùng multipart budget riêng `12 MiB`.
- **WIRE-04 (Headers Bảo mật & Không Cache):** Mọi response chứa credential, bootstrap, join, recovery poll/redeem, owner invitation, completion history/current/subresources, photo stream của Worker và các lỗi Worker SHALL đặt `Cache-Control: no-store` và `X-Content-Type-Options: nosniff`. Cấm tuyệt đối truyền `invitationToken` hay Worker JWT qua URL path hoặc query string.

### 3.2. Danh mục Toàn bộ 26 Endpoints (`7` Owner + `19` Worker Portal)

#### Nhóm A — OrchardOwner Endpoints (trên `CareTasksController`, `[Authorize(Roles = Roles.OrchardOwner)]`)
| # | Method & Route | OperationId | Auth / Input | Success & Behavior |
| --- | --- | --- | --- | --- |
| **O1** | `POST /api/care-tasks/{id}/worker-invitation` | `CareTasks_CreateOrReturnWorkerInvitation` | User (`OrchardOwner`); body `{ rowVersion }` | `201 Created` (`Location` tới `CareTasks_GetWorkerInvitation`) nếu tạo mới/sau revoke/rework; `200 OK` nếu trả lại thư mời đang active cùng generation hiện hành; trả `WorkerInvitationResponseDto` (`Cache-Control: no-store`). |
| **O2** | `GET /api/care-tasks/{id}/worker-invitation` | `CareTasks_GetWorkerInvitation` | User (`OrchardOwner`); không body | `200 OK` giải mã `InvitationProtectedToken` của generation đang active (không tự rotate/tạo mới). Nếu chưa tạo hoặc `!IsInvitationActive` -> `404 WorkerPortal.InvitationNotFound`. |
| **O3** | `POST /api/care-tasks/{id}/worker-invitation/revoke` | `CareTasks_RevokeWorkerInvitation` | User (`OrchardOwner`); body `{ rowVersion }` | `200 OK` `RevokeWorkerInvitationResponseDto` (`invitationActive: false`). Vô hiệu hóa atomic thư mời + toàn bộ token/attempt/request/grant/reservation thuộc generation hiện tại. Nếu đã inactive cùng `rowVersion` hợp lệ -> no-op idempotent `200 OK` không rotate generation. Không dùng `DELETE`/`If-Match`. |
| **O4** | `GET /api/care-tasks/{id}/worker-rejoin-requests` | `CareTasks_GetWorkerRejoinRequests` | User (`OrchardOwner`); query `{ pageNumber=1, pageSize=20 }` | `200 OK` `PaginatedList<WorkerRejoinRequestItemDto>` (chuẩn `Int32` `{ items, metadata }` theo Điều 3, bounded `offset <= 10,000`, chỉ trả `Pending` và `Approved` còn hạn; loại ngay các request terminal/hết hạn), kèm `taskRowVersion` trên từng item (và header `X-Task-RowVersion` trên response `200`). Sort `(createdAt DESC, requestId ASC)`. |
| **O5** | `POST /api/care-tasks/{id}/worker-rejoin-requests/{requestId}/approve` | `CareTasks_ApproveWorkerRejoinRequest` | User (`OrchardOwner`); body `{ requestRowVersion, taskRowVersion, selectedWorkerId }` | `200 OK` `WorkerRejoinDecisionResponseDto`. Tạo grant trên request (`Pending -> Approved`), không đổi `RequestedName`/`RequestedPhone`, không cấp Worker JWT cho Owner, không gia hạn `ExpiresAt` 15 phút. |
| **O6** | `POST /api/care-tasks/{id}/worker-rejoin-requests/{requestId}/deny` | `CareTasks_DenyWorkerRejoinRequest` | User (`OrchardOwner`); body `{ requestRowVersion, taskRowVersion }` | `200 OK` `WorkerRejoinDecisionResponseDto` (`Pending -> Denied`), ghi `EffectiveTerminalAt = now`, tính `PiiDeleteDueAt = now + 7 ngày`, giải phóng seat tương ứng ngay. |
| **O7** | `POST /api/care-tasks/{id}/worker-rejoin-admission-reservations` | `CareTasks_ReserveWorkerRejoinAdmission` | User (`OrchardOwner`); body `{ admissionReceiptId, taskRowVersion }` | `200 OK` `WorkerRejoinAdmissionReservationDto`. Giữ seat Owner-reserved (`seat 1` trong `2+1`) cho `admissionReceiptId` hợp lệ với `ExpiresAt = min(receipt.ExpiresAt, bootstrapExpiresAt)`. Replay cùng receipt còn hạn & đúng `taskRowVersion` trả cùng kết quả. |

#### Nhóm B — Worker Portal Endpoints (trên `WorkerPortalController`, `[Route("api/worker-portal")]`)
| # | Method & Route | OperationId | Scheme / Input | Success & Behavior |
| --- | --- | --- | --- | --- |
| **W1** | `POST /api/worker-portal/bootstrap` | `WorkerPortal_Bootstrap` | `[AllowAnonymous]` (`// PUBLIC ENDPOINT`); body `{ invitationToken }` (43 ký tự canonical base64url của 32 bytes) | `200 OK` `WorkerBootstrapResponseDto`: `{ accessToken, tokenType: "Bearer", expiresAt, admissionReceiptId }`. Tạo `WorkerJoin` session/attempt (`5m`) và `admissionReceiptId`. Không echo `taskId`, `name`, `phone`, metadata task. Mọi invitation sai/thiếu/inactive/closed trả đồng nhất `401 WorkerPortal.InvitationRejected`. |
| **W2** | `POST /api/worker-portal/tasks/{id}/join` | `WorkerPortal_JoinTask` | `WorkerJoin`; body `{ name, phoneNumber }` | `201 Created` (`Location` tới `WorkerPortal_GetTaskDetail`) + `WorkerJoinSessionDto` nếu tạo mới `Worker` / ghép mới `CareTaskWorker`; `202 Accepted` + `WorkerRecoveryReceiptDto` (`WorkerRecovery` JWT `15m`) nếu trùng `(MemberOrchardId, PhoneNumber)` cần Owner xác nhận (tiêu thụ slot `2 public`); `200 OK` replay cùng `sid` + cùng canonical `(Join, trimmedName, trimmedPhone)`. Nếu có reserved hold còn hạn -> `409 WorkerPortal.AdmissionRequiresExplicitRejoin`. |
| **W3** | `POST /api/worker-portal/tasks/{id}/rejoin-requests` | `WorkerPortal_CreateRejoinRequest` | `WorkerJoin`; body `{ name, phoneNumber }` | `202 Accepted` + `WorkerRecoveryReceiptDto` (`WorkerRecovery` JWT `15m`). Nếu `sid` có reserved hold còn hạn -> chuyển nguyên tử hold sang reserved seat; nếu không -> dùng `2 public` slots. Cùng `sid` + cùng canonical `(ExplicitRejoin, trimmedName, trimmedPhone)` replay `202` cùng receipt; khác intent -> `409 WorkerPortal.JoinIntentMismatch`. |
| **W4** | `GET /api/worker-portal/tasks/{id}/rejoin-requests/{requestId}` | `WorkerPortal_GetRejoinRequestStatus` | `WorkerRecovery`; không body | `200 OK` `WorkerRejoinStatusResponseDto` (`{ requestId, status, expiresAt }`). Chỉ trả trạng thái không PII; không làm mới TTL. |
| **W5** | `POST /api/worker-portal/tasks/{id}/rejoin-requests/{requestId}/redeem` | `WorkerPortal_RedeemRejoinRequest` | `WorkerRecovery`; **không body** (body non-empty -> `400 WorkerPortal.Body.NotAllowed`) | `201 Created` (`Location` tới `WorkerPortal_GetTaskDetail`) + `WorkerJoinSessionDto` (`WorkerTask` JWT `8h` absolute). Đóng các `WorkerTask` session cũ của cùng `(taskId, selectedWorkerId)` và `Invalidated` mọi `Approved` grant khác chưa redeem cho cùng `(taskId, selectedWorkerId, generation)`. Replay cùng credential trong hạn trả `200 OK` cùng `WorkerTask` JWT (`sid`/`iat`/`nbf`/`exp` giữ nguyên, không gia hạn). |
| **W6** | `GET /api/worker-portal/tasks/{id}` | `WorkerPortal_GetTaskDetail` | `WorkerTask`; không body | `200 OK` `WorkerTaskDetailDto`: scalar allowlist `{ id, taskType, status, executionDate, startedAt, workInstructions, notes, reworkReason, rowVersion, target }`. Nhãn luống trong target dùng tên; ID sẵn có và scope không đổi. **Cấm** trả `TotalLaborCost`, `LaborCostNote`, đơn giá, danh bạ Worker, `OwnerId`. |
| **W7** | `GET /api/worker-portal/tasks/{id}/progress-updates` | `WorkerPortal_GetProgressUpdates` | `WorkerTask`; query `{ pageNumber=1, pageSize=20 }` | `200 OK` `PaginatedList<WorkerProgressUpdateItemDto>` (`Int32`, `offset <= 10,000`). Sort `(updatedAt DESC, id ASC)`. |
| **W8** | `POST /api/worker-portal/tasks/{id}/progress-updates` | `WorkerPortal_CreateProgressUpdate` | `WorkerTask`; body `{ note, issueFlag, rowVersion }` | `201 Created` (`Location`: `/api/worker-portal/tasks/{id}?progressId={progressId}`) + `WorkerProgressUpdateResponseDto` (`rowVersion` mới sau commit). Bản ghi đầu tiên chuyển `Scheduled -> InProgress`, giữ `IsInvitationActive`. **Không** làm biến động tồn kho (`GBR-92`). |
| **W9** | `GET /api/worker-portal/tasks/{id}/resources` | `WorkerPortal_GetResources` | `WorkerTask`; query `{ pageNumber=1, pageSize=20 }` | `200 OK` `PaginatedList<WorkerResourceItemDto>` (`Int32`, `offset <= 10,000`). Chỉ trả `{ inventoryItemId, name, unit, plannedQuantity }`, sort `inventoryItemId ASC`. Tuyệt đối không lộ tồn kho, thiếu hụt, đơn giá hay thành tiền. |
| **W10** | `GET /api/worker-portal/tasks/{id}/target-plants` | `WorkerPortal_GetTargetPlants` | `WorkerTask`; query `{ pageNumber=1, pageSize=20 }` | `200 OK` `PaginatedList<WorkerTargetPlantItemDto>` (`Int32`, `offset <= 10,000`). Sort `plantId ASC`; nhãn luống là `rowName`, giữ `plantCode` số vị trí. |
| **W11** | `POST /api/worker-portal/tasks/{id}/photos` | `WorkerPortal_UploadPhoto` | `WorkerTask`; `multipart/form-data` đúng 1 file section `file`; optional header `Idempotency-Key` (`<= 64` ký tự) | `201 Created` (`Location` tới `WorkerPortal_GetPhoto`) + `WorkerAttachmentDto`; verified replay -> `200 OK`. Tái dụng pipeline streaming/decode/CAS Issue #50 với binding Worker (`ActorType.WorkerToken`, `UploadedBy = null`, `WorkerId`, `sid`, `generation`). |
| **W12** | `GET /api/worker-portal/tasks/{id}/photos/{photoId}` | `WorkerPortal_GetPhoto` | `WorkerTask`; header `Accept: image/*` hoặc `*/*` | `200 OK` binary stream (`image/jpeg`, `image/png`, `image/webp`); `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`, `Content-Disposition: inline`. Trả ảnh staging của **chính session hiện tại** HOẶC ảnh đã tham chiếu trong `Current`/`History` (bao gồm Worker-origin và **Owner-origin** theo `E3.O`). Thiếu/foreign/staging Worker khác/staging Owner -> `404 CareTask.NotFound`. |
| **W13** | `POST /api/worker-portal/tasks/{id}/complete` | `WorkerPortal_CompleteTask` | `WorkerTask`; body `{ photoAttachmentIds, completionNotes?, rowVersion }` | `200 OK` `WorkerCompleteTaskResponseDto` (`status: "Completed"`, **không** `Verified`). Kiểm tra 1..10 ảnh thuộc **chính session/generation hiện tại**, chưa referenced (`ReusedHistoricPhoto` / `InvalidAttachment`), CAS claim + update `CareTask` (`ReportCompletion`) + cập nhật projection (`E2`) + đóng `IsInvitationActive` & generation hiện tại + audit cùng một UoW `SaveChanges`. |
| **W14** | `GET /api/worker-portal/tasks/{id}/completion-history` | `WorkerPortal_GetCompletionHistory` | `WorkerTask`; query `{ pageNumber=1, pageSize=20, historyRowVersion? }` | `200 OK` `WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>` (**`Int64`**, `<= 2^53 - 1`), bắt buộc trả header `X-History-RowVersion`. `historyRowVersion` tùy chọn ở trang 1 (nếu gửi vẫn kiểm Base64 8-byte & `409`), **bắt buộc** ở `pageNumber > 1`. Sort `historyOrdinal DESC`. |
| **W15** | `GET /api/worker-portal/tasks/{id}/current-completion` | `WorkerPortal_GetCurrentCompletion` | `WorkerTask`; không body | `200 OK` `WorkerCurrentCompletionDto?` (trả JSON `null` với status `200` — **không** trả `204` — khi dataset `Ready` và `HasCurrent == false`), bắt buộc trả header `X-History-RowVersion`. Chứa summary `{ completedAt, completedByWorkerId, photoCount, completionNotes, reworkReason }` với descriptor `{ isNull, chunkCount }`. |
| **W16** | `GET /api/worker-portal/tasks/{id}/current-completion/photos` | `WorkerPortal_GetCurrentCompletionPhotos` | `WorkerTask`; query `{ historyRowVersion, pageNumber=1, pageSize=20 }` | `200 OK` `WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>` (**`Int64`**) + header `X-History-RowVersion`. **`historyRowVersion` BẮT BUỘC NGAY Ở TRANG 1.** Sort `photoOrdinal ASC`. |
| **W17** | `GET /api/worker-portal/tasks/{id}/current-completion/text-chunks` | `WorkerPortal_GetCurrentCompletionTextChunks` | `WorkerTask`; query `{ field, historyRowVersion, pageNumber=1, pageSize=20 }` | `200 OK` `WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>` (**`Int64`**) + header `X-History-RowVersion`. `field` thuộc `completionNotes` \| `reworkReason`. **`historyRowVersion` BẮT BUỘC NGAY Ở TRANG 1.** Sort `chunkOrdinal ASC`. |
| **W18** | `GET /api/worker-portal/tasks/{id}/completion-history/{historyOrdinal}/photos` | `WorkerPortal_GetHistoryCompletionPhotos` | `WorkerTask`; route `historyOrdinal`; query `{ historyRowVersion, pageNumber=1, pageSize=20 }` | `200 OK` `WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>` (**`Int64`**) + header `X-History-RowVersion`. **`historyRowVersion` BẮT BUỘC NGAY Ở TRANG 1.** Sort `photoOrdinal ASC`. |
| **W19** | `GET /api/worker-portal/tasks/{id}/completion-history/{historyOrdinal}/text-chunks` | `WorkerPortal_GetHistoryCompletionTextChunks` | `WorkerTask`; route `historyOrdinal`; query `{ field, historyRowVersion, pageNumber=1, pageSize=20 }` | `200 OK` `WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>` (**`Int64`**) + header `X-History-RowVersion`. `field` thuộc `completionNotes` \| `reworkReason`. **`historyRowVersion` BẮT BUỘC NGAY Ở TRANG 1.** Sort `chunkOrdinal ASC`. |

### 3.3. Cấu trúc DTO & Quy tắc Validation Đầu vào
```csharp
// Owner Requests & Responses (CareTasksController)
WorkerInvitationActionRequest(string RowVersion)
WorkerInvitationResponseDto(Guid TaskId, string InvitationUrl, int Generation, bool InvitationActive, string RowVersion)
RevokeWorkerInvitationResponseDto(Guid TaskId, bool InvitationActive, string RowVersion)

ApproveWorkerRejoinRequestDto(string RequestRowVersion, string TaskRowVersion, Guid SelectedWorkerId)
DenyWorkerRejoinRequestDto(string RequestRowVersion, string TaskRowVersion)
WorkerRejoinDecisionResponseDto(Guid RequestId, string Status, string RequestRowVersion, string TaskRowVersion)

ReserveWorkerRejoinAdmissionRequestDto(string AdmissionReceiptId, string TaskRowVersion)
WorkerRejoinAdmissionReservationDto(Guid ReservationId, Guid TaskId, string AdmissionReceiptId, string Status, DateTimeOffset ExpiresAt, string TaskRowVersion)

WorkerRejoinRequestItemDto(Guid RequestId, string RequestedName, string RequestedPhone, string Status, string SeatClass, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, string RequestRowVersion, string TaskRowVersion)

// Worker Portal Requests
BootstrapWorkerPortalRequestDto(string InvitationToken)
JoinWorkerTaskRequestDto(string Name, string PhoneNumber)
CreateWorkerProgressUpdateRequestDto(string Note, string IssueFlag, string RowVersion) // IssueFlag: chuỗi "None" | "MaterialShortage" | "ToolIssue"
CompleteWorkerTaskRequestDto(IReadOnlyList<Guid> PhotoAttachmentIds, string? CompletionNotes, string RowVersion)

// Worker Portal Responses
WorkerBootstrapResponseDto(string AccessToken, string TokenType, DateTimeOffset ExpiresAt, string AdmissionReceiptId)
WorkerJoinSessionDto(Guid TaskId, Guid WorkerId, Guid ParticipantId, string AccessToken, string TokenType, DateTimeOffset ExpiresAt)
WorkerRecoveryReceiptDto(Guid RequestId, string Status, string AccessToken, string TokenType, DateTimeOffset ExpiresAt, string PollUrl)
WorkerRejoinStatusResponseDto(Guid RequestId, string Status, DateTimeOffset ExpiresAt)

WorkerTaskTargetDto(string Scope, Guid? TargetZoneId, string? ZoneName, Guid? TargetRowId, string? RowName, Guid? TargetPlantId, string? PlantCode)
WorkerTaskDetailDto(Guid Id, string TaskType, string Status, DateOnly ExecutionDate, DateTimeOffset? StartedAt, string? WorkInstructions, string? Notes, string? ReworkReason, string RowVersion, WorkerTaskTargetDto Target)
WorkerProgressUpdateItemDto(Guid Id, string Note, string IssueFlag, DateTimeOffset UpdatedAt)
WorkerProgressUpdateResponseDto(Guid Id, Guid TaskId, string Note, string IssueFlag, DateTimeOffset UpdatedAt, string RowVersion)
WorkerResourceItemDto(Guid InventoryItemId, string Name, string Unit, decimal PlannedQuantity)
WorkerTargetPlantItemDto(Guid PlantId, string PlantCode, string? RowName, string? ZoneName)
WorkerAttachmentDto(Guid Id, Guid TaskId, string FileName, long FileSize, string ContentType, int Width, int Height, DateTimeOffset UploadedAt, string DownloadUrl)
WorkerCompleteTaskResponseDto(Guid Id, string Status, DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt, string RowVersion)

// Completion Projection & Subresources (Phương án A — Int64 <= 2^53 - 1)
WorkerCompletionTextDescriptorDto(bool IsNull, long ChunkCount)
WorkerCurrentCompletionDto(DateTimeOffset CompletedAt, Guid? CompletedByWorkerId, long PhotoCount, WorkerCompletionTextDescriptorDto CompletionNotes, WorkerCompletionTextDescriptorDto ReworkReason)
WorkerCompletionHistoryItemDto(long HistoryOrdinal, DateTimeOffset CompletedAt, Guid? CompletedByWorkerId, DateTimeOffset? ReworkRequestedAt, long PhotoCount, WorkerCompletionTextDescriptorDto CompletionNotes, WorkerCompletionTextDescriptorDto ReworkReason)
WorkerCompletionPhotoItemDto(long PhotoOrdinal, Guid Id, string FileName, string ContentType, long FileSize, DateTimeOffset UploadedAt, string DownloadUrl)
WorkerCompletionTextChunkDto(long ChunkOrdinal, string Text)
```

*(Ghi chú DTO `O4`: Tuân thủ tuyệt đối `CONSTITUTION.md` Điều 3, `CareTasks_GetWorkerRejoinRequests` trả trực tiếp `PaginatedList<WorkerRejoinRequestItemDto>` với root JSON duy nhất `{ items, metadata }`, mang `taskRowVersion` trên từng item và có thể đọc khi queue rỗng qua `CareTasks_GetById` hoặc header `X-Task-RowVersion` nếu đăng ký thêm ở cổng OpenAPI/CORS.)*

- **VAL-WP-01 (`RowVersion`):** Mọi trường `RowVersion`, `RequestRowVersion`, `TaskRowVersion`, `HistoryRowVersion` bắt buộc non-blank và giải mã Base64 thành **đúng 8 byte**. Thiếu/rỗng -> `*.Required`; sai định dạng hoặc khác 8 byte -> `*.InvalidFormat`.
- **VAL-WP-02 (`Bootstrap`):** `invitationToken` phải là chuỗi non-blank dài đúng `43` ký tự thuộc bảng chữ cái canonical `base64url` (`[A-Za-z0-9_-]`, không dấu `=`, giải mã thành `32` bytes). Nếu JSON bind thành công mà token sai định dạng/độ dài/không tồn tại/inactive -> trả đồng nhất `401 WorkerPortal.InvitationRejected` (không leak lý do).
- **VAL-WP-03 (`Join` & `ExplicitRejoin`):** Trim `name` (`1..100` ký tự -> `WorkerPortal.Name.Required` / `MaxLength`) và `phoneNumber` (`1..20` ký tự -> `WorkerPortal.PhoneNumber.Required` / `MaxLength`). Không thêm regex quốc gia hoặc chuẩn hóa xóa ký tự ngoài `Trim()` vì Domain dùng `(MemberOrchardId, PhoneNumber)`. Không sửa `Name`/`PhoneNumber` của `Worker` đã tồn tại từ dữ liệu nhập mới.
- **VAL-WP-04 (`ProgressUpdate`):** `note` trim `1..1000` ký tự -> từ chối `400` (`WorkerPortal.Note.Required` / `MaxLength`) tại tầng HTTP/Application thay vì để Domain tự cắt chuỗi (`ProgressUpdate.MaxNoteLength = 1000`). `issueFlag` bắt buộc string thuộc `{ "None", "MaterialShortage", "ToolIssue" }` (`WorkerPortal.IssueFlag.Required` / `Invalid`), từ chối giá trị số hoặc thiếu trường.
- **VAL-WP-05 (`Complete`):** `photoAttachmentIds` `1..10` GUID (`CareTask.PhotoAttachmentIds.Required` / `ExceedsLimit`), mọi phần tử khác `Guid.Empty` (`WorkerPortal.PhotoAttachmentIds.InvalidItem`), không trùng lặp (`WorkerPortal.PhotoAttachmentIds.Duplicate`); `completionNotes` nullable, sau trim rỗng chuẩn hóa thành `null`, quá `500` ký tự -> `CareTask.CompletionNotes.MaxLength`.
- **VAL-WP-06 (`Owner Approve/Deny/Reserve`):** `Approve` bắt buộc `selectedWorkerId != Guid.Empty` (`WorkerPortal.SelectedWorkerId.Required`); `Worker` thuộc orchard khác hoặc không tồn tại -> `404 Worker.NotFound`. `Deny` không nhận `selectedWorkerId`. `Reserve` bắt buộc `admissionReceiptId` non-blank (`WorkerPortal.AdmissionReceiptId.Required` / `TooLong`).
- **VAL-WP-07 (`Redeem`):** Không nhận body; gửi request body non-empty (bất kỳ payload nào khác 0 bytes) -> `400 Common.ValidationFailed` với `WorkerPortal.Body.NotAllowed`.
- **VAL-WP-08 (`Subresources Query`):** `field` trên `text-chunks` bắt buộc thuộc `"completionNotes"` hoặc `"reworkReason"` (`WorkerPortal.CompletionTextField.Invalid`). `historyOrdinal` phải là số nguyên thuộc `[0 .. 9,007,199,254,740,991]` (`WorkerPortal.HistoryOrdinal.Invalid`); nếu nằm trong miền hợp lệ nhưng vượt quá `head.HistoryCount - 1` hoặc `Current` vắng mặt trả `404 WorkerPortal.CompletionRecordNotFound`.

---

## 4. Hợp đồng Số học `Int64`, Pagination & Header Fence (`Phương án A — LOCKED`)

### 4.1. Cặp Model Phân trang Riêng cho Worker Completion History & Subresources
```csharp
// src/Application/Common/Models/WorkerPortalPaginationMetadata.cs
public sealed record WorkerPortalPaginationMetadata(
    long PageNumber,
    int PageSize,
    long TotalCount,
    long TotalPages,
    bool HasPreviousPage,
    bool HasNextPage);

// src/Application/Common/Models/WorkerPortalPaginatedList.cs
public sealed class WorkerPortalPaginatedList<T>
{
    public IReadOnlyList<T> Items { get; }
    public WorkerPortalPaginationMetadata Metadata { get; }
    // Checked arithmetic; không cast TotalCount/PageNumber sang Int32
}
```
- **PAG-01:** THE hệ thống SHALL giữ nguyên `PaginationMetadata` và `PaginatedList<T>` (`Int32`) cho toàn bộ repo hiện hữu và các danh sách không-history của Worker Portal (`progress-updates`, `resources`, `target-plants`, `worker-rejoin-requests`). Các danh sách `Int32` này kiểm tra `offset = checked((long)(pageNumber - 1) * pageSize) <= 10_000`; vượt quá trả `400 Common.ValidationFailed` với `WorkerPortal.Page.WindowExceeded` trước khi truy vấn SQL.
- **PAG-02:** THE hệ thống SHALL sử dụng `WorkerPortalPaginationMetadata` và `WorkerPortalPaginatedList<T>` cho **đúng 5 paged endpoints** thuộc nhóm Completion History & Subresources (`#W14`, `#W16`, `#W17`, `#W18`, `#W19`), bảo đảm shape JSON công khai `{ items, metadata: { pageNumber, pageSize, totalCount, totalPages, hasPreviousPage, hasNextPage } }` khớp 100% `CONSTITUTION.md` Điều 3.

### 4.2. Toàn bộ 8 Trường `Int64` & Biên Toán học JavaScript (`<= 2^53 - 1`)
Mọi trường trong bảng dưới đây khai báo kiểu C# `long` (`Int64`, OpenAPI `type: integer`, `format: int64`) và **PHẢI** thỏa `<= 9_007_199_254_740_991L` (`2^53 - 1`, `Number.MAX_SAFE_INTEGER`):

| # | Tên trường JSON | Phạm vi sử dụng | Biên hợp lệ |
| --- | --- | --- | --- |
| **1** | `pageNumber` | Query & `metadata.pageNumber` (`#W14`, `#W16–W19`) | `1 <= x <= 9,007,199,254,740,991` (lỗi input -> `400 WorkerPortal.PageNumber.OutOfRange`) |
| **2** | `totalCount` | `metadata.totalCount` (`#W14`, `#W16–W19`) | `0 <= x <= 9,007,199,254,740,991` (vượt ở read model -> `503 WorkerPortal.ProjectionUnavailable`) |
| **3** | `totalPages` | `metadata.totalPages` (`#W14`, `#W16–W19`) | `0 <= x <= 9,007,199,254,740,991` (`N == 0 ? 0 : (N / pageSize) + (N % pageSize > 0 ? 1 : 0)`) |
| **4** | `historyOrdinal` | Item & route `{historyOrdinal}` (`#W14`, `#W18`, `#W19`) | `0 <= x <= 9,007,199,254,740,991` (input vượt -> `400 WorkerPortal.HistoryOrdinal.Invalid`) |
| **5** | `photoOrdinal` | Item `WorkerCompletionPhotoItemDto` (`#W16`, `#W18`) | `0 <= x <= 9,007,199,254,740,991` |
| **6** | `chunkOrdinal` | Item `WorkerCompletionTextChunkDto` (`#W17`, `#W19`) | `0 <= x <= 9,007,199,254,740,991` |
| **7** | `photoCount` | Summary descriptor (`#W14`, `#W15`) | `0 <= x <= 9,007,199,254,740,991` |
| **8** | `chunkCount` | `WorkerCompletionTextDescriptorDto.ChunkCount` (`#W14`, `#W15`) | `0 <= x <= 9,007,199,254,740,991` (`isNull == true => 0`) |

- **PAG-03 (Checked Ordinal-Range Seeking — Không `OFFSET`):** Với tổng số phần tử đã xác minh `N` (`N <= 2^53 - 1`) và `pageSize` (`1..100`, default `20`):
  - Nếu `N == 0`: trả `items = []`, `totalCount = 0`, `totalPages = 0`, `hasPreviousPage = false`, `hasNextPage = false`.
  - Kiểm tra `pageNumber > totalPages` **trước** khi thực hiện phép nhân phân trang: trả `items = []`, `totalCount = N`, `totalPages`, `hasPreviousPage = pageNumber > 1`, `hasNextPage = false` (vẫn kiểm `historyRowVersion` và trả header `X-History-RowVersion`).
  - Khi `1 <= pageNumber <= totalPages`: tính `offset = checked((pageNumber - 1) * pageSize)`.
    - Cho `completion-history` (`DESC`): `upper = N - 1 - offset`, `lower = Math.Max(0L, upper - pageSize + 1)` -> query `RecordOrdinal BETWEEN @lower AND @upper ORDER BY RecordOrdinal DESC`.
    - Cho `photos` & `text-chunks` (`ASC`): `lower = offset`, `upper = lower + Math.Min((long)pageSize, N - lower) - 1` -> query `Ordinal BETWEEN @lower AND @upper ORDER BY Ordinal ASC`.
  - Số bản ghi SQL trả về bắt buộc bằng đúng `upper - lower + 1`; thiếu hoặc lệch -> `503 WorkerPortal.ProjectionUnavailable`.

### 4.3. Header `X-History-RowVersion`, OpenAPI Transformer & CORS `FrontendPolicy`
- **HDR-01 (6 Read Endpoints Bắt buộc Header):** Cả 6 endpoints `#W14`–`#W19` **BẮT BUỘC** trả HTTP response header `X-History-RowVersion` chứa chuỗi Base64 8 byte của `CareTask.RowVersion` được đọc **trong cùng transaction read-pin** đã xác thực quyền và projection.
- **HDR-02 (Quy tắc `historyRowVersion` Query):**
  - `#W14` (`WorkerPortal_GetCompletionHistory`): `pageNumber == 1` tùy chọn `historyRowVersion` (nếu có truyền vẫn phải đúng Base64 8-byte và kiểm mismatch `409`); `pageNumber > 1` **BẮT BUỘC** truyền (`WorkerPortal.HistoryRowVersion.Required`).
  - `#W15` (`WorkerPortal_GetCurrentCompletion`): Không nhận query `historyRowVersion`; trả `X-History-RowVersion` để client truyền xuống subresources.
  - `#W16`, `#W17`, `#W18`, `#W19`: **BẮT BUỘC** truyền `historyRowVersion` ngay từ **`pageNumber == 1`**. Nếu `RowVersion` hiện hành của `CareTask` trong read-pin khác giá trị query -> trả `409 Common.ConcurrencyConflict` để client tải lại từ trang 1 (`summary`/`history` trang 1).
- **HDR-03 (OpenAPI Transformer):** `OpenApiContractDocumentTransformer.cs` (hoặc `IOpenApiOperationTransformer` đăng ký cùng pipeline OpenAPI) SHALL khai báo response header `X-History-RowVersion` (`required: true` cho HTTP `200`, schema `type: string`, `format: byte`) trên đúng 6 operation IDs `#W14`–`#W19` để `openapi.json` phản ánh đúng hợp đồng.
- **HDR-04 (CORS Production/Staging `FrontendPolicy`):** Tại `src/Api/DependencyInjection.cs` (`FrontendPolicy`), **BẮT BUỘC** cập nhật `.WithExposedHeaders("Retry-After", "Location", "X-History-RowVersion")`. Cấm dùng `.WithExposedHeaders("*")` và giữ nguyên `WithOrigins(allowedOrigins)`, `AllowCredentials()`. Thiếu header expose trong CORS là lỗi tích hợp; client không được fallback bỏ `historyRowVersion`.

---

## 5. Kiến trúc Giao dịch, Projection Read Model, Khóa & Backfill (`E1–E4`)

### 5.1. Dữ liệu Security & Admission (SQL Authority theo `R3` & `ADR-022`)
```text
CareTasks (thêm cột):
  CompletionRevision: bigint NOT NULL DEFAULT 0, CHK >= 0

WorkerSecurityRoot (singleton/deployment row):
  Id: tinyint PK
  DeploymentId: varchar(64) NOT NULL
  RestoreEpoch: varchar(64) NOT NULL
  UpdatedAt: datetimeoffset NOT NULL

WorkerSigningIssuanceRegistry:
  Purpose: varchar(32) PK -- 'WorkerJoin' | 'WorkerTask' | 'WorkerRecovery'
  ConfigEpoch: bigint NOT NULL
  ActiveKid: varchar(64) NOT NULL
  Status: varchar(20) NOT NULL -- 'Issuing' | 'Rotating'
  UpdatedAt: datetimeoffset NOT NULL

WorkerTaskSecurityStates:
  CareTaskId: uniqueidentifier PK, FK -> CareTasks(Id) RESTRICT
  InvitationGeneration: int NOT NULL DEFAULT 0
  RestoreEpoch: varchar(64) NOT NULL
  IsClosed: bit NOT NULL DEFAULT 0
  UpdatedAt: datetimeoffset NOT NULL
  RowVersion: rowversion NOT NULL

WorkerPortalSessions:
  Id (sid): uniqueidentifier PK
  CareTaskId: uniqueidentifier FK -> CareTasks(Id) RESTRICT, NOT NULL
  WorkerId: uniqueidentifier FK -> Workers(Id) RESTRICT, NULL -- NOT NULL khi Purpose = 'WorkerTask'
  CareTaskWorkerId: uniqueidentifier NULL -- tham chiếu participant khi Join/Redeem
  Purpose: varchar(20) NOT NULL -- 'WorkerJoin' | 'WorkerTask' | 'WorkerRecovery'
  InvitationGeneration: int NOT NULL
  RestoreEpoch: varchar(64) NOT NULL
  State: varchar(20) NOT NULL -- 'Active' | 'Consumed' | 'Revoked' | 'Expired' | 'Invalidated'
  AttemptMode: varchar(20) NULL -- 'Join' | 'ExplicitRejoin'
  CanonicalName: nvarchar(100) NULL -- Join intent PII, redact ngay sau WorkerJoin.ExpiresAt
  CanonicalPhoneNumber: nvarchar(20) NULL -- Join intent PII, redact ngay sau WorkerJoin.ExpiresAt
  IntentRedactedAt: datetimeoffset NULL
  AdmissionReceiptId: varchar(128) NULL -- UQ filtered trên (CareTaskId, AdmissionReceiptId) WHERE NOT NULL
  IssuedKid: varchar(64) NOT NULL
  Jti: uniqueidentifier NOT NULL
  IssuedAt: datetimeoffset NOT NULL
  NotBeforeAt: datetimeoffset NOT NULL
  ExpiresAt: datetimeoffset NOT NULL
  ConsumedAt: datetimeoffset NULL
  OutcomeKind: varchar(30) NULL -- 'SessionCommitted' | 'RecoveryPending'
  OutcomeTargetId: uniqueidentifier NULL -- WorkerTask sid hoặc WorkerRejoinRequest Id
  RevokedAt: datetimeoffset NULL
  RevocationReason: nvarchar(100) NULL
  RowVersion: rowversion NOT NULL

WorkerRejoinAdmissionReservations:
  Id: uniqueidentifier PK
  CareTaskId: uniqueidentifier FK -> CareTasks(Id) RESTRICT, NOT NULL
  InvitationGeneration: int NOT NULL
  RestoreEpoch: varchar(64) NOT NULL
  BootstrapSessionId: uniqueidentifier FK -> WorkerPortalSessions(Id) RESTRICT, NOT NULL
  AdmissionReceiptId: varchar(128) NOT NULL
  State: varchar(20) NOT NULL -- 'Reserved' | 'Consumed' | 'Expired' | 'Invalidated'
  CreatedByUserId: uniqueidentifier FK -> Users(Id) RESTRICT, NOT NULL
  CreatedAt: datetimeoffset NOT NULL
  ExpiresAt: datetimeoffset NOT NULL
  ConsumedRequestId: uniqueidentifier NULL
  RowVersion: rowversion NOT NULL
  -- Filtered Unique Index: UQ_RejoinReservation_ActiveSeat (CareTaskId) WHERE [State] = 'Reserved'
  -- Unique: UQ_RejoinReservation_Task_Receipt (CareTaskId, AdmissionReceiptId)

WorkerRejoinRequests:
  Id: uniqueidentifier PK
  CareTaskId: uniqueidentifier FK -> CareTasks(Id) RESTRICT, NOT NULL
  InvitationGeneration: int NOT NULL
  RestoreEpoch: varchar(64) NOT NULL
  RequesterBootstrapSid: uniqueidentifier FK -> WorkerPortalSessions(Id) RESTRICT, NOT NULL
  SeatClass: varchar(20) NOT NULL -- 'Public' | 'OwnerReserved' (bất biến sau khi tạo)
  ReservationId: uniqueidentifier FK -> WorkerRejoinAdmissionReservations(Id) RESTRICT, NULL
  RequestedName: nvarchar(100) NULL -- copy PII phục vụ đối chiếu, clear NULL khi PiiRedactedAt
  RequestedPhone: nvarchar(20) NULL -- copy PII phục vụ đối chiếu, clear NULL khi PiiRedactedAt
  SelectedWorkerId: uniqueidentifier FK -> Workers(Id) RESTRICT, NULL
  State: varchar(20) NOT NULL -- 'Pending' | 'Approved' | 'Denied' | 'Redeemed' | 'Expired' | 'Invalidated'
  CreatedAt: datetimeoffset NOT NULL
  ExpiresAt: datetimeoffset NOT NULL
  DecidedByUserId: uniqueidentifier FK -> Users(Id) RESTRICT, NULL
  DecidedAt: datetimeoffset NULL
  EffectiveTerminalAt: datetimeoffset NULL
  PiiDeleteDueAt: datetimeoffset NULL
  PiiRedactedAt: datetimeoffset NULL
  RedeemedSessionId: uniqueidentifier NULL
  IssuedRecoveryKid: varchar(64) NOT NULL
  RecoveryJti: uniqueidentifier NOT NULL
  RecoveryExpiresAt: datetimeoffset NOT NULL
  RowVersion: rowversion NOT NULL
  -- Unique active request per (CareTaskId, InvitationGeneration, RequesterBootstrapSid)
  -- Index phục vụ cleanup PII: IX_WorkerRejoinRequests_PiiDeleteDueAt ON (PiiDeleteDueAt) WHERE PiiRedactedAt IS NULL AND PiiDeleteDueAt IS NOT NULL

WorkerPhotoBindings (quan hệ provenance ảnh Worker & liên kết upload):
  AttachmentId: uniqueidentifier PK, FK -> Attachments(Id) RESTRICT
  CareTaskId: uniqueidentifier FK -> CareTasks(Id) RESTRICT, NOT NULL
  WorkerId: uniqueidentifier FK -> Workers(Id) RESTRICT, NOT NULL
  WorkerSessionId: uniqueidentifier FK -> WorkerPortalSessions(Id) RESTRICT, NOT NULL
  InvitationGeneration: int NOT NULL
  CreatedAt: datetimeoffset NOT NULL
```

### 5.2. Mô hình Read Model Completion Projection (`E1–E4`)
`CareTask.CompletionPayload` (`nvarchar(max) NULL`) vẫn là nguồn dữ liệu nghiệp vụ authoritative trong Domain; toàn bộ 6 endpoint đọc completion (`#W14`–`#W19`) **CHỈ** đọc từ các bảng projection dưới đây (cấm tuyệt đối request-time `OPENJSON`, deserialize qua EF value converter hoặc đọc trực tiếp cột `CompletionPayload` trên đường GET):

```text
CareTaskCompletionDatasets:
  Id: uniqueidentifier PK
  CareTaskId: uniqueidentifier FK -> CareTasks(Id) RESTRICT, NOT NULL
  SourceCompletionRevision: bigint NOT NULL
  State: varchar(20) NOT NULL -- 'Building' | 'Sealed' | 'Validated' | 'Published' | 'RetiredDeleting' | 'Aborted'
  HistoryCount: bigint NOT NULL DEFAULT 0 -- CHK >= 0 AND <= 9007199254740991
  HasCurrent: bit NOT NULL DEFAULT 0
  ManifestDigest: varchar(128) NULL
  ValidationVersion: varchar(32) NULL
  CreatedAt: datetimeoffset NOT NULL
  PublishedAt: datetimeoffset NULL
  RetiredAt: datetimeoffset NULL
  RowVersion: rowversion NOT NULL
  -- Unique composite phục vụ composite FK chống gắn nhầm task: UQ_CompletionDataset_Task_Id (CareTaskId, Id)

CareTaskCompletionProjectionHeads:
  CareTaskId: uniqueidentifier PK, FK -> CareTasks(Id) RESTRICT
  Status: varchar(20) NOT NULL -- 'NotReady' | 'Ready' | 'Invalid'
  ActiveDatasetId: uniqueidentifier NULL
  CoveredCompletionRevision: bigint NOT NULL DEFAULT 0
  HistoryCount: bigint NOT NULL DEFAULT 0
  HasCurrent: bit NOT NULL DEFAULT 0
  UpdatedAt: datetimeoffset NOT NULL
  RowVersion: rowversion NOT NULL
  -- Composite FK (CareTaskId, ActiveDatasetId) -> CareTaskCompletionDatasets(CareTaskId, Id)

CareTaskCompletionProjectionRecords:
  DatasetId: uniqueidentifier NOT NULL
  RecordOrdinal: bigint NOT NULL -- -1 = Current, >= 0 = History 0-based
  RecordKind: varchar(10) NOT NULL -- 'Current' | 'History'
  CompletedAt: datetimeoffset NOT NULL
  CompletedByWorkerId: uniqueidentifier NULL
  PhotoCount: bigint NOT NULL DEFAULT 0
  CompletionNotesIsNull: bit NOT NULL
  CompletionNotesChunkCount: bigint NOT NULL DEFAULT 0
  ReworkReasonIsNull: bit NOT NULL
  ReworkReasonChunkCount: bigint NOT NULL DEFAULT 0
  ReworkRequestedAt: datetimeoffset NULL
  ReworkRequestedByUserId: uniqueidentifier NULL -- chỉ nội bộ/audit, CẤM lộ ra Worker DTO
  -- PK (DatasetId, RecordOrdinal), FK DatasetId -> CareTaskCompletionDatasets(Id)
  -- CHK_Record_Kind_Ordinal: (RecordKind = 'Current' AND RecordOrdinal = -1) OR (RecordKind = 'History' AND RecordOrdinal >= 0)

CareTaskCompletionProjectionPhotos:
  DatasetId: uniqueidentifier NOT NULL
  RecordOrdinal: bigint NOT NULL
  PhotoOrdinal: bigint NOT NULL -- liên tục 0..PhotoCount-1 theo thứ tự nguồn (không distinct/bỏ sót)
  AttachmentId: uniqueidentifier FK -> Attachments(Id) RESTRICT, NOT NULL
  ProvenanceKind: varchar(20) NOT NULL -- 'WorkerSession' | 'OwnerOrigin'
  SourceWorkerSessionId: uniqueidentifier NULL -- NOT NULL khi ProvenanceKind = 'WorkerSession'
  SourceOwnerUserId: uniqueidentifier NULL -- NOT NULL khi ProvenanceKind = 'OwnerOrigin' (CẤM lộ ra Worker DTO)
  -- PK (DatasetId, RecordOrdinal, PhotoOrdinal), FK (DatasetId, RecordOrdinal)

CareTaskCompletionProjectionTextChunks:
  DatasetId: uniqueidentifier NOT NULL
  RecordOrdinal: bigint NOT NULL
  TextField: varchar(20) NOT NULL -- 'completionNotes' | 'reworkReason'
  ChunkOrdinal: bigint NOT NULL -- liên tục 0..ChunkCount-1
  TextChunk: nvarchar(2048) NOT NULL -- tối đa 2048 Unicode scalar values/chunk, chia đúng ranh giới scalar (không cắt surrogate pair)
  -- PK (DatasetId, RecordOrdinal, TextField, ChunkOrdinal), FK (DatasetId, RecordOrdinal)
```

### 5.3. Thứ tự Khóa (`sp_getapplock`), Transaction Boundary & UoW Guard (`E2` & `R3`)
1. **Thứ tự khóa duy nhất (Zero Deadlock Order — timeout `5000 ms`):**
   - Nhánh ghi & upload: `Global_StorageVolume_Accounting` $\rightarrow$ `CareTask_PhotoUpload_{taskId}` $\rightarrow$ `CareTask_Security_{taskId}` $\rightarrow$ `WorkerRegistry_{orchardId}`. Có thể lấy tập con nhưng **tuyệt đối cấm** quay ngược lại khóa đứng trước.
   - Nhánh Worker `Complete` (`#W13`) & Owner `Complete`: lấy `CareTask_PhotoUpload_{taskId}` $\rightarrow$ `CareTask_Security_{taskId}` trước khi fresh-authorize và CAS ảnh.
   - Nhánh Join mới tạo `Worker`: lấy `CareTask_Security_{taskId}` $\rightarrow$ `WorkerRegistry_{orchardId}` trước khi lookup `(MemberOrchardId, PhoneNumber)`.
   - Nhánh Projection Publish / Detach: lấy `CareTask_Security_{taskId}` $\rightarrow$ `CareTask_CompletionDataset_{datasetId}`. Cleanup batch xóa rows chỉ dùng transaction candidate `CareTask_CompletionDataset_{datasetId}` (không giữ `CareTask_Security_{taskId}`).
   - **Xử lý mã trả về `sp_getapplock`:** `-1` (timeout) -> rollback, `503 WorkerPortal.CoordinationUnavailable`; `-2` (cancelled) -> rollback, `503 WorkerPortal.CoordinationUnavailable` nếu kết nối còn mở; `-3` (deadlock victim) -> rollback, `409 Common.ConcurrencyConflict`; giá trị âm khác -> rollback, `500 Common.UnexpectedError`.
2. **Outer Transaction Coordinator & Forced Scalar Touch (`E2`):**
   - Toàn bộ command Worker Portal & các command Owner có ảnh hưởng quyền/payload (`CreateOrReturnWorkerInvitation`, `RevokeWorkerInvitation`, `Approve/Deny/ReserveRejoin`, `Start`, `Complete`, `Rework`, `Verify`, `Cancel`, `UpdateCareTaskDetails`) chạy qua một outer SQL transaction coordinator (`IWorkerPortalCoordinator`) dùng chung một scoped `ApplicationDbContext`. Cấm lồng thêm `Spatial`/`Publication`/`InputCoordination` markers; phát hiện overlap -> fail trước DML. Handler và repository tuyệt đối không tự gọi `SaveChanges`.
   - Với `CreateProgressUpdate`: do `CareTask.AddProgress` khi đang `InProgress` chỉ thêm child entity `ProgressUpdate`, tầng Infrastructure **BẮT BUỘC** đánh dấu `Entry(task).Property(t => t.Status).IsModified = true` (giữ nguyên giá trị) để EF gửi predicate `WHERE RowVersion = @orig` và sinh `CareTask.RowVersion` mới trong cùng UoW commit.
   - Với `RequestRework`: dù Domain `CareTask.RequestRework` đặt `IsInvitationActive = (ExecutionMethod == Worker)`, coordinator **BẮT BUỘC** vô hiệu hóa generation cũ, đặt `IsClosed`/not-issued cho thế hệ mới, revoke toàn bộ `WorkerPortalSession`, `WorkerRejoinRequest`, `WorkerRejoinAdmissionReservation` của generation cũ trong cùng UoW commit.
   - Với `UpdateCareTaskDetails`: nếu chuyển `ExecutionMethod` từ `Worker -> Personal`, đóng generation & thu hồi toàn bộ credential/request/reservation của Worker trong cùng UoW commit; chuyển từ `Personal -> Worker` không mở lại generation cũ.
   - **UoW SaveChanges Pre-DML Guard:** Trước `SaveChanges`, kiểm tra mọi tracked `CareTask` ở trạng thái `Added` hoặc có `CompletionPayload` bị sửa đổi phải đi kèm tăng `CompletionRevision` (+1 checked) và thay đổi projection tương ứng (cùng `NotReady`/`Ready` invariant); thiếu marker đồng bộ -> fail trước DML.
   - **Blob I/O & Redis ngoài SQL Lock:** Tuyệt đối **không** gọi Redis, blob `Exists`/`OpenRead`, hay giữ stream qua SQL transaction/lock. Preflight `Exists` ở `Worker Complete` chạy trên một scope ngoài SQL transaction trước khi mở transaction `PhotoUpload -> Security`, rồi re-verify binding/metadata/CAS trong SQL transaction.
   - **After-commit Buffer & `CommitUnknown`:** Domain events và security log callbacks phải buffer theo scope transaction, **chỉ** thực thi sau confirmed SQL commit; rollback/commit-unknown phải clear buffer. Lỗi callback sau confirmed commit không làm đổi kết quả đã commit thành `CommitAmbiguous` và không retry handler. Khi SQL commit rơi vào trạng thái không rõ -> trả `503 WorkerPortal.CommitAmbiguous`, tra cứu outcome bằng fresh context dưới cùng lock, cấm auto-retry.

### 5.4. Read-Pin Giao dịch, Backfill Lifecycle & Cleanup Hai Pha (`E3`, `E3.O`, `E3.L`, `E4`)
- **READ-PIN-01 (Đọc Projection Nhất quán):** Mọi request `#W14`–`#W19` mở read transaction ngắn sở hữu `sp_getapplock CareTask_Security_{taskId}`, kiểm `RestoreEpoch`, fresh-authorize `WorkerTask` (`sid`, `generation`, `workerId`, `ExpiresAt`, `RevokedAt`, trạng thái task/membership), kiểm `CareTaskCompletionProjectionHeads.Status == Ready` và `CoveredCompletionRevision == CareTask.CompletionRevision`, kiểm `historyRowVersion` nếu có, đọc đúng tập bounded DTO + `CareTask.RowVersion`, đóng & giải phóng lock/transaction **trước** khi serialize gửi mạng. Không trả `IQueryable`/`IAsyncEnumerable` lazy sau khi nhả khóa. Thiếu head/`NotReady`/`Invalid`/revision mismatch/corrupt/provenance unproven -> `503 WorkerPortal.ProjectionUnavailable`.
- **READ-PIN-02 (`E3.O` Disclosure Ảnh Owner-origin):** Trong `#W12` (`GET /api/worker-portal/tasks/{id}/photos/{photoId}`), `WorkerTask` hợp lệ (sau khi acquire atomic concurrent-download lease Redis `1/sid, 2/task, 8/shared` với hard duration `90s`, lease TTL `120s` trong candidate `C3`) chạy short SQL transaction dưới `CareTask_Security_{taskId}` để xác minh `photoId` là:
  - Ảnh staging thuộc **chính `sid` & `generation` hiện tại** (`WorkerPhotoBindings`, `ActorType.WorkerToken`), HOẶC
  - Ảnh đã tham chiếu trong `Current`/`History` của đúng task trên dataset `Ready` (cùng `CareTask.CompletionRevision`), với `ProvenanceKind == WorkerSession` hoặc `OwnerOrigin` (`Attachment.EntityType == "CareTask"`, `EntityId == taskId`, `FileType.Photo`, `DocumentKind.CompletionPhoto`, `ActorType.User`, có `SourceOwnerUserId` và bằng chứng upload/reference hợp lệ).
  Đóng SQL transaction và nhả SQL lock **trước** `OpenReadAsync`/stream HTTP; vẫn giữ lease Redis qua `finally` sau khi response body hoàn tất/hủy. Nếu auth/open lỗi trước khi gửi header -> release lease và trả `404`/`503`; nếu lỗi sau khi bắt đầu ghi body -> abort stream, release lease, không chèn ProblemDetails vào giữa stream.
- **READ-PIN-03 (`E3.L` Chunking Text):** Khi xây dựng hoặc cập nhật projection cho `CompletionNotes`/`ReworkReason`, giữ nguyên nội dung gốc sau chuẩn hóa định dạng đã duyệt (không tự ý cắt còn `500` ký tự cho dữ liệu legacy), tách thành chuỗi các chunk tối đa `2048` **Unicode scalar values** (`Rune`, không cắt giữa UTF-16 surrogate pair; chuỗi `null` -> `IsNull = true, ChunkCount = 0`; chuỗi rỗng -> `IsNull = false, ChunkCount = 0`; raw Unicode không hợp lệ -> fail staging validation thành `Aborted`, không dùng ký tự thay thế).
- **BACKFILL-01 (5 Trạng thái Staging & Raw Validator `E4`):** Dataset backfill đi qua vòng đời chặt `Building -> Sealed -> Validated -> Published -> RetiredDeleting | Aborted`. Parser streaming ngoài business transaction phải đọc theo đúng một `SourceRowVersion` cố định và **cấm** dùng `TaskCompletionRecord.Restore` làm bộ kiểm định đầu vào (vì `Restore` tự bỏ qua `Guid.Empty`, khử trùng và `Trim`); phải kiểm nguyên vẹn raw schema/type/property duplicates/ordinal liên tục/photo duplicates hoặc `Guid.Empty`/provenance hợp lệ rồi mới cho phép chuyển `Sealed -> Validated -> Published`.
- **CLEANUP-01 (Hai pha Projection Cleanup):** Pha 1 dưới khóa `Security(task) -> candidate(dataset)` chỉ CAS dataset không còn là `ActiveDatasetId` sang `RetiredDeleting`; Pha 2 chạy batch nhỏ ngoài `Security` lock (chỉ giữ khóa `candidate(dataset)`) xóa `TextChunks` + `Photos` $\rightarrow$ `ProjectionRecords` $\rightarrow$ `Dataset`. Tuyệt đối không xóa `CareTask.CompletionPayload` hoặc `Attachment` đã tham chiếu.
- **PII-CLEANUP-01 (Recovery PII & Join Intent Retention):** Job dọn dẹp PII đọc theo chỉ mục `PiiDeleteDueAt` (`<= 7 ngày` từ `EffectiveTerminalAt`, target vận hành `+24 giờ`), và xóa ngay `CanonicalName`/`CanonicalPhoneNumber` của `WorkerPortalSessions` khi quá `WorkerJoin.ExpiresAt` (`5 phút`). Execute qua stored/repository CAS nguyên tử, **cấm** ghi bản sao PII vào `ChangeHistory`, log hoặc exception.

---

## 6. Bảng Error Catalog & Ánh xạ OpenAPI (`100% Tuân thủ Regex ADR-017`)

Tuân thủ tuyệt đối `OpenApiErrorCatalogIntegrityTests.cs`:
- Mọi mã thuộc layer **Domain** (`*Errors.cs`) và **Api** (`*ErrorCodes.cs`) **BẮT BUỘC** khớp regex 2 đoạn: `^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*$`.
- Mọi mã thuộc layer **Application** (`*ValidationCodes.cs`, trừ framework `Common.ValidationFailed` / `Common.UnknownRule`) **BẮT BUỘC** khớp regex 3 đoạn: `^[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*\.[A-Z][A-Za-z0-9]*$`.

### 6.1. Bảng chuẩn hóa các mã lỗi đề xuất cũ sang chuẩn ADR-017
| Tên trong bản thảo/proposal lịch sử | Tên chuẩn hóa bắt buộc trong `SPEC CORE` | Layer & Tệp khai báo | Lý do chuẩn hóa |
| --- | --- | --- | --- |
| `HistoryRowVersion.Required` | `WorkerPortal.HistoryRowVersion.Required` | Application (`WorkerPortalValidationCodes.cs`) | Thiếu tiền tố Aggregate; chuẩn 3 đoạn `{Aggregate}.{Field}.{Rule}`. |
| `HistoryRowVersion.InvalidFormat` | `WorkerPortal.HistoryRowVersion.InvalidFormat` | Application (`WorkerPortalValidationCodes.cs`) | Thiếu tiền tố Aggregate; chuẩn 3 đoạn `{Aggregate}.{Field}.{Rule}`. |
| `ProjectionUnavailable` | `WorkerPortal.ProjectionUnavailable` | Domain (`WorkerPortalErrors.cs`) | Thiếu tiền tố Aggregate; chuẩn 2 đoạn `{Aggregate}.{RuleName}`. |
| `SecurityStateUnavailable` | `WorkerPortal.SecurityStateUnavailable` | Domain (`WorkerPortalErrors.cs`) | Đảm bảo chuẩn 2 đoạn thống nhất toàn bảng. |
| `WorkerPortal.CompletionRecord.NotFound` | `WorkerPortal.CompletionRecordNotFound` | Domain (`WorkerPortalErrors.cs`) | Trước đây có 3 đoạn trong Domain; gộp thành 2 đoạn theo `_twoSegmentRegex`. |
| `WorkerPortal.Admission.ReceiptUnavailable` (nếu viết 3 đoạn) | `WorkerPortal.AdmissionReceiptUnavailable` | Domain (`WorkerPortalErrors.cs`) | Chuẩn 2 đoạn Domain. |
| `WorkerPortal.UnknownField` / `DuplicateField` (nếu đặt ở Application) | Giữ `WorkerPortal.UnknownField` & `WorkerPortal.DuplicateField` ở **Api layer** | Api (`WorkerPortalApiErrorCodes.cs`) | Là lỗi parser/binding HTTP JSON; ở Api layer được kiểm bằng `_twoSegmentRegex`. |

### 6.2. Danh mục Mã Lỗi Mới — Domain Layer (`src/Domain/Errors/WorkerPortalErrors.cs` — 2 đoạn)
| Mã lỗi (`Code`) | HTTP | `Location` | Điều kiện phát sinh & Phân biệt |
| --- | :---: | --- | --- |
| `WorkerPortal.InvitationRejected` | `401` | `errorCode` | `Bootstrap` nhận token sai độ dài/format base64url 43 ký tự, không tồn tại, `IsInvitationActive == false`, task không ở `Scheduled`\|`InProgress` hoặc `Personal`, hoặc vượt restore epoch. Không phân biệt lý do chi tiết. |
| `WorkerPortal.InvitationNotFound` | `404` | `errorCode` | `Owner GET .../worker-invitation` khi task thuộc Owner hợp lệ nhưng chưa từng tạo invitation hoặc hiện không active. |
| `WorkerPortal.CredentialRejected` | `401` | `errorCode` | Principal JWT hợp lệ theo scheme `WorkerJoin`/`WorkerRecovery`/`WorkerTask`, nhưng kiểm SQL fresh-check phát hiện session/grant bị thu hồi/hết hạn, sai `InvitationGeneration`, sai `RestoreEpoch`, task đã đóng hoặc đổi sang `Personal`. |
| `WorkerPortal.RequestNotFound` | `404` | `errorCode` | `requestId` của rejoin không tồn tại hoặc thuộc task/orchard khác. |
| `WorkerPortal.RequestNotPending` | `409` | `errorCode` | Owner `Approve` hoặc `Deny` trên request không còn ở `Pending`. |
| `WorkerPortal.RequestExpired` | `409` | `errorCode` | Owner `Approve` hoặc `Deny` khi request còn gắn trạng thái `Pending` nhưng `now >= ExpiresAt`. |
| `WorkerPortal.RejoinNotReady` | `409` | `errorCode` | Worker `Redeem` khi request vẫn đang ở trạng thái `Pending` (chưa được Owner duyệt). |
| `WorkerPortal.RejoinDenied` | `409` | `errorCode` | Worker `Redeem` khi request đã chuyển `Denied`. |
| `WorkerPortal.JoinIntentMismatch` | `409` | `errorCode` | Cùng `WorkerJoin` `sid` gửi `/join` hoặc `/rejoin-requests` khác canonical `(mode, trimmedName, trimmedPhoneNumber)` với intent/outcome đã persist. |
| `WorkerPortal.AdmissionReceiptUnavailable` | `409` | `errorCode` | Owner `Reserve` với `admissionReceiptId` không tồn tại, đã hết hạn, khác task/generation/epoch hoặc `sid` đã bắt đầu/tiêu thụ intent. |
| `WorkerPortal.AdmissionSeatBusy` | `409` | `errorCode` | Owner `Reserve` khi ghế Owner-reserved (`seat 1` trong `2+1`) đang bị giữ hoặc có request `Pending`/`Approved` còn hạn trên ghế đó. |
| `WorkerPortal.AdmissionRequiresExplicitRejoin` | `409` | `errorCode` | `WorkerJoin` `sid` chưa có durable outcome nhưng đã có Owner reserved hold còn hạn mà gọi `/join` thay vì `/rejoin-requests`. |
| `WorkerPortal.CompletionRecordNotFound` | `404` | `errorCode` | `historyOrdinal` không tồn tại hoặc `Current` vắng mặt trên dataset `Ready` khi gọi `#W16–W19`. |
| `WorkerPortal.SecurityStateUnavailable` | `503` | `errorCode` | SQL security authority, control store/epoch gate hoặc key material không khả dụng/mất đồng bộ; fail-closed kèm `Retry-After: 5`. |
| `WorkerPortal.RateLimitUnavailable` | `503` | `errorCode` | Distributed Redis rate limiter hoặc download-lease authority lỗi/không khả dụng; fail-closed kèm `Retry-After: 5`. |
| `WorkerPortal.CoordinationUnavailable` | `503` | `errorCode` | `sp_getapplock` trả `-1` (timeout 5000ms) hoặc `-2` (cancelled khi transport mở); rollback + fail-closed kèm `Retry-After: 5`. |
| `WorkerPortal.CommitAmbiguous` | `503` | `errorCode` | Kết quả SQL commit không xác định sau biên giao dịch (`CommitUnknown`); giữ nguyên dữ liệu/outcome để tra cứu an toàn, không auto-retry. |
| `WorkerPortal.ProjectionUnavailable` | `503` | `errorCode` | Head chưa `Ready` (`NotReady`/`Invalid`), mismatch `CoveredCompletionRevision`, thiếu row trong khoảng ordinal, metadata vượt `2^53 - 1`, dữ liệu hỏng hoặc ảnh thiếu provenance proof. |

*(Lưu ý kế thừa mã lỗi hiện hữu: Tái dụng nguyên trạng `CareTask.NotFound`, `CareTask.InvalidStatusTransition`, `CareTask.InvitationNotAllowed`, `CareTask.CrossOrchardTarget`, `CareTask.CompletionReportRequired`, `Worker.NotFound`, `Common.ConcurrencyConflict`, `Storage.BlobUnavailable`, `Storage.DecoderBusy`, `Auth.Unauthorized`, `Auth.Forbidden`, `Common.TooManyRequests`, `Common.ValidationFailed`, `Common.InvalidJsonFormat`, `Common.InvalidInputType`, `Common.InvalidInput`, `Common.MethodNotAllowed`, `Common.UnsupportedMediaType`, `Common.UnexpectedError`. Với nhóm mã ảnh Issue #50 (`ERR-10..ERR-30`) trong worktree `UC049` đang chứa định dạng 3 đoạn `CareTask.PhotoAttachment.*` và 2 đoạn `Storage.*`, Worker upload/complete giữ tương thích ngữ nghĩa với Issue #50 và phải được rà đồng bộ cùng Issue #50 nếu hợp nhất với test `_twoSegmentRegex` trên nhánh chính).*

### 6.3. Danh mục Mã Lỗi Mới — Api Layer (`src/Api/Errors/WorkerPortalApiErrorCodes.cs` — 2 đoạn)
| Mã lỗi (`Code`) | HTTP | `Location` | Điều kiện phát sinh |
| --- | :---: | --- | --- |
| `WorkerPortal.DuplicateField` | `400` | `validationErrorItem` | Payload JSON trên `/api/worker-portal/...` chứa hai property trùng tên (kể cả khác hoa/thường sau camelCase). Root là `Common.ValidationFailed`. |
| `WorkerPortal.UnknownField` | `400` | `validationErrorItem` | Payload JSON hoặc query key lạ không thuộc allowlist của DTO Worker Portal (tuyệt đối không echo giá trị thô). Root là `Common.ValidationFailed`. |

### 6.4. Danh mục Mã Validation Mới — Application Layer (`src/Application/Common/Validation/WorkerPortalValidationCodes.cs` — 3 đoạn)
Mọi mã dưới đây mặc định `HTTP 400`, `Location = validationErrorItem` dưới root `Common.ValidationFailed`:

- **Route & Paging & Fence:**
  - `WorkerPortal.TaskId.Required` (`id == Guid.Empty`)
  - `WorkerPortal.RequestId.Required` (`requestId == Guid.Empty`)
  - `WorkerPortal.PhotoId.Required` (`photoId == Guid.Empty`)
  - `WorkerPortal.HistoryOrdinal.Invalid` (`historyOrdinal < 0` hoặc `> 9,007,199,254,740,991`)
  - `WorkerPortal.PageNumber.OutOfRange` (`pageNumber < 1` hoặc `> 9,007,199,254,740,991`)
  - `WorkerPortal.PageSize.OutOfRange` (`pageSize < 1` hoặc `pageSize > 100`)
  - `WorkerPortal.Page.WindowExceeded` (`offset > 10,000` trên `#O4`, `#W7`, `#W9`, `#W10`)
  - `WorkerPortal.HistoryRowVersion.Required` (thiếu `historyRowVersion` ở `#W14` trang `> 1` hoặc `#W16–W19` trang `>= 1`)
  - `WorkerPortal.HistoryRowVersion.InvalidFormat` (`historyRowVersion` không phải Base64 đúng 8 byte)
  - `WorkerPortal.CompletionTextField.Invalid` (`field` trên `#W17`, `#W19` thiếu hoặc khác `completionNotes` \| `reworkReason`)
- **Owner Rejoin & Reservation:**
  - `WorkerPortal.RequestRowVersion.Required` & `WorkerPortal.RequestRowVersion.InvalidFormat`
  - `WorkerPortal.TaskRowVersion.Required` & `WorkerPortal.TaskRowVersion.InvalidFormat`
  - `WorkerPortal.SelectedWorkerId.Required` (`Guid.Empty` trên Approve)
  - `WorkerPortal.AdmissionReceiptId.Required` & `WorkerPortal.AdmissionReceiptId.TooLong` (`> 128` ký tự)
- **Worker Join, Rejoin, Progress, Complete & Redeem:**
  - `WorkerPortal.Name.Required` & `WorkerPortal.Name.MaxLength` (`> 100` ký tự sau trim)
  - `WorkerPortal.PhoneNumber.Required` & `WorkerPortal.PhoneNumber.MaxLength` (`> 20` ký tự sau trim)
  - `WorkerPortal.Note.Required` & `WorkerPortal.Note.MaxLength` (`> 1000` ký tự sau trim)
  - `WorkerPortal.IssueFlag.Required` & `WorkerPortal.IssueFlag.Invalid` (không thuộc `None` \| `MaterialShortage` \| `ToolIssue`)
  - `WorkerPortal.PhotoAttachmentIds.InvalidItem` (chứa `Guid.Empty`) & `WorkerPortal.PhotoAttachmentIds.Duplicate` (chứa GUID trùng) *(dùng kèm `CareTask.PhotoAttachmentIds.Required`, `CareTask.PhotoAttachmentIds.ExceedsLimit`, `CareTask.CompletionNotes.MaxLength`, `CareTask.RowVersion.Required`, `CareTask.RowVersion.InvalidFormat` đã có trong `CareTaskValidationCodes.cs`)*
  - `WorkerPortal.Body.NotAllowed` (`Redeem` có request body non-empty)

### 6.5. Ánh xạ Per-Action cho `OpenApiErrorMappingRegistry.cs`
Mọi action mới trên `CareTasksController` (`7` actions) và `WorkerPortalController` (`19` actions) bắt buộc đăng ký `ForAction<TController>(...)` trong `OpenApiErrorMappingRegistry.RegisterAll()` để thỏa `OpenApiErrorCatalogIntegrityTests` & `ControllerResponseMetadataTests`:

| OperationId (`expectedOperationId`) | Profiles cơ sở | `400` Validation/Business | `401` / `403` / `404` | `409` / `429` / `503` (và khác) |
| --- | --- | --- | --- | --- |
| `CareTasks_CreateOrReturnWorkerInvitation` (`O1`) | `common-model-binding-body`, `common-validation-behaviour`, `common-auth-challenge`, `common-authz-forbid`, `common-uow-concurrency`, `common-content-negotiation` | `CareTask.Id.Required`, `CareTask.RowVersion.Required`, `CareTask.RowVersion.InvalidFormat` | `Auth.Unauthorized`, `Auth.Forbidden`, `CareTask.NotFound` | `CareTask.InvitationNotAllowed`, `Common.ConcurrencyConflict`, `Common.TooManyRequests`, `WorkerPortal.SecurityStateUnavailable`, `WorkerPortal.CoordinationUnavailable`, `WorkerPortal.RateLimitUnavailable` |
| `CareTasks_GetWorkerInvitation` (`O2`) | `common-validation-behaviour`, `common-auth-challenge`, `common-authz-forbid` | `CareTask.Id.Required` | `Auth.Unauthorized`, `Auth.Forbidden`, `CareTask.NotFound`, `WorkerPortal.InvitationNotFound` | `Common.TooManyRequests`, `WorkerPortal.SecurityStateUnavailable`, `WorkerPortal.CoordinationUnavailable`, `WorkerPortal.RateLimitUnavailable` |
| `CareTasks_RevokeWorkerInvitation` (`O3`) | Như `O1` | Như `O1` | `Auth.Unauthorized`, `Auth.Forbidden`, `CareTask.NotFound` | `Common.ConcurrencyConflict`, `Common.TooManyRequests`, `WorkerPortal.SecurityStateUnavailable`, `WorkerPortal.CoordinationUnavailable`, `WorkerPortal.RateLimitUnavailable` |
| `CareTasks_GetWorkerRejoinRequests` (`O4`) | `common-model-binding-query`, `common-validation-behaviour`, `common-auth-challenge`, `common-authz-forbid` | `CareTask.Id.Required`, `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`, `WorkerPortal.Page.WindowExceeded` | `Auth.Unauthorized`, `Auth.Forbidden`, `CareTask.NotFound` | `Common.TooManyRequests`, `WorkerPortal.SecurityStateUnavailable`, `WorkerPortal.CoordinationUnavailable`, `WorkerPortal.RateLimitUnavailable`, `WorkerPortal.ProjectionUnavailable` |
| `CareTasks_ApproveWorkerRejoinRequest` (`O5`) | Như `O1` | `CareTask.Id.Required`, `WorkerPortal.RequestId.Required`, `WorkerPortal.RequestRowVersion.Required/InvalidFormat`, `WorkerPortal.TaskRowVersion.Required/InvalidFormat`, `WorkerPortal.SelectedWorkerId.Required` | `Auth.Unauthorized`, `Auth.Forbidden`, `CareTask.NotFound`, `WorkerPortal.RequestNotFound`, `Worker.NotFound` | `Common.ConcurrencyConflict`, `WorkerPortal.RequestNotPending`, `WorkerPortal.RequestExpired`, `CareTask.InvalidStatusTransition`, `Common.TooManyRequests`, `WorkerPortal.SecurityStateUnavailable`, `WorkerPortal.CoordinationUnavailable`, `WorkerPortal.RateLimitUnavailable` |
| `CareTasks_DenyWorkerRejoinRequest` (`O6`) | Như `O1` | `CareTask.Id.Required`, `WorkerPortal.RequestId.Required`, `WorkerPortal.RequestRowVersion.Required/InvalidFormat`, `WorkerPortal.TaskRowVersion.Required/InvalidFormat` | `Auth.Unauthorized`, `Auth.Forbidden`, `CareTask.NotFound`, `WorkerPortal.RequestNotFound` | Như `O5` (trừ `Worker.NotFound`) |
| `CareTasks_ReserveWorkerRejoinAdmission` (`O7`) | Như `O1` | `CareTask.Id.Required`, `WorkerPortal.AdmissionReceiptId.Required/TooLong`, `WorkerPortal.TaskRowVersion.Required/InvalidFormat` | `Auth.Unauthorized`, `Auth.Forbidden`, `CareTask.NotFound` | `Common.ConcurrencyConflict`, `WorkerPortal.AdmissionReceiptUnavailable`, `WorkerPortal.AdmissionSeatBusy`, `CareTask.InvalidStatusTransition`, `Common.TooManyRequests`, `WorkerPortal.SecurityStateUnavailable`, `WorkerPortal.CoordinationUnavailable`, `WorkerPortal.RateLimitUnavailable` |
| `WorkerPortal_Bootstrap` (`W1`) | `common-model-binding-body`, `common-validation-behaviour`, `common-content-negotiation` (+ `worker-strict-json`) | `WorkerPortal.DuplicateField`, `WorkerPortal.UnknownField`, `Common.InvalidInput` (`413` ingress) | `401 WorkerPortal.InvitationRejected` | `429 Common.TooManyRequests`, `503 WorkerPortal.SecurityStateUnavailable`, `503 WorkerPortal.CoordinationUnavailable`, `503 WorkerPortal.RateLimitUnavailable`, `503 WorkerPortal.CommitAmbiguous` |
| `WorkerPortal_JoinTask` (`W2`) | `common-model-binding-body`, `common-validation-behaviour`, `common-auth-challenge`, `common-authz-forbid`, `common-content-negotiation` (+ `worker-strict-json`) | `WorkerPortal.TaskId.Required`, `WorkerPortal.Name.Required/MaxLength`, `WorkerPortal.PhoneNumber.Required/MaxLength`, `WorkerPortal.DuplicateField`, `WorkerPortal.UnknownField` | `401 Auth.Unauthorized`, `401 WorkerPortal.CredentialRejected`, `403 Auth.Forbidden`, `404 CareTask.NotFound` | `409 Common.ConcurrencyConflict`, `409 WorkerPortal.JoinIntentMismatch`, `409 WorkerPortal.AdmissionRequiresExplicitRejoin`, `429 Common.TooManyRequests`, `503 SecurityStateUnavailable/CoordinationUnavailable/RateLimitUnavailable/CommitAmbiguous` |
| `WorkerPortal_CreateRejoinRequest` (`W3`) | Như `W2` | Như `W2` | Như `W2` | `409 Common.ConcurrencyConflict`, `409 WorkerPortal.JoinIntentMismatch`, `429 Common.TooManyRequests`, `503 SecurityStateUnavailable/CoordinationUnavailable/RateLimitUnavailable/CommitAmbiguous` |
| `WorkerPortal_GetRejoinRequestStatus` (`W4`) | `common-validation-behaviour`, `common-auth-challenge`, `common-authz-forbid` | `WorkerPortal.TaskId.Required`, `WorkerPortal.RequestId.Required` | `401 Auth.Unauthorized`, `401 WorkerPortal.CredentialRejected`, `403 Auth.Forbidden`, `404 CareTask.NotFound`, `404 WorkerPortal.RequestNotFound` | `429 Common.TooManyRequests`, `503 SecurityStateUnavailable/CoordinationUnavailable/RateLimitUnavailable` |
| `WorkerPortal_RedeemRejoinRequest` (`W5`) | `common-validation-behaviour`, `common-auth-challenge`, `common-authz-forbid` | `WorkerPortal.TaskId.Required`, `WorkerPortal.RequestId.Required`, `WorkerPortal.Body.NotAllowed` | Như `W4` | `409 WorkerPortal.RejoinNotReady`, `409 WorkerPortal.RejoinDenied`, `409 Common.ConcurrencyConflict`, `429 Common.TooManyRequests`, `503 SecurityStateUnavailable/CoordinationUnavailable/RateLimitUnavailable/CommitAmbiguous` |
| `WorkerPortal_GetTaskDetail` (`W6`) | `common-validation-behaviour`, `common-auth-challenge`, `common-authz-forbid` | `WorkerPortal.TaskId.Required` | `401 Auth.Unauthorized/CredentialRejected`, `403 Auth.Forbidden`, `404 CareTask.NotFound` | `429 Common.TooManyRequests`, `503 SecurityStateUnavailable/CoordinationUnavailable/RateLimitUnavailable/ProjectionUnavailable` |
| `WorkerPortal_GetProgressUpdates` (`W7`), `GetResources` (`W9`), `GetTargetPlants` (`W10`) | `common-model-binding-query`, `common-validation-behaviour`, `common-auth-challenge`, `common-authz-forbid` | `WorkerPortal.TaskId.Required`, `WorkerPortal.PageNumber.OutOfRange`, `WorkerPortal.PageSize.OutOfRange`, `WorkerPortal.Page.WindowExceeded`, `WorkerPortal.UnknownField` | Như `W6` | `429 Common.TooManyRequests`, `503 SecurityStateUnavailable/CoordinationUnavailable/RateLimitUnavailable/ProjectionUnavailable` |
| `WorkerPortal_CreateProgressUpdate` (`W8`) | Như `W2` + `common-uow-concurrency` | `WorkerPortal.TaskId.Required`, `WorkerPortal.Note.Required/MaxLength`, `WorkerPortal.IssueFlag.Required/Invalid`, `CareTask.RowVersion.Required/InvalidFormat`, `WorkerPortal.DuplicateField`, `WorkerPortal.UnknownField` | Như `W6` | `409 CareTask.InvalidStatusTransition`, `409 Common.ConcurrencyConflict`, `429 Common.TooManyRequests`, `503 SecurityStateUnavailable/CoordinationUnavailable/RateLimitUnavailable/CommitAmbiguous` |
| `WorkerPortal_UploadPhoto` (`W11`) | `common-validation-behaviour`, `common-auth-challenge`, `common-authz-forbid` | Tương ứng Issue #50 `ERR-10..16`, `WorkerPortal.TaskId.Required` | Như `W6` | `409 ERR-19`, `410 ERR-20`, `413 ERR-15`, `415`, `422 ERR-21`, `429 Common.TooManyRequests` & `Storage.DailyIngestionCeilingExceeded`, `507 ERR-23`, `503 Security/Rate/Coordination/Storage ERR-24..30` |
| `WorkerPortal_GetPhoto` (`W12`) | `common-validation-behaviour`, `common-auth-challenge`, `common-authz-forbid` | `WorkerPortal.TaskId.Required`, `WorkerPortal.PhotoId.Required` | `401 Auth.Unauthorized/CredentialRejected`, `403 Auth.Forbidden`, `404 CareTask.NotFound` | `429 Common.TooManyRequests`, `503 Storage.BlobUnavailable`, `503 WorkerPortal.SecurityStateUnavailable`, `503 WorkerPortal.CoordinationUnavailable`, `503 WorkerPortal.RateLimitUnavailable`, `503 WorkerPortal.ProjectionUnavailable` |
| `WorkerPortal_CompleteTask` (`W13`) | Như `W8` | `WorkerPortal.TaskId.Required`, `CareTask.PhotoAttachmentIds.Required/ExceedsLimit`, `WorkerPortal.PhotoAttachmentIds.InvalidItem/Duplicate`, `CareTask.CompletionNotes.MaxLength`, `CareTask.RowVersion.Required/InvalidFormat`, `ERR-17/18`, `WorkerPortal.DuplicateField`, `WorkerPortal.UnknownField` | Như `W6` | `409 CareTask.InvalidStatusTransition`, `409 Common.ConcurrencyConflict`, `429 Common.TooManyRequests`, `503 Security/Coordination/RateLimit/Storage.BlobUnavailable/ProjectionUnavailable/CommitAmbiguous` |
| `WorkerPortal_GetCompletionHistory` (`W14`) | `common-model-binding-query`, `common-validation-behaviour`, `common-auth-challenge`, `common-authz-forbid` | `WorkerPortal.TaskId.Required`, `WorkerPortal.PageNumber.OutOfRange`, `WorkerPortal.PageSize.OutOfRange`, `WorkerPortal.HistoryRowVersion.Required` (trang `>1`), `WorkerPortal.HistoryRowVersion.InvalidFormat`, `WorkerPortal.UnknownField` | Như `W6` | `409 Common.ConcurrencyConflict`, `429 Common.TooManyRequests`, `503 SecurityStateUnavailable/CoordinationUnavailable/RateLimitUnavailable/ProjectionUnavailable` |
| `WorkerPortal_GetCurrentCompletion` (`W15`) | `common-validation-behaviour`, `common-auth-challenge`, `common-authz-forbid` | `WorkerPortal.TaskId.Required`, `WorkerPortal.UnknownField` | Như `W6` | `429 Common.TooManyRequests`, `503 SecurityStateUnavailable/CoordinationUnavailable/RateLimitUnavailable/ProjectionUnavailable` |
| `WorkerPortal_GetCurrentCompletionPhotos` (`W16`) & `GetHistoryCompletionPhotos` (`W18`) | Như `W14` | `WorkerPortal.TaskId.Required`, `WorkerPortal.HistoryOrdinal.Invalid` (`W18`), `WorkerPortal.PageNumber.OutOfRange`, `WorkerPortal.PageSize.OutOfRange`, `WorkerPortal.HistoryRowVersion.Required` (**trang `>= 1`**), `WorkerPortal.HistoryRowVersion.InvalidFormat`, `WorkerPortal.UnknownField` | `401 Auth.Unauthorized/CredentialRejected`, `403 Auth.Forbidden`, `404 CareTask.NotFound`, `404 WorkerPortal.CompletionRecordNotFound` | `409 Common.ConcurrencyConflict`, `429 Common.TooManyRequests`, `503 SecurityStateUnavailable/CoordinationUnavailable/RateLimitUnavailable/ProjectionUnavailable` |
| `WorkerPortal_GetCurrentCompletionTextChunks` (`W17`) & `GetHistoryCompletionTextChunks` (`W19`) | Như `W14` | Như `W16`/`W18` + `WorkerPortal.CompletionTextField.Invalid` | Như `W16`/`W18` | Như `W16`/`W18` |

---

## 7. Yêu cầu Phi chức năng, Giới hạn Tải `C2`/`C3` & An toàn Thông tin

- **NFR-WP-01 (Bảng Rate Limiting Fixed-Window `60s` — `C2` LOCKED):** Áp dụng Redis distributed fixed-window `60s` (`QueueLimit = 0`, clock server UTC, không nhân theo số node, cập nhật nguyên tử các dimension trong cùng stage, hết budget hoặc quá ngưỡng partition -> `429 Common.TooManyRequests` kèm `Retry-After` chính xác tới ranh giới cửa sổ bị chặn; Redis lỗi -> `503 WorkerPortal.RateLimitUnavailable`):
  - Coarse ingress toàn Worker Portal + 7 Owner endpoints: `1200`/IP, `3000`/Shared.
  - Bootstrap (sau validate invitation): `60`/IP, `20`/Invitation, `200`/Shared.
  - Join + ExplicitRejoin (chung class, charge trước collision lookup): `60`/IP, `5`/WorkerJoin `sid`, `20`/Task, `200`/Shared.
  - Recovery Poll: `12`/WorkerRecovery `sid`, `60`/Task, `600`/Shared.
  - Recovery Redeem: `5`/WorkerRecovery `sid`, `20`/Task, `100`/Shared.
  - JSON Reads (`detail`, `current`, `history`, `photos` list, `text-chunks`, `progress`, `resources`, `target-plants`): `30`/WorkerTask `sid`, `180`/Task, `1800`/Shared.
  - Worker Progress + Complete: `10`/WorkerTask `sid`, `40`/Task, `200`/Shared.
  - Worker Photo Upload Starts: `6`/WorkerTask `sid`, `20`/Task, `100`/Shared.
  - Worker Private Photo Download Starts: `20`/WorkerTask `sid`, `80`/Task, `400`/Shared.
  - Owner Reserve + Approve + Deny: `30`/User, `10`/Task, `120`/Shared.
  - Owner Recovery Queue Reads: `60`/User, `30`/Task, `300`/Shared.
- **NFR-WP-02 (Concurrent Download Lease & Partition Caps — `C3` Baseline Candidate có điều kiện):**
  - Download binary đang sống: tối đa `1`/WorkerTask `sid`, `2`/Task, `8`/Shared; hard stream duration `90s`, lease TTL `120s` (không renew/sliding, release CAS theo `leaseId`).
  - Dynamic rate partition entries tối đa `8192` toàn phân hệ (`2048` pre-auth IP + `6144` validated capability/sid/User/Task), xóa entry sau `window-end + 60s`; không nhận request tạo partition vô hạn từ token chưa xác thực.
- **NFR-WP-03 (Chống Rò rỉ Dữ liệu & Logging):** Cấm tuyệt đối log `Authorization` header, `invitationToken`, `InvitationProtectedToken`, `RequestedName`, `RequestedPhone`, `CanonicalName`, `CanonicalPhoneNumber`, `StorageKey`, hay raw stack trace/exception SQL có giá trị dữ liệu. `ChangeHistory` của thao tác Worker ghi `ActorType.WorkerToken`, `ChangedBy = null`, IP qua `ADR-022`; thao tác Owner ghi `ActorType.User` và `UserId` Owner.

---

## 8. Ranh giới Phụ thuộc, Ngoài phạm vi & Tiêu chí Nghiệm thu (`AC-WP-01 .. AC-WP-10`)

### 8.1. Ranh giới Phụ thuộc Giữa Các Phân hệ
1. **Phụ thuộc Issue #50 (`feat-care-task-execution-verification-api`):** `POST /api/worker-portal/tasks/{id}/photos` và `POST /api/worker-portal/tasks/{id}/complete` tái sử dụng toàn bộ hạ tầng streaming, prefix sniff, `DecoderWorker` (`ImageSharp 3.2.0`), ledger `StorageVolumeAccounting` / `DailyStorageIngestionLedger` / `StorageReservation` và `Global -> PhotoUpload` lock từ Issue #50 (hiện đang dở dang/uncommitted trên `D:\HQSCare_Server_UC049`), mở rộng thêm `WorkerPhotoBindings` cho `ActorType.WorkerToken`. Các API Owner (`Start`, `Complete`, `Rework`, `Verify`, `Photos`) giữ nguyên hợp đồng `UC-057/058`, chỉ yêu cầu các writer liên quan (`Complete`, `Rework`, `Verify`, `Cancel`, `UpdateCareTaskDetails`) tham gia khóa `CareTask_Security_{taskId}` và projection guard `E2`.
2. **Ngoài phạm vi (`Out of Scope`):**
   - **KHÔNG** triển khai bộ phát thông báo `UC-086` hay durable transactional outbox (chỉ buffer & dispatch domain event sau confirmed SQL commit).
   - **KHÔNG** mở bất kỳ endpoint hoặc trường dữ liệu chi phí nhân công / vật tư (`UC-074`) cho Worker.
   - **KHÔNG** chỉnh sửa mã nguồn, schema client sinh tự động hay test trong repo Frontend `D:\HQSCare_Web` (thuộc Giai đoạn 5 riêng sau khi BE xuất `openapi.json` & cập nhật `API-CHANGELOG.md`).
   - **KHÔNG** phê duyệt từ tài liệu này cấu hình cloud/backup 7 ngày artifact thực tế, cấp khóa bí mật thật hay bỏ qua cổng test-first (`Report 5.0–5.5` -> NUnit Red -> Code Green).

### 8.2. Danh mục Tiêu chí Nghiệm thu (`Not Run / UNVERIFIED — Chưa kiểm chứng thực thi`)
> **Trạng thái kiểm chứng:** Tất cả `AC-WP-01 .. AC-WP-10` đều ở trạng thái **`[ ] Not Run / UNVERIFIED`**. Không tự đánh dấu đạt từ bản đặc tả này.

- [ ] **AC-WP-01 (`O1–O3`, `UC-056`):** Chủ vườn đúng orchard tạo (`201`), mở lại cùng link active (`200` khi active, không tự rotate), đọc `GET` (`200` / `404 WorkerPortal.InvitationNotFound` khi inactive), và thu hồi qua `POST .../revoke` (`200` atomic + idempotent với cùng `rowVersion`); từ chối `Completed`/`Verified`/`Cancelled`/`Personal` (`409 CareTask.InvitationNotAllowed`), foreign orchard (`404 CareTask.NotFound`), stale `rowVersion` (`409 Common.ConcurrencyConflict`).
- [ ] **AC-WP-02 (`W1` Bootstrap `P1` & Rate/Validation):** `POST /bootstrap` nhận `43`-char canonical `base64url` trả `200` (`WorkerJoin` JWT `5m` + `admissionReceiptId`, `no-store`) mà không tạo `Worker`/`CareTaskWorker`; mọi token sai/inactive/closed/rỗng trả đồng nhất `401 WorkerPortal.InvitationRejected`; body JSON syntax/unknown/duplicate sai trả `400` với `WorkerPortal.UnknownField`/`DuplicateField`.
- [ ] **AC-WP-03 (`W2` Join Mới & Idempotent Replay):** `WorkerJoin` hợp lệ tạo mới `Worker` + `CareTaskWorker` dưới khóa `Security(task) -> WorkerRegistry(orchard)` trong một UoW `SaveChanges`, trả `201` (`WorkerTask` JWT `8h` absolute); gửi lại cùng `sid` + cùng canonical `(Join, trimmedName, trimmedPhone)` trả `200` cùng outcome/exp gốc (không gia hạn 8h); gửi khác mode/dữ liệu trên cùng `sid` trả `409 WorkerPortal.JoinIntentMismatch`.
- [ ] **AC-WP-04 (`W2/W3/O4–O7/W4–W5` Rejoin 2+1 & Redeem):** Khi trùng `(MemberOrchardId, PhoneNumber)`, `/join` trả `202` (`WorkerRecovery` JWT `15m`, slot trong `2 public`) mà không lộ `WorkerId`/PII cũ; khi `2 public` đầy trả `429 Common.TooManyRequests` (không lấn seat reserved). Owner reserve (`O7`) tạo hold (`409 AdmissionReceiptUnavailable`/`AdmissionSeatBusy` khi tranh chấp); `/join` trên `sid` có hold trả `409 WorkerPortal.AdmissionRequiresExplicitRejoin`; `/rejoin-requests` (`W3`) chuyển hold sang reserved seat. Owner `Approve`/`Deny` (`O5`/`O6`) kiểm `selectedWorkerId` cùng orchard + hai `RowVersion`; Worker `Redeem` (`W5`, empty body) cấp `WorkerTask` JWT mới, thu hồi session cũ và `Invalidated` các `Approved` grant cạnh tranh của cùng `(task, worker, generation)`.
- [ ] **AC-WP-05 (`W6–W10` Task Detail, Resources, Plants & Progress):** `WorkerTask` xem detail (`W6`, có `notes` & `reworkReason`, tuyệt đối không lộ `TotalLaborCost`/giá/tồn kho/User FK), đọc phân trang `progress-updates`/`resources`/`target-plants` (`Int32`, `offset > 10,000 -> 400 WorkerPortal.Page.WindowExceeded`). `POST .../progress-updates` (`W8`) reject HTTP `note > 1000` (`400`) & enum số (`400 WorkerPortal.IssueFlag.Invalid`), chuyển `Scheduled -> InProgress`, giữ nguyên tồn kho (`GBR-92`), forced scalar touch đổi `CareTask.RowVersion` dù đang `InProgress`.

- [ ] **B6 — chưa nghiệm thu:** W6/W10: raw JSON và OpenAPI target không có rowCode, trả rowName theo nullability hiện hành, giữ plantCode và allowlist; không thêm FK/ID ngoài quyền.
- [ ] **AC-WP-06 (`W11–W13` Ảnh, `E3.O` Disclosure & Complete):** Upload ảnh qua streaming/decoder (`Issue #50`) gán `ActorType.WorkerToken`, `UploadedBy = null`, `WorkerPhotoBindings`. `Complete` (`W13`) kiểm `1..10` ảnh thuộc đúng `sid` & `generation` hiện tại (cấm ảnh staging phiên cũ/Worker khác/Owner/History), CAS claim + projection update + đóng `IsInvitationActive` & generation cùng UoW commit (`Status = Completed`, không `Verified`). `GET .../photos/{photoId}` (`W12`) giữ concurrency lease (`1/sid, 2/task, 8/shared`), cho xem ảnh staging của `sid` hiện tại và ảnh đã tham chiếu trong `Current`/`History` gồm cả **Owner-origin** (`E3.O`), chặn staging của Owner/Worker khác bằng `404 CareTask.NotFound`.
- [ ] **AC-WP-07 (`W14–W19` Completion Projection, `Int64 <= 2^53 - 1` & `X-History-RowVersion`):** Tất cả 6 endpoints `#W14–W19` đọc từ projection `Ready` dưới read-pin `CareTask_Security_{taskId}`, trả header `X-History-RowVersion` (`no-store`) và model `WorkerPortalPaginationMetadata` (`Int64`, `{ items, metadata }` chuẩn). `#W14` bắt buộc `historyRowVersion` từ trang `> 1`; `#W16–W19` bắt buộc `historyRowVersion` ngay trang `1`; mismatch trả `409 Common.ConcurrencyConflict`; `NotReady`/thiếu row/lệch revision/vượt `2^53 - 1` trả `503 WorkerPortal.ProjectionUnavailable`. Đọc đầy đủ text legacy (`> 500` ký tự) theo chunk `<= 2048` Unicode scalar values nguyên vẹn không cắt surrogate pair và đọc đủ `> 10` ảnh legacy (`E3.L`).
- [ ] **AC-WP-08 (`Rework`, `Cancel`, `Verify`, `UpdateDetails` & Writer Guard):** Sau `Rework` (kể cả Domain đặt `IsInvitationActive = true`), toàn bộ token/request/grant/hold thế hệ cũ trả `401 WorkerPortal.CredentialRejected` cho tới khi Owner tạo thư mời thế hệ mới; đổi `Worker -> Personal` ở `UpdateCareTaskDetails` đóng ngay toàn bộ phiên Worker trong cùng UoW; sửa `CompletionPayload` thiếu cập nhật `CompletionRevision` & projection bị UoW pre-DML guard chặn fail-closed.
- [ ] **AC-WP-09 (Audit `ADR-022`, PII Cleanup & Restore Fence):** Mutation Worker ghi `ChangeHistory` với `ActorType.WorkerToken`, `ChangedBy = null`; mọi bản ghi `CanonicalName`/`CanonicalPhoneNumber` bị redact sau `WorkerJoin` 5m; bản sao `RequestedName`/`RequestedPhone` bị redact chậm nhất `EffectiveTerminalAt + 7 ngày` (không xóa `Worker` master/audit/ảnh tham chiếu). Mô phỏng restore với `RestoreEpoch` mới từ chối toàn bộ token/invitation tiền-restore và xác nhận không còn bản sao PII tiền-restore chưa redact trước reopen.
- [ ] **AC-WP-10 (ArchitectureTests, OpenAPI Header & CORS):** `OpenApiErrorCatalogIntegrityTests` kiểm tra 100% mã Worker Portal khớp đúng `_twoSegmentRegex` (Domain/Api) hoặc `_threeSegmentRegex` (Application); `OpenApiErrorMappingRegistry` đủ 26 operations; `openapi.json` chứa header `X-History-RowVersion` (`type: string`, `format: byte`) trên đủ 6 endpoints `#W14–W19`; `CorsIntegrationTests` với `FrontendPolicy` thật xác nhận `Access-Control-Expose-Headers` chứa `Retry-After, Location, X-History-RowVersion` không `*`.

---

## 9. Câu hỏi còn mở ở Cổng Vận hành (Ngoài phạm vi Chặn SPEC CORE)

1. Các tham số vận hành thực tế cho môi trường pilot/production (phần cứng Redis/SQL HA, dung lượng tối đa backup retention `7 ngày` theo từng artifact vật lý, cấu hình `ControlStore` độc lập ngoài DB nghiệp vụ, và xác nhận `Cors:AllowedOrigins` thực tế ngoài dev) giữ làm cổng quyết định triển khai trước khi phát hành production.
2. Việc rà đồng bộ mã lỗi ảnh `CareTask.PhotoAttachment.*` (3 đoạn trong worktree `UC049`) với rule `_twoSegmentRegex` trên nhánh `develop` được xử lý tại bước hợp nhất Issue #50 và Worker Portal trước khi chạy `ArchitectureTests` xanh toàn giải pháp.
