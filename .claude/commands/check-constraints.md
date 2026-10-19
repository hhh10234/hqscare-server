---
description: Tự rà code vừa viết theo checklist PR và báo PASS/FAIL trước khi coi task là xong
---

Rà soát các thay đổi của task hiện tại (Playbook §10.4.5). Mục tiêu là tìm lỗi,
không phải xác nhận là đã đúng.

Phạm vi: các file ghi trong file plan đang IN PROGRESS ở `.sdd/plans/`, hoặc "$ARGUMENTS"
nếu có. Đọc lại từng file đã thay đổi. Không rà từ trí nhớ.

1. Đọc `.github/pull_request_template.md`. Checklist trong đó là **nguồn duy nhất**,
   không tự thêm hoặc bớt mục.
2. Với từng mục, ghi `✅ PASS`, `❌ FAIL` (kèm `file:dòng` và lý do), `➖ N/A` (kèm lý do
   không áp dụng) hoặc `⚠️ UNVERIFIED` (không kiểm được và vì sao).
   Mục "Tự kiểm" cuối template là của người, ghi `➖ N/A (người duyệt tự xác nhận)`.
3. Task CORE: đối chiếu thêm từng điều khoản SHALL, Out of Scope và Acceptance Criteria
   trong SPEC tương ứng.
4. **Thực sự chạy**, qua `.claude/tools/run-evidence.ps1` (AGENTS.md › bằng chứng), từng lệnh một: lệnh trước chạy
   nền thì chờ log của nó có `FINISHED=`:
   - `dotnet build` ở gốc repo — phải 0 warning, 0 error
   - `dotnet test` ở gốc repo — ghi số test pass/fail, gồm ArchitectureTests.
     Integration test cần SQL Server đang chạy; nếu không chạy được, ghi rõ `⚠️ UNVERIFIED`
     và chạy riêng các project không cần DB.

Kết quả cuối:
- Bảng tổng hợp các mục FAIL/UNVERIFIED (nếu không có thì ghi rõ).
- Có FAIL: sửa, rồi chạy lại lệnh này. Không đánh dấu task DONE khi còn FAIL.
- Hết FAIL: điền mục "Kết quả cuối" trong file plan: output thật của build/test chèn bằng
  `.claude/tools/Insert-Excerpts.ps1` (dòng `@@EXCERPT …@@` gồm cả dòng lệnh và `EXIT_CODE` của file, không gõ lại,
  không tóm tắt bằng lời). Đổi Status = **REVIEW** — không phải DONE; chỉ người duyệt đặt DONE. Lệnh cuối cùng là
  `-Check` chạy qua `run-evidence.ps1` vào file evidence mới, phải ra `RESULT: PASS` và `EXIT_CODE=0`.
- **Không sửa trạng thái kiểm chứng** (`[Đã tích hợp]`, `[Đã chạy đạt]`) trong ADR hay bảng chỉ mục
  `CLAUDE.md`. Ghi đề xuất vào mục "Đề xuất trạng thái ADR" của plan, kèm tên test làm bằng chứng.
- Nếu có lesson learned (mất > 1 giờ vì một lỗi), đề xuất một dòng cho `CLAUDE.md` trong plan.
