# ADR-022: IP trong audit lưu trữ và retention

| | |
| --- | --- |
| Trạng thái | Policy được người dùng duyệt 2026-11-06; source và tests đã tích hợp, Navigator review bằng chứng sandbox ngày 2026-11-07; chưa xác nhận deployment hoặc điều kiện vận hành production |
| Phạm vi | UC038 issue32, nullable ClientIp trong ChangeHistory, retention của field này |
| Nguồn | SPEC orchard-spatial §17; Constitution điều2; ADR011 và ADR021 giữ nguyên lịch sử |

## Bối cảnh

Constitution yêu cầu audit gồm IP. ChangeHistory hiện chưa có IP; UC038 cần audit nguyên tử cho cập nhật Plant. IP là dữ liệu cá nhân. ADR011 chốt file log30ngày, không phải policy DB audit. Ngày2026-11-06 người dùng trực tiếp chốt đề xuất DB audit-IP30ngày/accesshạnchế/restorepurgebeforeuse. Không lấy quyền tự chọn HOW thay quyền đặt policy; policy này có chấp thuận riêng của người dùng.

## Quyết định

- Thêm nullable ClientIp varchar45; legacy rows/callers giữ null, không backfill. Chỉ mở recording UC038, không tuyên bố retrofit audit toànrepo. Actor/timestamp/nội dung lịch sử giữ nguyên.
- Canonical IP từ trusted IClientIpProvider, normalize mappedIPv4/IPv6 bỏscope riêng auditboundary; invalid/null=>unknown, không nhận input client hoặc truncate. Không sửa shared security logging formatter, không log audit payload/IP/notes.
- IP đủ30x24h theo ChangedAt/UTC thì null riêng ClientIp, không xóa history. Không trả qua Plant API/DTO/export nghiệp vụ. Chỉ người được giao điều tra bảo mật/vận hành có thẩm quyền được access/export; task không tạo endpoint hoặc grants mới.
- Maintenance adapter Infrastructure qua Application interface: bounded idempotent cleanup, index filtered ChangedAt/Id nonnullIP; startup catch-up sau migration trước serve, periodic worker fail-closed StopApplication khi error/backlog. Chi tiết batch500/cadence5phút/budgets và test gates ở SPEC§17; không hard physical purge SLA trong downtime.
- Additive migration mới; Down từ chối schema downgrade, không DropColumn. App rollback giữ schema và chỉ dùng retention-capable build. Không legacy-only rollback tự làm maintenance biến mất.
- Immutable backup không sửa. Backup expiry theo policy phải xác minh riêng, chưa có sốngày được chốt. Restore isolated/fence mọi consumer, cleanup expiredIP và finalcheck trước datause. Startup gate không thay operational fencing, không support restoreonline dưới liveconsumers.

## Hệ quả và điều kiện triển khai

Recording không được release trước retention schema/service/startup/worker và tests. Availability phụ thuộc maintenance vì chọn failclosed thay tiếp tục serve khi retention lỗi. Mỗinode failure chỉ dừng node đó; external monitoring/restart/clock-sync/DBgrants/fence/backup expiry cần vận hành kiểm thật, chưa được chứng nhận bởi tài liệu/tests sandbox. Runbook/tests không phải approval deployment hay quyền sửa infrastructure.

## Kiểm chứng và runbook — Navigator 2026-11-07

Source triển khai migration additive/Down refusal, atomic audit và guarded bounded retention/startup/worker. Navigator review trực tiếp source và actual execution theo plan issue32, gồm SQL retention/startup/restore simulation, full API 1015 tests pass (log139), worker/coordinator14tests pass sau timer-registration barrier (log148), isolated build0warning/error (log147). Đây là sandbox evidence được review, không phải Navigator đã chạy lại mọi suite hoặc production rehearsal. Các failed attempts vẫn giữ trong plan; publication/sourcecommit và nghiệm thu toànissue theo gate riêng, không suy từ trạng thái ADR.

Runbook: [Persisted audit IP retention](../../docs/audit-ip-retention-runbook.md). Monitoring, clock synchronization, grants/access restrictions, consumer fencing, restart policy và backup expiry vẫn UNVERIFIED ở production; phải được người vận hành xác minh trước deployment. Không nâng tất cả các điều kiện này thành đã chạy đạt từ kết quả sandbox.

Không sửa ADR011/021/Constitution để hợp code. Không claim xoá toàn bộIP trong backups sau30ngày. Không log bản saoIP khi purge. Không tạo audit mới chứa IP đãxóa. Restore hoặc rollback không được bỏ retention policy.
