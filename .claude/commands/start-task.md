---
description: Bắt đầu một task mới theo ADD — nạp rule, viết Execution Plan, dừng chờ duyệt
---

Bắt đầu task dưới đây theo quy trình ADD. Làm đúng thứ tự:

1. Nếu `AGENTS.md` chưa có trong context, đọc nó ở thư mục gốc repo.
2. Tra bảng "ĐỌC GÌ TRƯỚC KHI LÀM GÌ" trong `AGENTS.md`, xác định các file `.rules/*.md`
   liên quan. Đọc TOÀN BỘ các file đó, không đọc lướt.
3. Phân loại task là CORE hay SHELL (ranh giới ở `CLAUDE.md` › "HÀNH VI MONG ĐỢI").
   CORE mà không có `.sdd/specs/feat-*/SPEC.md` được duyệt: DỪNG, báo thiếu spec, không viết plan.
4. Nếu yêu cầu còn mơ hồ ở điểm ảnh hưởng thiết kế (không phải chi tiết HOW): hỏi trước,
   tối đa 3 câu, rồi dừng.
5. Copy `.sdd/plans/_template.md` thành `.sdd/plans/YYYY-MM-DD-<slug>.md`, điền đủ Intent,
   Definition of Done, Execution Plan (file tạo/sửa/không đụng, test strategy, rủi ro, giả định),
   Status = DRAFT. Dòng Session: chạy `Get-Date -Format 'yyyy-MM-dd HH:mm zzz'` rồi chép kết quả —
   không tự điền giờ.
6. Nếu phát hiện mâu thuẫn giữa rule/ADR/code hiện có ảnh hưởng tới task: ghi vào plan và báo
   rõ. Không tự chọn một cách hiểu rồi âm thầm làm theo. Giữ nguyên các ADR trong `.sdd/rfcs/`.
7. Trả lời ngắn: đường dẫn file plan, danh sách rule đã đọc, tóm tắt các bước.
   **DỪNG. Không viết code** cho tới khi người dùng duyệt plan.

Sau khi được duyệt: đổi Status = IN PROGRESS, làm từng bước, cập nhật plan sau mỗi bước,
ghi Issues/Failed Attempts trước khi đổi hướng. Xong thì chạy `/check-constraints`.

Task: $ARGUMENTS
