# ADR-026: FE-02 recipient snapshot và scoped durable notification worker

| | |
| --- | --- |
| Trạng thái | Đã chốt thiết kế bởi người dùng; chưa nghiệm thu implementation |
| Ngày | 2026-11-15 |
| Nguồn duyệt | D10 chọn 2026-11-14; G0/Execution Plan duyệt 2026-11-15 “duyệt quyết định cho cả 2 bước” |
| Liên quan | ADR014/021/024; UC086 hiện hữu; SPEC API FE02 amendment v0.3 |
| Cơ chế kiểm tra dự kiến | [Quy tắc tài liệu] API producer→UC086 list/open, two-worker/restart/fencing/dedupe/rollback tests; chưa tích hợp/đạt |

## Bối cảnh

Fanout chỉ lưu một job rồi query owners sau commit không thể giữ recipients tại event time. Insert Notifications từng user đồng bộ làm nặng business transaction; transient event handler không durable. Worker retry/crash có thể nhân hoặc bỏ recipients nếu cursor và insert không atomic.

## Quyết định

- Reuse UC086 list/open, không tạo notification API khác. Payload typed safe target IDs/template, không buyer/price/IP/SAS. Owner target projection không có commercial properties dù null.
- Allocation changed/QC/supplement stage Notifications cùng business/history transaction; allocation no-op không tạo history/notification. Mỗi batch có thể nhiều owner, không gọi là luôn1-1.
- Publish và DeliveryRecorded fanout stage scoped FE02 SQL job cùng distinct user recipient snapshot ledger bằng set-based INSERT SELECT trong chính business transaction. Snapshot chỉ user đủ điều kiện lúc event commit, không query sau commit rồi nhận là snapshot.
- Background adapter batches: unique(EventId,RecipientId), notification insert và recipient/progress update cùng transaction. CAS lease có monotonic fencing để worker cũ hết lease không commit progress/insert trái quyền. Retry/crash trước/sau commit và cạnh tranh hai worker không mất/trùng.
- Worker được loại recipient đã mất tư cách trước delivery, không thêm owner mới vào event cũ. Open target luôn reauthorize theo hiện tại; foreign Notification404, target unavailable theo UC086 contract hiện hữu. Worker giữ original event actor metadata, không giả HTTP JWT.
- Adapter worker có transaction kỹ thuật riêng, là ngoại lệ hẹp cho thực thi background của ADR014 §3; HTTP handler vẫn một UoW save, không mediator loop/multiple SaveChanges/generic outbox. Business change và intent/history vẫn atomic ADR021.

## Hệ quả

Recipient ledger tăng write volume tại business commit, cần indexes/batch bounds/grants/monitoring. Snapshot và eligibility hiện tại có semantics riêng, phải test owner đổi/mất quyền, không phát sự kiện cũ cho owner mới. Scoped durable job không giải quyết delivery toàn repo hoặc email/SMS/push.

## Rủi ro còn mở

NFR event commit→UC086<=30s và normalAPI<=2s cần đo trên dataset/load đã thống nhất; set-based insert/job không chứng minh SLA. Worker outage/dependency errors phải surfaced/retried, không silent skip. Chưa có performance acceptance hay production monitoring verification.
