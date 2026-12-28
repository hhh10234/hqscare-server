# AMENDMENT v0.9 — FE-02: chuyến giao cho bên mua, hàng trả lại, bảng kê thanh toán, năng lực cung ứng, giao theo đợt

> Version: 0.9 | Ngày: 2026-12-22
> Status: **APPROVED — phạm vi.** Ngày 2026-12-22 người dùng yêu cầu: "lập kế hoạch xong thực hiện code theo phạm vi cho cả
> fe và be không cần chờ duyệt nhé", sau câu "nhưng sao không code thêm phần này bổ sung đi" về UC-095 đến UC-101.
> Các quyết định thiết kế D1–D14 dưới đây do agent chọn trong phạm vi đó. Không phải nghiệm thu, không cho phép push/PR/merge.
> Nguồn: CR-08 đến CR-11; SRS v1.2 (UC-095 đến UC-101, GBR-145 đến GBR-155, MSG-119 đến MSG-135) và `TruyVet_FE02.md` (B1–B10, C1).
> Nền: SPEC v0.2 + AMENDMENT-v0.3 → [AMENDMENT-v0.8](AMENDMENT-v0.8.md). Tất cả thuộc **BF-02**, không có BF-08.
> Tiền: VND, làm tròn đến đồng (`MidpointRounding.AwayFromZero`) ở **từng dòng**; tổng là tổng các dòng đã làm tròn.

## §1. Điều khoản thêm vào hợp đồng và thông báo nhu cầu
- `OutputContracts.PenaltyTerms nvarchar(2000) NULL`: chỉ lưu chữ, hệ thống không tính phạt.
- `ContractItems.TolerancePercent decimal(5,2) NOT NULL DEFAULT 0`, từ 0 đến 20.
- `SupplyRequestItems.ServiceFeePerUnit decimal(18,2) NOT NULL DEFAULT 0`, từ 0 đến giá mua của xã viên.
  Tăng phí dịch vụ sau khi phát hành làm tăng phiên bản điều khoản (GBR-131), vì vườn nhận ít tiền hơn. **(D1)**
- Commitment chụp thêm `AcceptedServiceFeePerUnit`. Bảng kê tính theo giá và phí mà vườn đã đồng ý. **(D2)**

## §2. Chuyến giao cho bên mua (UC-095, GBR-33, 145, 147)
- Bảng `BuyerShipments` (Id, OutputContractId, ShipmentCode, ShipmentDate, Note, audit) — mã duy nhất trong hợp đồng;
  `BuyerShipmentLines` (Id, BuyerShipmentId, DeliveryLotId, Quantity) — mỗi lô một dòng trong một chuyến.
- Còn xuất được của lô = lượng đạt − tổng đã xuất. Hàng bị trả **không** quay lại phần còn xuất được. **(D3)**
- `ContractItems.QuantityDeliveredToBuyer` = đã xuất − bị trả, cập nhật ngay ở mỗi chuyến giao và mỗi lần trả.
- `GET /api/output-contracts/{id}/shipment-proposal`: mỗi mặt hàng còn cần xuất = max(0, yêu cầu − đã xuất ròng). Lấy phần trong chỉ tiêu
  trước, theo ngày giao rồi mã lô; còn thiếu mới lấy phần vượt chỉ tiêu, chia theo tỉ lệ chỉ tiêu của từng vườn.
  "Trong chỉ tiêu" của một vườn = chỉ tiêu đã nhận + yêu cầu bổ sung đã nhận. **(D4)**
- `POST /api/output-contracts/{id}/shipments` `{shipmentCode, shipmentDate, note?, lines[], confirmAboveTolerance, uploadIds[], uploadRowVersions}`.
  Lỗi: dòng vượt phần còn xuất được → 400 `BuyerShipment.ExceedsUnshipped`; mã trùng → 409 `BuyerShipment.CodeAlreadyExists`;
  vượt yêu cầu × (1 + dung sai) mà chưa xác nhận → 409 `BuyerShipment.AboveTolerance`; hợp đồng không mở → 409 như hiện có.
- `GET /api/output-contracts/{id}/shipments`: danh sách chuyến kèm dòng, lượng trả và chứng từ.
- Sửa kết quả kiểm định không được hạ lượng đạt dưới lượng lô đã xuất → 409 `DeliveryLot.AcceptedBelowShipped`.

## §3. Bên mua trả hàng (UC-096, GBR-148)
- Bảng `BuyerReturns` (Id, BuyerShipmentId, ReturnDate, ReasonGroup, Note, audit), `BuyerReturnLines` (Id, BuyerReturnId, BuyerShipmentLineId, Quantity, SettlementStatementId NULL).
- `POST /api/output-contracts/{id}/shipments/{shipmentId}/returns` `{returnDate, reasonGroup, note?, lines[]}`. Mỗi dòng > 0 và ≤ lượng dòng − đã trả trước đó.
  Hợp đồng còn mở, hoặc đã kết thúc không quá 30 ngày (tính từ ngày hoàn thành/đóng thiếu, giờ VN).
- Vườn nhận thông báo có mã lô, số lượng, nhóm lý do; không có tên bên mua, không có ghi chú tự do (GBR-135).
- `SettlementStatementId` cho biết lần trả đã được đưa vào bảng kê nào. Trả sau khi phát hành bảng kê thì để trống:
  bảng kê chưa trả tiền phải hủy và lập lại trước khi ghi nhận thanh toán; bảng kê đã trả tiền thì lập **bảng kê điều chỉnh**. **(D5)**

## §4. Hoàn thành và đóng thiếu (UC-031, GBR-32, 121, 147)
- Bỏ `buyerDeliveries` khỏi hai yêu cầu; số giao cho bên mua lấy từ các chuyến giao.
- Hoàn thành khi mọi mặt hàng có đã xuất ròng ≥ yêu cầu × (1 − dung sai) và không còn lô chờ nhận hoặc chờ kiểm định.
- Hoàn thành đóng thông báo nhu cầu, yêu cầu bổ sung và báo cho vườn, giống đóng thiếu (B1).

## §5. Bảng kê thanh toán (UC-097 đến UC-099, GBR-146, 149 đến 152)
- Bảng `SettlementStatements`, `SettlementLines`, `SettlementDeductions`. Trạng thái: `Draft → Issued → Confirmed → Paid`, `Issued → Disputed`,
  `Issued/Disputed/Confirmed → Cancelled`. Cho hủy cả bảng kê đã xác nhận nhưng chưa trả tiền. **(D6)**
- `POST /api/output-contracts/{id}/settlement-statements/prepare`: hợp đồng `Completed`/`ClosedShort`, không còn lô chờ. Tạo hoặc tính lại bản nháp cho
  từng vườn chưa có bảng kê đang hiệu lực; giữ dòng đã bỏ chọn và khoản trừ khác của bản nháp cũ.
- Dòng tiền theo **từng lô**:
  - `Sale`: đã xuất − bị trả, × giá mua của xã viên;
  - `Substandard`: phần mua dưới chuẩn × giá mua hàng dưới chuẩn;
  - `Unshipped`: đạt nhưng chưa xuất, trong phần chỉ tiêu còn lại (chỉ tiêu đã nhận + bổ sung đã nhận − đã xuất), × giá mua của xã viên;
  - `SurplusReturned`: đạt, vượt chỉ tiêu, không xuất: trả lại vườn, đơn giá 0, chỉ để vườn đối chiếu. **(D7)**
- Khoản trừ: vật tư ứng trước (dòng bàn giao đã xác nhận × đơn giá thực tế của đợt, chưa trừ ở bảng kê khác; HTX bỏ chọn được dòng vườn đã trả tiền),
  phí dịch vụ (lượng bán × phí), khoản khác (mô tả + số tiền). Một dòng bàn giao chỉ nằm trong một bảng kê hiệu lực (unique index).
- Thực nhận = max(0, tiền hàng − khoản trừ); phần âm lưu ở `OutstandingBalance`, không tự chuyển sang bảng kê sau.
- `PUT /api/output-contracts/{id}/settlement-statements/{statementId}` sửa khoản trừ của bản nháp. `POST /api/output-contracts/{id}/settlement-statements/issue` phát hành nhiều bản nháp;
  số liệu nguồn đã đổi so với bản nháp → 409 `SettlementStatement.DraftOutdated`. Số bảng kê: `{mã hợp đồng}-BK{thứ tự}`.
- `POST …/settlement-statements/{statementId}/cancel` (lý do bắt buộc); `POST /api/orchards/{orchardId}/settlement-statements/{id}/response` (`Confirm`/`Dispute` + lý do).
- `POST …/settlement-statements/{statementId}/payment` `{rowVersion, paymentDate, method, reference, receiptUploadId?}`: chỉ khi `Confirmed`. Hệ thống không chuyển tiền.
- Doanh thu: mỗi mùa vụ một `RevenueTransaction` nguồn `CooperativeContract`, tham chiếu là số bảng kê. Số tiền = tiền hàng − phí dịch vụ − khoản trừ khác.
  **Không** trừ vật tư ứng trước, vì vật tư nhận về đã được tính là chi phí của vườn khi dùng (UC-022, UC-084); trừ nữa là trừ hai lần. **(D8)**
- Bảng kê điều chỉnh (`Kind = Adjustment`): lượng âm cho phần bị trả sau khi đã trả tiền; doanh thu âm được phép riêng cho nguồn `CooperativeContract`. **(D9)**
- Hợp đồng kết thúc trước v0.9 (có số giao cho bên mua nhưng không có chuyến giao) không lập được bảng kê: 409 `SettlementStatement.ShipmentsMissing`. **(D10)**
- JOB-06 nhắc vườn có bảng kê `Issued`: mỗi ngày một lần, tối đa 3 lần.

## §6. Năng lực cung ứng (UC-100, GBR-153, 154)
- `CropSeasons`: `ExpectedYieldKg decimal(18,4)`, `ExpectedHarvestFrom`, `ExpectedHarvestTo` — cùng có hoặc cùng trống; tính bằng kg như phiếu thu hoạch. **(D11)**
  `PUT /api/crop-seasons/{id}/expected-yield` (chủ vườn, mùa vụ đang hoạt động, ghi lịch sử).
- `GET /api/supply-capacity?fruitTypeId&varietyId&from&to` (HTX): từng tháng và từng vườn: dự kiến (chia đều theo ngày), đã cam kết còn phải giao
  (theo tháng của hạn giao), đã giao, còn lại = dự kiến − cam kết còn phải giao − đã giao. Mặt hàng tính bằng đơn vị không quy ra kg được thì không cộng và trả cờ báo.
- GBR-154 sửa: **không** bắt chọn mùa vụ khi cam kết và không chặn lô khác mùa vụ, vì một mùa vụ chỉ thuộc một khu và một giống, vườn nhiều khu sẽ không giao được.
  Thay vào đó, khi tổng cam kết còn phải giao vượt sản lượng dự kiến còn lại của các mùa vụ cùng loại, cùng giống thì cảnh báo, xác nhận là gửi được
  (409 `OutputCommitment.AboveExpectedYield`, `confirmAboveExpectedYield`). Bỏ MSG-133. **(D12)**

## §7. Giao theo đợt (UC-101, GBR-155)
- Bảng `ContractDeliveryTranches` (Id, ContractItemId, Sequence, Quantity, Deadline).
  `PUT /api/output-contracts/{id}/items/{itemId}/delivery-schedule` `{rowVersion, tranches[]}`; danh sách rỗng = bỏ lịch, coi như một đợt.
- Tổng = số lượng yêu cầu (400 `ContractItem.ScheduleQuantityMismatch`), hạn tăng dần và ≤ hạn giao của mặt hàng, đợt đã xuất đủ không được đổi (409 `ContractItem.TrancheLocked`).
- Lượng đã xuất ròng lấp lần lượt từ đợt 1. Dung sai tính trên cả mặt hàng, không tính theo đợt. **(D13)**
- Sửa hợp đồng làm đổi số lượng hoặc đưa hạn giao về trước đợt cuối thì xóa lịch của mặt hàng đó, ghi vào lịch sử. **(D14)**
- JOB-06 nhắc HTX khi một đợt quá hạn mà lượng xuất cộng dồn chưa đủ.

## §8. Sửa các chỗ lệch SRS (`TruyVet_FE02.md`)
B2 xin điều chỉnh được khi thông báo đã đóng; B3 thông báo đã đóng coi như đã đóng đăng ký khi phân bổ; B4 nháp nhận `removedItemIds`;
B5 từ chối yêu cầu bổ sung thì đóng yêu cầu, sửa yêu cầu thì vườn trả lời lại; B6 API chỉ tiêu trả giá mua; B7 JOB-06 nhắc xác nhận lại điều khoản
(mỗi ngày, tối đa 3 lần); B8 thêm lượng cân nhận, hao hụt, đã xuất, bị trả vào tiến độ; B10 số vườn tham gia;
C1 điều khoản đổi mà chưa giao lô nào thì được rút cam kết dù đã nhận chỉ tiêu, chỉ tiêu về 0 cùng lúc.
B9 (câu chữ tiếng Việt của thông báo) sửa ở FE.

Hai chỗ giữ nguyên code, SRS sửa theo (người dùng duyệt “Sửa SRS” 22/12/2026):
- **C3** (GBR-140): đóng đăng ký chặn cả sửa và rút cam kết → 409 `OutputCommitment.RegistrationClosed`. Ngoại lệ duy nhất là rút khi điều khoản đổi (GBR-132). Vườn vẫn từ chối được chỉ tiêu (UC-092).
- **C6** (UC-027 bước 6): chỉ cảnh báo dưới mục tiêu và vượt cam kết phải xác nhận. `ContractAllocation.TermsNotReconfirmed` chỉ để HTX biết, vì vườn chưa xác nhận lại thì chưa giao được.

Tìm thấy khi đối chiếu demo ngày 23/12/2026 (người dùng duyệt “Sửa cả 6 lỗi”):
- **C9, C10** (UC-028 bước 2): `GET /api/orchards/{orchardId}/allocations` trả thêm `contractOpen`, `deliveredQuantity` (không tính lô hủy) và `inspectedAcceptedQuantity`.
  FE chỉ cho chọn mặt hàng của hợp đồng đang mở và hiện chỉ tiêu, đã giao, đạt chuẩn của từng mặt hàng.
- **C12** (UC-032, GBR-122): hạn giao ở `GET /api/orchards/{orchardId}/supply-contributions` lấy từ thông báo nhu cầu mà vườn tham gia, muộn nhất nếu có nhiều;
  vườn chỉ có yêu cầu bổ sung thì lấy hạn của yêu cầu đó. Sửa hạn giao của hợp đồng không đổi hạn vườn đã đồng ý. HTX vẫn thấy hạn của hợp đồng.
- **C11, C13, C14** chỉ sửa ở FE: form xác nhận lại đủ giá mua hàng dưới chuẩn và hạn giao; nhãn khi HTX đóng đăng ký sớm; bảng đóng góp vừa màn hình laptop.

Tìm thấy khi rà lại code ngày 23/12/2026 (người dùng yêu cầu thiếu gì thì sửa ngay):
- **C15** (UC-027): thêm `GET /api/output-contracts/{id}/allocations` (HTX), trả từng chỉ tiêu theo dòng thông báo nhu cầu và vườn. Trước đó bảng phân bổ đọc tổng theo mặt hàng
  hợp đồng nên sai ở hai chỗ: vườn cam kết ở hai thông báo của cùng mặt hàng thì mỗi dòng hiện tổng của cả hai, áp dụng là nhân đôi; chỉ tiêu của vườn không có cam kết
  thì không hiện và làm lần áp dụng sau luôn báo bản xem trước đã cũ.
- **C16** (UC-092, UC-093) sửa ở FE: trang chủ vườn chỉ hiện đề nghị còn hiệu lực. Hợp đồng đã kết thúc hoặc yêu cầu đã đóng thì ẩn; quá hạn trả lời thì ghi “Hết hạn trả lời” và bỏ nút.
- **C17** (GBR-141): chỉ tiêu quá hạn trả lời thì HTX áp dụng lại phương án là vườn được hỏi lại, thêm 2 ngày, kể cả khi số lượng giữ nguyên.
- **C18** (UC-030, UC-093, GBR-143): HTX sửa hoặc đóng yêu cầu bổ sung thì báo cho vườn (`SupplementaryChanged` MSG-136, `SupplementaryClosed` MSG-137, không kèm lý do của HTX).
  Vườn trả lời kèm `rowVersion`; trả lời bản cũ → 409 `Common.ConcurrencyConflict`.
- **C19** (UC-095): ngày chuyến giao không được trước ngày lô về đến HTX → 400 `BuyerShipment.DateInvalid`. Ngày về = ngày sớm hơn giữa ngày giao vườn khai và ngày cân
  (vườn có thể khai ngày giao muộn hơn, HTX có thể nhập phiếu cân trễ). `shipment-proposal` trả thêm `arrivedOn`.
- **C20** (UC-094) sửa ở FE: xin điều chỉnh cam kết về 0 được, vì vườn mất mùa có thể không giao được nữa.

## §9. Gỡ tệp tải nhầm (UC-088 bước 4.1, UC-095 bước 7.1, GBR-156)
Người dùng duyệt “Làm luôn” ngày 23/12/2026.
- `POST /api/output-contracts/{id}/attachments/{attachmentId}/removal` `{reason, replacementUploadId?, replacementUploadRowVersion?}` → 204. Chỉ Đại diện HTX, chỉ khi hợp đồng đang mở, lý do bắt buộc.
- Gỡ được: tệp hợp đồng, phụ lục sửa đổi, phiếu giao hàng của chuyến giao. Không gỡ: biên bản bàn giao, chứng từ trả tiền → 400 `Attachment.RemovalNotAllowed`. Đã gỡ rồi → 409 `Attachment.AlreadyRemoved`.
- Tệp thay thế là một bản tải lên có cùng mục đích, nhận vào cùng chỗ (cùng loại, cùng hợp đồng hoặc cùng chuyến giao) trong một giao dịch. **(D15)** Phiếu giao hàng không có cách nào khác để thêm tệp đúng, vì chuyến giao đã lưu không sửa được.
- Bảng `ContractDocumentRemovals` (Id, OutputContractId, AttachmentId duy nhất, RemovedBy, RemovedAt, Reason, ReplacementAttachmentId), chỉ thêm. **(D16)** Không thêm cột vào `Attachments` vì bảng này dùng chung với các tính năng khác.
- Tệp đã gỡ: đọc nội dung → 404 `Attachment.NotFound`; danh sách vẫn hiện tên, người gỡ, thời điểm, lý do. **(D17)** Tệp trên Azure giữ nguyên, không xóa, để còn đối chiếu.
- Lịch sử sửa đổi hợp đồng trỏ tới phụ lục thay thế mới nhất; phụ lục bị gỡ mà không thay thì `appendixRemoved = true`.
