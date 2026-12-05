# ADR-028: Tách gói Enforce khóa tên V1 khỏi startup API và giữ nguyên schema khi quay lui ứng dụng

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt về thiết kế |
| Ngày | 2026-11-29 |
| Liên quan | [Plan khóa tên nghiệp vụ](../plans/2026-11-17-business-codes-names.md), mục «Duyệt Navigator 2026-11-29 sau Check 248» và phương án A–D |
| Cơ chế kiểm tra dự kiến | [Quy tắc tài liệu] Kiểm độc lập gói API Bridge, gói DDL, API Enforce và bản ứng dụng rollback trong môi trường cách ly; chưa nghiệm thu runtime hay vận hành. |

## Bối cảnh

Ở giai đoạn Bridge, năm cột khóa tên V1 có thể còn NULL hoặc lệch tên hiện tại. Startup API thường có thể chạy các EF migration đang chờ. Nếu đặt DDL Enforce vào chuỗi đó, một replica có thể bật ràng buộc trước khi các writer đã dừng ghi và dữ liệu được đối soát. Sau Enforce, quay lại binary chỉ hiểu Bridge cũng không an toàn: lookup có thể dùng collation hiển thị thay vì byte V1 hoặc writer có thể bỏ khóa tên.

## Quyết định

Ngày 2026-11-29 người dùng duyệt phương án B/D và giao Navigator ghi ADR này cùng dòng chỉ mục. Quyết định áp dụng cho năm khóa tên nghiệp vụ; không thay chính sách migration chung của dự án.

1. **Tách gói đổi schema.** Gói Enforce được chạy tường minh, ngoài output và cơ chế discovery migration của cả hai API. Bridge vẫn dừng ở Expand cho thay đổi này. Trước khi chuyển, chặn và chờ các writer đang chạy kết thúc; đối soát cả khóa NULL và khóa không NULL nhưng đã cũ. Giữ chặn ghi qua commit DDL cho tới khi xác nhận runtime tương thích sẵn sàng. Sai nền, mất điều kiện chặn ghi hoặc có dữ liệu cản trở thì dừng, không tự chữa dữ liệu.
2. **API Enforce chỉ nhận đúng schema.** Xác minh phiên bản V1 và metadata thực của năm cột/index cùng các index legacy theo plan trước khi migrate, seed, bật worker hoặc nhận request. Nếu không khớp thì dừng; không tự chạy gói DDL và không lùi sang so tên hiển thị. Không bật/tắt chế độ này theo request.
3. **Ưu tiên quay lui ứng dụng, không tự hạ schema.** Chuẩn bị một bản ứng dụng xác định đã kiểm khả năng đọc, ghi và xử lý xung đột đúng trên schema Enforce. Giữ chặn ghi khi chuyển sang bản đó; chỉ mở lại sau khi kiểm readiness và smoke. Không coi một binary Bridge bất kỳ là bản rollback. Nếu chưa có bản đạt thì duy trì chặn ghi. Hạ schema là quyết định riêng: phải được duyệt và kiểm va chạm theo collation thật trước khi phục hồi unique index hiển thị của FruitType; không dùng migration `Down` xóa khóa.

## Hệ quả

Release phải quản lý riêng danh tính/hash các binary, quyền chạy gói DDL và bản rollback; phức tạp hơn tự migrate nhưng tách được thời điểm đổi schema khỏi thời điểm khởi động API. Kiểm adapter hoặc DDL trong fixture không thay kiểm các gói phát hành thật. Bước A có thể kiểm adapter V1 độc lập mà không đổi cách Bridge đang phục vụ.

## Rủi ro còn mở

Chưa xác nhận đầy đủ writer ngoài repo, khả năng chặn và chờ mọi writer trên môi trường vận hành, rollback binary, hoặc việc FE lấy lại `rowVersion` sau xung đột. Các bằng chứng này thuộc các gate riêng trong plan. ADR không cấp quyền rollout, chạy trên DB thật, commit hay merge.
