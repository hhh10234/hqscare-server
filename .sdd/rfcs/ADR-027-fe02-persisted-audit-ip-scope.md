# ADR-027: Mở recording persisted audit IP cho FE-02, giữ retention ADR-022

| | |
| --- | --- |
| Trạng thái | Đã chốt thiết kế/phạm vi bởi người dùng; chưa nghiệm thu implementation |
| Ngày | 2026-11-15 |
| Nguồn duyệt | D09 chọn 2026-11-14; G0/Execution Plan duyệt 2026-11-15 “duyệt quyết định cho cả 2 bước” |
| Liên quan | Bổ sung scope recording ADR022, giữ nguyên nội dung/lịch sử ADR011/014/021/022/023; SPEC FE02 amendment v0.3 |
| Cơ chế kiểm tra dự kiến | [Quy tắc tài liệu] FE02 atomic audit + null/known trusted IP + retention/restore/startup/worker-failure tests; chưa tích hợp/đạt |

## Bối cảnh

CONSTITUTION yêu cầu audit gồm IP; ADR022 mới mở recording UC038, không blanket toàn repo. FE02 cần UC023–031 và staging lifecycle audit nhưng không được dùng yêu cầu này để hạ fail-closed retention hoặc chép IP vào business snapshots/notifications.

## Quyết định

- Mở recording ClientIp nullable cho business mutations UC023–031 và staging state-changing operations cần trace FE02. No-op allocation/GET không giả audit mutation. Ghi chủ động ChangeHistory qua repository, atomic với business SQL transaction theo ADR021; technical worker transitions dùng actor BackgroundJob/ChangedBy null phù hợp, không fabricate user.
- User actor chỉ JWT ICurrentUser; IP chỉ trusted IClientIpProvider và canonical audit boundary ADR022, unknown=>null, không request-supplied actor/IP và không backfill legacy. Worker giữ original event actor metadata riêng, không ghi đè lịch sử user thành worker.
- Giữ nguyên ADR022: IP đủ30×24hUTC theo ChangedAt→null riêng ClientIp, restricted access/export, startup catch-up trước serve, bounded periodic maintenance, error/backlog fail-closed StopApplication, restore isolated/fenced purge-before-use. Không thực hiện câu v0.2 “tránh StopApplication”. Không tạo grants/endpoint audit-IP mới.
- IP không PreviousValue/NewValue/snapshot/notification/DTO/export nghiệp vụ hoặc ordinary logs; purge không tạo bản sao IP mới. Không sửa shared security event IP formatter vì audit policy.
- Recording FE02 không release trước retention schema/service/startup/worker và tests tương ứng có hiệu lực trên rows mới. App rollback/restore không bỏ retention; backup expiry không bị policy FE02 tự đổi.

## Hệ quả

Mở rõ phạm vi policy nhưng không claim audit-compliant toàn repo hoặc production. Availability phụ thuộc maintenance theo lựa chọn fail-closed cũ. Cần test fresh-scope rows FE02 đúng cutoff/equality, retention không xóa history/business fields, startup không serve trước purge và worker failure dừng node đúng policy.

## Rủi ro còn mở

Production grants/access restrictions/monitoring/clock sync/restart/fencing/backup expiry cần ops kiểm thực; sandbox test/runbook không là production nghiệm thu. Immutable backups không tự xóa IP sau30ngày; restore purge-before-use vẫn bắt buộc. Không dùng ngoại lệ G6 UC005–009 làm quyền của ADR này.
