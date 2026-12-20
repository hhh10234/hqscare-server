# AMENDMENT v0.8 — FE-02 Đợt 3: đóng đăng ký, vườn nhận/từ chối chỉ tiêu, xin điều chỉnh cam kết, nhắc hạn

> Version: 0.8 | Ngày: 2026-12-20
> Status: **APPROVED — thiết kế.** Người dùng trả lời "Chốt theo đề xuất" ngày 2026-12-20 cho bản đề xuất
> `plans/2026-12-20-fe02-amendment-v0.7-v0.8-proposal.md` (thư mục làm việc ChatGPT), Phần B: F4, F5, F6 theo cột Đề xuất.
> Không phải nghiệm thu implementation, không cho phép push/PR.
> Nguồn: CR-06, CR-07; SRS v1.2 (GBR-140→144, MSG-109→114, UC-092→094, JOB-06; sửa UC-025, 027, 028, 030).
> Nền: SPEC v0.2 + AMENDMENT-v0.3 → [AMENDMENT-v0.7](AMENDMENT-v0.7.md). Code đối chiếu: `feat/fe02-flow-wave2`.
> Quy ước chung như v0.6 §0. Mọi đường dẫn chủ vườn theo mẫu hiện có `/api/orchards/{orchardId}/...`.

### B1. Đóng đăng ký (GBR-140)
- `OrchardSupplyRequests.RegistrationClosedAt NULL`, `RegistrationClosedBy NULL`; `POST /api/supply-requests/{id}/close-registration` (HTX, request `Published`, chưa đóng đăng ký).
- Sau khi đóng đăng ký: không gửi cam kết mới, không sửa số lượng cam kết → 409 `OutputCommitment.RegistrationClosed`.
  **F5:** vẫn xác nhận lại điều khoản được. Vẫn giao theo chỉ tiêu.
- Phân bổ (preview và apply) cho mặt hàng còn hạn phản hồi của request chưa đóng đăng ký → 400 `ContractAllocation.RegistrationOpen` (MSG-109).

### B2. Vườn nhận/từ chối chỉ tiêu (GBR-141, UC-092)
- **F4:** `ContractAllocations` thêm `AcceptedQuantity decimal(18,4)` (phần vườn đã nhận) cạnh `AllocatedQuantity` (phần HTX đề nghị),
  `ResponseStatus` (`Pending`/`Accepted`/`Declined`), `ResponseDeadline date NULL`, `RespondedAt NULL`, `DeclineReason nvarchar(500) NULL`, `ReminderCount int`.
  - Mới hoặc tăng → `Pending`, hạn = hôm nay (giờ VN) + 2 ngày. Nhận → `AcceptedQuantity = AllocatedQuantity`.
    Từ chối (lý do bắt buộc) → `AllocatedQuantity = AcceptedQuantity` (chỉ tiêu mới về 0, phần tăng bị bỏ), `Declined`.
  - Giảm → áp ngay cho cả hai (không dưới lượng đã giao, GBR-127), thông báo vườn, không cần phản hồi; nếu đang chờ thì vẫn chờ phần còn lại.
  - Quá hạn: không tự nhận; vẫn `Pending`, hiện "Quá hạn phản hồi", HTX phân bổ lại được. Phản hồi sau hạn → 400 `ContractAllocation.ResponsePeriodEnded` (MSG-112).
- Tạo lô: chỉ tính phần `AcceptedQuantity` (và yêu cầu bổ sung đã nhận). Không có phần đã nhận → 409 `DeliveryLot.AllocationNotAccepted`.
  Vượt phần đã nhận dùng lại luồng `confirmAboveAllocation` hiện có.
- `GET /api/orchards/{orchardId}/allocations` (lọc `responseStatus`), `POST /api/orchards/{orchardId}/allocations/{id}/response`
  `{action: "Accept"|"Decline", reason?, rowVersion}`. Thông báo HTX MSG-110 (nhận) / MSG-111 (từ chối, theo mẫu, không chèn lý do vườn gõ vào tiêu đề).
- Danh sách phân bổ của HTX trả thêm `acceptedQuantity`, `responseStatus`, `responseDeadline`, `declineReason`.

### B3. Yêu cầu bổ sung (GBR-143, UC-093)
- `SupplementaryRequests` thêm `ResponseStatus`, `ResponseDeadline` (hôm nay + 2 ngày), `RespondedAt`, `DeclineReason`, `ReminderCount`.
- Chỉ giao theo yêu cầu bổ sung đã nhận (`DeliveryLot.SupplementaryNotAccepted`). Từ chối hoặc quá hạn → lượng bổ sung được giải phóng
  (không tính vào phần đang giữ khi HTX lập yêu cầu bổ sung khác).
- `POST /api/orchards/{orchardId}/supplementary-requests/{id}/response`, cùng body và mã lỗi như B2.

### B4. Yêu cầu điều chỉnh cam kết (GBR-142, UC-094)
- Vườn đã nhận chỉ tiêu cho mặt hàng (`AcceptedQuantity > 0`) thì "Sửa"/"Rút" cam kết → 409 `OutputCommitment.AllocationAccepted`; dùng "Xin điều chỉnh".
- Bảng mới `CommitmentAdjustmentRequests` (Id, OutputCommitmentId, RequestedQuantity, Reason, Status `Pending/Approved/Rejected`,
  DecidedBy, DecisionNote, CreatedAt/By, DecidedAt, RowVersion).
- **F6:** chỉ xin giảm (`RequestedQuantity` < lượng cam kết, ≥ 0), mỗi cam kết tối đa một yêu cầu đang chờ (`CommitmentAdjustment.PendingExists`).
  Lượng đề nghị < lượng đã giao (lô không huỷ) → 400 `CommitmentAdjustment.BelowDelivered`.
- Duyệt → cam kết và chỉ tiêu (cả `AllocatedQuantity` và `AcceptedQuantity`) giảm về lượng đề nghị; từ chối bắt buộc ghi chú → giữ nguyên. Thông báo MSG-113 / MSG-114.
- `POST /api/orchards/{orchardId}/output-commitments/{id}/adjustment-requests`; `GET /api/output-contracts/{id}/adjustment-requests`;
  `POST /api/commitment-adjustments/{id}/decision` `{decision: "Approve"|"Reject", note?, rowVersion}`.

### B5. Nhắc hạn JOB-06 (GBR-144)
- Chạy mỗi ngày 07:00 giờ Việt Nam, theo mẫu job nhắc việc có sẵn (khoá phân tán + đếm số lần đã gửi để không gửi trùng).
- Mốc: chưa cam kết (1 ngày trước hạn phản hồi); chưa giao đủ (2 ngày trước hạn giao); HTX khi mặt hàng quá hạn giao mà chưa đủ;
  vườn có chỉ tiêu / yêu cầu bổ sung chờ phản hồi (mỗi ngày, **tối đa 3 lần**). Mốc "bảng kê chờ xác nhận" để Đợt 5.

### B6. Dữ liệu cũ
- Phân bổ và yêu cầu bổ sung cũ: `Accepted`, `AcceptedQuantity = AllocatedQuantity` (đã chạy thật, không bắt vườn xác nhận lại).
- Thông báo nhu cầu cũ: `RegistrationClosedAt = NULL`; mặt hàng đã quá hạn phản hồi vẫn phân bổ được như hiện nay.

### B7. FE
- Chủ vườn, bảng Thông báo nhu cầu: khối "Chỉ tiêu chờ bạn xác nhận" và "Yêu cầu bổ sung chờ xác nhận" (Nhận / Từ chối + lý do, hiện hạn);
  khi đã nhận chỉ tiêu, nút "Xin điều chỉnh" thay "Điều chỉnh"/"Rút".
- HTX: nút "Đóng đăng ký" ở thông báo nhu cầu; tab Phân bổ có cột trạng thái phản hồi; danh sách yêu cầu điều chỉnh (Duyệt / Từ chối + ghi chú).

---

## Quyết định đã chốt

| # | Câu hỏi | Chốt |
| --- | --- | --- |
| F4 | Tăng chỉ tiêu đã nhận | **Tách phần đã nhận và phần đề nghị; vườn vẫn giao phần đã nhận trong lúc chờ** |
| F5 | Sau khi đóng đăng ký có xác nhận lại điều khoản được không | **Có** |
| F6 | Yêu cầu điều chỉnh | **Chỉ giảm; mỗi cam kết một yêu cầu đang chờ** |
