# ADR-0NN: [Câu khẳng định ngắn gọn về quyết định]

| | |
| --- | --- |
| Trạng thái | 🟡 Đề xuất / ✅ Đã chốt / ⛔ Bị thay thế bởi ADR-0MM |
| Ngày | YYYY-MM-DD |
| Liên quan | [ADR-0XX](...) · `.rules/...md` |
| Cơ chế kiểm tra dự kiến | [Quy tắc tài liệu] / [Có template kiểm tra] / [Đã tích hợp] / [Đã chạy đạt] — mô tả test/analyzer/CI |

## Bối cảnh

<!--
Vấn đề là gì? Vì sao phải quyết định? Đã cân nhắc những phương án nào?
Viết đủ để 6 tháng sau người khác (hoặc chính bạn) hiểu được tại sao,
mà không cần hỏi ai.
Nếu chỉ có một phương án khả dĩ thì đó không phải ADR — ghi vào .rules/ là đủ.
-->

## Quyết định

<!--
Chốt cái gì. Viết ở thể khẳng định: "Dùng X", không phải "nên dùng X".
Kèm code mẫu nếu giúp hiểu nhanh hơn.
-->

## Hệ quả

<!--
Quan trọng không kém phần Quyết định. Bao gồm cả mặt xấu:
- Chi phí phải trả (viết thêm code, thêm dependency, thêm điểm hỏng)
- Ràng buộc kéo theo cho các quyết định khác
- Bẫy mà người viết code (kể cả AI) dễ rơi vào
- Cái gì trở nên khó hơn sau quyết định này
-->

## ⚠️ Rủi ro còn mở

<!--
Bỏ mục này nếu không có. Dùng khi rủi ro đã biết nhưng chưa chặn được tự động —
ghi rõ ra để không ai tưởng là đã an toàn.
-->

---

**Quy ước:**

- Số ADR là **định danh bất biến** — không bao giờ đổi, kể cả khi ADR bị thay thế.
  Nhiều file `.rules/` và `AGENTS.md` tham chiếu tới số này
- Thay đổi quyết định cũ → viết ADR mới, đánh dấu ADR cũ là ⛔ và trỏ tới ADR mới.
  **Không sửa nội dung ADR đã chốt** — lịch sử quyết định là thứ có giá trị
- Thêm một dòng vào bảng chỉ mục trong `CLAUDE.md` khi tạo ADR mới
- Tên file: `ADR-0NN-mo-ta-ngan-khong-dau.md`
