# AMENDMENT v0.10 — FE-02: 12 lỗi tìm ra khi thử hết các trường hợp

> Version: 0.10 | Ngày: 2026-12-29
> Status: **APPROVED.** Ngày 2026-12-29 người dùng yêu cầu "Sửa cả 12 lỗi" theo danh sách và đề xuất trong `EdgeCase_FE02.md`.
> Không phải nghiệm thu, không cho phép push/PR/merge.
> Nền: SPEC v0.2 + AMENDMENT-v0.3 → [AMENDMENT-v0.9](AMENDMENT-v0.9.md). Tất cả thuộc **BF-02**.

## §1. Giá chốt trên từng lô (lỗi 1, 2 — GBR-124, 131, 149, 150)
- `DeliveryLots` thêm `AgreedMemberPurchasePrice`, `AgreedDowngradedPrice` (decimal(18,2) NULL) và `AgreedServiceFeePerUnit` (decimal(18,2) NOT NULL DEFAULT 0).
  Vườn tạo lô thì lô giữ giá mua, giá mua hàng dưới chuẩn và phí dịch vụ đang có của mặt hàng. Bảng kê tính theo giá trên lô. Thay quyết định D2 của v0.9.
- HTX đổi giá sau đó không ảnh hưởng lô đã tạo, kể cả khi vườn xác nhận lại điều khoản để giao tiếp.
- Tăng giá mua hoặc giảm phí không làm tăng phiên bản điều khoản, nên áp dụng ngay cho cam kết đang theo điều khoản hiện tại (`Accepted*` của cam kết đổi theo).
  Cam kết đang chờ xác nhận lại thì giữ nguyên đến khi vườn xác nhận.
- Lô tạo khi mặt hàng chưa có giá dưới chuẩn: lấy giá đang có lúc kiểm định. **(D18)**
- Migration `AddDeliveryLotAgreedPrices` điền giá cho lô cũ đúng như bảng kê đang tính (giá vườn đã đồng ý, không có cam kết thì giá của mặt hàng).

## §2. Phân bổ (lỗi 3, 7 — UC-027, UC-030, GBR-146, 147)
- Cảnh báo mới `ContractAllocation.AboveTarget` khi tổng phân bổ của mặt hàng vượt yêu cầu × (1 + dung sai). Áp dụng phải có `confirmAboveTarget = true`,
  thiếu → 409 `ContractAllocation.ConfirmationRequired`. Trường này không bắt buộc, để web bản cũ vẫn phân bổ được các phương án không vượt.
- Tăng chỉ tiêu hoặc gửi yêu cầu bổ sung cho vườn đã ngừng, chưa có chủ, hoặc chủ vườn đã bị vô hiệu hóa → 409 `MemberOrchard.NotAvailableForSupply`.
  Giảm chỉ tiêu của vườn đó vẫn được. **(D19)** Chỉ tiêu quá hạn trả lời của vườn đó không được gửi lại.

## §3. Cân nhận (lỗi 4 — GBR-133, 136, UC-091)
- Số cân (cả khi sửa số cân) cộng các lô khác của cùng phiếu hái không được vượt phiếu hái → 400 `DeliveryLot.ExceedsHarvestRemaining`. Vườn sửa phiếu hái trước rồi HTX cân lại.
- Chỉ kiểm khi số cân lớn hơn số đang tính cho lô, nên cân thiếu luôn ghi được.

## §4. Xin giảm cam kết (lỗi 8 — GBR-142, UC-094, UC-031, UC-090)
- Trạng thái mới `Cancelled = 4`. Hợp đồng kết thúc, hoặc vườn rút cam kết, thì yêu cầu đang chờ tự chuyển sang trạng thái này, có dòng lịch sử.
- Migration `AddCommitmentAdjustmentCancellation` mở CHECK và đóng các yêu cầu đang treo.

## §5. Đơn vị và các ngày (lỗi 5, 6, 9 — GBR-122, 133, 155, GBR-158 mới)
- Mặt hàng mới, hoặc mặt hàng đổi đơn vị, phải dùng kg, tạ hoặc tấn → 400 `OutputContract.Items.UnitNotMass`. Mặt hàng cũ dùng đơn vị khác vẫn sửa được phần còn lại.
- Hạn giao trong thông báo nhu cầu không được sau hạn giao của mặt hàng hợp đồng (tạo, sửa nháp, phát hành) → 400 `SupplyRequestItem.DeliveryDeadlineExceedsContract`.
  Sửa hợp đồng chỉ so hạn giao khi hạn giao có đổi.
- Ngày ký không sau hôm nay (`OutputContract.SigningDate.InFuture`); hạn giao không sau ngày hết hạn (`OutputContract.DeliveryDeadline.ExceedsExpiry`);
  ngày bàn giao không trước ngày ký (`OutputContract.HandoverDate.BeforeSigning`, thay giả định A36 của SPEC); hạn yêu cầu bổ sung không sau ngày hết hạn (`SupplementaryRequest.DeliveryDeadline.ExceedsExpiry`);
  ngày giao của lô không sau hôm nay (`DeliveryLot.DeliveryDate.InFuture`); đợt giao mới hoặc đổi hạn không ở quá khứ (`ContractItem.ScheduleDeadlineInPast`).
- Khi sửa hợp đồng, các ngày chỉ kiểm lại khi có đổi, để hợp đồng cũ không bị khóa. **(D20)**

## §6. Thông báo nhu cầu và mã (lỗi 10, 11, 12 — UC-024, UC-028)
- `DELETE /api/supply-requests/{id}?rowVersion=` xóa bản nháp → 204, có dòng lịch sử. Đã phát hành → 400 `OrchardSupplyRequest.InvalidStatusTransition`.
- Giá mua của vườn phải lớn hơn 0.
- Trùng mã → 409 `OrchardSupplyRequest.CodeAlreadyExists`, `DeliveryLot.CodeAlreadyExists` (trước đây là `Common.UniqueConstraintViolation`).
