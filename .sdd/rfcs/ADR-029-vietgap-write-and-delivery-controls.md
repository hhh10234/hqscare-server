# ADR-029 · Kiểm soát ghi và giao hàng VietGAP #99

Nguồn quyết định là D-01, D-03, D-08, D-09 trong Shadow Plan ngày 23/12/2026 và xác nhận của người dùng cùng ngày. Chỉ ghi nhận thiết kế đã duyệt. Kiểm chứng và phát hành theo evidence riêng.

## Quyết định

- FE lấy chế độ ghi theo giống. BE kiểm tra lại khi ghi. Xung đột buộc tải lại chế độ và bảo toàn nháp. Khi đã có phân kỳ, giữ đường đọc grant và khóa xuất bản cũ.
- Giữ giao và PHI là hai điều kiện độc lập. Ghi nhận ngày thu thực tế, giữ lịch sử giao. Gỡ từng lý do bằng tham chiếu của người xác minh HTX được phân công khác người xử lý. Không gỡ PHI bằng thao tác này.
- Ngày hiệu lực UC049 tính theo ngày Việt Nam khi không truyền. Ngày hẹn trong tương lai để JOB-04 áp dụng đúng hạn. Tách ngày này khỏi lịch chăm sóc một lần.

## Hệ quả vận hành

Triển khai schema trước BE và FE. Chỉ backfill khi có quyết định đã đối soát, thử trước khi ghi và đối chiếu lại grant cùng audit khi chạy lặp. Không tạo lệnh giữ hoặc chứng nhận từ dữ liệu thiếu nguồn. Nếu đã có lịch sử giữ, giữ schema và sửa tiến tới. Không quay về bản ứng dụng cho giao mà bỏ qua lệnh giữ. Khi cần khôi phục phải dừng cấp phép giao cho tới khi bản đọc kiểm tra đủ PHI và lệnh giữ.

Cảnh báo xuyên phiên bản, truyền giữ qua lô gộp và đánh giá chứng nhận còn phải kiểm chứng riêng theo SPEC quản trị. Không dùng kết quả PHI để công bố chứng nhận.