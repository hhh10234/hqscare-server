# Persisted audit IP retention — UC038

## Phạm vi và trạng thái

Policy được người dùng duyệt ngày 2026-11-06, theo ADR-022 và SPEC orchard-spatial §17. Runbook mô tả cơ chế trong source và điều kiện vận hành; không phải giấy phép deploy, bằng chứng production rehearsal hoặc xác nhận infrastructure đang đáp ứng. Không áp policy file log ADR-011 thay policy DB audit.

Chỉ UC038 bắt đầu ghi `ChangeHistories.ClientIp`; legacy rows/callers vẫn null. Không tuyên bố retrofit toàn bộ audit. Không có endpoint/export nghiệp vụ cho IP. Chỉ nhân sự security/operations được giao thẩm quyền mới được access/export; task không tạo grants mới.

## Cơ chế được triển khai

- IP nullable `varchar(45)`, canonical tại audit boundary; invalid/absent thành `unknown`. Không lấy IP do body tự khai; trusted forwarded-header/RemoteIpAddress pipeline giữ nguyên.
- Expired khi `ChangedAt <= UTC now - 30 × 24 giờ`. Cleanup chỉ đặt `ClientIp = NULL`; giữ rows, actor, timestamps, reason, old/new JSON và Plant rowversion. Áp mọi row có IP, không giới hạn entity/action.
- Store dùng một UPDATE có subquery tối đa500, thứ tự ChangedAt/Id và predicate expired/non-null ở cả outer update và selection. Mỗi batch có final EXISTS dùng cutoff mới; không suy drained từ affected=0 hoặc <500. Idempotent, nhiều node có thể cạnh tranh cùng batch mà không cần distributed lock.
- Sau migration/initialisation, startup coordinator drain trước `RunAsync`; budget2phút với linked cancellation. SQLfailure, timeout hoặc backlog còn lại làm startup thất bại, không serve bằng node đó.
- Hosted worker chạy ngay rồi chờ5phút sau cycle thành công. Mỗi periodic cycle tối đa20batches hoặc30giây, có final EXISTS. Failure/backlog gọi `StopApplication` cho node hiện tại, không tiếp tục serve bằng retry vô hạn. Normal shutdown hủy delay/store, không gọi StopApplication giả vì lỗi maintenance.
- getdocument generation không thực hiện initialisation/retention/hosted-worker DB work. Đây là đường sinh tài liệu, không phải production disable switch.
- Budget phụ thuộc cancellation responsiveness của provider; không bảo đảm process kill đúng deadline. Không cam kết purge vật lý đúng mili-giây thứ30ngày hoặc SLA5phút trong downtime.

Nguồn: `src/Infrastructure/Persistence/Repositories/AuditIpRetentionStore.cs`, `src/Infrastructure/Services/AuditIpRetentionCoordinator.cs`, `AuditIpRetentionWorker.cs`, `src/Api/Program.cs`. Các suite sandbox kiểm cutoff/bounds/concurrency/atomicity/startup/worker; không chứng minh production grants, fencing hoặc backup expiry.

## Điều kiện bắt buộc trước deployment

| Điều kiện | Người vận hành cần xác minh | Trạng thái hiện tại |
| --- | --- | --- |
| Database grants | Runtime identity chỉ có quyền cần cho app/migration/cleanup; audit IP access/export restricted, không quyền đọc tràn cho BI/direct consumers | UNVERIFIED — không kiểm grants production |
| Monitoring | Thu nhận heartbeat/cycle status, last success, backlog, duration/count/cutoff; cảnh báo node dừng/startupfail và heartbeat mất; không ghi IP/IDs/SQLparameters/audit payload | UNVERIFIED — chưa cấu hình/kiểm hệ thống giám sát |
| Clock | UTC clock synchronization trên mọi node; điều tra clock drift trước resume | UNVERIFIED — chưa kiểm clock production |
| Restart/availability | Retention-capable build trên mọi node; restart chỉ sau xử lý nguyên nhân, không vòng restart vô hạn để lách failclosed | UNVERIFIED — chưa kiểm orchestrator/runbook thực tế |
| Restore fence | Inventory đầy đủ API, workers, BI, exports, direct consumers; quyền và cơ chế ngăn tất cả đọc dữ liệu đến khi cleanup/finalcheck đạt | UNVERIFIED — chưa rehearsal production |
| Backups | Retention/expiry của immutable backups và quyền access riêng; không suy backup hết IP sau30ngày | UNVERIFIED — chưa có số ngày backup được xác minh |

Chỉ phát hành recording cùng retention schema/service/startup/worker trong một release. Không release recording trước maintenance hoặc bỏ retention để giữ availability. Người chịu trách nhiệm deployment phải xử lý/ghi bằng chứng các điều kiện ngoài sandbox; merge/CI/test xanh không thay các bước này.

## Khi maintenance lỗi hoặc backlog còn lại

1. Tôn trọng failclosed: node không được phục vụ bằng build bỏ guard/worker. Không sửa timeout/batch/retention hoặc disable worker để làm xanh.
2. Nhân sự có thẩm quyền kiểm trạng thái DB connectivity/permissions, clock, cancellation responsiveness, backlog và heartbeat qua công cụ vận hành được phê duyệt. Không đưa IP, credentials, connection strings hoặc raw audit JSON vào ticket/log.
3. Fence các consumer có thể sử dụng dữ liệu ngoài app node đã dừng; StopApplication một node không tự fence node khác hoặc BI.
4. Sau xử lý nguyên nhân, khởi động retention-capable build theo quyền vận hành. Startup drain và final EXISTS phải hoàn tất trước nhận traffic. Không claim cleanup trong khoảng downtime.

Runbook không cho phép tự start/stop API/SQL/Redis, không chứa command dùng credentials và không thêm scheduler/sidecar/SQLAgent.

## Restore purge-before-use

1. Lập inventory/fence mọi consumer **trước** khi mở dữ liệu restore; bao gồm API, worker, BI, exports và direct DB access. Restore vào môi trường cô lập, không online restore dưới live nodes.
2. Giữ immutable backup nguyên trạng. Chỉ cleanup bản DB đã restore; access giới hạn cho nhân sự được giao.
3. Dùng retention-capable build đã kiểm với đúng clock UTC và schema phù hợp; initialisation/migration rồi startup drain trước serve. Chỉ coi cleanup xong khi final EXISTS không còn IP expired tại cutoff hiện tại và không có failure/timeout/cancellation chưa giải quyết.
4. Người vận hành lưu bằng chứng trạng thái/cutoff/count/finalcheck an toàn và xác nhận fence vẫn còn hiệu lực trong toàn bộ quá trình. Không xuất giá trị IP hoặc secrets làm evidence.
5. Chỉ release fence sau khi người có thẩm quyền xác minh mọi consumer sẽ dùng bản dữ liệu đã cleanup và retention tiếp tục hoạt động. Startup gate của một API không chứng minh tất cả consumer đã fenced.

Sandbox restore/startup simulation không phải production restore proof. Backup expiry được xác minh riêng; purge DB restore không xóa IP trong immutable backups.

## Rollback

Migration `20261106232259_AddChangeHistoryClientIp` additive nullable + filtered index. Down chủ động ném `NotSupportedException`, không drop column/index; không dùng schema downgrade để rollback app. Chỉ rollback về retention-capable build giữ schema và policy. Nếu không có build phù hợp, giữ fence/ngừng sử dụng dữ liệu và xử lý theo vận hành; không chuyển về legacy-only build làm maintenance biến mất.

## Ranh giới nghiệm thu

Build/tests/coverage và deterministic OpenAPI thuộc kiểm chứng source/sandbox. Source commit/schema hash/immutable publication do Navigator chốt trong cùng feature PR. Merge không xác nhận deployment, FE sync/E2E, quyền truy cập production, backup expiry hay rehearsal restore. Các mục UNVERIFIED ở trên là release conditions thực tế, không được đánh dấu PASS chỉ từ runbook này.
