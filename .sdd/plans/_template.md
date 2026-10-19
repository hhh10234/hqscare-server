# [T-YYYYMMDD-slug]: [Tên task ngắn]

<!-- HƯỚNG DẪN — XOÁ KHỐI NÀY KHI TẠO PLAN.
Mẫu plan cho một task (Plan-Act-Check). Copy thành .sdd/plans/YYYY-MM-DD-<slug>.md. Agent cập nhật file
sau mỗi bước; đây là bộ nhớ ngoài của task, để session mới đọc là làm tiếp được mà không cần lịch sử chat.
Agent triển khai KHÔNG sửa SPEC/ADR và KHÔNG tick tiêu chí nghiệm thu — chỉ đề xuất trong plan. -->


**Status:** DRAFT | APPROVED | IN PROGRESS | BLOCKED | REVIEW | DONE
(agent triển khai dừng ở REVIEW; chỉ người duyệt đặt DONE)
**Loại:** CORE (cần SPEC) | SHELL
**Spec:** `.sdd/specs/feat-*/SPEC.md` hoặc "không cần — SHELL"
**Session:** [YYYY-MM-DD HH:mm +07:00] (thêm dòng mới mỗi lần mở session tiếp tục)
(lấy giờ bằng lệnh `Get-Date -Format 'yyyy-MM-dd HH:mm zzz'` — **không đoán giờ**; ghi kèm múi giờ)

## Intent (WHAT + WHY, không phải HOW)

[1–3 câu: muốn đạt được gì, vì sao.]

## Definition of Done của task

- [ ] [Tiêu chí nghiệm thu cụ thể, kiểm chứng được]
- [ ] DoD chung trong `AGENTS.md` (build 0 warning, test gồm ArchitectureTests, openapi.json…)

## Execution Plan — chờ duyệt trước khi code

Rule đã đọc: [`.rules/...`, ADR-...]

| # | Bước | File tạo / sửa | Kiểm chứng |
| --- | --- | --- | --- |
| 1 | | | |

Files **không** đụng tới: [xác nhận phạm vi]
Test strategy: [unit cho gì, integration cho gì]
Rủi ro: [...]
Giả định: [...]

## Tiến độ

- [ ] Bước 1 — …

## Issues Encountered

- [Bước N: mô tả. Giả định đã dùng. → cần người duyệt?]
- [Lần chạy hỏng: tên file log, rồi dòng `@@EXCERPT <file> <dòng lỗi>@@` (số dòng do `-Check` báo); không gõ lại lỗi.]

## Failed Attempts (không xoá — tránh thử lại cách đã hỏng)

- Cách đã thử: … · Kết quả: … · Quyết định: …

## Rollback Point

[Repo chưa có git → ghi danh sách file đã tạo/sửa để có thể hoàn tác thủ công.
Khi có git: commit hash trước khi bắt đầu task.]

## Kết quả cuối

- Đã thay đổi: …
- Lệnh kiểm chứng đã **thực sự chạy** qua `.claude/tools/run-evidence.ps1` (xem AGENTS.md) + đoạn trích gồm dòng
  `EXECUTABLE`, `ARG[…]`, `EXIT_CODE` và output: ghi dòng `@@EXCERPT <file evidence> <dải dòng>@@` rồi chạy
  `.claude/tools/Insert-Excerpts.ps1` (không gõ lệnh hay output): …
- Chưa kiểm chứng được: …
- Lesson learned cần đưa vào `CLAUDE.md` (nếu mất > 1 giờ vì một lỗi): …

## Đề xuất trạng thái ADR (agent ghi, người duyệt quyết)

| ADR | Trạng thái hiện tại | Đề xuất | Bằng chứng (tên test / lệnh) |
| --- | --- | --- | --- |

## Duyệt (chỉ người duyệt ghi)

- Người duyệt: … · Ngày: …
- Đã tự chạy lại: …
- Kết luận: DONE / trả lại (lý do)
