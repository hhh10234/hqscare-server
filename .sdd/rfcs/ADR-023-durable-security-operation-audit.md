# ADR-023: Điều phối thao tác bảo mật bằng SQL intent và Redis receipt

| | |
| --- | --- |
| Trạng thái | Đã duyệt phương án bởi người dùng ngày 2026-11-09; chưa nghiệm thu implementation |
| Ngày | 2026-11-09 |
| Liên quan | Bổ sung ngoại lệ hẹp cho [ADR-014 §3](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md), [ADR-021](ADR-021-ghi-nhan-chu-dong-change-history-trong-uow.md); giữ [ADR-018](ADR-018-trang-thai-bao-mat-redis-rate-limit-401.md), [ADR-022](ADR-022-persisted-audit-ip-retention.md); SPEC account-onboarding §4 |
| Cơ chế kiểm tra dự kiến | `[Quy tắc tài liệu]` — các ca kiểm tra bắt buộc ở §9 chưa phải kết quả đã chạy |

## Bối cảnh

G6 yêu cầu SQL intent **được commit trước** thao tác Redis, rồi ghi outcome có correlation.
Unlock hiện tại xóa lock trước khi UoW lưu ChangeHistory: SQL lỗi hoặc process dừng có thể
để lại Redis đã thay đổi mà không có audit bền vững. Reset-access còn có revocation trước
password commit và unlock sau commit. Chỉ gọi AddAsync cho intent trong UoW đang mở không
đáp ứng yêu cầu committed intent.

ADR-014 §3 quy định một lần lưu qua UoW; ADR-021 gắn successful business history vào cùng
transaction với business mutation. Không có transaction phân tán SQL/Redis/SMTP. Vì vậy
cần ngoại lệ điều phối cụ thể, thay vì ngầm sửa UoW chung hoặc mô tả một failure sau commit
như rollback toàn bộ request.

### Nguồn phê duyệt và quyền soạn

Người dùng yêu cầu triển khai G6, sau đó trả lời **“đồng ý đề xuất”** cho phương án tám mục,
được ghi trong plan `2026-11-03-uc005-uc007-review-fixes.md`, mục phê duyệt ngày 2026-11-09
12:04 +07:00. Sau thảo luận chính sách, người dùng chọn **“Mở thay đổi chính sách”** và xác
nhận **“oke được sửa ADR nếu ADR bị thiếu”**. Ngoại lệ authoring hẹp được ghi ở AGENTS backend.
ADR này ghi lại quyết định đó, không phải agent tự duyệt thiết kế mới, nghiệm thu code,
nâng trạng thái kiểm chứng hoặc sửa quyết định lịch sử.

## Quyết định

### 1. Phạm vi và ranh giới

Áp dụng cho UC009 unlock-only, reset-access (revocation và unlock sau password commit),
và bước revocation của UC008 deactivate. Không mở rộng toàn bộ login/logout, OTP, cache
hoặc SMTP. Không thêm package, saga framework, queue hoặc distributed transaction.

Giữ actor từ JWT qua ICurrentUser và kiểm tra quyền riêng với target. Domain/Application
không biết EF. Handler không gọi SaveChanges. UoW thông thường và quy tắc domain event
chỉ phát sau commit thành công vẫn giữ nguyên.

**Ngoại lệ cho ADR-014 §3:** adapter G6 chuyên biệt trong Infrastructure được dùng nhiều
DbContext/transaction độc lập để commit intent, dispatch claim và outcome. Application
chỉ thấy abstraction trung lập EF. Ngoại lệ không trao quyền SaveChanges cho mọi handler,
repository hoặc query; không thay persistence semantics ngoài G6.

**Bổ sung ADR-021:** business SQL mutation và successful business ChangeHistory vẫn cùng
transaction. Intent/dispatch là technical audit riêng, không là successful business history.
Với Redis mutation, outcome đã được chứng minh và business ChangeHistory tương ứng được
commit cùng một SQL transaction, sau Redis; không tuyên bố transaction đó bao trùm Redis.
Giữ nguyên file ADR-014/021 để bảo toàn lịch sử, không đánh dấu toàn bộ hai quyết định đã bị thay thế.

### 2. SQL coordination và technical audit

- `SecurityOperations`: trạng thái điều phối có OperationId, loại thao tác, actor, target,
  reason, request fingerprint, mốc UTC, trạng thái từng bước, rowVersion/CAS claim và cutoff
  revocation cố định của operation. Có đủ dữ kiện không nhạy cảm để đối chiếu receipt mà không
  dùng lại request body hoặc credential. Idempotency scope phải được cưỡng chế bằng unique constraint.
- `SecurityOperationEvents`: append-only technical audit liên kết operation và step; các sự kiện
  gồm IntentRecorded, DispatchStarted, Applied, NoChange, Rejected, Unknown. Terminal outcome
  và successful ChangeHistory được bảo vệ unique theo operation/step để reconciliation không ghi trùng.
- `ChangeHistories`: chỉ ghi thay đổi nghiệp vụ thực sự, thêm correlation operation/step.
  Không ghi credential, password hash, token, OTP, request payload hoặc receipt chứa secret
  trong cả ba bảng, log hay evidence. Password hash chỉ ở credential store hiện có của User.
- Thời gian dùng TimeProvider và DateTimeOffset UTC. Persisted audit IP nếu có phải tuân
  ADR-022, không tự tạo cột IP ngoài retention/access policy hiện hành.

### 3. Unlock và receipt

1. Xác thực, phân quyền, validation; với request có yêu cầu rowVersion, kiểm version client trước no-op.
   Không tự thêm rowVersion vào unlock-only vốn chỉ nhận reason; SQL target-row lock/revalidation
   vẫn bắt buộc cho execution phase của thao tác này.
2. Commit SQL intent trước mọi Redis mutation thuộc protocol.
3. CAS claim duy nhất và commit DispatchStarted trước dispatch.
4. Trong execution phase có thời hạn, lấy SQL target-row lock, đọc lại role/Active/phiên bản
   theo điều kiện nghiệp vụ; serialize với deactivate. Không giữ transaction vô hạn khi Redis chậm.
5. Lua kiểm receipt theo OperationId trước. Có receipt thì trả đúng outcome cũ, không mutation lại.
   Chưa có receipt thì conditional unlock và ghi receipt **trong cùng Lua**.
6. Commit actual outcome và successful ChangeHistory cùng SQL transaction. Chỉ Applied đã
   được lưu mới trả thành công. NotLocked ghi NoChange, trả 409, không tạo success history.

Dispatcher chỉ được chạy sau claim hợp lệ. DispatchStarted mà không tìm thấy receipt **không**
cho phép redispatch tự động: có thể Redis đã áp dụng nhưng receipt bị mất. Retry/reconciler
không được xóa lock mới hình thành sau thao tác cũ. Không suy success từ việc lock key hiện vắng.

Receipt bất biến theo operation/step, không chứa secret; mặc định TTL 7 ngày. Các key trong
một Lua phải tương thích cùng Redis slot nếu triển khai Cluster; layout lock hiện tại chưa
là bằng chứng hỗ trợ Cluster. Không tự thay toàn bộ keyspace login để tuyên bố hỗ trợ Cluster.

### 4. Reset-access theo ba giai đoạn

**A — Revocation:** commit intent trước Redis, dùng cutoff cố định của operation; retry không
nâng cutoff để thu hồi các session mới hơn. Lưu receipt/outcome. Redis error hoặc Unknown
chặn bước thay credential. SQL lỗi sau Redis không khôi phục session và không được claim rollback.

**B — Credential SQL:** trong UoW business hiện có, lưu temporary-password hash, one-time flags,
MustChangePassword, business history và unlock intent. Không lưu password plaintext/ciphertext
cho replay; không ghi LockoutStatus=Unlocked trước khi có unlock outcome thật. User update
vẫn dùng rowVersion client, không đọc bản mới rồi thay original version của request.

**C — Postcommit unlock:** chạy receipt protocol, lưu outcome/history thực tế. Chỉ trả temporary
password khi các bước bắt buộc hoàn tất; response no-store. Nếu credential SQL đã commit nhưng
unlock/outcome lỗi, trả lỗi không chứa credential; không claim SQL rollback. Operation giữ
khả năng reconciliation. Cấp credential mới cần operation mới và rowVersion mới; không cố
khôi phục credential plaintext từ audit.

UC008 deactivate dùng cùng fixed-cutoff revocation protocol; SQL trạng thái và business history
vẫn atomic. Audit phải thể hiện đúng những bước đã áp dụng dù bước SQL sau revocation thất bại.

### 5. Idempotency và hợp đồng HTTP

Các endpoint quản trị thuộc protocol yêu cầu `Idempotency-Key` UUID. Bind key với actor,
target, operation type và fingerprint của input nghiệp vụ chuẩn hóa, bao gồm rowVersion;
không nhận actor identity từ header/body. Fingerprint không chứa hoặc băm password để lưu audit.

- Same key, same bound request: không chạy mutation mới; lookup replay trước kiểm version
  hiện tại, vì chính lần thành công trước có thể đã thay rowVersion.
- Same key, actor/target/type/payload khác: 409, không tiết lộ thông tin operation khác.
- In-progress hoặc Unknown: 409 với mã riêng, không trả success giả hoặc tự redispatch.
- Completed unlock: có thể replay 200 từ SQL.
- Completed reset: không reissue temporary password; response bị mất cần reset mới với key
  và version mới. Không cache response chứa secret trong SQL/Redis.

Đây là breaking delta: validation/error catalog, OpenAPI, API-CHANGELOG và test contract phải
đổi đồng bộ. FE được người dùng hoãn; không tuyên bố FE hiện tại compatible hoặc đã sync.

### 6. Reconciliation và cancellation

BackgroundService nhỏ trong Infrastructure, mặc định scan 30 giây, bounded batches, chỉ đọc
receipt và pending SQL operations. Ghi outcome/history idempotently; không gọi unlock hoặc
revoke lại. Receipt thiếu sau deadline thích hợp -> Unknown và cảnh báo vận hành, không suy
đoán Applied. Bằng chứng receipt xác thực tìm lại được có thể dùng để hoàn tất outcome một
cách idempotent; thiếu receipt không đủ bằng chứng kết luận NoChange hay Applied.

Sau dispatch dùng completion budget nội bộ có giới hạn, mặc định 10 giây, để lưu outcome khi
request bị ngắt; không dùng CancellationToken.None vô hạn. Crash/process kill vẫn có thể
ngắt completion: durable intent và receipt/reconciler xử lý phần còn lại. Cancellation trước
dispatch không được biến thành Applied. SQL row lock, Redis timeout và completion deadline
phải có thứ tự/giới hạn rõ để cạnh tranh không giữ request hoặc transaction vô hạn.

Receipt TTL không là SQL audit retention. Không xóa SQL audit chỉ vì receipt hết hạn. Không
claim exactly-once cross-store hoặc khả năng phục hồi outcome sau mọi dạng mất Redis.

### 7. Phương án không chọn

- Add intent rồi chờ UoW cuối request: chưa commit trước Redis, không durable.
- Redis trước, chỉ ghi log/ChangeHistory sau: mất audit nếu SQL lỗi/crash.
- Reconciler gọi unlock lại: có thể xóa lock mới, sai nghiệp vụ và audit.
- SQL/Redis distributed transaction: không có bảo đảm này trong stack hiện tại.
- Lưu temporary password để replay reset: tăng rủi ro credential, trái phạm vi đã duyệt.
- Thay UoW chung hoặc thêm generic outbox/framework: mở rộng quá phạm vi G6 cần thiết.

### 8. Hệ quả và rủi ro còn mở

Tăng schema, adapter, state transitions và tests. SecurityOperations là mutable coordination;
SecurityOperationEvents/ChangeHistory là audit, không lẫn ba trách nhiệm. Có cửa sổ partial
completion có chủ đích: revocation có thể tồn tại dù password/status SQL thất bại; credential
có thể đã commit dù client chưa nhận secret. Cần chỉ dẫn vận hành rõ, không “rollback” giả.

Redis mất receipt có thể buộc operator xử lý Unknown. SQL lock trong khi gọi Redis tăng latency
và nguy cơ deadlock; implementation phải chứng minh bounded execution/lock ordering bằng tests.
Unique constraints và CAS là bắt buộc, không dùng kiểm tra trước trong bộ nhớ làm bảo đảm race.
Key TTL/Redis durability/HA và quyền vận hành production vẫn cần xác minh riêng.

### 9. Kiểm tra bắt buộc trước nghiệm thu

- SQL intent failure -> không có Redis mutation.
- Redis Applied nhưng outcome SQL failure -> intent còn, reconciliation lưu đúng một outcome/history.
- Relock trước retry/reconciliation -> lock mới còn nguyên.
- Concurrent same key -> một dispatcher; different operations cùng lock -> không hai success history.
- Competing deactivate/reset/unlock; target-role/Active và rowVersion được revalidate đúng.
- Crash/cancellation mỗi phía commit intent, DispatchStarted, Lua, password commit, outcome commit.
- Receipt mất/hết TTL -> Unknown, không success từ key vắng và không redispatch tự động.
- Reset lỗi sau password commit -> không secret trong response/audit/log và không claim rollback.
- Fixed revocation cutoff không trượt khi retry; replay không thu hồi session mới.
- Idempotency header/binding/conflicts/replay trong validation, runtime và generated contract.
- Migration mới, rollback/constraints/indexes được kiểm tra trên SQL test; không sửa migration đã commit.
- Build 0 warning, targeted/full tests gồm ArchitectureTests và coverage business logic mới >=80%.

Đây là tiêu chí tương lai; ADR không tự chứng minh implementation hoặc tests đã đạt.
