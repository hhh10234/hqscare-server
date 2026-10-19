---
description: Tiếp tục một task dở trong session mới, dựa vào file plan thay vì lịch sử chat
---

Tiếp tục task đang dở. Không dựa vào trí nhớ của session trước; nguồn sự thật là file plan.

1. Xác định file plan:
   - Nếu có tham số: dùng `.sdd/plans/` file khớp với "$ARGUMENTS".
   - Nếu không: tìm trong `.sdd/plans/` (bỏ `_template.md`) các file có Status `IN PROGRESS`
     hoặc `BLOCKED`. Có đúng một thì dùng nó. Có nhiều thì liệt kê và hỏi, rồi dừng.
     Không có thì báo và dừng.
2. Đọc toàn bộ file plan, đặc biệt: Execution Plan, Issues Encountered, Failed Attempts.
3. Đọc lại các `.rules/*.md` được ghi ở dòng "Rule đã đọc" trong plan.
4. Chạy `dotnet build` để biết trạng thái hiện tại của code (không tin vào mô tả trong plan).
5. Thêm một dòng Session mới vào plan, giờ lấy từ `Get-Date -Format 'yyyy-MM-dd HH:mm zzz'`
   (không tự điền giờ). Báo ngắn: bước tiếp theo là gì, còn issue nào mở.
6. Nếu Status là `BLOCKED` hoặc có issue đang chờ người duyệt: DỪNG và hỏi.
   Nếu không: làm tiếp từ bước đầu tiên chưa có `[x]`, cập nhật plan sau mỗi bước.
7. Không thử lại cách đã nằm trong Failed Attempts trừ khi giải thích được điều gì đã khác.
