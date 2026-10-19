# SPEC — [Tên tính năng]

> Version: 0.1 (DRAFT) | Owner: [@tên] | Ngày: [YYYY-MM-DD]
> Status: DRAFT → REVIEWED → **APPROVED** (khoá trong sprint)

---

> ⚠️ **Chỉ viết SPEC cho feature CORE**: auth, phân quyền, thanh toán, thao tác trên tiền,
> luồng nhiều trạng thái. Feature CRUD/báo cáo thường **không cần file này** —
> prompt + Definition of Done là đủ. Viết spec cho mọi thứ là anti-pattern.

---

## 1. Bối cảnh & Mục tiêu

<!-- Tại sao tính năng này tồn tại? Giải quyết vấn đề gì? Đo thành công bằng gì? -->

## 2. Actor & Quyền

| Actor | Được làm gì |
| --- | --- |
| | |

Actor **không** thuộc phạm vi: <!-- liệt kê rõ -->

## 3. Yêu cầu chức năng (EARS)

> Cú pháp: `THE hệ thống SHALL ...` / `WHEN <sự kiện>, THE hệ thống SHALL ...` /
> `WHILE <trạng thái>, ...` / `WHERE <điều kiện/lỗi>, ...`
> Dùng **SHALL** cho bắt buộc. SHOULD/MAY agent có thể bỏ qua.

### Luôn đúng (Ubiquitous)

- THE hệ thống SHALL ...

### Theo sự kiện (Event-driven)

- WHEN ..., THE hệ thống SHALL ...

### Theo trạng thái (State-driven)

- WHILE ..., THE hệ thống SHALL ...

### Xử lý lỗi & edge case (Unwanted) ★

> Mục quan trọng nhất và hay bị bỏ qua nhất. Nếu mục này ít hơn 1/3 tổng số yêu cầu,
> bạn chưa nghĩ đủ về lỗi — agent sẽ tự bịa cách xử lý.

- WHERE ..., THE hệ thống SHALL trả về [mã lỗi] với ProblemDetails `{ type, title, detail }`
- WHERE ..., THE hệ thống SHALL ...

## 4. Yêu cầu phi chức năng

- Thời gian phản hồi: p95 < ___ ms
- Đồng thời: ___
- Audit: ghi lại ___
- (Số cụ thể. "Nhanh" là vô nghĩa với agent.)

## 5. Dữ liệu

```
Bảng/DTO: cột — kiểu — ràng buộc
```

- Cột tiền: `decimal(18,2)`
- Cột chứa tiếng Việt: `nvarchar`
- Cần `rowversion` cho concurrency? [có/không]

## 6. Sơ đồ trạng thái *(chỉ khi có > 3 trạng thái)*

```text
[A] ──sự kiện──► [B] ──► [C]
```

**Chuyển trạng thái HỢP LỆ** (agent chỉ được implement đúng danh sách này):

- A → B: khi ...

**Chuyển trạng thái CẤM:**

- A → C (phải đi qua B)

**Bất biến (luôn đúng ở mọi trạng thái):**

1.

## 7. Tiêu chí nghiệm thu

> Mỗi dòng = 1 test case. Nếu không viết được thành test thì viết lại cho cụ thể hơn.

- [ ]
- [ ]

## 8. Ngoài phạm vi (Out of Scope) ★

> Agent được huấn luyện để "hữu ích" — nó sẽ tự thêm feature nếu bạn không chặn.
> Liệt kê tường minh, kèm lý do để agent hiểu chứ không chỉ tuân thủ.

- KHÔNG làm: ___ — lý do: ___
- KHÔNG tự đổi: ___

## 9. Câu hỏi chưa giải quyết

> **Spec chưa được APPROVED khi mục này còn dòng nào.**

- [ ] Q1: ___ — người trả lời: ___

---

## Trước khi chuyển sang APPROVED

- [ ] Đã chạy AI review: _"Đọc spec này. Liệt kê logic gap, mâu thuẫn, edge case còn thiếu, yêu cầu mơ hồ. Đừng viết code."_
- [ ] Mọi issue AI tìm ra đã được xử lý hoặc ghi vào Out of Scope
- [ ] Không còn từ mơ hồ: "nhanh", "hợp lý", "thân thiện", "phù hợp"
- [ ] Không còn Câu hỏi chưa giải quyết
- [ ] Có người review ngoài tác giả
- [ ] Đổi Status → APPROVED, tăng version lên 1.0.0, commit
