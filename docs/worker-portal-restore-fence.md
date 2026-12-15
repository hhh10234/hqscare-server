# Khôi phục Worker Portal và kiểm soát quyền mở lại

Áp dụng khi khôi phục backup hoặc point-in-time recovery có thể đưa dữ liệu Worker Portal về trước lúc thu hồi
credential hoặc trước hạn xóa PII. Chính sách nguồn tại [Restore Fallback và SEC-WP-08](../.sdd/specs/feat-worker-task-portal-api/SPEC.md).
Đây là runbook bàn giao cho DBA, DevOps và chủ trì bảo mật. Xác nhận triển khai cần diễn tập riêng và phê duyệt theo môi trường.

## Vai trò

- DBA xác minh môi trường, catalog, thời điểm backup/restore theo UTC và mốc dữ liệu mới nhất có thể đối chiếu.
  DBA lưu bằng chứng tổng hợp, không trích PII hoặc nội dung ảnh.
- DevOps cô lập ingress và background jobs có thể ghi trước khi restore. Giữ tất cả replica và đường phụ thuộc đóng
  cho tới khi được phép mở lại. Xác minh cấu hình Data Protection riêng theo môi trường.
- Chủ trì bảo mật kiểm nguồn thu hồi, phiên, generation và hạn PII theo mốc restore. Chủ trì bảo mật chấp thuận fence,
  kết quả rút quyền và redaction. DevOps chỉ mở dịch vụ sau xác nhận của DBA và chủ trì bảo mật theo quy trình sự cố.

## Thứ tự thực hiện

1. DevOps chặn truy cập Worker Portal và các thao tác quản lý lời mời từ bên ngoài, khóa job ghi và ghi nhận trạng thái
   mọi node. DBA thực hiện restore theo kế hoạch đã phê duyệt.
2. DBA và chủ trì bảo mật đối chiếu nguồn thu hồi và thời hạn PII từ mốc restore tới mốc dừng. Nếu có đủ nguồn, thực thi
   kế hoạch đối chiếu đã được phê duyệt và xác minh kết quả. Nếu nguồn thiếu, mâu thuẫn hoặc không chứng minh được độ đầy
   đủ, dùng Restore Fallback trước khi mở bất kỳ đường truy cập nào.
3. Trong fallback, cấp một `RestoreEpoch` mới duy nhất cho bản restore qua entry point vận hành được phê duyệt. Mã hiện có
   là `WorkerRestoreFenceCoordinator.RotateRestoreEpochAndPurgeAsync` cùng `WorkerPiiRetentionStore`. Coordinator nội bộ
   được đăng ký qua DI. Chưa xác định entry point vận hành được phê duyệt và cách xử lý đủ các bản sao Join trên môi trường thật.
   Thao tác thu hồi và redaction phải dùng cơ chế được duyệt. Nếu thiếu khả năng kiểm chứng
   bất kỳ bước nào, giữ ingress và các job ghi ở trạng thái đóng rồi chuyển sự cố cho chủ trì bảo mật.
4. Đối chiếu epoch đã commit và generation cũ đã đóng, lời mời cũ đã vô hiệu, session/request/reservation không còn hiệu
   lực. Xác minh token Join, Task, Recovery, attempt, grant và receipt cũ mất quyền ở đường gọi tương ứng, kể cả replay.
   Xác minh bằng nguồn được phép rằng bản sao tên/số điện thoại recovery và Join intent đã được redact trước khi mở lại.
   Việc mất quyền sử dụng credential do epoch không tự chứng minh dữ liệu trên đĩa đã redact.
5. DBA xác nhận Worker, CareTaskWorker, tiến độ, completion, audit hợp lệ và ảnh còn tham chiếu được bảo toàn. Đối chiếu
   số lượng và định danh kỹ thuật đã khử nhạy cảm. DevOps kiểm key ring và thu log qua probes đã phê duyệt trong cửa sổ
   đóng. Chủ trì bảo mật kiểm tra các từ chối invitation và credential cũ gồm HTTP 401 ở đường cần xác thực, status/mã
   vấn đề phù hợp ở các đường khác và không có phiên được tạo ngoài ý muốn.
6. DBA và chủ trì bảo mật phê duyệt dựa trên bằng chứng, rồi DevOps mở từng đường phục vụ theo quy trình sự cố. Ghi người
   xác nhận, thời điểm UTC, môi trường, restore point, epoch đã xác minh, kết quả test và mốc mở từng lớp. Giữ đóng khi
   fence thất bại, thiếu bằng chứng hoặc các bản sao PII chưa được xử lý.

## Bằng chứng cần lưu

| Điều kiện | Hồ sơ tối thiểu |
| --- | --- |
| Phạm vi và diễn tiến | Mốc UTC trước/sau, điểm khôi phục, catalog, instance, các đường ingress/job đóng, người phụ trách. |
| Fence | Kết quả SQL đã commit, kiểm lại epoch trên node, đối chiếu lỗi của lời mời và credential trước khôi phục. |
| PII | Kết quả tổng hợp redaction Recovery và Join, xử lý ngoại lệ, người kiểm độc lập. |
| Bảo toàn | Số liệu tổng hợp Worker, liên kết, tiến độ, completion và ảnh tham chiếu trước mở lại. |
| Mở lại | Chấp thuận của DBA và bảo mật, thao tác DevOps, thời điểm và kết quả hậu kiểm. |

[Kiểm restore epoch và redaction](../tests/HQSCare.Infrastructure.UnitTests/Security/WorkerTokenAndPiiRetentionTests.cs) và
[kiểm vô hiệu token sau restore qua API](../tests/HQSCare.Api.IntegrationTests/Controllers/WorkerPortalAuthAndRejoinIntegrationTests.cs) là nguồn đối chiếu kỹ thuật cho
coordinator, xoay epoch và hủy quyền. Diễn tập với chính quy trình DBA/DevOps, redaction đầy đủ và phục hồi key ring
vẫn chờ xác nhận thực địa.
