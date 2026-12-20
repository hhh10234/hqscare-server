# AMENDMENT v0.7 — FE-02 Đợt 2: tiếp nhận và cân, kiểm định trên lượng thực nhận, quả loại, giá mua hàng dưới chuẩn

> Version: 0.7 | Ngày: 2026-12-20
> Status: **APPROVED — thiết kế.** Người dùng trả lời "Chốt theo đề xuất" ngày 2026-12-20 cho bản đề xuất
> `plans/2026-12-20-fe02-amendment-v0.7-v0.8-proposal.md` (thư mục làm việc ChatGPT): F1 = (a), F2, F3 theo cột Đề xuất;
> đổi tên hiển thị "giá hạ hạng" thành "giá mua hàng dưới chuẩn". Không phải nghiệm thu implementation, không cho phép push/PR.
> Nguồn: CR-04, CR-05; SRS v1.2 (GBR-125 sửa, GBR-136→139, MSG-103→108, UC-091; sửa UC-023, 024, 028, 029, 032). GBR-138 sửa theo F1 (a).
> Nền: SPEC v0.2 + AMENDMENT-v0.3, v0.4, v0.5 (đề xuất đã code), [AMENDMENT-v0.6](AMENDMENT-v0.6.md). Code đối chiếu: `feat/fe02-flow-wave1` `a52791c`.
> Quy ước chung như v0.6 §0. "Lô không huỷ" từ nay = `Delivered`, `Received` hoặc `Inspected`.


### A1. Trạng thái lô
`Delivered` (vườn báo giao) → `Received` (HTX đã cân) → `Inspected`. `Cancelled` chỉ từ `Delivered`.
Chủ vườn chỉ sửa/huỷ lô `Delivered` (GBR-125 sửa, GBR-137). Kiểm định chỉ từ `Received`.

### A2. Tiếp nhận và cân (UC-091, GBR-136)
- Cột mới `DeliveryLots`: `ReceivedQuantity decimal(18,4) NULL`, `ReceivedAt`, `ReceivedBy`, `WeighingNote nvarchar(500) NULL`,
  `ReceiptAcknowledgedAt NULL`, `ReceiptDisputeReason nvarchar(500) NULL`, `ReceiptDisputedAt NULL`.
- `POST /api/delivery-lots/{id}/receipt` (HTX) body `{receivedQuantity, weighingNote?, rowVersion}`:
  lô phải `Delivered`, hợp đồng Open; lượng > 0, ≤ 4 chữ số thập phân; |khai − thực nhận| / khai > 5% mà không ghi chú → 400 `DeliveryLot.WeighingNoteRequired` (MSG-105).
  Thành công: `Received`, thông báo chủ vườn MSG-104.
- `POST /api/delivery-lots/{id}/receipt-corrections` (HTX) cùng body + `reason`: chỉ khi `Received` (chưa kiểm định); ghi lịch sử; xoá trạng thái khiếu nại cũ; thông báo lại MSG-104.
- `POST /api/orchards/{orchardId}/delivery-lots/{id}/receipt-response` (chủ vườn) body `{action: "Acknowledge"|"Dispute", reason?, rowVersion}`:
  chỉ khi `Received`; khiếu nại bắt buộc lý do → thông báo HTX MSG-106. **Không bắt buộc xác nhận để kiểm định** (đã chốt ở CR-04 c).
- Tiến độ và phần thu hoạch còn lại: lô `Received` tính theo `ReceivedQuantity` (GBR-133 đã chốt "lượng thực nhận nếu đã cân").
  `Inspected` vẫn tính theo lượng đạt.

### A3. Kiểm định trên lượng thực nhận (GBR-137) và quả loại (GBR-139)
- Đạt + loại = `ReceivedQuantity` (thay cho lượng khai). Hao hụt không bao giờ ghi thành loại.
- **F2 — Quả loại chia theo nhiều cách xử lý.** CR-05 ghi một cột `RejectionDisposition`, nhưng ví dụ demo (70 loại: 40 mua giá dưới chuẩn, 30 trả lại) cần chia.
  **Đề xuất:** ba cột `DowngradedQuantity`, `ReturnedQuantity`, `DestroyedQuantity` (≥ 0, tổng = lượng loại) + `DestructionReason` (bắt buộc khi huỷ > 0).
  Lượng loại > 0 mà tổng ba cột ≠ lượng loại → 400 `DeliveryLot.RejectionDispositionRequired` (MSG-107).
  Mua giá dưới chuẩn > 0 mà mặt hàng không có giá mua dưới chuẩn → 400 `DeliveryLot.DowngradedPriceMissing` (MSG-108).
- Lượng mua giá dưới chuẩn không tính tiến độ hợp đồng, chỉ lưu để thanh toán (Đợt 5). Lượng trả lại vườn **không** trả về phần thu hoạch còn lại.
- Sửa kết quả kiểm định (GBR-126) dùng cùng quy tắc.

### A4. Giá mua hàng dưới chuẩn (tên cũ trong CR-05: giá hạ hạng)
- `SupplyRequestItems.DowngradedMemberPrice decimal(18,2) NULL`, nhập ở bản nháp và ở `/changes`; phải < giá thu mua thành viên nếu cả hai có.
- **F3 — Hạ giá mua dưới chuẩn có buộc vườn xác nhận lại không?** **Đề xuất: không** (GBR-131 chỉ nêu tiêu chuẩn và giá chính); vẫn ghi vào thông báo thay đổi.

### A5. Hạng (GBR-138)
- **F1 — Danh mục hạng hiện thuộc từng vườn**, không phải của HTX: `HarvestGrades` có `MemberOrchardId` + `VarietyId` (UC-078).
  HTX lập hợp đồng không có một danh mục chung để chọn, nên GBR-138 không làm được nguyên văn.
  - **(a) Đề xuất:** dòng hợp đồng giữ hạng dạng chữ như hiện nay, nhưng form gợi ý các tên hạng đang dùng của giống đó (gộp từ danh mục các vườn, bỏ trùng).
    Kết quả kiểm định: phần đạt mặc nhiên là hạng của dòng hợp đồng (không chọn lại); ô "hạng" tự do ở hộp kiểm định bỏ đi. Sửa câu GBR-138 trong SRS cho khớp.
  - (b) Làm danh mục hạng chung của HTX theo giống (bảng mới, màn quản lý mới, sửa UC-078). Đúng nguyên văn nhưng thêm ~2 ngày và đụng vùng FE-06.

### A6. Dữ liệu cũ (migration)
- Lô `Inspected` cũ: `ReceivedQuantity = DeliveredQuantity`, `ReceivedAt = InspectedAt`. Lượng loại cũ không có cách xử lý: để NULL, FE hiện "Chưa ghi (dữ liệu cũ)".
- Lô `Delivered` cũ: giữ nguyên, HTX tiếp nhận trước khi kiểm định.

### A7. FE
- HTX, tab Lô giao: nhóm "Chờ tiếp nhận" + hộp "Tiếp nhận và cân" (lượng cân, ghi chú, hao hụt tự tính); lô `Received` có nút "Sửa phiếu cân", "Kiểm định".
  Hộp kiểm định: đạt/loại trên lượng thực nhận; khi loại > 0 thì ba ô Mua giá dưới chuẩn / Trả lại vườn / Huỷ (+ lý do).
- Chủ vườn, Lô giao của tôi: "Đã tiếp nhận: x kg (khai y kg)", nút "Xác nhận phiếu cân" / "Khiếu nại"; khoá sửa/huỷ sau khi tiếp nhận.
- Thông báo nhu cầu: ô "Giá mua hàng dưới chuẩn (tuỳ chọn)". Hợp đồng: gợi ý hạng theo F1.

---

## Quyết định đã chốt

| # | Câu hỏi | Đề xuất |
| --- | --- | --- |
| F1 | Hạng trên hợp đồng khi danh mục hạng thuộc từng vườn | **(a) Giữ chữ + gợi ý tên hạng; phần đạt mặc nhiên đúng hạng dòng hợp đồng; sửa câu GBR-138** |
| F2 | Quả loại chia nhiều cách xử lý | **Ba lượng: mua giá dưới chuẩn / trả lại / huỷ (+ lý do)** |
| F3 | Hạ giá mua dưới chuẩn có buộc xác nhận lại | **Không** |
