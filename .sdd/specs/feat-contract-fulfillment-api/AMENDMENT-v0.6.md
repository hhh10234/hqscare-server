# AMENDMENT v0.6 — FE-02 Đợt 1: phiên bản điều khoản, lô giao theo thu hoạch, thông báo theo mẫu

> Version: 0.6 | Ngày: 2026-12-16
> Status: **APPROVED — thiết kế.** Người dùng trả lời "Chốt theo đề xuất" ngày 2026-12-16 cho bản đề xuất
> `plans/2026-12-16-fe02-amendment-v0.6-proposal.md` (thư mục làm việc ChatGPT), chấp nhận §1–§11 và F1–F6 ở §12 theo cột Đề xuất.
> Không phải nghiệm thu implementation, không cho phép push/PR.
> Nguồn: CR-01, CR-02, CR-03 (bộ CR FE-02 chốt 2026-12-15); câu chữ chuẩn trong SRS v1.2 `Docs/HQSCare_Report3_SRS_v1.2.docx`
> (GBR-123 sửa, GBR-131→135, MSG-81 sửa, MSG-97→102, UC-090; sửa UC-024, 025, 026, 027, 028, 079, 088). Plan: `.sdd/plans/2026-12-15-fe02-flow-wave1.md`.
> Nền: SPEC v0.2 + [AMENDMENT-v0.3](AMENDMENT-v0.3.md) + [AMENDMENT-v0.4](AMENDMENT-v0.4.md) + đề xuất v0.5 (đã duyệt 2026-11-29, đã code). Code đối chiếu: `develop` `ce5ffea`.
> Amendment chỉ **bổ sung**. API thay đổi theo kiểu additive, trừ 3 chỗ ghi ở §7.

## 0. Quy ước chung

- "Hôm nay" là ngày theo giờ Việt Nam (`GetVietnamToday`), như các phần trước.
- Mọi mutation cam kết, phân bổ, lô giao vẫn chạy qua `ContractTransactionBehaviour` (applock hợp đồng) và kiểm `rowVersion` → 409 `Common.ConcurrencyConflict`.
- Mã lỗi dạng `Aggregate.Reason`, có `[ErrorMetadata]`, có trong catalog và bảng mapping OpenAPI. FE dịch theo mã.
- Thông báo cho chủ vườn lưu tiếng Anh (ADR-015), chỉ theo mẫu (GBR-135).
- `ChangeHistory.Action` chỉ nhận `Create | Update | Delete | StatusChange` (CHECK `CK_ChangeHistories_Action`). Việc mới ghi bằng `Update`.
- "Lô không huỷ" = lô ở trạng thái `Delivered` hoặc `Inspected`.

## 1. Phiên bản điều khoản của mặt hàng (GBR-131, GBR-123 sửa; UC-024 Step 11.2)

**Dữ liệu**
- `SupplyRequestItems.TermsVersion int NOT NULL DEFAULT 1`, CHECK `CK_SupplyRequestItems_TermsVersion` (`>= 1`).
- `OutputCommitments.AcceptedTermsVersion int NOT NULL DEFAULT 1`, CHECK `CK_OutputCommitments_AcceptedTermsVersion` (`>= 1`).
- `OutputCommitments.AcceptedQualityCriteria nvarchar(1000) NULL` và `AcceptedMemberPurchasePrice decimal(18,2) NULL`:
  ảnh chụp điều khoản lúc vườn đồng ý, để hiện "điều khoản cũ / điều khoản mới" (UC-090 bước 2). Xem F2.

**Khi nào tăng phiên bản (D1)**
- Chỉ trong `POST /api/supply-requests/{id}/changes`. Mỗi lần gọi, mỗi mặt hàng tăng **đúng 1** nếu có ít nhất một trong hai:
  - tiêu chuẩn chất lượng khác (so sau khi cắt khoảng trắng, phân biệt hoa thường);
  - giá thu mua thành viên giảm: cả giá cũ và giá mới có giá trị và giá mới < giá cũ.
- Không tăng: tăng giá, đặt giá lần đầu (cũ NULL), đổi số lượng cần, gia hạn phản hồi. Sửa bản nháp (`PUT`) không bao giờ tăng.
- Giá hạ hạng (GBR-131 nhắc `Downgraded Member Price`) thuộc Đợt 2, AMENDMENT-v0.7.

**Bỏ lệnh cấm (D2)**
- Bỏ kiểm `SupplyRequestItem.HasActiveCommitments` trong `/changes`: giảm số lượng cần, đổi tiêu chuẩn, đổi giá đều được kể cả khi đã có cam kết.
  Mọi kiểm khác của `/changes` giữ nguyên (gia hạn ≥ hôm nay, ≤ hạn giao; tiêu chuẩn bắt buộc; giá hợp lệ; request Published; hợp đồng Open).
- Mã `SupplyRequestItem.HasActiveCommitments` không còn được trả từ `/changes`. Giữ hằng số trong catalog nếu oracle kiến trúc còn cần.

**Trạng thái "chờ xác nhận lại"**
- Cam kết **chờ xác nhận lại** khi `DeletedAt IS NULL` và `AcceptedTermsVersion < SupplyRequestItem.TermsVersion`.
  Đây là giá trị suy ra, không lưu thành cột trạng thái.

**Thông báo MSG-81 (`SupplyRequestChanged`)**
- Người nhận giữ như v0.5 (vườn đã nhận bản phát hành + vườn có cam kết).
- Không có mặt hàng nào tăng phiên bản: giữ câu cũ `Supply request {code} has been updated: {changes}.`
- Có: `Supply request {code} has been updated; orchards that committed to an item marked "reconfirm" must reconfirm their commitment: {changes}.`
  Mặt hàng tăng phiên bản ghi `{name} (reconfirm): {parts}`. Câu yêu cầu đặt trước danh sách để không bị cắt khi quá 1000 ký tự.

## 2. Cam kết: gửi, sửa, xác nhận lại, rút (GBR-132; UC-025, UC-090)

**Gửi** `POST /api/orchards/{orchardId}/output-commitments`
- `items[]` thêm `termsVersion?` (int ≥ 1; sai → 400 `OutputCommitment.Items.InvalidValue`).
- Có `termsVersion` mà khác phiên bản hiện tại của mặt hàng → 409 `OutputCommitment.TermsChanged` (MSG-97), cả lô gửi bị từ chối.
- Không gửi `termsVersion` → dùng phiên bản hiện tại (giữ tương thích). FE luôn gửi.
- Thành công: `AcceptedTermsVersion` = phiên bản hiện tại; chụp tiêu chuẩn và giá hiện tại.

**Sửa** `PUT /api/orchards/{orchardId}/output-commitments/{id}`
- Body thêm `termsVersion?`, kiểm như khi gửi. Thành công thì cam kết theo phiên bản hiện tại (sửa = đồng ý điều khoản hiện tại).
- Quy tắc hạn phản hồi giữ nguyên: chỉ sửa được khi hôm nay ≤ hạn phản hồi.

**Xác nhận lại (mới, UC-090)** `POST /api/orchards/{orchardId}/output-commitments/{id}/reconfirm`
- Quyền `OrchardOwner`, chỉ cam kết của vườn mình. Đi qua `CommitmentMutationGuard` như sửa và rút.
- Body: `termsVersion` (int ≥ 1, bắt buộc), `quantity?` (decimal), `rowVersion`. Trả 200 `CommitmentMutationDto`.
- Thứ tự kiểm:
  1. Không thuộc vườn → 404 `OutputCommitment.NotFound`.
  2. Hợp đồng không Open → 409 như hiện có.
  3. Thông báo nhu cầu Closed: vẫn cho xác nhận lại nếu cam kết đang chờ (F4). Nếu không → 400 `OutputCommitment.SupplyRequestClosed`.
  4. `rowVersion` cũ → 409 `Common.ConcurrencyConflict`.
  5. Cam kết đã rút → 400 `OutputCommitment.AlreadyWithdrawn`.
  6. `termsVersion` khác phiên bản hiện tại → 409 `OutputCommitment.TermsChanged` (MSG-97).
  7. Cam kết không chờ xác nhận lại → 409 `OutputCommitment.NoReconfirmationNeeded`.
  8. Đổi số lượng (F3), khi `quantity` có và khác số đang cam kết:
     - Hôm nay ≤ hạn phản hồi và request Published: như sửa, mọi số > 0.
     - Còn lại (quá hạn hoặc request Closed): chỉ được **giảm**, và chỉ khi vườn chưa có lô không huỷ cho mặt hàng.
       Nếu không → 400 `OutputCommitment.ResponseDeadlineExpired`, hoặc `OutputCommitment.SupplyRequestClosed` khi request Closed.
     - Số ≤ 0 hoặc quá 4 chữ số thập phân → mã số lượng sẵn có.
- Kết quả:
  - `AcceptedTermsVersion` = phiên bản hiện tại (kể cả khi HTX đã đổi nhiều lần: từ v1 lên thẳng v3); chụp lại tiêu chuẩn và giá.
  - `ChangeHistory` `Update`, trường `AcceptedTermsVersion` (thêm `CommittedQuantity` nếu đổi), có giá trị cũ và mới (GBR-13).
  - Không gửi thông báo cho HTX, trừ khi số lượng đổi và vườn có chỉ tiêu > 0: khi đó gửi `CommitmentChanged` (MSG-84) như khi sửa.

**Rút** `POST /api/orchards/{orchardId}/output-commitments/{id}/withdraw` (D3)
- Cam kết đang chờ xác nhận lại được rút **kể cả khi quá hạn phản hồi hoặc request đã Closed**, nếu vườn chưa có lô không huỷ cho mặt hàng.
  Có lô thì giữ lỗi cũ: 400 `OutputCommitment.ResponseDeadlineExpired`, hoặc `SupplyRequestClosed` khi request Closed.
- Cam kết không chờ xác nhận lại: giữ nguyên quy tắc cũ. Thông báo MSG-84 cho HTX khi vườn có chỉ tiêu: giữ nguyên.

**Đọc**
- `SupplyRequestItemDto` (HTX và chủ vườn) thêm `termsVersion`.
- `OutputCommitmentDetailDto` (chủ vườn, danh sách và chi tiết) thêm `acceptedTermsVersion`, `currentTermsVersion`, `needsReconfirmation`,
  `acceptedQualityCriteria?`, `acceptedMemberPurchasePrice?`.
- `CommitmentMutationDto` thêm `acceptedTermsVersion`.
- `OrchardCommitmentDetailDto` (HTX, `GET /api/output-contracts/{id}/commitments`) thêm `acceptedTermsVersion`, `needsReconfirmation`.
- `ContractCommitmentItemSummaryDto` (`…/commitments/summary`) thêm `awaitingReconfirmationQuantity`, là phần của `totalCommitted` đang chờ (UC-026 Step 3.2).

## 3. Phân bổ (GBR-132; UC-027) — D5

- Xem trước và áp dụng phân bổ thêm cảnh báo `ContractAllocation.TermsNotReconfirmed` (`contractItemId`, `supplyRequestItemId`, `memberOrchardId`).
  Phát sinh cho mỗi cặp có chỉ tiêu > 0 mà cam kết của vườn đang chờ xác nhận lại.
- Chỉ là cảnh báo: áp dụng **không** cần cờ xác nhận như `BelowTarget` hay `AboveCommitment`. Việc chặn nằm ở lúc tạo lô (§4).
- Đợt 1 không có hạn tự động cho việc xác nhận lại. Nhắc hạn để JOB-06 (Đợt 3).

## 4. Lô giao (GBR-132, GBR-133; UC-028)

**Bắt buộc bản ghi thu hoạch (D6)**
- `POST /api/orchards/{orchardId}/delivery-lots`: thiếu `harvestRecordId` → 400 `DeliveryLot.Field.Required`.
- Lô cũ không có bản ghi thu hoạch giữ nguyên. Sửa lô cũ không bắt bổ sung bản ghi.

**Chưa xác nhận lại thì không giao (D4)**
- Vườn có cam kết cho mặt hàng đang chờ xác nhận lại:
  - tạo lô → 409 `DeliveryLot.TermsReconfirmationRequired` (MSG-98);
  - sửa lô làm **tăng** số lượng → cùng lỗi (F5).
- Giảm số lượng, sửa ngày hoặc thông tin giao, huỷ lô: vẫn được.
- Vườn không có cam kết (chỉ có yêu cầu bổ sung, hoặc HTX phân bổ cho vườn chưa cam kết): không kiểm. Việc vườn nhận chỉ tiêu thuộc Đợt 3.

**Đơn vị (D7, chỉnh theo F1)**
- Bản ghi thu hoạch luôn nhập theo `KG`, `TA` hoặc `TAN`, và `TotalHarvestedQuantity` đã quy về kg (`HarvestMassUnit.NormalizeToKg`).
- Mặt hàng có mã đơn vị `KG`, `TA` hoặc `TAN`: so sánh theo kg, `lượng lô (kg) = DeliveredQuantity × hệ số của đơn vị mặt hàng`.
- Mặt hàng có đơn vị khác (thùng, quả…) → 400 `DeliveryLot.HarvestUnitMismatch` (MSG-101).

**Không vượt phần thu hoạch còn lại**
- `đã dùng(H)` = tổng kg của mọi lô không huỷ có `HarvestRecordId = H`, ở **mọi hợp đồng**. Lô `Inspected` vẫn tính `DeliveredQuantity`, không tính `AcceptedQuantity`.
  Lô cũ có mặt hàng đơn vị không phải khối lượng thì không tính. Đợt 2 đổi sang lượng thực nhận khi lô đã cân.
- Tạo lô: `đã dùng(H) + lượng lô ≤ TotalHarvestedQuantity` (so đúng, không làm tròn), nếu không → 400 `DeliveryLot.ExceedsHarvestRemaining` (MSG-100).
- Sửa lô có bản ghi thu hoạch mà tăng số lượng: kiểm như trên, không tính chính lô đó. Lô cũ có mặt hàng đơn vị không phải khối lượng thì bỏ qua kiểm này.
- Huỷ lô tự trả lại phần thu hoạch, vì lô huỷ không nằm trong tổng.

**Thứ tự kiểm khi tạo lô**
1. Kiểm hiện có: phạm vi, hợp đồng Open.
2. D4 (409).
3. Kiểm hiện có: giống/mùa vụ, hạn mức bổ sung, quy tắc phân bổ, `DeliveryLot.Create` (gồm `HarvestRecordMismatch` khi khác mùa vụ/khu vực).
4. Đơn vị.
5. Phần còn lại.
6. PHI.

Quy tắc PHI của FE #99 (`DeliveryLot.PhiViolation`, `PhiEvidenceInsufficient`) giữ nguyên và nay luôn có bản ghi thu hoạch để đánh giá.

**Đồng thời**
- Một bản ghi thu hoạch thuộc đúng một mùa vụ, và lô phải cùng mùa vụ với bản ghi thu hoạch của nó.
- Tạo lô và sửa bản ghi thu hoạch đã cùng khoá dòng `CropSeasons WITH (UPDLOCK, HOLDLOCK)` qua `PhiSeasonTransactionBehaviour`.
  Vì vậy chỉ cần đọc `đã dùng(H)` **sau** khoá đó; không thêm khoá mới.
- `UpdateDeliveryLotCommand` hiện chưa đi qua khoá mùa vụ. Lệnh này SHALL lấy cùng khoá, tìm mùa vụ theo lô như các lệnh kiểm định.
- Thứ tự khoá giữ một chiều: applock hợp đồng → dòng mùa vụ. Sửa thu hoạch chỉ lấy dòng mùa vụ.

**Thông báo nhu cầu đã đóng (C5)**
- Vườn có chỉ tiêu vẫn tạo lô được sau khi request Closed, vì đóng chỉ là ngừng nhận cam kết. Giữ hành vi, thêm test ghim.

## 5. Sửa bản ghi thu hoạch (GBR-134; UC-079)

- `PUT /api/crop-seasons/{cropSeasonId}/harvests/{harvestRecordId}`: tổng kg mới < `đã dùng(H)` → 409 `HarvestRecord.BelowDeliveredQuantity` (MSG-102).
  Kiểm sau khi tính tổng mới và trước khi lưu, dưới khoá mùa vụ sẵn có.
- `HarvestRecordDto` (`GET …/harvests` và `GET …/harvests/{id}`) thêm `deliveredQuantityKg` (= `đã dùng(H)`) và
  `remainingQuantityKg` (= max(`totalHarvestedQuantityKg` − `deliveredQuantityKg`, 0)). FE dùng hai số này cho ô chọn ở màn lô giao.

## 6. Thông báo cho chủ vườn theo mẫu (GBR-135; UC-088, UC-024)

- `OutputContractAmended` hiện ghi `Output contract {ContractCode} has been amended (...). Reason: {reason}`. Thay bằng (F6):
  `The cooperative has amended an output contract: {n} item(s) you supply changed in supply request(s) {codes}. Check the supply request for the current terms.`
  - `{codes}` là `RequestCode` (khác nhau, sắp xếp) của các thông báo nhu cầu Published hoặc Closed chứa mặt hàng bị đổi.
  - Không chèn lý do, không chèn `ContractCode` (HTX tự gõ, có thể lộ người mua).
  - Lý do vẫn lưu trong `ContractAmendment` và `ChangeHistory`, chỉ HTX xem.
- Đã rà các thông báo khác gửi chủ vườn, đều theo mẫu, không đổi:
  - `SupplyRequestPublished`, `OutputContractEnded`: câu cố định;
  - `SupplyRequestChanged`: theo mẫu, không có lý do.

## 7. Tóm tắt thay đổi API

| Loại | Nội dung |
| --- | --- |
| Endpoint mới | `POST /api/orchards/{orchardId}/output-commitments/{id}/reconfirm` |
| Request thêm | `items[].termsVersion?` (gửi cam kết), `termsVersion?` (sửa cam kết) |
| Response thêm | `SupplyRequestItemDto.termsVersion`; `OutputCommitmentDetailDto` 5 trường; `CommitmentMutationDto.acceptedTermsVersion`; `OrchardCommitmentDetailDto` 2 trường; `ContractCommitmentItemSummaryDto.awaitingReconfirmationQuantity`; `HarvestRecordDto.deliveredQuantityKg`, `remainingQuantityKg` |
| Cảnh báo mới | `ContractAllocation.TermsNotReconfirmed` |
| **Đổi hành vi 1** | `/changes` không còn trả `SupplyRequestItem.HasActiveCommitments` (nới quy tắc) |
| **Đổi hành vi 2** | Tạo lô bắt buộc `harvestRecordId` (client cũ không gửi sẽ nhận 400; FE hiện tại đã bắt buộc) |
| **Đổi hành vi 3** | Nội dung thông báo `OutputContractAmended` đổi theo §6 |

`openapi.json` sinh lại; `API-CHANGELOG.md` ghi ADDED/CHANGED theo mẫu các mục v0.5.

## 8. Mã lỗi mới

| Mã | HTTP | Khi nào | MSG |
| --- | --- | --- | --- |
| `OutputCommitment.TermsChanged` | 409 | Gửi, sửa, xác nhận lại với `termsVersion` cũ | MSG-97 |
| `OutputCommitment.NoReconfirmationNeeded` | 409 | Xác nhận lại cam kết đã theo phiên bản hiện tại | — (FE: "Cam kết đã theo điều khoản mới nhất.") |
| `DeliveryLot.TermsReconfirmationRequired` | 409 | Tạo lô, hoặc tăng số lượng lô, khi cam kết đang chờ xác nhận lại | MSG-98 |
| `DeliveryLot.HarvestUnitMismatch` | 400 | Mặt hàng không dùng đơn vị khối lượng KG/TA/TAN | MSG-101 |
| `DeliveryLot.ExceedsHarvestRemaining` | 400 | Lô vượt phần còn lại của bản ghi thu hoạch | MSG-100 |
| `HarvestRecord.BelowDeliveredQuantity` | 409 | Sửa thu hoạch xuống dưới lượng đã dùng cho lô | MSG-102 |

MSG-99 (xác nhận lại thành công) là thông báo nhanh ở FE, không phải mã lỗi.

## 9. Dữ liệu cũ và migration

- Một migration mới, ví dụ `AddFe02TermsVersion`. Không sửa migration cũ. Không thêm package.
- Mọi mặt hàng và cam kết cũ có phiên bản 1, nên không cam kết cũ nào rơi vào "chờ xác nhận lại".
- Ảnh chụp điều khoản: chép tiêu chuẩn và giá hiện tại của mặt hàng vào **cam kết đang hiệu lực**. Cam kết đã rút để NULL vì không biết họ đồng ý bản nào.
  Việc chép đúng vì trước v0.6, khi còn cam kết hiệu lực thì không đổi được tiêu chuẩn hay giá.
- Lô cũ không có bản ghi thu hoạch: giữ, không backfill. Lô cũ đã vượt thu hoạch (nếu có): giữ. Phần còn lại tính ra 0, lô mới từ bản ghi đó bị chặn.

## 10. Tiêu chí kiểm chứng (chưa nghiệm thu)

- [ ] AC-W1-01 Đổi tiêu chuẩn hoặc hạ giá khi đã có cam kết → 200. Phiên bản mặt hàng +1, cam kết `needsReconfirmation = true`, job `SupplyRequestChanged` có câu yêu cầu xác nhận lại.
- [ ] AC-W1-02 Tăng giá, đặt giá lần đầu, đổi số lượng, gia hạn → phiên bản giữ nguyên. Một lần gọi vừa đổi tiêu chuẩn vừa hạ giá → chỉ +1.
- [ ] AC-W1-03 Đổi hai lần liên tiếp (v3, cam kết v1) → xác nhận lại ghi `acceptedTermsVersion = 3`.
- [ ] AC-W1-04 Gửi, sửa, xác nhận lại với `termsVersion` cũ → 409 `TermsChanged`, không ghi gì. Gửi không có `termsVersion` → dùng bản hiện tại.
- [ ] AC-W1-05 Xác nhận lại thành công → lịch sử `Update` với `AcceptedTermsVersion` cũ và mới; DTO chủ vườn có điều khoản đã đồng ý và hiện tại.
  Xác nhận lại khi không cần → 409 `NoReconfirmationNeeded`.
- [ ] AC-W1-06 Xác nhận lại kèm số lượng: trước hạn được tăng hoặc giảm. Sau hạn chỉ giảm và khi chưa có lô không huỷ. Sau hạn mà tăng → 400.
- [ ] AC-W1-07 Rút cam kết đang chờ, quá hạn: không có lô → 200; có lô `Delivered` → 400; chỉ có lô huỷ → 200; request Closed, không có lô → 200.
- [ ] AC-W1-08 Xem trước và áp dụng phân bổ có cảnh báo `TermsNotReconfirmed` đúng cặp. Áp dụng không cần cờ xác nhận.
- [ ] AC-W1-09 Tạo lô khi cam kết đang chờ → 409. Sửa lô tăng số lượng khi đang chờ → 409. Sửa lô giảm số lượng → 200.
- [ ] AC-W1-10 Tạo lô thiếu `harvestRecordId` → 400 `DeliveryLot.Field.Required`. Lô cũ không có bản ghi thu hoạch vẫn sửa được.
- [ ] AC-W1-11 Mặt hàng đơn vị "thùng" → 400 `HarvestUnitMismatch`. Thu hoạch nhập 1 tấn, mặt hàng theo kg → giao được tới 1.000 kg.
- [ ] AC-W1-12 Thu hoạch 1.000 kg, đã giao 600:
  - giao 400 → 201; giao 400,0001 → 400 `ExceedsHarvestRemaining`;
  - huỷ lô 600 → giao 1.000 được;
  - hai lô 700 ở hai hợp đồng gửi đồng thời → đúng một 201, một 400;
  - sửa lô không tính chính nó.
- [ ] AC-W1-13 Sửa thu hoạch xuống dưới lượng đã dùng → 409 `BelowDeliveredQuantity`.
  Danh sách thu hoạch trả `deliveredQuantityKg` không tính lô huỷ (lô 600 + lô huỷ 300 → 600).
- [ ] AC-W1-14 Thông báo `OutputContractAmended` đúng câu ở §6: không chứa lý do, không chứa mã hợp đồng.
- [ ] AC-W1-15 Request Closed, vườn có chỉ tiêu → tạo lô 201 (ghim C5).
- [ ] AC-W1-16 Migration:
  - dòng cũ có phiên bản 1;
  - cam kết hiệu lực có ảnh chụp điều khoản, cam kết đã rút là NULL;
  - CHECK từ chối phiên bản 0.
- [ ] AC-W1-17 Hợp đồng API và kiểm toàn bộ:
  - `openapi.json`, `API-CHANGELOG.md`, catalog và mapping lỗi cập nhật;
  - BE build 0 cảnh báo; `dotnet test` toàn bộ xanh, gồm ArchitectureTests;
  - FE đồng bộ API, mã lỗi mới có bản dịch.

## 11. Ngoài phạm vi (để các amendment sau)

- Giá hạ hạng trong GBR-131; lượng thực nhận khi đã cân trong GBR-133 → v0.7 (Đợt 2).
- Đóng đăng ký (GBR-140), vườn nhận/từ chối chỉ tiêu (GBR-141), xin điều chỉnh khi đã có lô (UC-090 Step 3.2 → UC-094) → v0.8 (Đợt 3).
- Hạn tự động cho việc xác nhận lại; nhắc qua JOB-06 → v0.8.
- Đổi điều khoản ở hợp đồng (UC-088) không tự lan sang thông báo nhu cầu. HTX tự cập nhật thông báo; FE Đợt 1 hiện lời nhắc sau khi sửa hợp đồng.
- Lô đang chờ kiểm định khi HTX đổi tiêu chuẩn: HTX kiểm theo tiêu chuẩn của mình, hệ thống không đổi gì.

## 12. Quyết định đã chốt

D1–D7 chốt cùng bộ CR (2026-12-15). F1–F6 dưới đây phát hiện khi đối chiếu code, chốt theo cột Đề xuất ngày 2026-12-16:

| # | Điểm | Đã chốt |
| --- | --- | --- |
| F1 | Thu hoạch luôn nhập theo KG/TA/TAN và đã quy về kg; "cùng đơn vị" (D7) sẽ chặn cả thu hoạch nhập theo tấn giao cho mặt hàng theo kg | **Quy đổi trong nhóm khối lượng KG/TA/TAN; chỉ chặn khi mặt hàng không dùng đơn vị khối lượng.** Sửa câu GBR-133 và MSG-101 trong SRS v1.2 cho khớp |
| F2 | UC-090 bước 2 cần hiện điều khoản cũ, nhưng hệ thống không lưu điều khoản theo phiên bản | **Lưu ảnh chụp tiêu chuẩn và giá đã đồng ý trên cam kết (2 cột NULL được)** thay vì thêm bảng phiên bản |
| F3 | UC-090 bước 3 cho đổi số lượng lúc xác nhận lại | **Trước hạn: như sửa. Sau hạn hoặc request Closed: chỉ giảm, và khi chưa có lô không huỷ** (giống quy tắc rút) |
| F4 | HTX đổi tiêu chuẩn rồi đóng thông báo nhu cầu: vườn kẹt, không xác nhận lại được và không giao được | **Cho xác nhận lại và rút cam kết đang chờ kể cả khi request Closed** |
| F5 | Lách D4: tạo lô nhỏ trước khi đổi điều khoản, sau đó sửa tăng số lượng | **Sửa lô tăng số lượng cũng bị chặn khi đang chờ xác nhận lại và cũng kiểm phần thu hoạch còn lại; lệnh sửa lô lấy khoá mùa vụ** |
| F6 | Thông báo sửa hợp đồng gửi chủ vườn đang chèn mã hợp đồng do HTX tự gõ | **Bỏ cả lý do và mã hợp đồng, thay bằng mã thông báo nhu cầu** |

## 13. Điều chỉnh so với plan Đợt 1 (kỹ thuật)

- Không thêm `HarvestConsumptionStore` khoá dòng `HarvestRecords`. Dùng khoá dòng `CropSeasons` sẵn có (§4); store chỉ đọc tổng đã dùng.
- Xác nhận lại ghi `ChangeHistory` với Action `Update`, không phải `"Reconfirm"` (CHECK của bảng không nhận).
- Thêm `awaitingReconfirmationQuantity` vào tổng hợp cam kết (UC-026 Step 3.2) và ảnh chụp điều khoản (F2) — plan Đợt 1 chưa có.
