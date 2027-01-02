# API-CHANGELOG

## 2027-01-02 · HTX, nhiều vườn, ranh giới và FE07

- Bổ sung GET /api/member-orchards/mine cho chủ vườn hiện tại; map và dashboard nhận OrchardId tường minh, kiểm ownership và giữ tương thích vườn đầu tiên đã lưu ranh giới cho consumer cũ.
- Từ chối ranh giới có diện tích chồng lấn, bao chứa hoặc bằng ranh giới vườn khác; cho phép chỉ chạm cạnh hoặc điểm.
- Bổ sung báo cáo chi tiết sai lệch quy trình và các projection dashboard/notification chỉ đọc trong phạm vi FE07. Giữ các thay đổi upstream đã bỏ hạng thu hoạch và hạng hợp đồng; không khôi phục trường Grade.
- SHA-256 của src/Api/openapi.json: 6BCED7911368A59504A2FDA339297E7BDB99DE656701D349DFC89178C824C0CC

## 2027-01-02 · Đổi hạn giao sau khi phát hành

- ➕ **ADDED** — `POST /api/supply-requests/{id}/changes` nhận thêm `deliveryDeadline` (tùy chọn) cho từng mặt hàng. Hạn mới được sớm hơn hoặc muộn hơn hạn cũ; không trước hôm nay (400 `SupplyRequestItem.DeliveryDeadlineInPast`), không trước hạn phản hồi (400 `SupplyRequestItem.ResponseDeadlineExceedsDelivery`), không sau hạn giao trong hợp đồng (400 `SupplyRequestItem.DeliveryDeadlineExceedsContract`). Vườn được báo hạn cũ và hạn mới, không phải xác nhận lại cam kết.

## 2027-01-01 · Ước tính sản lượng và năng lực cung ứng

- ➕ **ADDED** — `GET /api/crop-seasons/{id}/yield-history` cho chủ vườn: sản lượng các mùa đã đóng cùng khu và giống, trung bình, thời gian hái gợi ý.
- 💥 **BREAKING** — `PUT /api/crop-seasons/{id}/expected-yield` nhận `outlook` (`Less`, `Same`, `More`) và `previousYieldKg` thay cho `expectedYieldKg`.
- 💥 **BREAKING** — `GET /api/crop-seasons/{id}` bỏ `expectedYieldKg`, thêm `yieldOutlook`, `previousYieldKg`, `expectedYieldLowKg`, `expectedYieldHighKg`.
- 💥 **BREAKING** — `GET /api/supply-capacity` bỏ `from`, `to`, nhận `deliverBy`; phản hồi tính theo khoảng, cộng dồn theo tháng và đã trừ phần HTX hứa với người mua.

## 2027-01-01 · Số thập phân của số lượng

- 🔧 **CHANGED** — Số lượng của hợp đồng, thông báo nhu cầu, cam kết, phân bổ, yêu cầu bổ sung, lô giao và chuyến giao nhận tối đa 2 số thập phân với kg và tạ, 3 với tấn (trước đây 4). Vượt thì trả 400 với mã lỗi đang có của từng yêu cầu.

## 2027-01-01 · Tìm và lọc danh sách hợp đồng

- ➕ **ADDED** — `GET /api/output-contracts?searchTerm=&status=&signedFrom=&signedTo=&pageNumber=&pageSize=` cho Đại diện HTX, xếp ngày ký mới nhất trước. Trang tổng quan vẫn dùng API chỉ số cũ.

## 2026-12-31 · Bỏ hạng thu hoạch

- ➖ **REMOVED** — `GET`, `POST`, `PUT`, `DELETE /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades…` và `POST …/retire`.
- ➖ **REMOVED** — `gradeQuantities`, `gradedQuantityKg` của phiếu hái; `gradedQuantityKg`, `ungradedQuantityKg`, `grades` của kết quả mùa vụ; `gradeDistributions` của so sánh mùa; `summaryGrades` của báo cáo công bố; `grades` của chi tiết dashboard và của màn thao tác mùa vụ. Gửi `gradeQuantities` lên thì bị bỏ qua.
- 🔧 **CHANGED** — Phần bỏ đi lớn hơn tổng sản lượng trả 400 `HarvestRecord.ExceedsTotalHarvested`.

## 2026-12-31 · Bỏ hạng quả trong hợp đồng và lô giao

- ➖ **REMOVED** — Trường `grade` trong yêu cầu và phản hồi của hợp đồng, thông báo nhu cầu, chỉ tiêu, lô giao, chuyến giao người mua và bảng kê. Gửi lên thì bị bỏ qua.
- ➖ **REMOVED** — `GET /api/grade-suggestions`.

## 2026-12-29 · Xóa bản nháp và mã trùng

- ➕ **ADDED** — `DELETE /api/supply-requests/{id}?rowVersion=` xóa bản nháp, trả 204. Thông báo đã phát hành trả 400 `OrchardSupplyRequest.InvalidStatusTransition`, hãy đóng nó.
- 🔧 **CHANGED** — Trùng mã trả 409 `OrchardSupplyRequest.CodeAlreadyExists` hoặc `DeliveryLot.CodeAlreadyExists` thay cho `Common.UniqueConstraintViolation`.
- 🔧 **CHANGED** — Giá mua của xã viên phải lớn hơn 0.

## 2026-12-29 · Đơn vị và ngày của hợp đồng đầu ra

- 🔧 **CHANGED** — Mặt hàng mới của hợp đồng, hoặc mặt hàng đổi đơn vị, chỉ nhận kg, tạ hoặc tấn: 400 `OutputContract.Items.UnitNotMass`.
- 🔧 **CHANGED** — Tạo và sửa hợp đồng trả 400 `OutputContract.SigningDate.InFuture`, `OutputContract.DeliveryDeadline.ExceedsExpiry`, `ContractItem.ScheduleDeadlineInPast`. Khi sửa, chỉ ngày thay đổi mới bị kiểm tra.
- 🔧 **CHANGED** — Hoàn thành hợp đồng trả 400 `OutputContract.HandoverDate.BeforeSigning`.
- 🔧 **CHANGED** — Hạn giao của thông báo nhu cầu không được sau hạn giao của mặt hàng trong hợp đồng: 400 `SupplyRequestItem.DeliveryDeadlineExceedsContract`. Hạn giao của yêu cầu bổ sung không được sau ngày hết hạn hợp đồng: 400 `SupplementaryRequest.DeliveryDeadline.ExceedsExpiry`.
- 🔧 **CHANGED** — Ghi hoặc sửa lô với ngày giao sau hôm nay trả 400 `DeliveryLot.DeliveryDate.InFuture`.

## 2026-12-29 · Yêu cầu giảm cam kết kết thúc cùng hợp đồng

- ➕ **ADDED** — `status` của yêu cầu giảm cam kết có thêm giá trị `Cancelled`: hợp đồng kết thúc hoặc vườn rút cam kết trước khi HTX quyết định.

## 2026-12-29 · Cân nhận không vượt phiếu hái

- 🔧 **CHANGED** — `POST /api/delivery-lots/{id}/receipt` và `/receipt-corrections` trả 400 `DeliveryLot.ExceedsHarvestRemaining` khi số cân lớn hơn phần còn lại của phiếu hái. Vườn sửa phiếu hái trước rồi HTX cân lại.

## 2026-12-29 · Phân bổ vượt hợp đồng và vườn đã ngừng hoạt động

- ➕ **ADDED** — `PUT /api/output-contracts/{id}/allocations` nhận thêm `confirmAboveTarget` (tùy chọn). Xem trước trả cảnh báo mới `ContractAllocation.AboveTarget` khi tổng phân bổ của một mặt hàng vượt số lượng hợp đồng cộng dung sai.
- 🔧 **CHANGED** — Có cảnh báo `AboveTarget` mà không gửi `confirmAboveTarget = true` thì trả 409 `ContractAllocation.ConfirmationRequired`.
- ➕ **ADDED** — 409 `MemberOrchard.NotAvailableForSupply` khi tăng phân bổ hoặc gửi yêu cầu bổ sung cho vườn đã ngừng hoạt động hoặc có tài khoản chủ vườn đã bị khóa. Giảm phân bổ của vườn đó vẫn được.

## 2026-12-24 · Season operations safety

GET operations adds trace[].phiStatus (PhiAssessmentStatus) independently of held. Only eligible
external sources are selectable. History keeps the original outcome and adds certificateStatus
and currentMayClaim. Use currentMayClaim for current eligibility, never a historical receipt.
POST move checks the full source and destination lineage. Ambiguous duplicate certificate evidence
and stale positive assessments return 409 SeasonOperation.Conflict. No new request fields.

## 2026-12-23 · Season operations

GET and POST /api/crop-seasons/{cropSeasonId}/operations. The workspace is role-specific. POST requires a requestId, kind and evidence reference. Use the current revision for transition requests. Repeated identical requests return the original receipt. Conflicting evidence or a stale snapshot returns 409. Owner-only revenue is excluded from cooperative history.
Operation reconcile requires an open legacy alert without a delivery list, its parentId and a reference. The verifier cannot reconstruct the list. Investigate every linked delivery before independent release. Cooperative responses omit harvest details and grade lists.
Role violations return 403. The workspace includes trace balances, investigation status, obligations and coverage.
Optional dates, handlerId, severity, groupCode, clauses and sourceId bind transition dates, findings and verified sources.
A recall uses the affected branch quantity. A lot alert requires an investigation before independent release.

## 2026-12-23 · VietGAP #99 D-03

GET và POST `/api/crop-seasons/{cropSeasonId}/delivery-holds` đọc và quyết định giữ theo vụ. HTX đặt với requestId, assignedVerifierId và reason. Chỉ người được phân công khác người đặt được gỡ bằng requestId và releaseReference. Gửi lại cùng quyết định không nhân đôi audit. Chủ chỉ đọc vụ của mình. Không tìm thấy hoặc ngoài phạm vi trả 404. Xung đột nội dung trả 409. PhiAssessmentResponse thêm hasActiveSafetyHold. Còn lệnh giữ chặn giao và nhận lượng dương với 409 DeliveryHold.Active khi PHI đạt. Lỗi PHI tiếp tục ưu tiên.

## 2026-12-23 · VietGAP #99 D-01

Thêm GET `/api/variety-lifecycles/write-mode?varietyId={uuid}` cho HTX, trả `orchardScopesEnabled` và `legacyPublicationLocked`. POST/PUT quy trình nhận thêm `expectedOrchardScopesEnabled` tùy chọn, trả 409 ScopeConflict khi chế độ đã đổi. Đồng bộ client trước khi bật 1B.

## 2026-12-23 · VietGAP #99 D-09

POST `/api/crop-seasons/{id}/care-plan/adjustments` dùng hôm nay giờ VN khi thiếu hoặc null `effectiveDate`. Ngày gửi lên được tôn trọng. Ngày tương lai hợp lệ tạo Pending chờ JOB-04, ngoài vụ trả 400. Giữ duyệt ngoại lệ, Pending cũ và cập nhật cùng ngày sau Applied với rowVersion mới.

> Nhật ký thay đổi hợp đồng API. Đây là kênh liên lạc giữa repo BE và repo FE —
> hai repo không có commit chung nào, nên **file này là nơi duy nhất** để bên kia biết có gì đổi.
>
> **Quy tắc:** mọi thay đổi làm `openapi.json` khác đi đều phải ghi vào đây, trong cùng commit.
>
> Đánh dấu:
> - 💥 **BREAKING** — FE sẽ hỏng nếu không sửa. Phải báo ngay.
> - ➕ **ADDED** — thêm mới, FE không hỏng.
> - 🔧 **CHANGED** — đổi nhưng tương thích ngược.

---

## 2026-12-23 · VietGAP VG-01 / 1B

- OpenAPI sinh từ backend có SHA-256 `9381BC04837F6EA1027C356851B22CA691ADB7F7327AE265309EDC0C89E93FD2` và 303 thao tác.
- ➕ **ADDED** — `POST /api/variety-lifecycles/preview` cho đại diện HTX. Trả tác động theo vườn, phiên bản trước và dự kiến, số vụ hoạt động, xung đột và `impactToken` khi chế độ phạm vi 1B được bật.
- ➕ **ADDED** — `POST` và `PUT` quy trình nhận `effectiveTo`, `reviewOn`, `excludedOrchardIds` và `impactToken`. DTO đọc bổ sung hạn, nguồn phiên bản và xác nhận, quyền sửa và danh sách phạm vi phù hợp với vai trò.
- 💥 **BREAKING** — Khi bật `VietGap:UseOrchardScopes`, lệnh phát hành cần preview khớp dữ liệu hiện tại; thiếu hoặc cũ trả 409 `VarietyLifecycle.ImpactChanged`. Lưu sửa phiên bản đã phát hành với `publishImmediately=false` tạo bản nháp riêng. Đọc current và chọn áp mới theo quyền từng vườn và ngày Việt Nam. Sau khi đã ghi phạm vi phân kỳ, giữ chế độ đọc theo grant khi xử lý rollback.
- Migration Expand bổ sung schema. Chỉ bật chế độ 1B sau khi BE/FE đã đồng bộ và dữ liệu phạm vi được đối soát. Chưa có thao tác chuyển dữ liệu production trong Session 3.

## 2026-12-21 · VietGAP VG-01 / 1A

- OpenAPI sinh từ backend HQSCare hiện tại có SHA-256 `5137AA4E776551AE5E2130CF509D84B621509914AF36DCF12150D32C63F9E6A8`. Giữ 302 thao tác.
- **ADDED** `GET /api/variety-lifecycles` và `GET /api/variety-lifecycles/{id}/versions` nhận query UUID tùy chọn `orchardId`. Summary và detail thêm boolean `canSelectForNewSeason`.
- **BREAKING** Quy trình hiện hành xét ngày Việt Nam và phạm vi vườn. `isCurrent` trong detail và versions phản ánh kết quả theo ngữ cảnh. Detail vẫn cho đọc bản ghim của vườn, và có thể hiện bản đã giao trước ngày hiệu lực.
- **BREAKING** Nhánh 409 bổ sung `CropSeason.ProtocolNotEffective` và `VarietyLifecycle.ScopeConflict` theo thao tác. Áp kế hoạch kiểm lại cây hoạt động theo mã 400 `CropSeason.NoActivePlantsInZone`. Xác nhận dùng `memberOrchardId` như trước và cần bản giao có căn cứ.
- **BREAKING** Mở vụ, đổi thiết lập và xác nhận quy trình trả 404 `VarietyLifecycle.NotFound` khi quy trình nằm ngoài quyền xem của vườn. Các mã 409 hiện có tiếp tục áp dụng khi chủ vườn được xem nhưng quy trình không đủ điều kiện cho thao tác.
- Không có thay đổi schema cơ sở dữ liệu.
## 2026-12-21 · Ảnh công việc và đồng bộ API với web

- Hợp đồng BE tại [src/Api/openapi.json](src/Api/openapi.json) có SHA-256 `4639D0C49BEF6E8F12EDEF7D1F711D3234DA3AC9448100181156D8ED6A02376D`. Bản FE tương thích có SHA-256 `05BDE79BE4F47F0E85B5A5F8C4CCE192F1183F17ECE0A02CE440D40E593C8411`. Tổng cộng 302 thao tác.
- **CHANGED** Development đo định kỳ kho ảnh cục bộ. Azure tiếp tục lấy số đo có thời gian thực từ Monitor. Khi có quyền ghi độc quyền, hệ thống chỉ khởi tạo sổ thiếu từ số đo mới cho kho trống và khi không có dữ liệu tệp, giữ chỗ hay sổ nhập trước đó. Giữ mã 503 `Storage.CapacityUnknownOrExceeded` khi không thể xác nhận dung lượng hoặc vượt ngưỡng.
- **ADDED** Chủ vườn đọc nhật ký tiến độ và sự cố qua `GET /api/care-tasks/{id}/progress-updates`. Chủ xem được ảnh có bằng chứng liên kết với báo cáo. Với công việc thuê thợ, chủ tải ảnh hoặc nộp thay nhận 403 `CareTask.OnlyWorkerCanReportCompletion`.
- **CHANGED** Nhận việc và vào lại bảo vệ người đã nhận phiếu bằng 409 `WorkerPortal.TaskAlreadyAssigned`. Yêu cầu làm lại trả 503 `WorkerPortal.ProjectionUnavailable` và hoàn tác nếu không cập nhật được lịch sử. Người cũ vào lại qua lời mời mới có chủ vườn phê duyệt.
- **CHANGED** Ngày thực hiện chăm sóc gắn lịch phải nằm trong cả hai biên đã duyệt. Lỗi 400 dùng `CareTask.ExecutionDateOutsideDueWindow` và `CareTask.PastExecutionDateNotAllowed`. Chủ vườn có thể điều chỉnh nhiều lần trong ngày. Ngày hiệu lực tính tự động.
- **ADDED** Đọc nhóm vật tư qua `GET /api/input-products/categories`. Hỗ trợ liên kết nhiều đơn vị theo vật tư, mặc định mua, hệ số quy đổi và quy cách chốt khi công bố đợt mua. Dữ liệu cũ giữ quy tắc cũ.
- **ADDED** Cập nhật, kết thúc, hủy mùa vụ và đổi tên với kiểm tra phiên bản. Hỗ trợ đính chính chi phí, kiểm tra, bất thường, giá nhập và yêu cầu bổ sung. Bổ sung lịch sử đính chính, quản lý bản nháp quy trình và đợt mua, đóng hoặc hủy đợt, xóa thông báo cá nhân. Các thay đổi lược đồ bổ sung cột và quan hệ, giữ dữ liệu hiện có.

## [Chưa phát hành]

### FE-02 đợt 4 · Chuyến giao cho bên mua, bảng kê thanh toán, năng lực cung ứng, giao theo đợt

Theo `.sdd/specs/feat-contract-fulfillment-api/AMENDMENT-v0.9.md`. Bản 331 operations (thêm 17).

- 💥 **BREAKING** — `POST /api/output-contracts/{id}/complete` và `/close-short`: bỏ `buyerDeliveries`. Số giao cho bên mua lấy từ các chuyến giao. Hoàn thành khi mọi mặt hàng có lượng xuất ròng (đã xuất − bị trả) ≥ yêu cầu × (1 − dung sai) và không còn lô chờ; chưa đủ → 400 `OutputContract.ContractCompletionConditionsNotMet`. Bỏ các mã `OutputContract.BuyerDeliveryExceedsAcceptedQuantity`, `OutputContract.BuyerDeliveriesMismatch`, `OutputContract.BuyerDeliveries.Required`, `OutputContract.BuyerDeliveries.InvalidValue`.
- 💥 **BREAKING** — Hoàn thành hợp đồng đóng mọi thông báo nhu cầu, yêu cầu bổ sung còn mở và báo cho vườn, giống đóng thiếu.
- 💥 **BREAKING** — `POST/PUT /api/orchards/{orchardId}/output-commitments…` (gửi, tăng số lượng, xác nhận lại): vượt sản lượng dự kiến còn lại → 409 `OutputCommitment.AboveExpectedYield`; gửi lại với `confirmAboveExpectedYield: true`. Vườn chưa khai sản lượng thì không hỏi.
- 💥 **BREAKING** — `POST /api/orchards/{orchardId}/supplementary-requests/{id}/response`: body thêm `rowVersion` bắt buộc, lấy từ `GET /api/supplementary-requests`. HTX đã sửa yêu cầu sau khi vườn đọc → 409 `Common.ConcurrencyConflict`.
- ➕ **ADDED** — `GET /api/output-contracts/{id}/allocations` (`OfferResponses_GetContractAllocations`, Đại diện HTX) trả từng chỉ tiêu theo dòng thông báo nhu cầu và vườn: `allocatedQuantity`, `acceptedQuantity`, `responseStatus`, `responseDeadline`, `responseExpired`, `declineReason`, `deliveredQuantity`. Có cả chỉ tiêu của vườn không có cam kết.
- ➕ **ADDED** — `POST /api/output-contracts/{id}/attachments/{attachmentId}/removal` (`OutputContracts_RemoveAttachment`, Đại diện HTX) body `{ reason, replacementUploadId?, replacementUploadRowVersion? }`, trả 204: gỡ tệp tải nhầm và có thể thay bằng tệp đúng (tải lên trước với cùng `purpose`). Chỉ khi hợp đồng đang mở. Lỗi: 400 `Attachment.RemovalNotAllowed` (biên bản bàn giao, chứng từ trả tiền); 409 `Attachment.AlreadyRemoved`. `AttachmentMetadataResponse` thêm `removedAt`, `removedByName`, `removalReason`; `ShipmentDocumentResponse` thêm `removedAt`, `removalReason`; `ContractAmendmentResponse` thêm `appendixRemoved`. Migration `AddContractDocumentRemoval`: 1 bảng mới.
- ➕ **ADDED** — Chuyến giao (Đại diện HTX): `GET …/{id}/shipment-proposal`, `GET …/{id}/shipments`, `POST …/{id}/shipments` body `{ shipmentCode, shipmentDate, note?, lines: [{ deliveryLotId, quantity }], uploadIds, uploadRowVersions, confirmAboveTolerance }`. Lỗi: 400 `BuyerShipment.LinesInvalid`, `.ExceedsUnshipped`, `.DateInvalid`; 409 `.CodeAlreadyExists`, `.AboveTolerance`.
- ➕ **ADDED** — `POST …/{id}/shipments/{shipmentId}/returns` body `{ returnDate, reasonGroup: "Quality" | "PesticideResidue" | "WrongSpecification" | "Other", note?, lines: [{ shipmentLineId, quantity }] }`. Được ghi đến 30 ngày sau khi hợp đồng kết thúc (400 `BuyerShipment.ReturnPeriodEnded`); vượt phần còn lại của dòng → 400 `BuyerShipment.ReturnExceedsShipped`.
- ➕ **ADDED** — Bảng kê thanh toán (Đại diện HTX): `GET …/{id}/settlement-statements`, `POST …/prepare` (204), `PUT …/{statementId}` (bỏ dòng vật tư, thêm khoản trừ), `POST …/issue`, `POST …/{statementId}/cancel`, `POST …/{statementId}/payment`. Mã lỗi `SettlementStatement.*`.
- ➕ **ADDED** — Bảng kê thanh toán (Chủ vườn): `GET /api/orchards/{orchardId}/settlement-statements`, `POST /api/orchards/{orchardId}/settlement-statements/{id}/response` body `{ rowVersion, action: "Confirm" | "Dispute", reason? }`.
- ➕ **ADDED** — `GET /api/supply-capacity?fruitTypeId&varietyId&from&to` (Đại diện HTX, tối đa 24 tháng, đơn vị kg). `PUT /api/crop-seasons/{id}/expected-yield` (Chủ vườn) body `{ expectedYieldKg, harvestFrom, harvestTo, rowVersion }`, cả ba giá trị hoặc bỏ trống cả ba. `CropSeasonDetailResponse` thêm `expectedYieldKg`, `expectedHarvestFrom`, `expectedHarvestTo`.
- ➕ **ADDED** — `PUT …/{id}/items/{itemId}/delivery-schedule` body `{ rowVersion, tranches: [{ quantity, deadline }] }`; danh sách rỗng là bỏ lịch. Lỗi: 400 `ContractItem.ScheduleQuantityMismatch`, `.ScheduleDeadlineInvalid`; 409 `ContractItem.TrancheLocked`.
- ➕ **ADDED** — Hợp đồng: `penaltyTerms`, `items[].tolerancePercent` (0–20), `items[].deliveryTranches[]`. Thông báo nhu cầu: `items[].serviceFeePerUnit`; tăng phí sau khi phát hành làm tăng `termsVersion`; sai → 400 `SupplyRequestItem.ServiceFeeInvalid`. Cam kết: `acceptedServiceFeePerUnit`.
- ➕ **ADDED** — `PUT /api/supply-requests/{id}` nhận `removedItemIds` để xóa dòng của bản nháp; dòng không gửi vẫn giữ nguyên.
- ➕ **ADDED** — `OrchardAllocationResponse`: `memberPurchasePrice`, `downgradedMemberPrice`, `serviceFeePerUnit`. Tổng hợp và đóng góp: `totalReceived`, `totalShrinkage`, `totalShipped`, `totalReturned`. Tổng hợp cam kết: `participatingOrchards`.
- 🔧 **CHANGED** — Xin điều chỉnh cam kết và phân bổ dùng được khi thông báo nhu cầu đã đóng. Từ chối yêu cầu bổ sung thì yêu cầu chuyển `Closed`; HTX sửa yêu cầu thì vườn phải trả lời lại. Điều khoản đổi mà chưa giao lô nào thì vườn được rút cam kết dù đã nhận chỉ tiêu, và chỉ tiêu về 0.
- 🔧 **CHANGED** — `PUT /api/output-contracts/{id}/allocations`: gửi lại đúng số lượng của chỉ tiêu đã quá hạn trả lời thì vườn được hỏi lại, thêm 2 ngày (thông báo `AllocationOffered`).
- 🔧 **CHANGED** — Sửa hoặc đóng yêu cầu bổ sung thì vườn nhận thông báo `SupplementaryChanged`, `SupplementaryClosed`.
- 🔧 **CHANGED** — `POST …/{id}/shipments`: `shipmentDate` trước ngày lô về đến HTX → 400 `BuyerShipment.DateInvalid`. `shipment-proposal` trả thêm `lines[].arrivedOn`.
- 🔧 **CHANGED** — `POST /api/delivery-lots/{id}/inspection-corrections`: hạ lượng đạt dưới lượng đã xuất → 409 `DeliveryLot.AcceptedBelowShipped`.
- 🔧 **CHANGED** — `POST /api/contract-document-uploads` nhận thêm `purpose` `BuyerShipment` và `SettlementPayment` (cần `targetContractId`; `SettlementPayment` dùng cho hợp đồng đã kết thúc).
- 🔧 **CHANGED** — Migration `AddBuyerShipmentAndMemberSettlement`: 8 bảng mới, cột mới có giá trị mặc định 0 hoặc NULL; yêu cầu bổ sung đã từ chối chuyển `Closed`. JOB-06 nhắc thêm: xác nhận lại điều khoản, bảng kê chờ xác nhận (mỗi loại tối đa 3 lần), đợt giao quá hạn.

### FE-02 đợt 3 · Đóng đăng ký, xác nhận chỉ tiêu và xin điều chỉnh cam kết

Theo `.sdd/specs/feat-contract-fulfillment-api/AMENDMENT-v0.8.md`. Bản 292 operations (thêm 7 `OfferResponses_*`).

- 💥 **BREAKING** — `POST/PUT /api/output-contracts/{id}/allocations[/preview]`: mặt hàng có thay đổi phân bổ mà nhu cầu chưa đóng đăng ký và còn hạn phản hồi → 400 `ContractAllocation.RegistrationOpen`. Phải gọi đóng đăng ký trước.
- 💥 **BREAKING** — Phân bổ mới hoặc tăng phân bổ không còn có hiệu lực ngay: `responseStatus` = `Pending`, hạn trả lời 2 ngày. Lô giao chỉ tính phần `acceptedQuantity`; vườn có phân bổ nhưng chưa nhận → `POST /api/orchards/{orchardId}/delivery-lots` trả 409 `DeliveryLot.AllocationNotAccepted`. Giảm phân bổ trong phần đã nhận có hiệu lực ngay.
- 💥 **BREAKING** — Yêu cầu bổ sung mới chờ chủ vườn nhận (2 ngày); giao lô theo yêu cầu chưa nhận → 409 `DeliveryLot.SupplementaryNotAccepted`. Yêu cầu bị từ chối trả lại số lượng ngay.
- 💥 **BREAKING** — Sau khi đóng đăng ký: gửi cam kết mới → 409 `OutputCommitment.RegistrationClosed`; sửa số lượng/rút cam kết → 409 `OutputCommitment.RegistrationClosed` (trừ rút khi đang chờ xác nhận lại điều khoản). Khi đã nhận chỉ tiêu > 0 → 409 `OutputCommitment.AllocationAccepted`; dùng xin điều chỉnh.
- ➕ **ADDED** — `POST /api/supply-requests/{id}/close-registration` (`OfferResponses_CloseRegistration`, Đại diện HTX). Body `{ rowVersion }`. 409 `OrchardSupplyRequest.RegistrationAlreadyClosed`. `SupplyRequestDetailDto`/`SupplyRequestMutationDto` thêm `registrationClosedAt`.
- ➕ **ADDED** — `GET /api/orchards/{orchardId}/allocations?responseStatus=` (`OfferResponses_GetOrchardAllocations`, Chủ vườn) trả `OrchardAllocationDto[]` (số phân bổ, số đã nhận, trạng thái, hạn, lý do từ chối, cam kết, số đang xin điều chỉnh, `rowVersion`).
- ➕ **ADDED** — `POST /api/orchards/{orchardId}/allocations/{id}/response` (`OfferResponses_RespondToAllocation`). Body `{ action: "Accept" | "Decline", reason?, rowVersion }`; `Decline` cần `reason` (400 `ContractAllocation.DeclineReasonRequired`), quá hạn → 400 `ContractAllocation.ResponsePeriodEnded`, không chờ → 409 `ContractAllocation.ResponseNotPending`. Trả `OfferResponseResultDto`.
- ➕ **ADDED** — `POST /api/orchards/{orchardId}/supplementary-requests/{id}/response` (`OfferResponses_RespondToSupplementary`). Body `{ action, reason? }` (bảng yêu cầu bổ sung không có `rowVersion`). Lỗi như trên. `SupplementaryRequestDetailDto` thêm `responseStatus`, `responseDeadline`, `declineReason`.
- ➕ **ADDED** — `POST /api/orchards/{orchardId}/output-commitments/{id}/adjustment-requests` (`OfferResponses_RequestAdjustment`). Body `{ requestedQuantity, reason, rowVersion }`; chỉ được giảm, không thấp hơn lượng đã giao (400 `CommitmentAdjustment.BelowDelivered`), mỗi cam kết một yêu cầu chờ (409 `CommitmentAdjustment.PendingExists`), cần chỉ tiêu đã nhận (409 `CommitmentAdjustment.NoAcceptedAllocation`).
- ➕ **ADDED** — `GET /api/output-contracts/{id}/adjustment-requests` (`OfferResponses_GetAdjustments`, Đại diện HTX) và `POST /api/commitment-adjustments/{id}/decision` (`OfferResponses_DecideAdjustment`) body `{ decision: "Approve" | "Reject", note?, rowVersion }`; `Reject` cần `note`. Duyệt hạ cam kết và hạ phân bổ/phần đã nhận về số mới.
- ➕ **ADDED** — `ContractFulfillmentContributionDto` thêm `acceptedAllocation`, `allocationResponseStatus`, `allocationResponseDeadline`, `allocationDeclineReason`.
- 🔧 **CHANGED** — Migration `AddAllocationResponseAndAdjustment`: phân bổ và yêu cầu bổ sung cũ coi như đã nhận (`acceptedQuantity` = `allocatedQuantity`). JOB-06 chạy 07:00 giờ VN: nhắc trả lời (tối đa 3 lần), nhắc cam kết trước hạn 1 ngày, nhắc giao trước hạn 2 ngày, báo HTX mặt hàng quá hạn.

### FE-02 đợt 2 · Tiếp nhận, cân lô và phân loại hàng không đạt

Theo `.sdd/specs/feat-contract-fulfillment-api/AMENDMENT-v0.7.md`. Bản 285 operations (thêm `DeliveryLots_Receive`, `DeliveryLots_CorrectReceipt`, `DeliveryLots_RespondToReceipt`, `GradeSuggestions_Get`).

- 💥 **BREAKING** — `DeliveryLotStatus` thêm `Received` (4) giữa `Delivered` và `Inspected`. `POST /api/delivery-lots/{id}/inspect` chỉ nhận lô `Received`; lô `Delivered` trả 400 `DeliveryLot.InvalidStatusForInspection`. Tổng nhận + loại phải bằng `receivedQuantity` (lô kiểm định trước đợt 2 vẫn so với `deliveredQuantity`). Sửa và huỷ lô vẫn chỉ được khi `Delivered`; lô đã tiếp nhận trả 409 `DeliveryLot.NotEditable`.
- ➕ **ADDED** — `POST /api/delivery-lots/{id}/receipt` (`DeliveryLots_Receive`, Đại diện HTX). Body `{ rowVersion, receivedQuantity, weighingNote? }`, HTTP 200 trả `DeliveryLotMutationDto`. Lệch giữa khai và cân lớn hơn 5% số khai thì bắt buộc `weighingNote` (đúng 5% không cần). Lỗi: 400 `DeliveryLot.ReceivedQuantityInvalid`, `DeliveryLot.WeighingNoteRequired`, `DeliveryLot.ReceiptTextTooLong`; 404 `DeliveryLot.NotFound`; 409 `DeliveryLot.NotDelivered`, `OutputContract.ContractNotOpen`/`ContractAlreadyCompleted`, `Common.ConcurrencyConflict`. Chủ vườn nhận thông báo `DeliveryLotReceived` (không chứa ghi chú cân).
- ➕ **ADDED** — `POST /api/delivery-lots/{id}/receipt-corrections` (`DeliveryLots_CorrectReceipt`, Đại diện HTX). Body `{ rowVersion, reason, receivedQuantity, weighingNote? }`; không đổi gì → 400 `DeliveryLot.NoChanges`, lô không ở `Received` → 409 `DeliveryLot.NotReceived`. Sửa cân xoá phản hồi cũ của chủ vườn và gửi lại `DeliveryLotReceived`.
- ➕ **ADDED** — `POST /api/delivery-lots/{id}/receipt-response` (`DeliveryLots_RespondToReceipt`, Chủ vườn của lô). Body `{ rowVersion, action: "Acknowledge" | "Dispute", reason? }`; `Dispute` bắt buộc `reason` (400 `DeliveryLot.ReceiptDisputeReasonRequired`). Không bắt buộc trước khi kiểm định. Khiếu nại báo cho đại diện HTX.
- ➕ **ADDED** — `inspect` và `inspection-corrections` nhận thêm `downgradedQuantity`, `returnedQuantity`, `destroyedQuantity`, `destructionReason`. Khi `rejectedQuantity` > 0, ba phần phải cộng đúng bằng số loại (400 `DeliveryLot.RejectionDispositionRequired`); phần huỷ > 0 cần `destructionReason` (400 `DeliveryLot.DestructionReasonRequired`); phần mua giá dưới chuẩn > 0 cần mặt hàng có `downgradedMemberPrice` (400 `DeliveryLot.DowngradedPriceMissing`). Bỏ `grade` thì phần đạt lấy hạng của mặt hàng hợp đồng.
- ➕ **ADDED** — `DeliveryLotDetailDto` thêm `receivedQuantity`, `receivedAt`, `weighingNote`, `shrinkage` (= khai − cân), `receiptAcknowledgedAt`, `receiptDisputeReason`, `receiptDisputedAt`, `downgradedQuantity`, `returnedQuantity`, `destroyedQuantity`, `destructionReason`. Lượng tính cho hợp đồng/phân bổ: `Delivered` = khai, `Received` = cân, `Inspected` = đạt; lô `Received` tính vào phần chờ kiểm định. Phần thu hoạch đã dùng tính theo `receivedQuantity` nếu có.
- ➕ **ADDED** — Giá mua hàng dưới chuẩn: tạo/sửa nháp nhận `items[].downgradedMemberPrice` (tùy chọn, > 0, tối đa 2 chữ số thập phân, thấp hơn giá thu mua; sai → 400 `OrchardSupplyRequest.Items.InvalidValue`). `POST /api/supply-requests/{id}/changes` nhận `items[].downgradedMemberPrice`; không thấp hơn giá thu mua → 400 `SupplyRequestItem.DowngradedPriceInvalid`. Đổi giá này không tăng `termsVersion`. `SupplyRequestItemDto.downgradedMemberPrice` có ở mọi phản hồi.
- ➕ **ADDED** — `GET /api/grade-suggestions?varietyId=` (`GradeSuggestions_Get`, Đại diện HTX) trả mảng tên hạng đang dùng của giống (gộp các vườn, theo thứ tự hạng). Giống không tồn tại → 404 `Variety.NotFound`.
- 🔧 **CHANGED** — Migration `AddDeliveryLotReceiptAndDisposition`: lô đã kiểm định có `receivedQuantity` = `deliveredQuantity`, `receivedAt`/`receivedBy` = lúc/người kiểm định; phần phân loại để trống.

### FE-02 đợt 1 · Phiên bản điều khoản và xác nhận lại cam kết

Theo `.sdd/specs/feat-contract-fulfillment-api/AMENDMENT-v0.6.md`. Bản 281 operations (thêm `Commitments_Reconfirm`).

- 🔧 **CHANGED** — `POST /api/supply-requests/{id}/changes` không còn trả 409 `SupplyRequestItem.HasActiveCommitments`: giảm số lượng cần, đổi tiêu chuẩn và đổi giá đều được khi đã có cam kết. Đổi tiêu chuẩn hoặc hạ giá thu mua (cả giá cũ và mới có giá trị) làm `termsVersion` của mặt hàng tăng 1. Khi đó thông báo `SupplyRequestChanged` có câu yêu cầu xác nhận lại và mặt hàng ghi `(reconfirm)`.
- ➕ **ADDED** — `SupplyRequestItemDto.termsVersion` (int, bắt đầu từ 1) ở mọi phản hồi thông báo nhu cầu.
- ➕ **ADDED** — `POST /api/orchards/{orchardId}/output-commitments` nhận `items[].termsVersion` và `PUT /api/orchards/{orchardId}/output-commitments/{id}` nhận `termsVersion` (tùy chọn, ≥ 1; sai → 400 `OutputCommitment.Items.InvalidValue` / `OutputCommitment.Update.InvalidValue`). Khác phiên bản hiện tại → 409 `OutputCommitment.TermsChanged`, không ghi gì. Gửi/sửa thành công nghĩa là đồng ý điều khoản hiện tại.
- ➕ **ADDED** — `POST /api/orchards/{orchardId}/output-commitments/{id}/reconfirm` (`Commitments_Reconfirm`, Chủ vườn). Body `{ termsVersion, quantity?, rowVersion }`, HTTP 200 trả `CommitmentMutationDto`. Lỗi: 404 `OutputCommitment.NotFound`; 409 `OutputContract.ContractNotOpen`/`ContractAlreadyCompleted`; 400 `OutputCommitment.SupplyRequestClosed` khi request đã đóng mà cam kết không chờ xác nhận lại, hoặc khi tăng số lượng sau khi đóng; 409 `Common.ConcurrencyConflict`; 400 `OutputCommitment.AlreadyWithdrawn`; 409 `OutputCommitment.TermsChanged`; 409 `OutputCommitment.NoReconfirmationNeeded`; 400 `OutputCommitment.ResponseDeadlineExpired` khi quá hạn mà tăng số lượng hoặc đã có lô.
- 🔧 **CHANGED** — `POST …/output-commitments/{id}/withdraw`: cam kết đang chờ xác nhận lại rút được cả khi quá hạn phản hồi hoặc request đã đóng, nếu vườn chưa có lô không huỷ cho mặt hàng.
- ➕ **ADDED** — `CommitmentMutationDto.acceptedTermsVersion`; `OutputCommitmentDetailDto.acceptedTermsVersion`, `currentTermsVersion`, `needsReconfirmation`, `acceptedQualityCriteria?`, `acceptedMemberPurchasePrice?`; `OrchardCommitmentDetailDto.acceptedTermsVersion`, `needsReconfirmation`; `ContractCommitmentItemSummaryDto.awaitingReconfirmationQuantity`.
- ➕ **ADDED** — Xem trước và áp dụng phân bổ trả thêm cảnh báo `ContractAllocation.TermsNotReconfirmed` (`contractItemId`, `supplyRequestItemId`, `memberOrchardId`) cho mỗi cặp có chỉ tiêu > 0 mà cam kết đang chờ xác nhận lại. Chỉ là cảnh báo, áp dụng không cần cờ xác nhận.
- 🔧 **CHANGED** — `POST /api/orchards/{orchardId}/delivery-lots` bắt buộc `harvestRecordId` (thiếu → 400 `DeliveryLot.Field.Required`). Lô cũ không có bản ghi thu hoạch vẫn sửa, huỷ được như trước.
- ➕ **ADDED** — Tạo lô: 409 `DeliveryLot.TermsReconfirmationRequired` khi cam kết của vườn cho mặt hàng đang chờ xác nhận lại; 400 `DeliveryLot.HarvestUnitMismatch` khi mặt hàng không có mã đơn vị `KG`, `TA` hoặc `TAN`; 400 `DeliveryLot.ExceedsHarvestRemaining` khi kg của các lô không huỷ cùng bản ghi thu hoạch (mọi hợp đồng) cộng lô này vượt tổng thu hoạch. Lô quy về kg theo đơn vị của mặt hàng (TA ×100, TAN ×1000).
- ➕ **ADDED** — `PUT /api/delivery-lots/{id}`: tăng số lượng khi cam kết đang chờ xác nhận lại → 409 `DeliveryLot.TermsReconfirmationRequired`; tăng vượt phần thu hoạch còn lại (không tính chính lô) → 400 `DeliveryLot.ExceedsHarvestRemaining`. Giảm số lượng, đổi ngày, đổi thông tin giao và huỷ lô vẫn được. Lệnh này nay khoá cùng dòng mùa vụ như tạo lô.
- ➕ **ADDED** — `PUT /api/crop-seasons/{cropSeasonId}/harvests/{harvestRecordId}`: tổng kg mới thấp hơn lượng các lô không huỷ đang dùng → 409 `HarvestRecord.BelowDeliveredQuantity`. `HarvestRecordDto` (danh sách và chi tiết) thêm `deliveredQuantityKg` và `remainingQuantityKg` (= max(`totalHarvestedQuantityKg` − `deliveredQuantityKg`, 0)).
- 🔧 **CHANGED** — Nội dung thông báo `OutputContractAmended` gửi chủ vườn: `The cooperative has amended an output contract: {n} item(s) you supply changed in supply request(s) {codes}. Check the supply request for the current terms.` Không còn mã hợp đồng và lý do; `{codes}` là mã các thông báo nhu cầu Published/Closed chứa mặt hàng bị đổi, sắp xếp, không trùng.

### FE-CROP-CATALOG-1214 · Danh mục cây trồng (2026-12-14)

- ➕ **ADDED** — `GET /api/crop-catalog/fruit-types` (`CropCatalog_GetFruitTypes`) phân trang loại theo `PageNumber` mặc định 1 và `PageSize` mặc định 12, kèm tổng số giống và chỉ báo tên giống khớp trên toàn nhóm.
- ➕ **ADDED** — `GET /api/crop-catalog/varieties` (`CropCatalog_GetVarieties`) tải lô theo `FruitTypeId`, mặc định 20 giống, cursor riêng theo nhóm và bộ lọc, `nextCursor: null` khi hết. Cursor sai, hết hạn hoặc khác nhóm/bộ lọc trả 400 `CropCatalog.Cursor.InvalidValue`. Quyền đọc dành cho đại diện HTX và chủ vườn.
- **Nguồn staging để FE chạy `api:sync`:** [OpenAPI chỉ thêm Danh mục cây trồng](C:/Users/hhhtt/Downloads/hqscare-navigator/artifacts/crop-catalog-1214/v2/fe/openapi.json), SHA-256 `F2B93FF6325E9929568C14C5202C1AA7660C1E7C5327BA35182C37902B8ACA5D`. Giữ nguyên toàn bộ hợp đồng pin FE hiện tại, thêm đúng hai GET, sáu schema, bốn mã lỗi và tag; diff cấu trúc đã kiểm.
- **Canonical sinh từ build Release BE cách ly:** [OpenAPI canonical](C:/Users/hhhtt/Downloads/hqscare-navigator/artifacts/crop-catalog-1214/v2/canonical/openapi.json), SHA-256 `6ECF025473EBB8104939E987A8E4761CE710D81EFD1C884BBED817C8573C09F4`. Bản này gồm nền RF-26–31 đã ghi riêng bên dưới. [Changelog bàn giao và diff RF](C:/Users/hhhtt/Downloads/hqscare-navigator/artifacts/crop-catalog-1214/v2/API-CHANGELOG.md).
- **Trạng thái:** V2 bổ sung mô tả bốn mã lỗi. Route, tham số, schema và mã lỗi giữ hợp đồng V1. Fixture QA chạy riêng ở 54121. Development 54021 chạy gói f8 + Danh mục do chủ dự án duyệt, không gồm RF-26–31. OpenAPI sinh từ f8 SHA-256 `68A0C1DF2BAC78C806FF6BF216E1472434EF845F9ABD8DD907A67DD27961C3A8`, khớp staging V2 về nội dung hợp đồng.

### RF-26–31 · Quy tắc giao vật tư, phiếu chăm sóc và lô giao (2026-12-14)

- 💥 **BREAKING** — `POST /api/care-tasks`, `PUT /api/care-tasks/{id}/schedule` và `PATCH /api/care-tasks/{id}/reschedule` dùng mốc đúng kỳ khi kiểm PHI của phiếu liên kết. PATCH so với ngày thực hiện trước khi sửa. PUT dùng ngày dự kiến của kỳ. POST tính cả ngày sớm hơn của phiếu đã hủy cùng kỳ. PATCH bổ sung hai mã 409 `CarePlanAdjustment.PhiEvidenceInsufficient` và `CarePlanAdjustment.PhiShorteningForbidden`. Mọi phạm vi của Routine phải thuộc đúng khu của mùa vụ. Cùng vườn sai khu trả 400 `CareTask.CrossOrchardTarget`. Tài nguyên vườn khác giữ 404.
- 💥 **BREAKING** — `POST /api/delivery-lots` và `PUT /api/delivery-lots/{id}` trả 409 `DeliveryLot.PhiEvidenceInsufficient` khi ngày giao đề nghị đi trước ngày hái có căn cứ. Khi tăng lượng trên PUT, API xét lại bằng chứng PHI tại ngày giao đề nghị và trả 409 `DeliveryLot.PhiEvidenceInsufficient` hoặc `DeliveryLot.PhiViolation`. Nếu lô bổ sung tăng lượng quá hạn theo ngày Việt Nam, API dùng lỗi 400 hiện hành `DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota`.
- 💥 **BREAKING** — Ngày ngoài miền biểu diễn có mã riêng. Verify trả 400 `CareTask.VerificationDateOutOfRange` hoặc 409 `CareTask.NextOccurrenceDateOutOfRange`. Apply, Review Stage và Adjust Care Plan trả 400 `CropSeason.CarePlanDateOutOfRange`. Adjust Care Plan và Review Protocol Exception trả 409 `CropSeason.CarePlanOccurrenceDateOutOfRange` khi kỳ đã lưu dẫn tới mốc không biểu diễn được.
- 💥 **BREAKING** — Xác nhận giao vật tư dùng ID đơn vị. Nhận trực tiếp theo đơn vị tồn có hệ số 1. Đơn vị bao có cấu trúc dùng hệ số đã lưu. So chữ code/name của đơn vị chỉ áp dụng cho bản ghi cũ chưa có ID bao.
- 🔧 **CHANGED** — Danh sách cây Worker Portal cho Row/Zone lọc Active trước đếm và phân trang. SpecificPlants giữ mục tiêu lịch sử theo snapshot.
- SHA-256 của `src/Api/openapi.json` là `4C1B5A35EFB9811F98BA1C546C2AC13FE0D624A81E358A7B41547723A9DE77D2`. Hợp đồng có 280 operation, 222 path, 564 schema và bốn mục mới trong danh mục lỗi. FE cần đồng bộ kiểu từ canonical bằng `npm run api:sync` sau bàn giao của Navigator, cập nhật bản dịch mã cận ngày và xử lý các nhánh 400/409 trên phiếu và lô giao.

### PHI · Đính chính kết quả kiểm định (2026-12-10)

- 🔧 **CHANGED** — `POST /api/delivery-lots/{id}/inspection-corrections` xét lại PHI tại ngày hái nếu lượng chấp nhận tăng. Khi lô vi phạm hoặc thiếu chứng từ, API trả 409 ProblemDetails với `DeliveryLot.PhiViolation` hoặc `DeliveryLot.PhiEvidenceInsufficient`. Giảm lượng, từ chối toàn bộ và đính chính thông tin ở cùng lượng tiếp tục theo GBR-126.
- SHA-256 của `src/Api/openapi.json` sau thay đổi này là `0F8DA728F8632D2E84FC3E45F5EDB27A6745E7379ADBD3676B7DE180223020F1`.

### Refactor · Thống nhất mã lỗi validation và tách phẳng query phân trang (2026-12-08)

Đồng bộ toàn bộ query phân trang `int` (`PageNumber` / `PageSize`) dùng chung cặp mã chuẩn `Common.PageNumber.OutOfRange` và `Common.PageSize.OutOfRange` trong danh mục `x-error-catalog` (`1.293` mã; `0` schema `*Dto`/`*Command`/`*Query`), đồng thời tách phẳng các tham số `[FromQuery]` của `10` endpoint GET thuộc `InputCoordination` thay thế DTO gom chung `InputCoordinationPage`. SHA-256 mới của `src/Api/openapi.json` là `3B39C2E06F60E1EB7877E0EE55A789FDBBB1F52A95ACAD37220DB8E257B674BD` (`4,511,988` byte, UTF-8 không BOM, LF).

- 💥 **BREAKING** — Xóa `6` mã lỗi phân trang trùng lặp/lệch chuẩn khỏi `x-error-catalog` và chuyển `5` operation sang `Common.PageNumber.OutOfRange` + `Common.PageSize.OutOfRange`:
  - `CareTasks_GetPaged`: bỏ `CareTask.PageNumber.OutOfRange`, `CareTask.PageSize.OutOfRange` → dùng `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`.
  - `Orchards_GetCareSchedule`, `CropSeasons_GetCareSchedule`, `Inspections_GetPaged`, `Findings_GetPaged`: bỏ `Common.PageNumber.Invalid`, `Common.PageSize.Invalid` → dùng `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`.
  - Xóa khỏi catalog 2 mã chưa map `InventoryItem.PageNumber.OutOfRange`, `InventoryItem.PageSize.OutOfRange` (đồng thời endpoint `GET /api/inventory-items` giữ nguyên dùng `Common.PageNumber.OutOfRange` / `Common.PageSize.OutOfRange`).
- 💥 **BREAKING** — Tách phẳng query phân trang `InputCoordination` (`10` operation), bỏ `InputCoordinationPage` và xóa `4` mã lỗi phân trang thừa (`InputCampaign.PageNumber.OutOfRange`, `InputCampaign.PageSize.OutOfRange`, `InputCampaign.Page.InvalidValue`, `Common.Page.Required`):
  - Thống nhất toàn bộ `10` operation GET phân trang dùng `Common.PageNumber.OutOfRange` + `Common.PageSize.OutOfRange`, chỉ giữ đúng các query parameter mà từng endpoint thực sự xử lý:
    - `InputCampaigns_GetItemsPaged`, `SupplierDeliveries_GetPaged`, `SupplierDeliveries_GetLinesPaged`, `InputHandovers_GetLinesPaged`: chỉ còn `pageNumber`, `pageSize`.
    - `InputCampaigns_GetDemandSummaryPaged`: `pageNumber`, `pageSize`, `campaignItemId`.
    - `InputDemands_GetMinePaged`, `InputDemands_GetPaged`, `InputDemands_GetAllocationsPaged`: `pageNumber`, `pageSize`, `campaignItemId`, `targetOrchardId`.
    - `InputCampaigns_GetPaged`: `pageNumber`, `pageSize`, `searchTerm`, `status`, `mode`.
    - `InputHandovers_GetPaged`: `pageNumber`, `pageSize`, `campaignId`, `targetOrchardId`, `handoverStatus`.

### Refactor · Chuẩn hóa tên schema Request / Response trong OpenAPI

Bản 280 operations giữ nguyên toàn bộ endpoint, HTTP method, `operationId`, mã trạng thái, tên property JSON, cấu hình validation và danh mục `errorCode`. SHA-256 mới của `src/Api/openapi.json` là `E06A9DCF33CF1DD19B539DEB844E408C1302E2C85048D80ABF8867625B7FE0D1` (UTF-8 không BOM, LF; `0` schema còn hậu tố `*Dto`, `*Command` hoặc `*Query`).

- 💥 **BREAKING** — Đổi tên `components.schemas` để đồng nhất hậu tố `*Request` / `*Response` (bỏ đuôi `Dto` và tách hết body `*Command` sang `*Request`); phía FE sau khi chạy `npm run api:sync` cần cập nhật tên type import tương ứng:
  - Các schema output / read `*Dto` và `*ResponseDto` → `*Response` (gồm các generic `PaginatedListOf*Dto` → `PaginatedListOf*Response`, `BoundedIndicatorSectionDtoOf*` → `BoundedIndicatorSectionResponseOf*`, `WorkerPortalPaginatedListOf*Dto` → `WorkerPortalPaginatedListOf*Response`).
  - Các schema input `*RequestDto` và `*Body` → `*Request` (giữ nguyên `*Body` cho 6 schema `CreateSupplyRequestBody`, `UpdateSupplyRequestBody`, `ChangeSupplyRequestBody`, `PublishSupplyRequestBody`, `CloseSupplyRequestBody`, `CreateSupplementaryRequestsBody`).
  - Các schema hình học / input con dùng chung bỏ hậu tố `Dto`: `GeoJsonPolygon`, `GeoJsonLineString`, `GeoJsonPoint`, `PositionCoordinates`, `PlannedResourceInput`, `ResourceVerificationItem`.
  - 24 schema input từng bind trực tiếp MediatR `*Command` trên 11 nhóm (`Account`, `Auth`, `CropSeasons`, `FruitTypes`, `InputProducts`, `MemberOrchards`, `OutputContracts`, `Units`, `Users`, `Varieties`, `VarietyLifecycles`) chuyển sang `*Request`: `ChangePasswordCommand` → `ChangePasswordRequest`, `ConfirmAccessResetCommand` → `ConfirmAccessResetRequest`, `ConfirmEmailVerificationCommand` → `ConfirmEmailVerificationRequest`, `ConfirmPasswordResetCommand` → `ConfirmPasswordResetRequest`, `ConfirmRecoveryEmailChangeCommand` → `ConfirmRecoveryEmailChangeRequest`, `CreateCropSeasonCommand` → `CreateCropSeasonRequest`, `CreateFruitTypeByNameCommand` → `CreateFruitTypeByNameRequest`, `CreateFruitTypeCommand` → `CreateFruitTypeRequest`, `CreateInputProductCommand` → `CreateInputProductRequest`, `CreateOrchardOwnerCommand` → `CreateOrchardOwnerRequest`, `CreateOutputContractCommand` → `CreateOutputContractRequest`, `CreateUnitByNameCommand` → `CreateUnitByNameRequest`, `CreateUnitCommand` → `CreateUnitRequest`, `CreateVarietyByNameCommand` → `CreateVarietyByNameRequest`, `CreateVarietyCommand` → `CreateVarietyRequest`, `CreateVarietyLifecycleCommand` → `CreateVarietyLifecycleRequest`, `LoginCommand` → `LoginRequest`, `LogoutCommand` → `LogoutRequest`, `RefreshTokenCommand` → `RefreshTokenRequest`, `RegisterMemberOrchardCommand` → `RegisterMemberOrchardRequest`, `RequestEmailVerificationCommand` → `RequestEmailVerificationRequest`, `RequestPasswordResetCommand` → `RequestPasswordResetRequest`, `RequestRecoveryEmailChangeCommand` → `RequestRecoveryEmailChangeRequest`, `UpdateProfileCommand` → `UpdateProfileRequest`.

### FE #99 · Phiếu chăm sóc bắt buộc chờ bố trí

Bản 280 operations sau hợp nhất `origin/develop` (`a83f0f3`, gồm các thay đổi FE-02/FE-05 và cụm `#99`/VietGAP/PHI/bố trí vườn). SHA-256 của `src/Api/openapi.json` là `B3FFFC5DE65FB2BD58F774A743764612E61B205EA7FBD364B563FB25BF35875A` (`4,551,888` byte, UTF-8 không BOM, LF, sinh từ build `135` và kiểm khớp OpenAPI disk artifact trong `ArchitectureTests` `139`). Nghiệm thu backend còn chạy.

- 💥 **BREAKING** — `CareTaskStatus` thêm `PendingScheduling`. `GET /api/care-tasks` nhận `status=PendingScheduling`. Danh sách và chi tiết có `canSchedule`, `expectedCareId`, `expectedCareOccurrenceNumber`, `expectedDate`, `dueWindowStart` và `dueWindowEnd`. Ba trường `executionDate`, `targetScope`, `executionMethod` ở cả hai phản hồi và `targetDescription` ở danh sách có thể là `null`. Phiếu chờ bị loại khi lọc theo ngày thực hiện và có `isOverdue=false`. FE lấy ngày dự kiến và hạn từ nghĩa vụ, lấy `rowVersion` hiện hành trong phản hồi GET khi gửi bố trí.
- ➕ **ADDED** — `PUT /api/care-tasks/{id}/schedule` (`CareTasks_Schedule`) dành cho Chủ vườn. Gửi `rowVersion` Base64 8 byte, `executionDate`, `targetScope`, định danh mục tiêu theo phạm vi và `executionMethod`. Hỗ trợ ghi chú, hướng dẫn và vật tư theo shape Routine. Bỏ hoặc gửi `null` cho `plannedResources` dùng mặc định có cấu trúc, còn `[]` chọn không giữ vật tư. HTTP 200 trả `id` hiện hữu, `status=Scheduled`, `rowVersion` mới và `shortageWarnings`.
- 🔧 **CHANGED** — `POST /api/crop-seasons/{id}/care-plan` trả `activeStage.expectedCares[].pendingCareTaskId`. Khi Transition, `POST /api/crop-seasons/{id}/stages/{stageId}/reviews` trả `nextActivatedStage.pendingCareTaskIds`. Hai GET chi tiết mùa vụ và kế hoạch trả `pendingCareTaskId` ở từng mốc đang còn phiếu bố trí được. Khi Verify cuốn nghĩa vụ lặp của luồng mới, lần đọc tiếp theo trả ID của kỳ vừa sinh.
- 🔧 **CHANGED** — Lịch vườn và lịch mùa vụ trả một dòng `ExpectedCare` ở ngày dự kiến của kỳ còn chờ, với `status=Planned` và `pendingCareTaskId` để mở phiếu thật. Chỉ tiêu và bộ lọc lịch đếm dòng dự kiến này một lần. Sau bố trí, lịch đối soát thành dòng thực hiện của cùng kỳ.
- 💥 **BREAKING** — Xem chi phí nhân công của phiếu chờ nhận `executionDate` và `executionMethod` nullable. DTO xem nhanh phiếu chăm sóc nhận `executionDate` và `targetScope` nullable. Danh sách đã thực hiện vẫn yêu cầu dữ liệu thực hiện đầy đủ.
- ➕ **ADDED** — POST tạo Routine nhận 409 `CareTask.ExpectedCareTaskAlreadyExists` nếu kỳ đã có phiếu tự sinh chưa hủy. Tải danh sách hoặc mốc hiện hành để mở cùng ID. Khi bố trí, 409 `CareTask.InvalidStatusTransition` cho phiếu hoặc kỳ không còn bố trí được và `Common.ConcurrencyConflict` cho token cũ. Cổng PHI trả 409 `CarePlanAdjustment.PhiShorteningForbidden` hoặc `CarePlanAdjustment.PhiEvidenceInsufficient`. Ngày quá khứ trả 400 `CareTask.PastExecutionDateNotAllowed`. Phiếu thiếu hoặc thuộc vườn khác trả 404 `CareTask.NotFound`.

### FE #99 · PHI tại ngày hái và KPI UC-089

Bản 270 operations đã bàn giao cho FE để đồng bộ và kiểm thử tích hợp. SHA-256 của `src/Api/openapi.json` là `77C08DABAC31F0473BE8F37D8EF71DD4AB6C69763E5321C86A49FA4EA479D506`. Backend đã kiểm đủ sáu ca PHI và chạy đủ năm project không filter trên cùng bộ DLL của build 085. Tổng cộng 7.513 ca đạt, 0 lỗi và 57 ca không thực thi. Lượt 103 xác nhận file OpenAPI bàn giao trùng từng byte với bản sinh cạnh DLL. Bản này phục vụ tích hợp FE. [Đối chiếu TRX](.sdd/evidence/2026-12-05-vietgap-phi-99/102-final-trx-crosscheck.txt) · [Kiểm hợp đồng](.sdd/evidence/2026-12-05-vietgap-phi-99/103-final-openapi-handoff.txt)

| Nghiệp vụ | Hợp đồng cho FE |
| --- | --- |
| Ghi và đọc phiếu hái, đọc lô | `RecordHarvestResponseDto`, `HarvestRecordDto` và `DeliveryLotDetailDto` có `phiAssessment`. Hiển thị `status` và `reasonCodes`, ngày hái `harvestDate` cùng `earliestSafeHarvestDate` khi xác định được. Từng phần tử trong `applications` cung cấp ngày dùng thực tế, PHI, đơn vị giờ của REI và phiên bản nhãn áp dụng. |
| Quyết định giao và nhận | `Compliant` qua điều kiện PHI. `Violation` và `InsufficientEvidence` giữ lô. Dùng `permitsDelivery` và `permitsAcceptance` cùng quyền và điều kiện giao nhận hiện có. Ghi nhận hái vẫn được khi vi phạm. Giao muộn vẫn xét ngày hái gốc. Nhận đạt một phần cũng phải đủ PHI. Lô đang giữ có thể bị từ chối toàn bộ. |
| Lỗi giao, nhận và điều chỉnh | Khi giao hoặc nhận đạt bị chặn, đọc `errorCode` từ HTTP 409 ProblemDetails. Mã cho lô là `DeliveryLot.PhiViolation` và `DeliveryLot.PhiEvidenceInsufficient`. Mã cho lịch là `CarePlanAdjustment.PhiShorteningForbidden` và `CarePlanAdjustment.PhiEvidenceInsufficient`. Khi có tranh chấp phiên bản, đọc lại theo `Common.ConcurrencyConflict`. |
| Đề xuất và ngoại lệ chăm sóc | `phiDecision.canSubmit`, `canApprove` và `reasonCodes` có trong DTO điều chỉnh/ngoại lệ. Server đánh giá lại khi ghi. Danh sách lý do có kiểu `PhiDecisionReasonCode`. |
| Gửi token khi duyệt ngoại lệ | Lấy `seasonRowVersion` từ `ProtocolExceptionItemDto` trong danh sách ngoại lệ và gửi vào `ReviewProtocolExceptionRequest.rowVersion`. Trường này tùy chọn cho client cũ. Khi token đã cũ, API trả HTTP 409 với `Common.ConcurrencyConflict`. FE tải lại hồ sơ để lấy quyết định PHI và token hiện hành. |
| Báo cáo HTX | Hai GET `/api/reports/protocol-compliance` và `/api/reports/protocol-compliance/orchards/{orchardId}` nhận `periodStart`, `periodEnd` theo lịch Việt Nam, gồm hai ngày biên. Hai trường này độc lập với `lookaheadDays`. Overview trả `dueMandatoryOccurrencesCount`, `verifiedMandatoryOccurrencesCount`, `approvedMandatoryOccurrenceExceptionsCount` và `occurrenceHistoryComplete`. Chi tiết vườn có `dueMandatoryOccurrences`. Khi lịch sử có khoảng trống, hiển thị số lần đã biết và cho phép tỷ lệ `overallMandatoryComplianceRatePercent` / `complianceRatePercent` nhận `null`. |

Năm operation chứng từ dùng đường dẫn gốc `/api/crop-seasons/{cropSeasonId}/phi-evidence`.

| Method và đường dẫn | Operation ID | Vai trò và dữ liệu |
| --- | --- | --- |
| GET đường dẫn gốc | `PhiEvidence_GetList` | Chủ vườn trong phạm vi sở hữu hoặc đại diện HTX. Danh sách có phân trang. |
| GET `/{evidenceId}` | `PhiEvidence_GetById` | Hai vai trò trên được đọc phiên bản và lịch sử theo phạm vi. |
| POST đường dẫn gốc | `PhiEvidence_Submit` | Chủ vườn nộp hồ sơ. HTTP 201 trả ID, revision, version, status và rowVersion. |
| PUT `/{evidenceId}` | `PhiEvidence_Correct` | Chủ vườn gửi `rowVersion` và nội dung đính chính. Giữ revision trước để tra cứu. |
| POST `/{evidenceId}/reviews` | `PhiEvidence_Review` | Đại diện HTX gửi `version`, `verified` và `reason`. Đọc lại phiếu/lô sau quyết định để lấy đánh giá mới. |

Hồ sơ cũ có `hasPhiWarning=false` và `phiWarningDetails=null` có thể thiếu ngày hái hoặc chứng từ. FE dùng đánh giá mới để quyết định trạng thái hiển thị và quyền thao tác. PHI bằng 0 có căn cứ và bản xác nhận không dùng thuốc là hai trường hợp riêng.

So với baseline 265 operations, hợp đồng có thêm 5 operations, 19 schemas và 13 mã lỗi. Toàn bộ operations, schemas và mã lỗi của baseline vẫn có trong bản 270. Bốn mã 409 cho giao/nhận và điều chỉnh đã nêu ở trên. Chín mã còn lại thuộc chứng từ và kỳ báo cáo.

| HTTP | Mã và vị trí trong phản hồi |
| --- | --- |
| 400 | `PhiEvidence.InvalidContent` có thể xuất hiện ở `errorCode` hoặc mục lỗi xác thực. Các mã `PhiEvidence.Content.Invalid`, `PhiEvidence.Id.Required`, `PhiEvidence.RowVersion.Invalid`, `PhiEvidence.Review.Invalid` và `ProtocolCompliance.PeriodEnd.BeforeStart` thuộc mục lỗi xác thực. |
| 403 | `PhiEvidence.SelfReviewForbidden` khi người nộp tự xác minh chứng từ. |
| 404 | `PhiEvidence.NotFound` khi không tìm được chứng từ trong phạm vi đọc. |
| 409 | `PhiEvidence.ApplicationAlreadyRecorded` khi lần sử dụng đã được ghi nhận. |

### Quản trị Quy trình VietGAP cấp Hợp tác xã & Kiểm soát Thực thi 3 Cấp
- **Quy trình Canh tác Giống cấp HTX (`/api/variety-lifecycles`)**:
  - Chuyển quyền tạo và phát hành phiên bản mới (`POST /api/variety-lifecycles`, `PUT /api/variety-lifecycles/{id}`) sang vai trò `CooperativeRepresentative` (`OrchardOwner` giữ quyền xem các quy trình áp dụng cho vườn của mình).
  - Bổ sung siêu dữ liệu chuẩn VietGAP (`ProtocolCode`, `ProtocolName`, `Status`, `StandardCode`, `StandardVersion`, `TechnicalReference`, `ScopeType`, `DesignatedOrchardIds`, `PublishImmediately`, `ApproverTechnicalTitle`, `ApproverCredentialRef`, `ChangeSummary`) và tách liên kết vật tư mặc định từ `InventoryItem` vườn sang danh mục chuẩn `DefaultInputProductId` (`InputProduct`).
  - Thêm các endpoint quản trị tiếp nhận & ngoại lệ:
    - `POST /api/variety-lifecycles/{id}/acknowledge-adoption` (`OrchardOwner` xác nhận tiếp nhận quy trình).
    - `GET /api/variety-lifecycles/exceptions` (`CooperativeRepresentative` tra cứu các yêu cầu ngoại lệ lệch chuẩn).
    - `POST /api/variety-lifecycles/exceptions/{adjustmentId}/review` (`CooperativeRepresentative` phê duyệt/từ chối ngoại lệ `UC-088`).
- **Danh mục Vật tư Chuẩn VietGAP (`/api/input-products`)**: Bổ sung thông tin `RegistrationCode`, `ActiveIngredient`, `PreHarvestIntervalDays`, `ReEntryIntervalHours`, `VietGapPermittedStatus`, `UsageRestrictionNote`.
- **Kế hoạch Mùa vụ & Tuân thủ 3 Cấp (`CropSeasons` & `CareTasks`)**: `ExpectedCare` hỗ trợ 3 mức độ (`Mandatory`, `Recommended`, `Advisory`), khung hạn (`DueWindowStart`, `DueWindowEnd`), người phụ trách (`AssignedOwnerUserId`), trạng thái tuân thủ (`ComplianceStatus`) và tự động kiểm tra quy tắc an toàn `GBR-77`/`GBR-79`/`GBR-124`; Worker `JOB-04` chỉ áp dụng điều chỉnh `AutoApproved`/`ApprovedException`, Worker `JOB-05` nhắc hạn việc bắt buộc quá hạn.
- **Kiểm tra Thời gian Cách ly (PHI) khi Thu hoạch & Lô Giao (`HarvestRecords`, `DeliveryLots`)**: Trả về cảnh báo vi phạm PHI (`PhiStatus`, `HasPhiViolation`, `ViolatingInputProductName`, `LatestUnsafeApplicationDate`, `SafeHarvestDate`, `DaysSinceLastApplication`, `RequiredPreHarvestIntervalDays`, `PhiWarningNote`).
- **Báo cáo Tuân thủ Quy trình (`GET /api/reports/protocol-compliance`, `GET /api/reports/protocol-compliance/orchards/{orchardId}`) & Dashboard HTX**: Bổ sung số liệu tuân thủ tổng hợp (`UC-089` / `ProtocolGovernanceSummaryDto`) bảo đảm cách ly dữ liệu tài chính/tồn kho riêng của từng vườn thành viên.

### 2026-12-05 — Contract-First Step 1: Orchard Relocation, Zone Auto-Layout Generation, Plant Position Deletion & Interactive Layout Versions
> **Trạng thái Step 1 (Contract-First):** Toàn bộ 11 endpoint mới hiện trả stub `Error.Failure("Contract.NotImplemented", ...)` cho tới khi Step 2 hoàn thiện domain/persistence/geometric implementation. Tổng hợp đồng OpenAPI: `260` operations (`128` operations có request body), catalog lỗi `1,194` mã toàn catalog (`1,183` ngoài nhóm G6/staging: `470` Domain, `701` Application, `12` Api).

- ➕ **ADDED — Nhóm A (Xoá vị trí cây / dọn vị trí luống):**
  - `DELETE /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/{positionId}?rowVersion=...` (`PlantPositions_DeletePosition`) -> `200 OK` `DeletePlantPositionResponseDto { positionId, deletionMode, remainingPositionCount }` (`"HardDeleted"` | `"SoftDeleted"`).
  - `DELETE /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions?rowVersion=...` (`PlantPositions_ClearRowPositions`) -> `200 OK` `ClearRowPositionsResponseDto { rowId, deletedCount, rowVersion }`.
- 🔧 **CHANGED — Nhóm A (`PlantPositionHistoryDto`):**
  - Bổ sung thuộc tính `isPositionDeleted: boolean` (mặc định `false`, tương thích ngược) vào `PlantPositionHistoryDto` (`GET /api/plants/positions/{positionId}/history`).
- ➕ **ADDED — Nhóm B (Dịch chuyển ranh giới vườn — Orchard Relocation):**
  - `POST /api/orchards/{orchardId}/relocate` (`Orchards_RelocateOrchard`), body `RelocateOrchardRequest { targetCenter, boundaryRowVersion }` -> `200 OK` `RelocateOrchardResponseDto { orchardId, boundary, boundaryRowVersion, relocatedZoneCount, relocatedRowCount, relocatedPositionCount, capturedPreRelocateVersionId }`.
- ➕ **ADDED — Nhóm C (Tạo tự động luống và vị trí theo khu — Zone Auto-Layout Generation):**
  - `POST /api/orchards/{orchardId}/zones/{zoneId}/rows/auto-generate/preview` (`PlantingRows_PreviewAutoGenerateLayout`), body `AutoGenerateZoneLayoutRequest` -> `200 OK` `AutoGenerateZoneLayoutPreviewResponse`.
  - `POST /api/orchards/{orchardId}/zones/{zoneId}/rows/auto-generate` (`PlantingRows_AutoGenerateLayout`), body `AutoGenerateZoneLayoutRequest` -> `201 Created` `AutoGenerateZoneLayoutResponse` (`Location: /api/orchards/{orchardId}/zones/{zoneId}/rows`).
  - Request dùng chung `AutoGenerateZoneLayoutRequest`: `directionMode` (`"LongestZoneEdge"` | `"ZoneEdgeIndex"` | `"CustomBearing"`, bắt buộc), `referenceEdgeIndex`, `bearingDegrees`, `rowSizingMode` (`"ByCount"` | `"BySpacing"`, bắt buộc), `rowCount`, `rowSpacingMeters`, `positionSizingMode` (`"None"` | `"ByCountPerRow"` | `"BySpacing"`, bắt buộc), `positionsPerRow`, `plantSpacingMeters`, `boundaryMarginMeters` (mặc định `1.5`), `rowNamePrefix`, `zoneRowVersion`.
- ➕ **ADDED — Nhóm D (Phiên bản bố cục vườn — Interactive Orchard Layout Versions):**
  - `POST /api/orchards/{orchardId}/versions` (`Orchards_CreateLayoutVersion`), body `CreateOrchardLayoutVersionRequest { versionName, notes?, cropSeasonId? }` -> `201 Created` `OrchardLayoutVersionSummaryDto`.
  - `GET /api/orchards/{orchardId}/versions` (`Orchards_GetLayoutVersions`, query: `pageNumber=1, pageSize=10, cropSeasonId?, sourceType?`) -> `200 OK` `PaginatedList<OrchardLayoutVersionSummaryDto>`.
  - `GET /api/orchards/{orchardId}/versions/{versionId}` (`Orchards_GetLayoutVersionById`) -> `200 OK` `OrchardLayoutVersionDetailDto` (kèm `VersionedZoneDetailDto`, `VersionedSeasonSummaryDto`, `VersionedRowDetailDto`, `VersionedPositionDetailDto`, `VersionedPlantSnapshotDto`).
  - `PATCH /api/orchards/{orchardId}/versions/{versionId}` (`Orchards_UpdateLayoutVersion`), body `UpdateOrchardLayoutVersionRequest { versionName, notes? }` -> `200 OK` `OrchardLayoutVersionSummaryDto`.
  - `DELETE /api/orchards/{orchardId}/versions/{versionId}` (`Orchards_DeleteLayoutVersion`) -> `200 OK`.
  - `POST /api/orchards/{orchardId}/zones/{zoneId}/rows/copy-from-version` (`PlantingRows_CopyLayoutFromVersion`), body `CopyZoneLayoutFromVersionRequest { versionId, sourceZoneId, includePositions, zoneRowVersion }` -> `201 Created` `AutoGenerateZoneLayoutResponse`.
- ➕ **ADDED — Mã lỗi Domain & Validation mới (Step 1):**
  - Domain (`+10`): `MemberOrchard.BoundaryRequiredForRelocation` (409), `Zone.AlreadyHasPlantingRows` (409), `Zone.InsufficientAreaForAutoLayout` (400), `Zone.VersionLayoutIncompatibleWithCurrentPolygon` (409), `PlantPosition.CannotDeleteWithActivePlant` (409), `PlantPosition.CannotClearRowWithActivePlants` (409), `OrchardLayoutVersion.NotFound` (404), `OrchardLayoutVersion.CannotDeleteSystemVersion` (409), `OrchardLayoutVersion.MaxManualVersionsExceeded` (409), `OrchardLayoutVersion.SourceZoneNotFoundInVersion` (404).
  - Application validation (`+39`): `Orchard.*` (`+7`), `PlantingRow.*` (`+23`), `OrchardLayoutVersion.*` (`+9`).

### 2026-12-06 — FE-02 AMENDMENT-v0.5 §6: Sửa hợp đồng tiêu thụ, phụ lục và lịch sử sửa (UC-088, GBR-122)

> **`openapi.json` SHA-256:** `3687055A04837178179391CAC38C714A4E87376421F25FE0EDF5098B0FB69FAC` (4,077,146 byte, 258 operation) — xếp chồng trên §5 bên dưới. **Thay thế** hash `88A04ECB…CBD1` của §5 cho nhánh này.

- ➕ **ADDED** `PUT /api/output-contracts/{id}` (`OutputContracts_Update`, chỉ `CooperativeRepresentative`, chạy trong khóa hợp đồng, hợp đồng phải `Open`, trả `200 OutputContractDetailDto`):
  body `rowVersion`, `reason` (1–500), `buyerName`, `signingDate`, `expiryDate`, `notes?`,
  `items[] {id?, fruitTypeId, varietyId?, unitId, qualityCriteria, grade?, requiredQuantity, agreedUnitPrice, deliveryDeadline}` (có `id` = sửa, không `id` = thêm; ít nhất 1 dòng),
  `removedItemIds[]`, `appendixUploadId?`, `uploadRowVersions` (rỗng khi không có phụ lục; đúng 1 khóa = `appendixUploadId` khi có). Mặt hàng không nêu và không xóa giữ nguyên; **không sửa mã hợp đồng**.
  - Kiểm như tạo hợp đồng (UC-023). Hạn giao của dòng mới, hoặc dòng cũ bị đổi hạn, không được ở quá khứ (`OutputContract.DeliveryDeadline.InPast`).
  - Mặt hàng đã có mặt hàng thông báo hoặc yêu cầu bổ sung: xóa, đổi loại quả/giống/đơn vị, hoặc dời hạn giao sớm hơn hạn giao của mặt hàng thông báo → `409 ContractItem.InUse` (MSG-14, H6).
  - `requiredQuantity` nhỏ hơn lượng đạt của lô đã kiểm → `400 ContractItem.RequiredBelowAccepted` (MSG-96; `detail` nêu id mặt hàng và lượng đã đạt). Không đổi gì và không có phụ lục → `400 OutputContract.NoChanges`.
  - Id dòng hoặc id xóa không thuộc hợp đồng → `404 ContractItem.NotFound`.
  - Mỗi lần sửa ghi `ContractAmendment` (cũ/mới dạng JSON + lý do + phụ lục) và `ChangeHistory`. Nếu có mặt hàng đang được cung cấp bị đổi, chủ vườn có cam kết còn hiệu lực
    hoặc phân bổ `> 0` trên mặt hàng đó nhận thông báo trong hệ thống `OutputContractAmended` (đích `OutputContract`).
- ➕ **ADDED** `GET /api/output-contracts/{id}/amendments` (`OutputContracts_GetAmendments`, `CooperativeRepresentative`, phân trang `pageNumber`/`pageSize` 1–100, mới nhất trước):
  `ContractAmendmentDto {id, actorId, actorName?, occurredAt, reason, previousValues, newValues, appendixAttachmentId?}` — `previousValues`/`newValues` là **chuỗi JSON** (header + items).
- 🔧 **CHANGED — upload:** `POST /api/contract-document-uploads` nhận `purpose=Amendment` (bắt buộc `targetContractId`, hợp đồng phải `Open`; thiếu → `400 Attachment.InvalidUploadPurpose`).
  Receipt `purpose` có thêm giá trị `Amendment`. Danh sách tệp `GET /api/output-contracts/{id}/attachments` có thêm `documentKind: "Amendment"`. **FE cần xử lý giá trị enum mới.**
- ➕ **ADDED — mã lỗi:** Domain `ContractItem.RequiredBelowAccepted` (400), `ContractItem.InUse` (409), `OutputContract.NoChanges` (400). `OutputContract.Reason.*` dùng lại.
- 📦 **Hợp đồng:** **`258` operations** (`256` + `2`), catalog **`1,185`** mã (`1,174` non-G6/non-staging: `486` Domain, `676` Application, `12` Api).
  Migration `20261205185035_AddContractAmendments`: bảng `ContractAmendments` (3 FK Restrict), CHECK `Attachments.DocumentKind` thêm `ContractAmendment`,
  CHECK `StagedUploads.Purpose` thêm `Amendment` + `CK_StagedUploads_AmendmentTarget`, CHECK `EventKind`/`Detail` thêm `OutputContractAmended`.
  Test Live Azure opt-in `ContractAmendmentLiveTests` (chỉ chạy khi `HQSCARE_RUN_LIVE_AZURE=1`, chưa chạy).

### 2026-12-06 — FE-02 AMENDMENT-v0.5 §5: Phân bổ không thấp hơn lượng đã giao, thông báo khi vườn có chỉ tiêu đổi cam kết (UC-027, UC-025 6.1, GBR-127)

> **`openapi.json` SHA-256:** `88A04ECB9DAA870F027521CEB0666CD40AC48BC43890D9219626CBFE21EACBD1` (4,041,114 byte, 256 operation) — xếp chồng trên §4 bên dưới. **Thay thế** hash `4596D6C2…EF53` của §4 cho nhánh này.

- 🔧 **CHANGED — phân bổ:** `POST /api/output-contracts/{id}/allocations/preview` (`Allocations_Preview`) và `PUT /api/output-contracts/{id}/allocations` (`Allocations_Apply`)
  trả `400 ContractAllocation.BelowDeliveredQuantity` (MSG-86) khi một cặp vườn × mặt hàng thông báo **bị đổi** có chỉ tiêu mới nhỏ hơn lượng vườn đã giao
  (lô chờ kiểm theo `deliveredQuantity`, lô đã kiểm theo `acceptedQuantity`; không tính lô hủy và lô theo yêu cầu bổ sung). `detail` nêu id vườn, id mặt hàng thông báo và lượng đã giao.
  Không phải cảnh báo xác nhận được (khác `BelowTarget`/`AboveCommitment`). **FE cần xử lý mã này.**
- 🔧 **CHANGED — cam kết:** `PUT /api/orchards/{orchardId}/output-commitments/{id}` (đổi số lượng) và `POST …/withdraw`: nếu vườn đã có chỉ tiêu `> 0` cho mặt hàng đó,
  đại diện HTX nhận thông báo trong hệ thống `CommitmentChanged` (MSG-84, đích `OutputCommitment`) nêu lượng cũ/mới, chỉ tiêu hiện tại và lý do. Không tự đổi phân bổ. Request/response không đổi.
- ➕ **ADDED — mã lỗi:** Domain `ContractAllocation.BelowDeliveredQuantity` (400).
- 📦 **Hợp đồng:** **`256` operations**, catalog **`1,182`** mã (`1,171` non-G6/non-staging: `483` Domain, `676` Application, `12` Api).
  Migration `20261205182801_AddCommitmentChangedNotification` chỉ cập nhật CHECK `EventKind`/`Detail` của `Fe02NotificationJobs`.

### 2026-12-06 — FE-02 AMENDMENT-v0.5 §4: Sửa kết quả kiểm định (UC-029 1.1, GBR-126)

> **`openapi.json` SHA-256:** `4596D6C2DC3ABB37AA08403A17C8DC41A9AAB3DC1285D5D572523A9D9166EF53` (4,038,706 byte, 256 operation) — xếp chồng trên §3 bên dưới. **Thay thế** hash `58E2D850…F8A3` của §3 cho nhánh này.

- ➕ **ADDED** `POST /api/delivery-lots/{id}/inspection-corrections` (`DeliveryLots_CorrectInspection`, chỉ `CooperativeRepresentative`, chạy trong khóa hợp đồng, hợp đồng phải `Open`, trả `200 InspectedDeliveryLotDto` như `inspect`):
  body `rowVersion`, `reason` (1–500), `acceptedQuantity`, `rejectedQuantity`, `qualityResult`, `grade?`, `rejectionReason?` — kiểm như lần kiểm định đầu (bảo toàn khối lượng, lý do loại khi có lượng loại).
  - Chỉ lô `Inspected` (khác → `409 DeliveryLot.NotInspected`); kết quả giống cũ → `400 DeliveryLot.NoChanges`.
  - Ghi `ChangeHistory` (`Update`, cũ/mới + lý do); thông báo trực tiếp `DeliveryInspectionCorrected` (MSG-90) cho chủ vườn. Tiến độ, quota bổ sung, cảnh báo phân bổ dùng kết quả mới.
- ➕ **ADDED — mã lỗi:** Domain `DeliveryLot.NotInspected` (409).
- 📦 **Hợp đồng:** **`256` operations** (`255` + `1`), catalog **`1,181`** mã (`1,170` non-G6/non-staging: `482` Domain, `676` Application, `12` Api). Không migration.

### 2026-12-06 — FE-02 AMENDMENT-v0.5 §3: Sửa/hủy lô giao, mã chuyến, xác nhận giao vượt phân bổ (UC-028 6.1/9.1/9.2, GBR-125, GBR-128, GBR-129)

> **`openapi.json` SHA-256:** `58E2D850A52FF80EED0F8241BFA7967E0E3F36E61FF5E5CF35F712333F94F8A3` (4,022,838 byte, 255 operation) — trên nhánh FE-02 phần 3 tách từ `develop` `b103823`.

- ➕ **ADDED** 2 endpoint trên `DeliveryLotsController` (chỉ `OrchardOwner` sở hữu lô, chạy trong khóa hợp đồng, hợp đồng phải `Open`, trả `200 DeliveryLotMutationDto {id, status, deliveredQuantity, rowVersion}`):
  - `PUT /api/delivery-lots/{id}` (`DeliveryLots_Update`): body `rowVersion`, `reason` (1–500), `deliveryDate`, `deliveredQuantity`, `deliveryInformation`, `deliveryTripReference?` (≤ 50), `confirmAboveAllocation` (mặc định `false`).
    Chỉ lô `Delivered` (chờ kiểm); không đổi mã lô, vụ, vùng, mặt hàng, yêu cầu bổ sung (sai thì hủy rồi tạo lại). Không đổi gì → `400 DeliveryLot.NoChanges`.
  - `POST /api/delivery-lots/{id}/cancel` (`DeliveryLots_Cancel`): body `rowVersion`, `reason`. `Delivered → Cancelled`.
  - Lô của người khác → `404 DeliveryLot.NotFound`; lô đã kiểm/đã hủy → `409 DeliveryLot.NotEditable`.
  - Mỗi lần sửa/hủy tạo thông báo trong hệ thống `DeliveryChanged` (MSG-89, đích `DeliveryLot`) cho đại diện HTX, kèm lý do; ghi `ChangeHistory` (cũ/mới + lý do).
- 🔧 **CHANGED — tạo lô:** `POST /api/orchards/{orchardId}/delivery-lots` thêm `deliveryTripReference?` và `confirmAboveAllocation` (mặc định `false`).
  Lô thường (không theo yêu cầu bổ sung) làm tổng giao của vườn cho mặt hàng vượt phân bổ mà chưa xác nhận → `400 DeliveryLot.AllocationExceededConfirmationRequired` (MSG-88); gửi lại với `confirmAboveAllocation: true`.
  Tổng giao = lô chờ kiểm theo `deliveredQuantity` + lô đã kiểm theo `acceptedQuantity`; không tính lô hủy và lô bổ sung. **FE cần xử lý mã này** (trước đây giao vượt phân bổ không bị chặn).
- 🔧 **CHANGED — enum response:** `DeliveryLotStatus` thêm `Cancelled` (3). `DeliveryLotDetailDto` thêm `deliveryTripReference?`, `cancellationReason?`, `cancelledAt?`.
- 🔧 **CHANGED — tổng lượng:** lô `Cancelled` không tính vào tổng đã giao, chờ kiểm, quota/giữ chỗ yêu cầu bổ sung; hợp đồng chỉ còn lô hủy vẫn hủy được (`OutputContract.ContractHasDeliveryLots` bỏ qua lô hủy).
- ➕ **ADDED — mã lỗi:** Domain `DeliveryLot.NotEditable` (409), `DeliveryLot.NoChanges` (400), `DeliveryLot.AllocationExceededConfirmationRequired` (400, MSG-88),
  `DeliveryLot.DeliveryTripReferenceTooLong` (400, không trả qua HTTP vì validator chặn trước); Application `DeliveryLot.Reason.Required`, `DeliveryLot.Reason.TooLong`.
- 📦 **Hợp đồng:** **`255` operations** (`253` + `2`), catalog **`1,180`** mã (`1,169` non-G6/non-staging: `481` Domain, `676` Application, `12` Api). Migration `20261205180735_AddDeliveryLotChanges` thêm `DeliveryLots.DeliveryTripReference`, `CancellationReason`, `CancelledAt`, CHECK trạng thái và EventKind `DeliveryChanged`.

### 2026-12-05 — `feat/fe05-structured-package` hợp nhất `develop` `7c00536` (PR #75 Issue #72 FE-02 đóng thiếu/hủy hợp đồng, PR #77 FE-02 điều chỉnh thông báo nhu cầu)

> **`openapi.json` SHA-256:** `C951C4B1CE5B1BF28D90D99E7E8BAA3154F62AE4C6B2341804B593ACF03C1424` (3,989,665 byte, 253 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. **Thay thế** hash `9E2218FD…DA41` của mục hợp nhất `89b0743` (nhánh này) và hash `BDFF30FC…7C82` của mục hợp nhất `feat/issue-72-fe02-contract-closure` bên dưới cho nhánh này.

- 🔧 **CHANGED — không có thay đổi hợp đồng mới:** `openapi.json` = hợp đồng `develop` `7c00536` (253 operation, SHA-256 `BDFF30FC…7C82`) + đúng phần thay đổi của mục FE-05 2026-12-03 bên dưới (6 operation `InventoryItems_*`, 7 schema). Các mục của hai bên bên dưới giữ nguyên nội dung.
- **Schema dùng chung:** so với `develop` `7c00536`: không operation, schema hay mã lỗi nào bị xoá hoặc đổi tên. Catalog lỗi 1.174 mã (+10 của FE-05 task B; 1.163 không tính G6 và staging: Domain 477, Application 674, Api 12).
- **Migration:** thêm `20261205161755_MergeStructuredPurchasePackageAfterDevelopFe02` (rỗng, chỉ mang model đích hợp nhất) sau `20261205104617_AddSupplyRequestChanges` của `develop`; không đổi schema.
- **FE:** nhánh FE của task B `api:sync` bằng hash này.

### 2026-12-05 — `feat/fe05-structured-package` hợp nhất `develop` `89b0743` (PR #74 FE-05 sắp xếp, PR #71 Issue #48, PR #73 `improve-batch-1`)

> **`openapi.json` SHA-256:** `9E2218FD455570C93737D5EB3E03B391A000CF02F8836E9C9E8D8BA8D0D7DA41` (3,908,439 byte, 249 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. **Thay thế** hash `CC472710…13E1` của mục FE-05 2026-12-03 và hash `1ED3504C…E219` của mục hợp nhất 2026-12-05 (`feat/fe05-inventory-sort`) bên dưới cho nhánh này.

- 🔧 **CHANGED — không có thay đổi hợp đồng mới:** `openapi.json` = hợp đồng `develop` `89b0743` (249 operation, SHA-256 `1ED3504C…E219`) + đúng phần thay đổi của mục FE-05 2026-12-03 bên dưới (quy cách đóng gói có cấu trúc, cỡ bao khi nhập kho, khoá hệ số, chặn trùng tên). Các mục của hai bên bên dưới giữ nguyên nội dung.
- **Schema dùng chung:** so với `develop` `89b0743`: không operation, schema hay mã lỗi nào bị xoá hoặc đổi tên; 7 schema và khai báo lỗi của 6 operation `InventoryItems_*` đổi đúng như mục FE-05 2026-12-03. Catalog lỗi 1.157 mã (+10; 1.146 không tính G6 và staging: Domain 464, Application 670, Api 12).
- **FE:** nhánh FE của task B (`feat/fe05-structured-package`) `api:sync` bằng hash này.

### 2026-12-05 — `feat/issue-72-fe02-contract-closure` hợp nhất `develop` (PR #74 FE-05 sắp xếp danh sách kho)

> **`openapi.json` SHA-256:** `BDFF30FC0B74B5D52B2A68DB5C08388AFA7FEAE2F7A39F476916D00E28F17C82` (3,972,207 byte, 253 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. **Thay thế** hash `79F6CD98…A6C9` của mục FE-02 §2 và `1ED3504C…E219` của mục FE-05 bên dưới.

- 🔧 **CHANGED — không có thay đổi hợp đồng mới:** hợp đồng = FE-02 §0–§2 (mục 2026-12-05 bên dưới) + FE-05 sắp xếp kho (`sortBy`, `sortDirection` trên `InventoryItems_GetItems`).
- 📦 **Hợp đồng:** **`253` operations**, **`126` request-body operations**, **`1,164` catalog codes** (`1,153` non-G6/non-staging: `473` Domain, `668` Application, `12` Api; `4` G6; `7` FE-02 staging). Không có migration mới từ `develop`.

### 2026-12-05 — FE-02 AMENDMENT-v0.5 §2: Điều chỉnh thông báo nhu cầu sau phát hành và giá thu mua thành viên (UC-024 6.1–6.3, GBR-123, GBR-124)

> Xếp chồng trên Issue #72 (`feat/issue-72-fe02-contract-closure`); số liệu hợp đồng dưới đây tính trên nhánh đó.

- 💥 **BREAKING — request:** `POST /api/output-contracts/{id}/supply-requests` và `PUT /api/supply-requests/{id}`: mỗi `items[]` bắt buộc thêm `memberPurchasePrice`
  (VND/đơn vị tính, `≥ 0`, tối đa 2 số lẻ, `decimal(18,2)`). Thiếu hoặc sai → `400 Common.ValidationFailed` với `OrchardSupplyRequest.Items.InvalidValue`. FE phải gửi trường này cùng đợt.
- 🔧 **CHANGED — publish:** `POST /api/supply-requests/{id}/publish` trả `400 SupplyRequestItem.MemberPurchasePriceRequired` nếu nháp cũ còn mặt hàng chưa có giá (sửa nháp để nhập giá).
- ➕ **ADDED** 2 endpoint trên `SupplyRequestsController` (chỉ `CooperativeRepresentative`, chạy trong khóa hợp đồng, trả `200 SupplyRequestMutationDto`):
  - `POST /api/supply-requests/{id}/changes` (`SupplyRequests_Change`): body `rowVersion`, `reason` (1–500 ký tự, chỉ lưu lịch sử, chủ vườn không thấy),
    `items[] {id, responseDeadline?, quantityNeeded?, qualityCriteria?, memberPurchasePrice?}` (mỗi dòng ít nhất 1 trường, không trùng `id`; trường bỏ trống giữ nguyên).
    Quy tắc GBR-123: hạn phản hồi chỉ được lùi về sau, `≥` hôm nay (giờ VN), `≤` hạn giao; tăng lượng luôn được; giảm lượng, đổi tiêu chuẩn hoặc đổi giá chỉ khi mặt hàng không có cam kết đang hiệu lực.
    Thông báo phải `Published`. Gia hạn mở lại việc cam kết cho mặt hàng đã quá hạn.
  - `POST /api/supply-requests/{id}/close` (`SupplyRequests_Close`): body `rowVersion`, `reason`. `Published → Closed`; giữ nguyên cam kết và phân bổ.
  - Mỗi lần thay đổi hoặc đóng tạo thông báo trong hệ thống `SupplyRequestChanged` (MSG-81, đích `OrchardSupplyRequest`) cho chủ vườn đã nhận thông báo phát hành và chủ vườn có cam kết đang hiệu lực; nội dung nêu phần thay đổi, không chứa lý do.
- 🔧 **CHANGED (tương thích ngược):** `SupplyRequestItemDto` thêm `memberPurchasePrice?` (cả HTX và chủ vườn; `null` với dữ liệu cũ). Chủ vườn xem được (`GET /api/supply-requests`, `/{id}`) cả thông báo `Closed` từng phát hành.
- 🔧 **CHANGED — cam kết:** gửi/sửa/rút cam kết trên thông báo `Closed` trả `400 OutputCommitment.SupplyRequestClosed` (MSG-82) thay vì `404 OutputCommitment.NotFound`. Hợp đồng đã kết thúc vẫn trả `409 OutputContract.ContractNotOpen` trước.
- ➕ **ADDED — mã lỗi:** Domain `OrchardSupplyRequest.AlreadyClosed` (409, MSG-13), `OrchardSupplyRequest.NoChanges` (400), `SupplyRequestItem.ResponseDeadlineNotExtended` (400),
  `SupplyRequestItem.ResponseDeadlineInPast` (400), `SupplyRequestItem.HasActiveCommitments` (409, MSG-14), `SupplyRequestItem.MemberPurchasePriceInvalid` (400, không trả qua HTTP vì validator chặn trước),
  `SupplyRequestItem.MemberPurchasePriceRequired` (400), `OutputCommitment.SupplyRequestClosed` (400, MSG-82); Application `OrchardSupplyRequest.Reason.Required`, `OrchardSupplyRequest.Reason.TooLong`.
- 📦 **Hợp đồng:** **`253` operations** (`251` + `2`), **`126` request-body operations** (`124` + `2`), **`1,162` catalog codes** (`1,151` non-G6/non-staging: `473` Domain, `666` Application, `12` Api; `4` G6; `7` FE-02 staging).
  Migration `20261205104617_AddSupplyRequestChanges` (sau `20261205091906_AddOutputContractClosure`) chỉ thêm cột `SupplyRequestItems.MemberPurchasePrice`, `Fe02NotificationJobs.Detail` và CHECK.

> **`openapi.json` SHA-256:** `79F6CD98283C489AF035D199BC8AB8056030076EDD202B75A15E4AB1FD54A6C9` (3,969,589 byte, 253 operations) — sinh qua build `src/Api` trên nhánh phần 2 xếp chồng trên `feat/issue-72-fe02-contract-closure`.

### 2026-12-05 — ADDED (Issue #72 / FE-02 AMENDMENT-v0.5 §0–§1): Đóng thiếu và hủy hợp đồng tiêu thụ (UC-031 Alt 1.1/1.2)

- ➕ **ADDED** 2 endpoint trên `OutputContractsController` (chỉ `CooperativeRepresentative`, chạy trong khóa hợp đồng):
  - `POST /api/output-contracts/{id}/close-short` (`OutputContracts_CloseShort`): body `rowVersion`, `reason` (1–500 ký tự), `handoverDate` (≤ hôm nay giờ VN),
    `buyerDeliveries[] {contractItemId, quantity}` (đủ mọi mặt hàng, `0 ≤ quantity ≤` lượng đạt), `finalUploadIds[]` (có thể rỗng),
    `primaryFinalUploadId?` (bắt buộc khi có tệp, phải nằm trong tập; phải `null` khi không có tệp), `uploadRowVersions`. Trả `200 OutputContractDetailDto` trạng thái `ClosedShort`.
  - `POST /api/output-contracts/{id}/cancel` (`OutputContracts_Cancel`): body `rowVersion`, `reason`. Chỉ khi hợp đồng chưa có lô giao. Trả `200` trạng thái `Cancelled`.
  - Kết thúc hợp đồng sẽ đóng các thông báo nhu cầu (Draft/Published → `Closed`) và yêu cầu bổ sung đang mở (`Open → Closed`) trong cùng giao dịch; giữ nguyên cam kết, phân bổ, lô; gửi thông báo trong hệ thống `OutputContractEnded` (đích `OrchardSupplyRequest`) tới chủ vườn có cam kết/phân bổ/bổ sung.
- 🔧 **CHANGED — enum response (FE cần xử lý giá trị mới):** `OutputContractStatus` thêm `ClosedShort`, `Cancelled`; `SupplyRequestStatus` thêm `Closed`; `SupplementaryRequestStatus` thêm `Closed`.
- 🔧 **CHANGED (tương thích ngược):** `OutputContractDetailDto` thêm `closureReason?`, `closedAt?`. Chủ vườn mở được thông báo nhu cầu `Closed` nếu nó từng được phát hành.
- ➕ **ADDED — mã lỗi:** Domain `OutputContract.ContractNotOpen` (409), `OutputContract.DeliveryLotAwaitingInspection` (400), `OutputContract.ContractHasDeliveryLots` (409),
  `OutputContract.BuyerDeliveriesMismatch` (400), `SupplementaryRequest.AlreadyClosed` (409, không trả qua HTTP); Application `OutputContract.Reason.Required`, `OutputContract.Reason.TooLong`.
- 🔧 **CHANGED — 409 trên 13 operation FE-02 hiện có** (upload chứng từ, cam kết, lô giao, kiểm định, phân bổ, thông báo nhu cầu, bổ sung, hoàn tất): hợp đồng `ClosedShort`/`Cancelled` trả `OutputContract.ContractNotOpen`; hợp đồng `Completed` vẫn trả `OutputContract.ContractAlreadyCompleted` như cũ.
- 📦 **Hợp đồng (rebase lên `origin/develop` `69cd79e`):** **`251` operations** (`249` + `2`), **`124` request-body operations** (`122` + `2`), **`1,152` catalog codes** (`1,141` non-G6/non-staging: `465` Domain, `664` Application, `12` Api; `4` G6; `7` FE-02 staging). Migration `20261205091906_AddOutputContractClosure` (sau `20261204185103_ExpandNormalizedNameKeys`) chỉ thêm cột/CHECK.

> **`openapi.json` SHA-256:** `E0F113724E0FD0061D72939911E5286A658E2BCCF84AE06AEE23AB7EF4128567` (3,930,052 byte, 251 operations) — sinh qua build `src/Api` trên nhánh `feat/issue-72-fe02-contract-closure`.

### 2026-12-05 — `feat/fe05-inventory-sort` hợp nhất `develop` `69cd79e` (PR #71 Issue #48, PR #73 `improve-batch-1`)

> **`openapi.json` SHA-256:** `1ED3504C5D7334B090FFAC408257EEF2A77C4E8E7598FA850E8A7563090CE219` (3,890,981 byte, 249 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. **Thay thế** hash `36C15FDE…B229` của mục FE-05 2026-12-02 và hash `4BC67867…437B` của mục hợp nhất 2026-12-04 bên dưới cho nhánh này.

- 🔧 **CHANGED — không có thay đổi hợp đồng mới:** `openapi.json` = hợp đồng `develop` `69cd79e` (249 operation, SHA-256 `4BC67867…437B`) + phần sắp xếp danh sách kho của mục FE-05 2026-12-02 bên dưới (2 query `sortBy`, `sortDirection` của `InventoryItems_GetItems`). Các mục của hai bên bên dưới giữ nguyên nội dung.
- **Schema dùng chung:** so với `develop` `69cd79e`: không operation, schema hay mã lỗi nào bị xoá hoặc đổi tên; chỉ `InventoryItems_GetItems` đổi (thêm 2 tham số, 2 mã validation trong khai báo 400). Thêm 2 schema `InventoryItemSortField`, `SortDirection` và 2 mã `InventoryItem.SortBy.InvalidValue`, `Common.SortDirection.InvalidValue`. Catalog lỗi 1.147 mã (1.136 không tính G6 và staging: Domain 460, Application 664, Api 12).
- **FE:** nhánh FE `feat/fe05-inventory-sort` cần `api:sync` lại bằng hash này.

### 2026-12-03 — FE-05: quy cách đóng gói có cấu trúc, cỡ bao khi nhập kho, khoá hệ số, chặn trùng tên

> Nhánh `feat/fe05-structured-package` (tách từ `feat/fe05-inventory-sort` `91aff36`; PR xếp chồng, merge task A trước). SPEC `feat-inventory-costing` v1.13.0 §22.
> **`openapi.json` SHA-256:** `CC47271012A461708451670821F9CDDA5F273606E4AB6D643D0E18C257EE13E1` (3,762,600 byte, 236 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. **Thay thế** hash `36C15FDE…B229` của mục 2026-12-02 bên dưới.

- 💥 **BREAKING** — bỏ field chữ tự do `purchasePackage` khỏi body `CreateInventoryItemRequest` (`InventoryItems_CreateItem`), `UpdateInventoryItemRequest`
  (`InventoryItems_UpdateItem`), `CreateLocalMaterialRequest` (`InventoryItems_CreateLocalMaterial`); thay bằng `purchasePackageUnitId` (uuid, nullable — id đơn vị bao
  trong danh mục `Units`). Client cũ vẫn gửi `purchasePackage` thì **không** bị 400 (field thừa bị bỏ qua) nhưng giá trị **không còn được lưu**.
  - `conversionFactor` giữ nguyên nghĩa: số đơn vị tồn trong một bao mặc định.
  - Vật tư không gửi `purchasePackageUnitId` → `conversionFactor` phải bằng 1, nếu không 400 `validationErrors[].code = InventoryItem.ConversionFactor.RequiresPackageUnit`.
  - Đơn vị bao trùng đơn vị tồn mà hệ số ≠ 1 → 400 `InventoryItem.InvalidPackageSize`. Đơn vị bao không tồn tại → 404 `Unit.NotFound`; đơn vị bao mới chọn đang ngưng dùng
    → 409 `InventoryItem.PackageUnitInactive` (đơn vị đang gắn sẵn thì giữ được). Công cụ gửi `purchasePackageUnitId` → 400 `InventoryItem.InvalidItemType`.
  - Mỗi lần `PUT` thành công đặt `purchasePackage` (chữ cũ) về `null`; lịch sử thay đổi vẫn giữ giá trị cũ.
- 💥 **BREAKING** — khoá hệ số: khi vật tư đã có ít nhất một lần nhập kho (UC-069 hoặc nhận hàng HTX), `PUT` đổi `conversionFactor` → 409 `InventoryItem.ConversionFactorLocked`.
  Đơn vị bao mặc định vẫn đổi được.
- 💥 **BREAKING** — chặn trùng tên: tên trùng một mặt hàng `Active` khác cùng vườn (mọi loại, không phân biệt hoa thường, đã gộp khoảng trắng) → 409 `InventoryItem.DuplicateName`
  ở `InventoryItems_CreateItem`, `InventoryItems_CreateLocalMaterial`, `InventoryItems_CreateLocalTool`, `InventoryItems_UpdateItem` (chỉ khi tên đổi) và
  `InventoryItems_UpdateItemStatus` (dùng lại `Retired` → `Active`).
- ➕ **ADDED** — nhập kho theo cỡ bao (`InventoryItems_RecordMaterialReceipt`, `RecordMaterialStockReceiptRequest`): 2 field tuỳ chọn `packageUnitId` (uuid) và
  `quantityPerPackage` (số đơn vị tồn mỗi bao, > 0, tối đa 4 chữ số thập phân). Gửi cả hai hoặc không gửi (400 `InventoryItem.PackageUnitId.Required` /
  `InventoryItem.QuantityPerPackage.Required`); không gửi → dùng quy cách mặc định của vật tư (hành vi cũ). Số lượng tồn = `packageQuantity × quantityPerPackage`,
  đơn giá vốn tính theo đơn vị tồn (WAC không đổi công thức). Đơn vị không tồn tại → 404 `Unit.NotFound`; ngưng dùng → 409 `InventoryItem.PackageUnitInactive`;
  trùng đơn vị tồn mà `quantityPerPackage` ≠ 1 → 400 `InventoryItem.InvalidPackageSize`. Response vẫn 200 rỗng.
- ➕ **ADDED** — field đọc: `InventoryItemDto` thêm `purchasePackageUnitId`, `purchasePackageUnitName`, `conversionFactorLocked` (boolean, `true` khi đã có lần nhập kho);
  `InventoryMovementDto` thêm `packageUnitId`, `packageUnitName`, `quantityPerPackage` (lần nhập cũ có `packageQuantity`: `quantityPerPackage` được điền lại từ dữ liệu,
  `packageUnitId` = `null`; nhận hàng HTX: cả hai `null`); `LocalInventoryItemDto` thêm `purchasePackageUnitId`. `purchasePackage` trong các DTO đọc giữ nguyên (dữ liệu cũ).
- ➕ **ADDED** 10 mã lỗi: Domain `InventoryItem.ConversionFactorLocked` (409), `InventoryItem.DuplicateName` (409), `InventoryItem.InvalidPackageSize` (400),
  `InventoryItem.PackageUnitInactive` (409); Application (`validationErrors[].code`) `InventoryItem.PurchasePackageUnitId.InvalidValue`,
  `InventoryItem.ConversionFactor.RequiresPackageUnit`, `InventoryItem.PackageUnitId.InvalidValue`, `InventoryItem.PackageUnitId.Required`,
  `InventoryItem.QuantityPerPackage.Required`, `InventoryItem.QuantityPerPackage.OutOfRange`.
- 🔧 **CHANGED** — `InventoryItem.PurchasePackage.TooLong` không còn phát ra (field đã bỏ) và đã gỡ khỏi khai báo lỗi của các operation; mã vẫn còn trong catalog.
- **Schema dùng chung:** không operation, schema hay mã lỗi nào bị xoá hoặc đổi tên. Đổi 7 schema: `CreateInventoryItemRequest`, `UpdateInventoryItemRequest`,
  `CreateLocalMaterialRequest` (−`purchasePackage`, +`purchasePackageUnitId`), `RecordMaterialStockReceiptRequest`, `InventoryItemDto`, `InventoryMovementDto`,
  `LocalInventoryItemDto` (chỉ thêm field). Khai báo lỗi đổi ở 6 operation `InventoryItems_*` nêu trên. Catalog lỗi 1.135 mã (+10: Domain +4, Application +6).
- **FE:** `api:sync` theo hash trên. Form vật tư chọn đơn vị bao + nhập hệ số (khoá ô hệ số khi `conversionFactorLocked`); form nhập kho cho chọn cỡ bao khác mặc định;
  hiển thị 409 `InventoryItem.DuplicateName`, `InventoryItem.ConversionFactorLocked`, `InventoryItem.PackageUnitInactive` theo `errorCode`.

### 2026-12-02 — FE-05: sắp xếp danh sách mặt hàng tồn kho (`InventoryItems_GetItems`)

> Nhánh `feat/fe05-inventory-sort` (tách từ `develop` `27622ce`). SPEC `feat-inventory-costing` v1.12.0 §21.
> **`openapi.json` SHA-256:** `36C15FDE73B22756DB71FAEAEA1A0C7891E9C4C99C71274B96559C33C6AAB229` (3,745,142 byte, 236 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. **Thay thế** hash `91A4BF8C…D095` của mục 2026-12-01 bên dưới.

- ➕ **ADDED** 2 query tuỳ chọn cho `GET /api/orchards/{orchardId}/inventory-items` (`InventoryItems_GetItems`):
  - `sortBy` — enum `InventoryItemSortField`: `ItemName`, `ItemType`, `Status`, `OnHandQuantity`, `AvailableQuantity`.
  - `sortDirection` — enum `SortDirection`: `Asc`, `Desc`.
  - Thiếu `sortBy` → `ItemName`; thiếu `sortDirection` → `Asc`. Không gửi cả hai → thứ tự cũ `ItemName ASC, Id ASC` (client hiện tại không đổi hành vi).
  - Khoá phụ: với cột khác `ItemName`, xếp tiếp `itemName` tăng dần; cuối cùng `id` tăng dần. Khoá phụ **không** đổi theo `sortDirection`.
  - `AvailableQuantity` xếp theo đúng giá trị `availableQuantity` trả về (vật tư = tồn − giữ chỗ; công cụ = pool khả dụng). Công cụ luôn có `onHandQuantity` = 0.
  - Response, quyền (chỉ chủ vườn, vườn người khác 404) và các endpoint khác không đổi.
- ➕ **ADDED** 2 mã validation (`validationErrors[].code`, kèm 400 `Common.ValidationFailed`): `InventoryItem.SortBy.InvalidValue`, `Common.SortDirection.InvalidValue`.
  Giá trị chữ không thuộc enum (vd. `sortBy=Foo`, `sortDirection=Up`) bị model binding từ chối trước: `Common.InvalidInputType` với `field` = `sortBy`/`sortDirection`.
- **Schema:** thêm `InventoryItemSortField`, `SortDirection`; danh sách `enum` của hai schema có phần tử `null` vì chỉ dùng ở tham số tuỳ chọn. Không operation, schema
  hay mã lỗi nào bị xoá hoặc đổi tên; catalog lỗi 1.125 mã (+2, Application 650).
- **FE:** `api:sync` theo hash trên. Màn danh sách kho gửi `sortBy`/`sortDirection` (map `'ASC'|'DESC'` của `app-filter` → `Asc`/`Desc`).

### 2026-12-04 — Hợp nhất `origin/develop` (`291f8bf`, FE-06 Harvest & `improve-batch-1`) vào Issue #48 (B6)
- Đồng bộ hợp đồng OpenAPI hợp nhất trên `feat/issue-48-business-codes-names` giữ nguyên B6 (bỏ năm mã danh mục khỏi hợp đồng công khai và FK) đồng thời tích hợp đầy đủ các endpoint/DTO mới từ `origin/develop` (`291f8bf`).
- Quy mô hợp đồng hợp nhất đã kiểm chứng qua `HQSCare.ArchitectureTests` và OpenAPI build Release:
  - Tổng số operations: `249` (`240` trên nhánh nguồn + `9` endpoint create-by-name bổ sung của Issue #48); tổng số operations có request body: `122` (`118` + `4`).
  - Tổng số mã lỗi catalog (`OpenApiErrorCatalogIntegrityTests`): `1,145` mã toàn catalog (`1,134` mã ngoài nhóm G6/staging: `460` Domain, `662` Application, `12` Api).
  - Snapshot `src/Api/openapi.json`: `3,888,363` bytes, UTF-8 không BOM, LF, `SHA-256=4BC67867F4EAEC9FF4B9E432527DBC72902D8E06E9AE37BB696A5438D94B437B`.
  - Migration Expand đồng bộ lại ngay sau `20261203040419_AddInputCampaignRegistrationDetails`: `20261204185103_ExpandNormalizedNameKeys`.

### 2026-11-30 — Issue #48 (B6): Bỏ năm mã danh mục khỏi hợp đồng hiện tại

- 💥 **BREAKING:** API hiện tại không còn nhận hoặc trả mã nghiệp vụ vườn, khu, luống, loại quả và giống. Điều này áp dụng cả route cũ lẫn các response lồng trong bản đồ, thống kê, cây/lịch sử, nhu cầu/phân bổ/giao nhận, danh sách chăm sóc, chi phí, dashboard và cổng nhân công. Dùng tên để hiển thị/tìm kiếm; dùng GUID làm giá trị chọn, bộ lọc, quan hệ và liên kết. `Location` tiếp tục trỏ đến chi tiết theo GUID. Không có `/v2` hoặc route thay thế nhận mã.
- POST cấp mã nội bộ; trường JSON cũ gửi thừa không đổi mã đã lưu và không còn lỗi validation theo các field mã đã bỏ. Xung đột tên trả `409` với `*.NameAlreadyExists` theo danh mục/phạm vi áp dụng, không tiết lộ mã đã cấp. Các route `by-name` và `name-options` hiện có vẫn dùng được; giữ `rowVersion` và quyền hiện có.
- `GET /api/orchardmap/search` và `GET /api/orchards/{orchardId}/spatial-summary` chỉ lọc loại quả bằng `fruitTypeId` (GUID, kết hợp AND). Tham số cũ `fruitType` trả `400` ProblemDetails với `Common.FruitType.Unsupported` trong `validationErrors` trên request hợp lệ đã qua phân quyền và kiểm quyền sở hữu khi áp dụng. GUID hợp lệ nhưng không tồn tại trả nhóm rỗng ở search, hoặc `404 FruitType.NotFound` ở summary. `filterApplied` và `locateCriteria` dùng `fruitTypeId` cho bộ lọc cây; cập nhật cả URL lưu sẵn và luồng summary → locate.
- `UnpublishedOrchards` dùng tên vườn, không dùng mã ở `subtitle`. Danh sách và kết quả tìm kiếm liên quan dùng thứ tự theo tên và ID thay cho mã; kiểm lại vị trí phân trang sau khi nâng cấp. Không đổi mã đơn vị/lô/chứng từ, `positionCode` hoặc `plantCode` biểu diễn số vị trí. Cột SQL, allocator và lịch sử vẫn giữ nội bộ.
- Mục này thay các mô tả giữ tương thích mã trên hợp đồng của năm danh mục ở các mục 27–29/11 dưới đây. Chưa phát hành hay đồng bộ FE.

### 2026-11-29 — Issue #48: Xung đột tên chuẩn hóa khi bật ràng buộc Enforce

- ➕ **ADDED:** Schema Enforce trả `409 application/problem+json` với `MemberOrchard.NameAlreadyExists` khi POST `/api/member-orchards-register` hoặc PUT `/api/member-orchards/{id}` trùng tên toàn HTX; `Zone.NameAlreadyExists` khi tạo hoặc đổi tên khu trong cùng vườn; `PlantingRow.NameAlreadyExists` khi tạo luống qua route legacy/by-name hoặc đổi tên luống trong cùng khu.
- `FruitType.NameAlreadyExists` và `Variety.NameAlreadyExists` giữ nguyên mã. Không thay route, shape lỗi hay mã lỗi legacy; xung đột chỉ về tên không tiết lộ mã tự sinh trên luồng tạo theo tên. Các ràng buộc tên mới chưa bật khi chỉ chạy schema Expand/Bridge.

### 2026-11-29 — Issue #48: Từ chối U+FFFE trong tên tạo/đổi

- 🔧 **CHANGED:** Các route tạo/đổi tên vườn, khu, luống, loại quả và giống (gồm route legacy và theo tên) trả `400 application/problem+json` khi tên chứa U+FFFE sau model binding. Root vẫn là `Common.ValidationFailed`; `validationErrors[]` dùng mã theo trường:
  - `orchardName`: `MemberOrchard.OrchardName.InvalidUnicode`
  - `zoneName`: `Zone.ZoneName.InvalidUnicode`
  - `rowName`: `PlantingRow.RowName.InvalidUnicode`
  - `name`: `FruitType.Name.InvalidUnicode` hoặc `Variety.Name.InvalidUnicode`.
- Không đổi route, schema response, quy tắc binding hay quyền. U+FFFD hợp lệ không bị từ chối bởi quy tắc mới.

### 2026-11-28 — Issue #48: Tạo và chọn loại quả, giống theo tên

- 💥 **BREAKING theo quy ước thêm route; không đổi client cũ:** `POST /api/fruit-types/by-name` và `POST /api/varieties/by-name` dành cho Đại diện HTX, không nhận mã; tạo giống cần `fruitTypeId` hợp lệ. Thành công trả `201`, ID và `Location` trỏ tới chi tiết hiện có.
- `GET /api/fruit-types/name-options` và `GET /api/varieties/name-options` dành cho Đại diện HTX và Chủ vườn. Kết quả phân trang, chỉ tìm theo tên, sắp theo tên rồi ID, trả `rowVersion` nhưng không trả `code`. Tra cứu giống có thể lọc theo `fruitTypeId`.
- Tiếp tục dùng PUT hiện có với ID và `rowVersion`. Đã sinh OpenAPI cho bốn route bằng MSBuild `GenerateOpenApiDocuments`; chưa phát hành hay đồng bộ FE.

> Snapshot `openapi.json`: 234 operations, 3.668.903 byte, SHA-256 `6FD5221D351FDC4522FAD90DF0589F86F3563790FDA7945DEAC190B8A7858B18`. So với snapshot 230 operations trước đó, chỉ thêm bốn route và schema mới; không đổi operation hoặc schema cũ.

### 2026-11-27 — Issue #48: Lọc bản đồ và thống kê vườn theo ID loại quả

- ➕ **ADDED:** `GET /api/orchard-map/search` và `GET /api/orchards/{orchardId}/spatial-summary` nhận thêm `fruitTypeId` (GUID tùy chọn), áp dụng cùng các bộ lọc hiện có theo AND. ID không khớp cho nhóm rỗng ở map search; ID loại quả không tồn tại trả `404 FruitType.NotFound` ở summary sau kiểm quyền sở hữu.
- Summary chỉ trả `fruitTypeId` trong `filterApplied` và tiêu chí định vị cây khi request dùng GUID. Không đổi physical occupancy, tiêu chí định vị vùng/luống/vị trí hay JSON khi không gửi ID. Delta có trong snapshot OpenAPI 234 operations ở trên.

### 2026-11-27 — Issue #48: Tạo và tra cứu luống theo tên

- 💥 **BREAKING theo quy ước thêm route; không đổi client cũ:** `POST /api/orchards/{orchardId}/zones/{zoneId}/rows/by-name` nhận tên và GeoJSON LineString, trả `201` cùng ID, hình học, `rowVersion` và `Location`. `GET /api/orchards/{orchardId}/zones/{zoneId}/rows/name-options` tìm theo tên, sắp theo tên rồi ID và phân trang. Hai response mới không trả `rowCode`; `Location` trỏ tới chi tiết legacy.
- Giữ quyền chủ vườn, hình học và audit; dùng PUT hiện có với ID và `rowVersion`. Không đổi các route cũ hoặc thứ tự vị trí cây. Delta có trong snapshot OpenAPI 234 operations ở trên; chưa đồng bộ FE.

### 2026-11-27 — Issue #48: Tra cứu khu theo tên

- 💥 **BREAKING theo quy ước thêm route; không đổi client cũ:** `GET /api/orchards/{orchardId}/zones/name-options` dành cho chủ vườn, tìm theo tên và trả danh sách phân trang gồm ID khu, ID vườn, tên, polygon và `rowVersion`, không trả `zoneCode`. Mặc định trang 1, kích cỡ 10; sắp xếp theo tên rồi ID.
- Không dùng route phân trang này thay cho tập bản đồ đầy đủ. `/zones`, `/zones/all`, chi tiết và POST/PUT cũ không đổi. Delta có trong snapshot OpenAPI 234 operations ở trên; chưa dùng mục này để đồng bộ FE.

### 2026-11-27 — Issue #48: Đường tạo và chọn đơn vị tính theo tên

- 💥 **BREAKING theo quy ước thêm route; không đổi client cũ:** `POST /api/units/by-name` nhận tên và mô tả, trả `201` cùng ID và `Location`. `GET /api/units/name-options` tìm theo tên, trả danh sách phân trang gồm ID, tên, mô tả, trạng thái và `rowVersion`, không trả `code`.
- Dùng ID khi gửi nghiệp vụ hoặc sửa đơn vị. Mã quy đổi hiện có không đổi; mã tự cấp cho đơn vị mới không hàm ý đơn vị khối lượng. Các route và schema Unit cũ không đổi. Đồng bộ FE sau khi có revision hợp đồng đã công bố; chưa deploy hoặc sync ở lượt này.

### 2026-11-27 — Issue #48 / UC-010: Đăng ký vườn không cần nhập mã

- 💥 **BREAKING (đổi tính bắt buộc theo quy ước hợp đồng; client cũ vẫn được hỗ trợ):** `POST /api/member-orchards-register` nhận `orchardCode` tùy chọn và cho phép `null`. Khi bỏ trường hoặc gửi `null`, server cấp mã `BRIDGED_` kèm 32 ký tự hex in hoa. Mã gửi tường minh vẫn được chuẩn hóa như trước; chuỗi rỗng/toàn khoảng trắng vẫn trả 400 và mã trùng vẫn trả 409.
- Không đổi `targetOwnerId`, quyền đăng ký, cấu trúc `201 Created`, `Location` hay trường `orchardCode` trong response.

### 2026-12-04 — FE-01: lý do phân bổ lần đầu và chỉnh sửa

> **`openapi.json` SHA-256:** `9732DB0773D5CABC0A5C94926D653EA5A08360F2D08002A3FA597EDA7DE71098` — giữ nguyên snapshot 240 operation, 119 operation có request body đã công bố bên dưới. Chỉ đổi điều kiện validation theo trạng thái hiện tại; không đổi DTO, errorCode, response shape, DB hoặc migration. Artifact nguồn vẫn là commit `b4bc8a742b3b47a56e7fc091fa2cb619be8f9a5e`; thay đổi hành vi BE của mục này đang ở working tree sau commit nguồn, chưa xác nhận deploy.

- 🔧 **CHANGED** `PUT /api/input-campaigns/{campaignId}/allocations` (`InputDemands_SetAllocations`): reason được bỏ trống nếu mọi dòng trong patch đều chưa có phân bổ (`AllocatedQuantity == null`). Gửi `reason: null` hoặc chuỗi trống khi không có lý do; schema request hiện hữu giữ nguyên.
- Khi patch chứa ít nhất một dòng đã phân bổ (`AllocatedQuantity.HasValue`), gồm **0** hoặc phân bổ tự động lúc chốt mua, reason bắt buộc không trắng. Các dòng không gửi trong patch không làm phát sinh yêu cầu lý do. Thiếu reason trả 400 `Common.ValidationFailed`, `validationErrors[].field = reason`, code `InputCampaign.Reason.Required`, trước mọi mutation của batch.
- Lý do vẫn tối đa **500 ký tự sau trim** cho cả lần đầu và chỉnh sửa; vượt giới hạn trả `InputCampaign.Reason.TooLong`. Version campaign, kiểm tổng lượng, hạn mức bàn giao và audit/UoW giữ nguyên.
- **FE:** chỉ bật required khi có dòng được chọn đã có allocatedQuantity khác null/undefined, không kiểm bằng `> 0` hoặc truthiness. FE còn validation bắt reason vô điều kiện cần cập nhật riêng; task này chỉ sửa BE. Nếu client đã sync đúng hash 240 operation thì không cần regenerate vì artifact không đổi.

### 2026-12-04 — FE-01: công bố snapshot sau merge main, UC-014 và review follow-ups

> **`openapi.json` SHA-256:** `9732DB0773D5CABC0A5C94926D653EA5A08360F2D08002A3FA597EDA7DE71098` (3788829 byte, UTF-8 no-BOM LF, **240 operation**, 119 operation có request body). Hash này là mốc đối chiếu mới nhất cho snapshot FE-01 hiện tại, thay thế mốc 236 operation ngày 2026-12-01 ở dưới khi sync bản bàn giao này.
> **Commit nguồn artifact:** `b4bc8a742b3b47a56e7fc091fa2cb619be8f9a5e`, path `src/Api/openapi.json`. Bytes working tree tại lúc công bố trùng bytes artifact đã commit tại revision này. Entry changelog bổ sung sau commit nguồn; không dùng riêng HEAD của changelog để suy ra revision artifact.

- **Phạm vi:** giữ 236 operation của main và bổ sung 4 operation FE-01 bên dưới. Các mục lịch sử FE-06/FE-03/FE-04 vẫn mô tả thay đổi của các snapshot cũ; dùng hash ở mục này để đối chiếu bản hợp nhất hiện tại.
- 💥 **BREAKING — UC-014:** `CreateCampaignInput.registrationStartDate` bắt buộc; `expectedDeliveryDate` cấp campaign tùy chọn. `CampaignSummaryDto`/`CampaignDetailDto` có `campaignCode`, `registrationStartDate`, `expectedDeliveryDate`; hai ngày legacy có thể null. Mã do BE sinh, không gửi trong request. Chi tiết ở mục UC-014 ngày 2026-12-03 bên dưới.
- ➕ **ADDED — CSV/chứng từ:**

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `GET /api/input-campaigns/{campaignId}/demand-summary/export` | `InputCampaigns_ExportDemandSummary` | 200 file `text/csv` |
  | `POST /api/input-documents/{targetType}/{targetId}` | `CoordinationDocuments_Upload` | 201 metadata + Location; request JSON base64 |
  | `GET /api/input-documents/{targetType}/{targetId}` | `CoordinationDocuments_GetPaged` | 200 metadata phân trang |
  | `GET /api/input-documents/{targetType}/{targetId}/{id}` | `CoordinationDocuments_Download` | 200 file `application/pdf`, `image/png` hoặc `image/jpeg` |

- 🔧 **CHANGED — hành vi FE-01:** publish tạo notification và gửi email best-effort sau commit; JOB-01 đóng đăng ký quá hạn; UC-022 quy đổi theo PurchasePackage/ConversionFactor đã xác minh, cùng đơn vị dùng hệ số 1. UC-022 không đổi request/response: `receivedQuantity` vẫn theo đơn vị campaign, mapping không xác định trả `InputHandover.IncompatibleInventoryItem`. Chi tiết ở mục review follow-ups ngày 2026-12-03 và [hướng dẫn FE](docs/fe01-frontend-implementation-guide.md).
- **Migration:** người dùng đã xác nhận chạy thành công `20261203040419_AddInputCampaignRegistrationDetails` trên DB của mình; không yêu cầu chạy lại để sync client. Không suy thành deploy mọi môi trường hoặc SQL/FE E2E đã đạt.
- **FE đợt A:** lấy đúng artifact từ commit nguồn hoặc file BE có bytes khớp hash trên; đối chiếu hash đầy đủ với mục mới nhất này rồi chạy pipeline `api:sync` hiện hữu. Regenerate toàn bộ client theo artifact 240 operation và review diff, dù đợt A chỉ triển khai UI campaign. Không cần ngoại lệ bỏ qua gate changelog/hash. Nếu bytes nguồn đổi, dừng và công bố lại snapshot trước sync.
- **Giới hạn công bố:** đây là công bố contract từ artifact đã commit, không phải xác nhận release/deploy. Kết quả build/kiểm contract offline của lần sửa merge nằm trong hồ sơ task; integration FE-01 bị chặn ở setup DB test riêng (SQL Server error 26). Lượt này chỉ sửa tài liệu, không sinh lại hoặc chỉnh JSON, không tự sync/sửa repo FE.

### 2026-12-01 — `feat/fe06-harvest` hợp nhất `develop` `24e167e` (PR #70: FE-03, FE-04, UC-064)

> Endpoint FE-06 (UC-078, UC-079, UC-082) vẫn **chưa có trên `develop`** cho tới khi PR của nhánh `feat/fe06-harvest` được merge.
> **`openapi.json` SHA-256:** `91A4BF8C8C85FA5D219A1B9586A456267C5B6BBC661E3A0FE5195009A810D095` (3,742,524 byte, 236 operation, 118 operation có request body) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. **Thay thế** hash ở mục UC-082 và các mục hợp nhất bên dưới cho nhánh này.

- 🔧 **CHANGED — không có thay đổi hợp đồng mới:** `openapi.json` = hợp đồng `develop` `24e167e` (225 operation, SHA-256 `693E4ABB…315E`) + 11 operation FE-06 của nhánh (6 `HarvestGrades_*`, 4 `HarvestRecords_*`, `CropSeasonResults_Get`). Các mục của hai bên bên dưới giữ nguyên nội dung, gồm cả thay đổi của `develop` ở endpoint và schema có sẵn.
- **Schema dùng chung:** so với `develop` `24e167e`: không operation, schema hay mã lỗi nào bị xoá; không operation nào bị sửa. Thêm 11 operation, 18 schema FE-06, 29 mã lỗi và 3 tag (`HarvestGrades`, `HarvestRecords`, `CropSeasonResults`). Chỉ hai phần có sẵn khác `develop`, đều đã ghi ở các mục FE-06 bên dưới: enum `CropSeasonStatus` bỏ phần tử `null` thừa (UC-082) và metadata của `HarvestRecord.SeasonClosed` (UC-079: `defaultHttpStatus` 400 → 409, `distinctions`). Catalog lỗi 1.123 mã (1.112 không tính G6 và staging: Domain 452, Application 648, Api 12).
- **FE:** nhánh FE `feat/fe06-harvest` cần `api:sync` lại bằng hash này.

### 2026-11-27 — UC-082 View Season Production Results: xem kết quả sản xuất mùa vụ

> Endpoint này **chưa có trên `develop`** (nhánh `feat/fe06-harvest`, FE-06 Harvest & Results).
> **`openapi.json` SHA-256:** `B8425CB5C649F8D2BA40581E552DAD02947DD78C77883667C9DAADE29E4212F6` (2,865,790 byte, 186 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. Thay thế hash của mục 2026-11-26 bên dưới.

- ➕ **ADDED** 1 endpoint (SPEC feat-harvest §12):

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `GET /api/crop-seasons/{cropSeasonId}/results` | `CropSeasonResults_Get` | 200 `CropSeasonProductionResultsDto` |

  Chỉ `OrchardOwner`, chỉ mùa vụ thuộc vườn của chính mình: mùa vụ không tồn tại hoặc của chủ khác → 404 `CropSeason.NotFound` (không phân biệt); HTX/Admin → 403;
  `cropSeasonId` rỗng → 400 `Common.ValidationFailed` với `validationErrors[].code = CropSeason.Id.Required`. Chỉ đọc, không ghi dữ liệu.
  - `CropSeasonProductionResultsDto { cropSeasonId, seasonName, zoneId, zoneName, varietyId, varietyName, status (CropSeasonStatus), startDate, endDate, asOfDate,
    isProvisional, hasHarvest, yield, financials, toolPurchaseSpending }`.
  - `yield` (`CropSeasonYieldResultsDto`): `{ harvestRecordCount, totalYieldKg, gradedQuantityKg, estimatedDiscardedQuantityKg, ungradedQuantityKg, grades }`;
    `grades[]` (`CropSeasonGradeYieldDto`): `{ harvestGradeId, gradeName, gradeOrder, gradeStatus (HarvestGradeStatus), quantityKg, percentageOfTotalYield }` — chỉ hạng
    có sản lượng, **gồm hạng `Retired`** (FE ghi chú theo `gradeStatus`), sắp `gradeOrder` → `gradeName` → `harvestGradeId`; phần trăm trên tổng sản lượng, 2 chữ số.
    `ungradedQuantityKg = totalYieldKg − gradedQuantityKg − estimatedDiscardedQuantityKg`. Khối lượng tính bằng kg, 4 chữ số thập phân.
  - `financials` (`CropSeasonFinancialResultsDto`): `{ recordedRevenue, revenueTransactionCount, verifiedConsumableCost, hasUnknownConsumableCost, recordedLaborCost,
    unrecordedLaborTaskCount, hasUnrecordedLaborCost, directExpenses, hasInconsistentCostAttribution, estimatedOperationalCost, estimatedMargin }`. Cách tính chi phí giống
    UC-085 (`CropSeasons_CompareCropSeasons`); `estimatedOperationalCost`/`estimatedMargin` = `null` khi có vật tư chưa có giá vốn hoặc chi phí gắn mâu thuẫn (FE hiển
    thị "chưa đủ dữ liệu chi phí" theo hai cờ); `hasUnrecordedLaborCost` chỉ là cảnh báo. Tiền 2 chữ số: `verifiedConsumableCost` làm tròn ToEven, chi phí = vật tư +
    nhân công + chi trực tiếp, margin = doanh thu − chi phí (số hiển thị luôn cộng khớp). **Estimated Margin là chỉ số ước tính, không phải lợi nhuận kế toán** (GBR-114).
  - `toolPurchaseSpending` (`ToolPurchaseSpendingDto`): `{ periodFrom, periodTo, purchaseCount, amount, hasUnknownAmount }` — chi mua công cụ **của cả vườn** trong kỳ
    `startDate`…`endDate` (mùa vụ đã đóng) hoặc `startDate`…`asOfDate` (hôm nay giờ VN), hiển thị riêng, **không** cộng vào chi phí hay margin (GBR-99/103);
    `amount = null` khi có lần mua chưa có số tiền. Hai mùa vụ chồng thời gian thấy cùng số — FE đặt nhãn "Chi mua công cụ của vườn trong kỳ".
  - `isProvisional = true` khi mùa vụ chưa `Closed` (FE hiện thông báo "kết quả tạm tính"); `hasHarvest = false` khi chưa ghi thu hoạch (vẫn 200, FE hiện thông báo
    "chưa ghi nhận thu hoạch").
- **Mã lỗi:** không có mã mới.
- 🔧 **CHANGED — schema dùng chung:** enum `CropSeasonStatus` đổi từ `["Active", "Closed", null]` thành `["Active", "Closed"]` (bộ sinh bỏ phần tử `null` thừa khi
  enum có thêm tham chiếu không nullable). `CostSummaryRowDto.cropSeasonStatus` vẫn nullable qua `oneOf: [{ type: null }, { $ref: CropSeasonStatus }]`; kiểu sinh ở FE
  không đổi ý nghĩa.
- **Schema dùng chung:** so `openapi.json` với `ca7d6ce`: thêm 1 operation, 5 schema (`CropSeasonProductionResultsDto`, `CropSeasonYieldResultsDto`, `CropSeasonGradeYieldDto`,
  `CropSeasonFinancialResultsDto`, `ToolPurchaseSpendingDto`), tag `CropSeasonResults`; không operation/schema nào bị xoá; schema có sẵn chỉ đổi enum `CropSeasonStatus` như trên.
  Hợp đồng UC-085 không đổi (bộ tính chi phí được tách dùng chung ở backend).
- **Lệch SDS (Report-4 Figure 4.107):** route `/api/crop-seasons/{cropSeasonId}/results` trên controller riêng thay cho `/api/cropseasons/{id}/results` của `CropSeasonsController`.
- **FE:** chạy `npm run api:sync` khi hash khớp; màn hình 8.1.3 dùng `isProvisional`, `hasHarvest`, hai cờ chi phí và `toolPurchaseSpending` riêng.

### 2026-11-26 — `feat/fe06-harvest` hợp nhất `develop` `5fd99b2` (FE-02, UC-031, công bố snapshot develop)

> Endpoint FE-06 (UC-078, UC-079) vẫn **chưa có trên `develop`** cho tới khi PR của nhánh `feat/fe06-harvest` được merge.
> **`openapi.json` SHA-256:** `CDDF3BED0B593AF941B5E19CEE8A8E045EA18425730E778DED250700E801ABBB` (2,853,308 byte, 185 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. **Thay thế** hash ở mục hợp nhất `50180a6` và mục UC-079 bên dưới cho nhánh này.

- 🔧 **CHANGED — không có thay đổi hợp đồng mới:** `openapi.json` = hợp đồng `develop` `5fd99b2` (175 operation, SHA-256 `96644F65…E78D`, FE `develop` đã sync) + 10 operation FE-06 của nhánh (6 `HarvestGrades_*`, 4 `HarvestRecords_*`). Các mục FE-02/UC-031 của `develop` bên dưới giữ nguyên nội dung.
- **Schema dùng chung:** so với `develop` `5fd99b2`: không operation, schema hay enum nào bị xoá hoặc sửa; chỉ thêm 10 operation, 13 schema FE-06 (`CreateHarvestGradeRequest`, `CreateHarvestGradeResponseDto`, `HarvestGradeDto`, `HarvestGradeStatus`, `RetireHarvestGradeRequest`, `UpdateHarvestGradeRequest`, `CorrectHarvestRecordRequest`, `HarvestGradeQuantityRequest`, `HarvestRecordDto`, `HarvestRecordGradeQuantityDto`, `PaginatedListOfHarvestRecordDto`, `RecordHarvestRequest`, `RecordHarvestResponseDto`), tag `HarvestGrades`/`HarvestRecords`, 29 mã lỗi FE-06 và `defaultHttpStatus` 409 của `HarvestRecord.SeasonClosed`. Catalog lỗi 953 mã (942 không tính G6 và staging: Domain 402, Application 530, Api 10).
- **FE:** nhánh FE `feat/fe06-harvest` nên merge FE `develop` trước rồi `api:sync` bằng hash này — diff file sinh so với FE `develop` chỉ gồm phần FE-06.

### 2026-11-26 — `feat/fe06-harvest` hợp nhất `develop` (UC-078/UC-079 + UC007–009, FE07)

> Endpoint FE-06 vẫn **chưa có trên `develop`** cho tới khi PR của nhánh `feat/fe06-harvest` được merge.
> **`openapi.json` SHA-256:** `942BDA9EBD9AD19D70ECB36DB54D932CF5B52C6466623261BCB86EC898177658` (2,459,173 byte, 154 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. Thay thế hash ở mục UC-079 bên dưới cho nhánh này.

- 🔧 **CHANGED — không có thay đổi hợp đồng mới:** `openapi.json` là hợp của 150 operation nhánh FE-06 (đến UC-079) và 4 operation mới của `develop` `50180a6` (PR #52, #59, #64). Các mục UC009, UC007, email đã xác minh, UC008, FE07 và tạo chủ vườn trước (2026-11-24 → 2026-11-26) bên dưới giữ nguyên nội dung, gồm các thay đổi 💥 **BREAKING** của `develop`.
- **Schema dùng chung:** không schema, enum hay operation nào bị sửa khi hợp nhất; Git tự gộp `openapi.json` và bản sinh lại lúc build trùng từng byte với bản gộp. Catalog lỗi gồm 881 mã (Domain 384 ngoài 4 mã G6, Application 483, Api 10).

### 2026-11-25 — UC-079 Record Harvest: ghi nhận thu hoạch và hiệu chỉnh

> Endpoint này **chưa có trên `develop`** (nhánh `feat/fe06-harvest`, FE-06 Harvest & Results).
> **`openapi.json` SHA-256:** `17356525DE1335783F404C39BAFBB6E3CF38AFB33C536B54FF156DAF75C5ED78` (2,401,969 byte, 150 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. Mục này bao toàn bộ hợp đồng tới thời điểm bàn giao (gồm UC-078).

- ➕ **ADDED** 4 endpoint (SPEC feat-harvest §11):

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `GET /api/crop-seasons/{cropSeasonId}/harvests?pageNumber=&pageSize=` | `HarvestRecords_GetList` | 200 `PaginatedList<HarvestRecordDto>` |
  | `GET /api/crop-seasons/{cropSeasonId}/harvests/{harvestRecordId}` | `HarvestRecords_GetById` | 200 `HarvestRecordDto` |
  | `POST /api/crop-seasons/{cropSeasonId}/harvests` | `HarvestRecords_Create` | 201 + `Location` + `RecordHarvestResponseDto { id }` |
  | `PUT /api/crop-seasons/{cropSeasonId}/harvests/{harvestRecordId}` | `HarvestRecords_Correct` | 200, body rỗng |

  Chỉ `OrchardOwner`, chỉ mùa vụ thuộc vườn của chính mình: mùa vụ không tồn tại hoặc của chủ khác → 404 `CropSeason.NotFound` (không phân biệt); HTX → 403. Lần thu hoạch không tồn tại hoặc thuộc mùa vụ khác → 404 `HarvestRecord.NotFound`. Hạng không tồn tại hoặc thuộc vườn khác → 404 `HarvestGrade.NotFound`. **Không có xoá** lần thu hoạch: ghi nhầm thì hiệu chỉnh.
  - Danh sách phân trang shape chuẩn (`items` + `metadata`), `pageNumber` ≥ 1 (mặc định 1), `pageSize` 1–100 (mặc định 20); thứ tự `harvestDate` giảm dần, rồi `id`.
  - `HarvestRecordDto`: `{ id, cropSeasonId, zoneId, harvestDate, measurementUnitId, measurementUnitCode, measurementUnitName, enteredQuantity, totalHarvestedQuantityKg, estimatedDiscardedQuantityKg, gradedQuantityKg, correctionReason, isCorrected, rowVersion, gradeQuantities: [{ harvestGradeId, gradeName, gradeOrder, gradeStatus, quantityKg }] }`. `gradeStatus` dùng enum có sẵn `HarvestGradeStatus`; `isCorrected = true` khi đã hiệu chỉnh ít nhất một lần, `correctionReason` là lý do lần gần nhất (mọi lần lưu ở lịch sử nội bộ, chưa có API xem).
  - Body ghi `RecordHarvestRequest { harvestDate, measurementUnitId, enteredQuantity, estimatedDiscardedQuantityKg?, gradeQuantities?: [{ harvestGradeId, quantityKg }] }`; hiệu chỉnh `CorrectHarvestRecordRequest { measurementUnitId, enteredQuantity, estimatedDiscardedQuantityKg?, gradeQuantities?, correctionReason, rowVersion }` (**không** đổi được ngày thu hoạch). Không gửi `zoneId` — zone lấy từ mùa vụ.
  - **Đơn vị:** `enteredQuantity` theo đơn vị chọn (`KG`, `TA` = 100 kg, `TAN` = 1000 kg); `estimatedDiscardedQuantityKg` và mỗi `gradeQuantities[].quantityKg` **tính bằng kg** — FE ghi nhãn "kg" ở các ô này. Dropdown đơn vị: lọc `GET /api/units` theo `code` ∈ {KG, TA, TAN} và `status = Active` (đơn vị chỉ seed ở dev). Dropdown hạng: `GET …/harvest-grades?status=Active` (UC-078); khi hiệu chỉnh hiển thị thêm các hạng đã có trên bản ghi (có thể đã `Retired`).
  - Quy tắc: ghi mới cần mùa vụ `Active` (Closed → 409 `HarvestRecord.SeasonClosed`); hiệu chỉnh được cả khi mùa vụ `Closed`, **luôn** bắt buộc `correctionReason` (1–500 ký tự); ngày thu hoạch ≤ hôm nay giờ Việt Nam và ≥ ngày bắt đầu mùa vụ; không bắt buộc dòng hạng; tối đa 50 dòng, mỗi hạng một dòng; tổng hạng + bỏ đi ≤ tổng (kg); số lượng > 0, tối đa 4 chữ số thập phân; đơn vị `Inactive` không chọn được cho lần ghi mới hay đổi sang khi hiệu chỉnh (giữ đơn vị cũ thì được); hiệu chỉnh giữ/đổi số lượng hạng đã `Retired` có sẵn trên bản ghi được, thêm hạng `Retired` mới thì không; `rowVersion` cũ → 409 `Common.ConcurrencyConflict`.
  - **Lỗi** (ProblemDetails): 400 `Common.ValidationFailed` với `validationErrors[].code` ∈ 14 mã mới (`HarvestRecord.CropSeasonId.Required`, `HarvestRecord.Id.Required`, `HarvestRecord.HarvestDate.Required`, `HarvestRecord.HarvestDate.InFuture`, `HarvestRecord.MeasurementUnitId.Required`, `HarvestRecord.EnteredQuantity.Required`, `HarvestRecord.GradeQuantities.TooMany`, `HarvestRecord.GradeQuantitiesHarvestGradeId.Required`, `HarvestRecord.GradeQuantitiesHarvestGradeId.Duplicate`, `HarvestRecord.GradeQuantitiesQuantityKg.Required`, `HarvestRecord.CorrectionReason.Required`, `HarvestRecord.CorrectionReason.TooLong`, `HarvestRecord.RowVersion.Required`, `HarvestRecord.RowVersion.InvalidFormat`) hoặc `Common.PageNumber.OutOfRange`/`Common.PageSize.OutOfRange`; 400 `errorCode` Domain: `HarvestRecord.HarvestDateBeforeSeasonStart`, `HarvestRecord.InvalidMassUnit`, `HarvestRecord.EnteredQuantityMustBePositive`, `HarvestRecord.EnteredQuantityScaleExceeded`, `HarvestRecord.EnteredQuantityExceedsAllowedRange`, `HarvestRecord.NormalizedQuantityOverflow`, `HarvestRecord.GradeQuantityMustBePositive`, `HarvestRecord.GradeQuantityScaleExceeded`, `HarvestRecord.GradeQuantityExceedsAllowedRange`, `HarvestRecord.DiscardedQuantityMustBeNonNegative`, `HarvestRecord.DiscardedQuantityScaleExceeded`, `HarvestRecord.DiscardedQuantityExceedsAllowedRange`, `HarvestRecord.AccumulationOverflow`, `HarvestRecord.ExceedsTotalHarvested`, `HarvestRecord.GradeVarietyMismatch`, `HarvestRecord.RetiredGradeNotAllowedForNewSelection`; binding `Common.InvalidJsonFormat`/`Common.InvalidInputType`; 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 `CropSeason.NotFound`, `HarvestRecord.NotFound`, `Unit.NotFound`, `HarvestGrade.NotFound`; 409 `HarvestRecord.SeasonClosed`, `HarvestRecord.MeasurementUnitInactive`, `Common.ConcurrencyConflict`; 415 `Common.UnsupportedMediaType` (POST/PUT).
- ➕ **ADDED — mã lỗi:** 14 mã validation + 2 mã Domain (`HarvestRecord.HarvestDateBeforeSeasonStart` 400, `HarvestRecord.MeasurementUnitInactive` 409). Tổng catalog 869 mã (865 không tính 4 mã G6: Domain 375, Application 480, Api 10).
- 🔧 **CHANGED — metadata mã lỗi:** `HarvestRecord.SeasonClosed` đổi `defaultHttpStatus` 400 → **409** trong `x-error-catalog` (mã chưa từng được endpoint nào trả trước UC-079, nên không ảnh hưởng FE hiện có).
- **Schema dùng chung:** không schema, enum hay operation có sẵn nào đổi (so `openapi.json` với `86c539d`: chỉ thêm 4 operation, 7 schema `CorrectHarvestRecordRequest`, `HarvestGradeQuantityRequest`, `HarvestRecordDto`, `HarvestRecordGradeQuantityDto`, `PaginatedListOfHarvestRecordDto`, `RecordHarvestRequest`, `RecordHarvestResponseDto`, tag `HarvestRecords`, 16 mã mới trong `x-error-catalog` và đổi `defaultHttpStatus` của `HarvestRecord.SeasonClosed`). Request cũ không bị ảnh hưởng.
- **Lệch SDS (Report-4 Figure 4.103/4.104):** route theo mùa vụ thay cho `POST/PUT /api/harvests` có `seasonId`/`zoneId` trong body; thêm GET danh sách/chi tiết; cân bằng sản lượng do Domain trả `HarvestRecord.ExceedsTotalHarvested` (SDS kiểm ở validator); hiệu chỉnh nhận thêm đơn vị. SDS sẽ cập nhật theo code.
- **FE:** chạy `npm run api:sync` khi hash khớp; thêm bản dịch 16 mã mới; MSG-64 ứng với `HarvestRecord.CorrectionReason.Required`.

### 2026-11-24 — UC-078 Configure Harvest Grades for Variety: cấu hình hạng thu hoạch theo giống

> Endpoint này **chưa có trên `develop`** (nhánh `feat/fe06-harvest`, mở FE-06 Harvest & Results).
> **`openapi.json` SHA-256:** `AF1668CF539EBF441FB6A763F8226F31E3839C0463D2D0E3764538BF20BA3581` (2,324,851 byte, 146 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. Mục này bao toàn bộ hợp đồng tới thời điểm bàn giao.

- ➕ **ADDED** 6 endpoint (FE-06 Harvest & Results, SPEC feat-harvest §10):

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `GET /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades` | `HarvestGrades_GetList` | 200 `HarvestGradeDto[]` |
  | `GET /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}` | `HarvestGrades_GetById` | 200 `HarvestGradeDto` |
  | `POST /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades` | `HarvestGrades_Create` | 201 + `Location` + `CreateHarvestGradeResponseDto { id }` |
  | `PUT /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}` | `HarvestGrades_Update` | 200, body rỗng |
  | `POST /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}/retire` | `HarvestGrades_Retire` | 200, body rỗng |
  | `DELETE /api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades/{gradeId}?rowVersion=` | `HarvestGrades_Delete` | 200, body rỗng |

  Chỉ `OrchardOwner`, chỉ vườn của chính mình: vườn người khác hoặc không tồn tại → 404 `MemberOrchard.NotFound` (không phân biệt); HTX → 403. Giống chỉ cần có trong danh mục dùng chung (không cần vườn đang trồng); không có → 404 `Variety.NotFound`. Hạng không tồn tại hoặc thuộc vườn/giống khác → 404 `HarvestGrade.NotFound`.
  - Danh sách: query `status` tuỳ chọn (`Active` | `Retired`; bỏ trống = tất cả); không phân trang (tối đa 50 hạng mỗi vườn + giống); thứ tự `gradeOrder` tăng, rồi `gradeName`, rồi `id`. Dropdown chọn hạng cho thu hoạch/doanh thu (UC-079/080) nên gọi `?status=Active`.
  - `HarvestGradeDto`: `{ id, varietyId, gradeName, gradeOrder, description, status, isUsed, rowVersion }`. `isUsed = true` khi hạng đã được dùng trong thu hoạch, doanh thu hoặc bản công bố HTX — FE hiện nút **Về hưu** thay cho **Xoá**.
  - Body tạo `CreateHarvestGradeRequest { gradeName, gradeOrder, description }`; sửa `UpdateHarvestGradeRequest { gradeName, gradeOrder, description, rowVersion }`; về hưu `RetireHarvestGradeRequest { rowVersion }`. `gradeName` bắt buộc, trim, tối đa 50 ký tự; `gradeOrder` bắt buộc, số nguyên 1–1000 (được trùng); `description` tuỳ chọn, tối đa 500 ký tự, rỗng → null. Xoá gửi `rowVersion` (base64) ở query.
  - Quy tắc: tên duy nhất trong vườn + giống, **tính cả hạng đã về hưu**, không phân biệt hoa thường → 409 `HarvestGrade.DuplicateName`; tối đa 50 hạng (mọi trạng thái) → 409 `HarvestGrade.LimitExceeded`; tạo hạng cho giống đã ngừng dùng → 409 `Variety.Inactive` (xem/sửa/về hưu/xoá vẫn được); sửa áp dụng cho cả hạng `Active` lẫn `Retired`, không đổi trạng thái; về hưu hạng đã về hưu → 409 `HarvestGrade.AlreadyRetired`; **không có** kích hoạt lại; xoá chỉ khi hạng chưa dùng, đã dùng → 409 `HarvestGrade.CannotDeleteReferenced` (gợi ý về hưu); `rowVersion` cũ → 409 `Common.ConcurrencyConflict`.
  - **Lỗi** (ProblemDetails): 400 `Common.ValidationFailed` với `validationErrors[].code` ∈ 11 mã mới (`HarvestGrade.OrchardId.Required`, `HarvestGrade.VarietyId.Required`, `HarvestGrade.Id.Required`, `HarvestGrade.GradeName.Required`, `HarvestGrade.GradeName.TooLong`, `HarvestGrade.GradeOrder.Required`, `HarvestGrade.GradeOrder.OutOfRange`, `HarvestGrade.Description.TooLong`, `HarvestGrade.RowVersion.Required`, `HarvestGrade.RowVersion.InvalidFormat`, `HarvestGrade.Status.InvalidValue`); binding `Common.InvalidJsonFormat`/`Common.InvalidInputType`; 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 `MemberOrchard.NotFound`, `Variety.NotFound`, `HarvestGrade.NotFound`; 409 `HarvestGrade.DuplicateName`, `HarvestGrade.LimitExceeded`, `HarvestGrade.AlreadyRetired`, `HarvestGrade.CannotDeleteReferenced`, `Variety.Inactive`, `Common.ConcurrencyConflict`; 415 `Common.UnsupportedMediaType` (POST/PUT có body).
- ➕ **ADDED — enum công khai mới:** `HarvestGradeStatus` (`Active`, `Retired`).
- ➕ **ADDED — mã lỗi:** 11 mã validation + 2 mã Domain (`HarvestGrade.AlreadyRetired`, `HarvestGrade.LimitExceeded`). Tổng catalog 853 mã (849 không tính 4 mã G6: Domain 373, Application 466, Api 10).
- **Schema dùng chung:** không schema, enum hay operation có sẵn nào đổi (so `openapi.json` với `e1de5c3`: chỉ thêm 6 operation, 6 schema `CreateHarvestGradeRequest`, `CreateHarvestGradeResponseDto`, `HarvestGradeDto`, `HarvestGradeStatus`, `RetireHarvestGradeRequest`, `UpdateHarvestGradeRequest`, 13 mã trong `x-error-catalog` và tag `HarvestGrades`). Request cũ không bị ảnh hưởng.
- **Lệch SDS (Report-4 Figure 4.101/4.102):** mỗi thao tác một endpoint theo vườn + giống thay cho batch `PUT /api/harvestgrades`; mã đã dùng là `HarvestGrade.CannotDeleteReferenced` (SDS ghi `InUse`); trùng tên trả 409 (SDS ghi 400). SDS sẽ cập nhật theo code.
- **FE:** chạy `npm run api:sync` khi hash khớp; thêm bản dịch 13 mã mới và nhãn `HarvestGradeStatus`.

### 2026-11-26 — INTEGRATED (Unified Delivery): Sync `origin/develop` (`5fd99b21` — `PR #59/#64/#65/#66/#69`) + `FE-03/FE-04` + `UC-064` + `SkiaSharp 3.119.1`

- ➕ **ADDED / 🔧 CHANGED — Hợp nhất hoàn chỉnh hai nhánh:** Tích hợp đầy đủ `FE-03/FE-04` (8 lát + `UC-064` Finding Photos + `DecoderWorker` `SkiaSharp 3.119.1`) cùng toàn bộ các thay đổi từ `origin/develop` (`5fd99b21`: `PR #59` FE-07, `PR #64` UC-007–009 email verified / SMTP reset link & `ToggleOrchardOwnerStatusRequest.Reason` bắt buộc, `PR #65` + `PR #66` + `PR #69` FE-02 hợp đồng đầu ra, chứng từ bàn giao, phân bổ, cam kết, giao nhận và thông báo).
- 📦 **Hợp đồng hợp nhất:** **`225` operations**, **`113` request-body operations** (`112` `[FromBody]` + `POST /api/contract-document-uploads` `multipart/form-data`), **`1,094` catalog codes** (`1,083` non-G6/non-staging: `448` Domain, `623` Application, `12` Api; `4` G6; `7` FE-02 staging).

> **`openapi.json` SHA-256:** `693E4ABB678D9B175DD02F1EB783E7FEBDAC9E00EFC547D265D76933211B315E` (3,574,419 byte, UTF-8 no-BOM LF, 225 operations, 113 request-body operations, 1,094 catalog codes) — sinh chính thức qua MSBuild `GenerateOpenApiDocuments` / `CopyOpenApiDocumentToContract` hậu sync `origin/develop`.

### 2026-11-26 — ADDED (Issue #68 / UC-064): Finding Photos & Cross-Platform `DecoderWorker` Hardening

- ➕ **ADDED** 2 endpoints trên `FindingsController` (`[Authorize(Roles = Roles.OrchardOwner)]`, không dùng `:guid` route constraints; nâng tổng số lên **190 operations** / **95** request-body operations, **1013** mã catalog):
  - `POST /api/orchards/{orchardId}/findings/{findingId}/photos` (`Findings_UploadPhoto`): upload `multipart/form-data` (`file`, tối đa `12 MiB`, hỗ trợ header `Idempotency-Key`), giải mã tĩnh `image/jpeg | image/png | image/webp` qua `DecoderWorker` (`SkiaSharp 3.119.1`), tái sử dụng bảng `TaskPhotoUploadReservations` (`DocumentKind.FindingPhoto = 5`), giới hạn tối đa 10 ảnh/Finding (`Finding.TooManyPhotos`), từ chối Finding đã `Resolved` (`409 Finding.AlreadyResolved`), ghi `ChangeHistory` (`Photos`) trong cùng SQL transaction; trả `201 Created` (`Location` + `FindingPhotoAttachmentDto`) hoặc `200 OK` khi idempotent replay.
  - `GET /api/orchards/{orchardId}/findings/{findingId}/photos/{photoId}` (`Findings_GetPhoto`): tải binary ảnh riêng tư kèm header `Cache-Control: private, no-store`, `X-Content-Type-Options: nosniff`, `Content-Disposition: inline`; trả `404 Finding.PhotoNotFound` khi thiếu/sai kind hoặc thiếu blob, `503 Storage.BlobUnavailable` khi lỗi storage I/O.
- 🔧 **CHANGED (tương thích ngược):** `FindingDetailDto` (`GET /api/orchards/{orchardId}/findings/{findingId}`) bổ sung `photos: FindingPhotoItemDto[]` (tối đa 10 phần tử, sắp xếp `uploadedAt ASC, id ASC`).
- ➕ **ADDED — mã lỗi:** `2` mã Domain (`Finding.PhotoNotFound`, `Finding.TooManyPhotos`) và `4` mã Application (`Finding.OrchardId.Required`, `Finding.FindingId.Required`, `Finding.PhotoId.Required`, `Finding.PhotoFile.Required`).
- 🔧 **CHANGED — khử trùng mã validation UC-050 (`CropSeason` Stage Review):** Đổi mã validation của `CropSeasonValidationCodes.ReasonRequired` / `ReasonTooLong` từ `CropSeason.Reason.Required` / `CropSeason.Reason.TooLong` sang `CropSeason.ReviewReason.Required` / `CropSeason.ReviewReason.TooLong` để không trùng với `AdjustCarePlanValidationCodes` (`UC-049` giữ nguyên `CropSeason.Reason.*`).

> **`openapi.json` SHA-256:** `6B20C225B44956066E330687771C40948E0B9C69B8E91BD465DBC9C677FA5FFC` (3,122,190 byte, UTF-8 no-BOM LF, 190 operation, 95 request-body operation, 1,013 catalog codes) — sinh chính thức qua MSBuild `GenerateOpenApiDocuments` / `CopyOpenApiDocumentToContract` trong Release build (`0 Warning(s), 0 Error(s)`).

### 2026-11-26 — INTEGRATED (FE-03 / FE-04): Hợp nhất 8 lát (#57 Worker Portal, #49 UC-049, #50 UC-057–058, #54 UC-051/054, #55 UC-050, #56 UC-063–066, #58 JOB-02/03, #67 UC-044/042 delta)

> Bản hợp nhất mã nguồn tại `D:/HQSCare_WT_Unified` (nhánh `feat/fe03-fe04-complete-integration`, base `868a3437`): tổng cộng **188 operations** (`94` request-body operations), **1005** mã catalog trong `x-error-catalog`. File `src/Api/openapi.json` đã hợp nhất sơ bộ toàn bộ paths/schemas/tags/error catalog và sẽ được Navigator build lại (`dotnet build -c Release`) để phát hành chính xác. DecoderWorker chuyển sang `SkiaSharp 3.119.1` (MIT) đa nền tảng Linux/Windows x64.

### 2026-11-26 — ADDED: Issue #57 Worker Portal API (O1–O7, W1–W19)

> Hợp đồng `src/Api/openapi.json` đã được MSBuild `GenerateOpenApiDocuments` / `CopyOpenApiDocumentToContract` sinh trên nhánh `feat/issue-57-worker-portal-api` (đã build solution `0 Error(s)`, đang chuẩn bị chạy xác minh test suites R1/R2).

- ➕ **ADDED** 26 operations (`7` Owner trên `/api/care-tasks/{id}/...` + `19` Worker Portal trên `/api/worker-portal/...`; nâng tổng số lên `166` operations / `82` request-body operations):
  - **Owner Worker Management (`CareTasks`):** `POST/GET /api/care-tasks/{id}/worker-invitation` (`O1` 201/200, `O2` 200), `POST /api/care-tasks/{id}/worker-invitation/revoke` (`O3` 200), `GET /api/care-tasks/{id}/worker-rejoin-requests` (`O4` 200 kèm `X-Task-RowVersion`), `POST /api/care-tasks/{id}/worker-rejoin-requests/{requestId}/approve` (`O5` 200), `.../deny` (`O6` 200), `POST /api/care-tasks/{id}/worker-rejoin-admission-reservations` (`O7` 200).
  - **Worker Bootstrap, Join & Rejoin (`WorkerPortal`):** `POST /api/worker-portal/bootstrap` (`W1` `[AllowAnonymous]`, 200 `WorkerJoin` JWT 5m + `admissionReceiptId`), `POST /api/worker-portal/tasks/{id}/join` (`W2` 201/200/202), `POST /api/worker-portal/tasks/{id}/rejoin-requests` (`W3` 202 `WorkerRecovery` JWT 15m), `GET /api/worker-portal/tasks/{id}/rejoin-requests/{requestId}` (`W4` 200), `POST /api/worker-portal/tasks/{id}/rejoin-requests/{requestId}/redeem` (`W5` body rỗng, 201/200 `WorkerTask` JWT 8h).
  - **Worker Operational, Photos & Complete (`WorkerPortal`):** `GET /api/worker-portal/tasks/{id}` (`W6` 200 + `X-Task-RowVersion`), `GET/POST /api/worker-portal/tasks/{id}/progress-updates` (`W7` 200, `W8` 201 + `X-Task-RowVersion`), `GET /api/worker-portal/tasks/{id}/resources` (`W9` 200), `GET /api/worker-portal/tasks/{id}/target-plants` (`W10` 200), `POST /api/worker-portal/tasks/{id}/photos` (`W11` `multipart/form-data`, `Idempotency-Key`, 201/200 `WorkerAttachmentDto`), `GET /api/worker-portal/tasks/{id}/photos/{photoId}` (`W12` binary `image/jpeg|png|webp`, `inline`, `no-store`, `nosniff`, gồm cả E3.O owner-origin referenced photos), `POST /api/worker-portal/tasks/{id}/complete` (`W13` 200 `WorkerCompleteTaskResponseDto` + `X-Task-RowVersion`).
  - **Completion Projection & Chunking (`WorkerPortal`, `Int64 <= 2^53 - 1`, `WorkerPortalPaginatedList`):** `GET .../completion-history` (`W14`), `.../current-completion` (`W15`), `.../current-completion/photos` (`W16`), `.../current-completion/text-chunks` (`W17`), `.../completion-history/{historyOrdinal}/photos` (`W18`), `.../completion-history/{historyOrdinal}/text-chunks` (`W19`), toàn bộ trả header bắt buộc `X-History-RowVersion` (`format: byte`) và `Cache-Control: no-store`.
- ➕ **ADDED — mã lỗi & profiles:** `10` mã Domain `StorageErrors` (`Storage.*`), `18` mã Domain `WorkerPortalErrors`, `28` mã Application `WorkerPortalValidationCodes`, `4` mã Application `CareTaskValidationCodes` (`PhotoAttachmentIds.Required`, `PhotoAttachmentIds.ExceedsLimit`, `CompletionNotes.MaxLength`, `FileSource.Required`), `2` mã Api `WorkerPortalApiErrorCodes` (`WorkerPortal.DuplicateField`, `WorkerPortal.UnknownField`), và `14` mã `CareTaskErrors.PhotoAttachment.*` (lớp con lồng nhau theo ADR-017/SPEC §9). Tổng catalog được khám phá qua `OpenApiErrorCatalogDiscovery`: `905` (`901` non-G6: Domain `401`, Application `488`, Api `12`).
- 🔧 **CHANGED — HTTP & Security:** Áp dụng `StrictWorkerPortalJson` (`16 KiB`, `MaxDepth 16`, từ chối trường trùng/lạ, `no-store`, `nosniff`), Redis fixed-window rate limits `C2` (`Retry-After`) + concurrent download lease `C3` (`1/sid, 2/task, 8/shared`, TTL `120s`, `90s` stream guard), `DecoderWorker` out-of-process (`SixLabors.ImageSharp 3.2.0`), hai pha ledger upload `StorageVolumeAccounting` / `DailyStorageIngestionLedger` / `TaskPhotoUploadReservation` / `WorkerPhotoBinding`, và CORS `WithExposedHeaders("Retry-After", "Location", "X-Task-RowVersion", "X-History-RowVersion")`.

> **`openapi.json` SHA-256:** `7B65584AFEE2330085FA0CC50076E9C881C972D2CD3CBF433042CABE8EC0498F` (2,685,088 byte, UTF-8 no-BOM LF, 166 operation, 82 request-body operation) — FE chỉ `api:sync` sau khi nhánh được nghiệm thu/hợp nhất và hash file nguồn trùng giá trị này.

### 2026-11-26 — UC-057 & UC-058: Thực thi CareTask phía Owner, Xác minh & Ảnh minh chứng riêng tư (Issue #50)

> **`openapi.json` SHA-256:** `BE6DA937EFB9AE761E7D5F309BF8F18B328BFA3D87B063ADCFBF1CE0904D99CE` (2,408,624 byte, 149 operation, 77 request body operation) — FE chỉ `api:sync` từ snapshot khi hash khớp và đã duyệt cập nhật pin.

- ➕ **ADDED** 6 endpoint (`CareTasksController`, chỉ `OrchardOwner`, kiểm tra quyền sở hữu `orchard.OwnerId == currentUser.Id`, trả `404 CareTask.NotFound` nếu không khớp hoặc không tồn tại):

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `POST /api/care-tasks/{id}/start` | `CareTasks_Start` | 200 `CareTaskActionResponseDto` |
  | `POST /api/care-tasks/{id}/photos` | `CareTasks_UploadPhoto` | 201 `AttachmentDto` + `Location` (`200` khi idempotent replay) |
  | `GET /api/care-tasks/{id}/photos/{photoId}` | `CareTasks_GetPhoto` | 200 private binary stream (`image/jpeg`, `image/png`, `image/webp`) |
  | `POST /api/care-tasks/{id}/complete` | `CareTasks_Complete` | 200 `CareTaskActionResponseDto` |
  | `POST /api/care-tasks/{id}/rework` | `CareTasks_Rework` | 200 `CareTaskActionResponseDto` |
  | `POST /api/care-tasks/{id}/verify` | `CareTasks_Verify` | 200 `CareTaskActionResponseDto` |

  - `POST /api/care-tasks/{id}/photos`: request `multipart/form-data` đúng một phần `file` (`1 KiB..10 MiB`, envelope tối đa `12 MiB` -> quá ngưỡng trả `413`), optional header `Idempotency-Key` tối đa `64` ký tự; giải mã kiểm tĩnh out-of-process, hỗ trợ `200 OK` cho idempotent replay, `409`/`410`/`422`/`429`/`503` (kèm `Retry-After: 5`)/`507`.
  - `GET /api/care-tasks/{id}/photos/{photoId}`: stream ảnh riêng tư kèm header bảo mật `Cache-Control: private, no-transform, max-age=86400`, `X-Content-Type-Options: nosniff`, `Content-Disposition: inline`.
  - `POST /api/care-tasks/{id}/complete`: đối chiếu 1..10 ảnh đã upload với `sp_getapplock` + CAS `Committed -> Referenced` trong cùng transaction `UnitOfWork`, chặn tái sử dụng ảnh lịch sử sau rework (`CareTask.PhotoAttachment.ReusedHistoricPhoto`).
  - `POST /api/care-tasks/{id}/verify` (và `OD-1` `GBR-52` ratified `2026-11-25`): đối chiếu vật tư/công cụ, tính `NextExpectedDate`, và nếu liên kết `ExpectedCare` thuộc `CareActionRecurrence.Recurring` thì rollover `ExpectedCare.ExpectedDate = task.NextExpectedDate.Value` trong cùng SQL transaction.
- ➕ **ADDED — DTOs mới:**
  - `StartCareTaskRequestDto` (`required`: `rowVersion`)
  - `CompleteCareTaskRequestDto` (`required`: `photoAttachmentIds`, `rowVersion`)
  - `RequestCareTaskReworkRequestDto` (`required`: `reworkReason`, `rowVersion`)
  - `VerifyCareTaskRequestDto` (`required`: `rowVersion`), `ResourceVerificationItemDto` (`required`: `inventoryItemId`)
  - `CareTaskActionResponseDto`, `AttachmentDto`
- ➕ **ADDED — mã lỗi mới (Domain & Application):**
  - **StorageErrors (`+10`):** `Storage.BlobUnavailable`, `Storage.DecoderBusy`, `Storage.IngressBusy`, `Storage.CapacityUnknownOrExceeded` (`503`/`507`), `Storage.DailyIngestionCeilingExceeded` (`429`), `Storage.LockTimeout`, `Storage.LockCancelled`, `Storage.LockFailed` (`500`), `Storage.DatabaseUnavailable`, `Storage.CommitAmbiguous`.
  - **CareTaskErrors (`+13` dưới `CareTask.PhotoAttachment.*` + `CareTask.CompletionReportRequired`, `ReworkReasonRequired`, `InvalidResourceQuantity`, `ToolQuantityMismatch`):** `DimensionsExceeded`, `AnimatedImagesNotAllowed`, `InvalidImageEnvelope`, `DecodeFailed`, `DecodeTimeout`, `StagingQuotaExceeded`, `InvalidAttachment`, `InvalidBinaryFormat`, `UnexpectedMultipartSection`, `ReusedHistoricPhoto`, `UploadInProgress` (`409`), `LeaseFencedOut` (`409`), `LeaseExpired` (`410`), `IdempotencyKeyPayloadMismatch` (`422`).
  - **CareTaskValidationCodes (`+11`):** `PhotoAttachmentIds.Required`, `PhotoAttachmentIds.ExceedsLimit`, `CompletionNotes.MaxLength`, `ReworkReason.Required`, `ReworkReason.MaxLength`, `ResourceVerifications.ItemInvalid`, `ActualVerifiedDate.FutureDate`, `TotalLaborCost.Invalid`, `TaskId.Required`, `PhotoId.Required`, `FileSource.Required`.
  - **Tổng catalog (`x-error-catalog`):** `887` unique codes (`883` non-G6: Domain `396`, Application `477`, Api `10`).
- **Hợp đồng tổng thể:** `149` operations, `77` request body operations (bao gồm `multipart/form-data` trên `CareTasks_UploadPhoto`), không thay đổi phá vỡ trên các endpoint trước đó.

### 2026-11-26 — Issue #56 (UC-063–066): Inspections, Findings, Observations, Resolution & Corrective Care Tasks

> Bản local trên nhánh `feat/issue-56-inspections-findings-corrective`, chờ Navigator verify toàn giải pháp và sinh `src/Api/openapi.json` bằng `-p:OpenApiGenerateDocuments=true` trước khi sync FE. Không suy ra trạng thái CI/deploy hoặc FE end-to-end.

- ➕ **ADDED** 9 endpoint lõi (role `OrchardOwner`, kiểm tra quyền sở hữu vườn trên mỗi request, trả 404 `MemberOrchard.NotFound` đồng nhất khi vườn không tồn tại hoặc thuộc chủ khác; không dùng inline `:guid` ở route nên tham số route sai định dạng trả `400 Common.InvalidInputType`):

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `POST /api/orchards/{orchardId}/inspections` | `Inspections_Create` | 201 + Location `InspectionDetailDto` |
  | `GET /api/orchards/{orchardId}/inspections` | `Inspections_GetPaged` | 200 `PaginatedList<InspectionSummaryDto>` |
  | `GET /api/orchards/{orchardId}/inspections/{inspectionId}` | `Inspections_GetById` | 200 `InspectionDetailDto` |
  | `POST /api/orchards/{orchardId}/findings` | `Findings_Create` | 201 + Location `FindingDetailDto` |
  | `GET /api/orchards/{orchardId}/findings` | `Findings_GetPaged` | 200 `PaginatedList<FindingSummaryDto>` |
  | `GET /api/orchards/{orchardId}/findings/{findingId}` | `Findings_GetById` | 200 `FindingDetailDto` |
  | `POST /api/orchards/{orchardId}/findings/{findingId}/observations` | `Findings_AddObservation` | 201 + Location `FindingObservationDto` |
  | `POST /api/orchards/{orchardId}/findings/{findingId}/resolve` | `Findings_Resolve` | 200 `FindingDetailDto` |
  | `POST /api/orchards/{orchardId}/findings/{findingId}/corrective-tasks` | `Findings_CreateCorrectiveTask` | 201 + Location `/api/care-tasks/{id}` `CareTaskCreatedResponseDto` |

- **Hợp đồng & Nghiệp vụ chính:**
  - `Inspections_Create` (`CreateInspectionRequest`): nhận `inspectionDate`, `scope` (`Zone` | `Row` | `Plant`, so khớp chính xác), một đích khớp scope (`targetZoneId` / `targetRowId` / `targetPlantId`), `result` (`NoAbnormality` | `AbnormalityFound`), `plannedCareActionId` tùy chọn (xác minh chuỗi sở hữu `CareAction -> SeasonalStage -> LifecycleStage -> VarietyLifecycle`), `notes`. `inspectionDate` tương lai theo ngày Việt Nam bị từ chối trước DB bằng root `400 Inspection.FutureDateNotAllowed` (không có child `validationErrors`).
  - `Inspections_GetPaged` & `Findings_GetPaged`: filter `pageNumber`/`pageSize` (`1..100`), `fromDate`/`toDate`, `scope`/`result` (Inspections) hoặc comma-separated `status` / `isUnresolved` / `affectedScope` (Findings). `status` chứa `Resolved` kèm `isUnresolved=true` trả `400 Finding.StatusFilter.Conflicting`. `NotesSnippet`/`DescriptionSnippet` cắt tối đa 150 ký tự + `"..."`.
  - `Findings_GetById` (`FindingDetailDto`): trả đầy đủ `description`/`notes`, `rowVersion` base64 8-byte, `observations` tối đa 50 (`ObservationItem`, kèm `totalObservationCount`/`isObservationListTruncated`) và `linkedCorrectiveTasks` tối đa 20 (`LinkedTaskItem`, kèm `totalCorrectiveTaskCount`/`isCorrectiveTaskListTruncated`).
  - `Findings_AddObservation` (`AddFindingObservationRequest` -> `FindingObservationDto`), `Findings_Resolve` (`ResolveFindingRequest` -> `FindingDetailDto`), `Findings_CreateCorrectiveTask` (`CreateCorrectiveCareTaskRequest` -> `CareTaskCreatedResponseDto`): dùng OCC token (`rowVersion` / `findingRowVersion`) và trả token mới (`updatedFindingRowVersion` / `rowVersion`). Token stale trả `409 Common.ConcurrencyConflict` trước khi kiểm tra trạng thái `Finding.AlreadyResolved`. Tạo corrective task kế thừa target từ finding, validate `plannedResources` (`CorrectivePlannedResourceInput`, decimal `(18,4)`, tool nguyên không phân số -> `400 CareTask.InvalidResourceQuantity`) và trả `shortageWarnings` (`CorrectiveResourceShortageWarningDto`: `inventoryItemId`, `shortageQuantity`).
- ➕ **ADDED — mã lỗi:** `1` Domain (`CareAction.NotFound` 404) và `45` Application validation codes (`5` `Common.*`, `5` `CareTask.*`, `12` `Inspection.*`, `23` `Finding.*`). Tổng catalog `889` unique codes (`885` non-G6: Domain `374`, Application `501`, Api `10`).

### 2026-11-26 — UC-051 Care Schedule Timeline & UC-054 Reschedule audit (nhánh cục bộ)

> Trạng thái hợp đồng: thay đổi trên nhánh cục bộ `feat/issue-54-care-schedule-timeline` (chưa gộp `develop`; đang chờ Navigator sinh lại `src/Api/openapi.json`).

- ➕ **ADDED** 2 endpoint chỉ đọc (FE-04 — UC-051 Unified Schedule Timeline):

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `GET /api/orchards/{orchardId}/care-schedule` | `Orchards_GetCareSchedule` | 200 `CareScheduleResponseDto` |
  | `GET /api/crop-seasons/{cropSeasonId}/care-schedule` | `CropSeasons_GetCareSchedule` | 200 `CareScheduleResponseDto` |

  Quyền: chỉ `OrchardOwner` (`[Authorize(Roles = Roles.OrchardOwner)]`), chỉ vườn/mùa vụ thuộc chủ vườn hiện tại (vườn/mùa vụ không tồn tại hoặc thuộc chủ khác → 404 `MemberOrchard.NotFound` / `CropSeason.NotFound`, không phân biệt; role khác → 403 `Auth.Forbidden`).
  - Query string: `cropSeasonId` (chỉ ở route `/api/orchards/{orchardId}/care-schedule`), `zoneId`, `stageId` (`Guid?`), `fromDate`, `toDate` (`DateOnly?` định dạng `yyyy-MM-dd`, so theo ngày Việt Nam UTC+7), `careType` (`Recurring` | `OneTime`, trim, không phân biệt hoa thường), `status` (chuỗi phân tách dấu phẩy gồm `Scheduled`, `InProgress`, `Completed`, `Verified`, `Cancelled`, `Planned`), `operationalState` (chuỗi phân tách dấu phẩy gồm `WaitingVerification`, `Overdue`, `Due`, `Normal`), `pageNumber` (mặc định `1`), `pageSize` (`1–100`, mặc định `20`).
  - DTO mới: `CareScheduleResponseDto` (`{ orchardId, orchardName, cropSeasonId, cropSeasonName, hasSeasonalPlan, asOfDate, summaryMetrics, pagedTimeline }`), `CareScheduleSummaryDto` (`{ totalItems, overdueCount, dueCount, waitingVerificationCount, completedVerifiedCount, plannedCount }`, tính trước khi phân trang), `PagedTimelineDto` (`{ items, metadata }`), `CareScheduleItemDto` (`{ id, itemKind, scheduledDate, status, operationalState, isOverdue, isDue, isWaitingVerification, taskType, careActionId, careActionName, cropSeasonId, cropSeasonName, cropSeasonStageId, cropSeasonStageName, targetScope, targetDescription, executionMethod, expectedCareId, rowVersion }`).
  - Đọc nhất quán ở `IsolationLevel.Snapshot`: fail-closed trả 503 `CareSchedule.ConsistentReadUnavailable` nếu CSDL chưa hỗ trợ snapshot isolation (không hạ cấp mức cô lập).
  - **Lỗi** (`ProblemDetails` RFC 9457):
    - `400 Common.ValidationFailed` với `validationErrors[].code` ∈ `Common.InvalidInputType`, `Common.InvalidInput`, `Common.Validation`, `Common.OrchardId.Invalid` (chỉ route orchard), `Common.CropSeasonId.Invalid`, `Common.ZoneId.Invalid`, `Common.StageId.Invalid`, `Common.PageNumber.Invalid`, `Common.PageSize.Invalid`, `Common.PageNumber.OutOfRange`, `CareSchedule.DateRange.Invalid` (field `dateRange`), `CareSchedule.CareType.Invalid`, `CareSchedule.Status.Invalid`, `CareSchedule.OperationalState.Invalid`.
    - `401 Auth.Unauthorized`; `403 Auth.Forbidden`; `404 MemberOrchard.NotFound` (route orchard), `CropSeason.NotFound` (cả 2 route); `503 CareSchedule.ConsistentReadUnavailable`.
- ➕ **ADDED — mã lỗi mới (UC-051):** 1 mã Domain (`CareSchedule.ConsistentReadUnavailable`, HTTP `503`, `errorCode`) và 4 mã validation riêng `CareSchedule.*` (`CareSchedule.DateRange.Invalid`, `CareSchedule.CareType.Invalid`, `CareSchedule.Status.Invalid`, `CareSchedule.OperationalState.Invalid`), cùng các mã query pagination/GUID trong `CommonValidationCodes` (`Common.OrchardId.Invalid`, `Common.CropSeasonId.Invalid`, `Common.ZoneId.Invalid`, `Common.StageId.Invalid`, `Common.PageNumber.Invalid`, `Common.PageSize.Invalid`, `Common.PageNumber.OutOfRange`).
- 🔧 **CHANGED — audit lịch sử đổi lịch `CareTasks_Reschedule` (UC-054):** `PATCH /api/care-tasks/{id}/reschedule` ghi nhận thêm `oldValues` JSON chứa ngày thực hiện cũ (`{"ExecutionDate":"yyyy-MM-dd"}`) vào bản ghi `ChangeHistory` (`entityType = "CareTask"`, `action = "Update"`, `changedFields = "ExecutionDate"`, `newValues = {"ExecutionDate":"yyyy-MM-dd"}`). Route, HTTP status và response DTO `RescheduleCareTaskResponseDto` không thay đổi.

### 2026-11-26 — ADDED (UC-050 / UC-052): Rà soát giai đoạn mùa vụ và phối hợp khóa giai đoạn

- **Thay đổi mã nguồn cục bộ (chưa sinh `src/Api/openapi.json`):** Mục này ghi nhận cập nhật hợp đồng API cục bộ trên nhánh `feat/issue-55-crop-season-stage-review` trước bước build tạo `src/Api/openapi.json`.
- **Endpoint mới:** `POST /api/crop-seasons/{id}/stages/{stageId}/reviews` (`OperationId`: `CropSeasons_ReviewStage`), nhận `ReviewStageRequestDto` và trả về `200 OK` cùng `ReviewStageResponseDto` (`NextActivatedStageDto` khi chuyển giai đoạn).
- **UC-050 (Rà soát giai đoạn mùa vụ):** Hỗ trợ quyết định `Keep` (gia hạn `NextReviewDate`) và `Transition` (hoàn tất giai đoạn hiện tại, kích hoạt giai đoạn kế tiếp, kiểm tra `OneTimeDates`, kiểm tra ràng buộc `RowVersion` OCC và baseline giai đoạn).
- **UC-052 (Phối hợp khóa giai đoạn):** Bổ sung `IStageLockTransactionManager` (khóa SQL `UPDLOCK, HOLDLOCK`) phối hợp giữa `ReviewCropSeasonStageCommandHandler` và `CreateRoutineCareTaskCommandHandler` kèm kiểm tra lại trạng thái giai đoạn `Active` sau khi giữ khóa.
- **Mã validation (`400 Bad Request`, `ValidationErrorItem`):** `CropSeasonValidationCodes.IdRequired`, `StageIdRequired`, `ReviewDateRequired`, `ObservationsRequired`, `ObservationsTooLong`, `DecisionRequired`, `DecisionInvalid`, `ReasonRequired`, `ReasonTooLong`, `NextReviewDateRequired`, `NextReviewDateInvalid`, `RowVersionRequired`, `RowVersionInvalidFormat`.
- **Mã lỗi nghiệp vụ (`ErrorCode`):**
  - `400 Bad Request`: `CropSeasonErrors.SeasonNotActive`, `InvalidStageTransition`, `InvalidDates`, `UnfinishedTasksRemain`, `BaselineLifecycleRequired`, `BaselineLifecycleMismatch`, `LifecycleStageNotFound`, `SeasonalStageNotFound`, `InvalidCareActionInOneTimeDates`, `OneTimeExpectedDateRequired`.
  - `404 Not Found`: `CropSeasonErrors.NotFoundCode`, `CropSeasonErrors.StageNotFound`.
  - Kế thừa các mã chuẩn từ common profiles (`400`, `401`, `403`, `409` OCC, `415`).

### 2026-11-18 — PR #49 / UC-049 Seasonal Care Plan Adjustment: điều chỉnh kế hoạch chăm sóc mùa vụ & lịch sử điều chỉnh

> **Publication PR #49 / UC-049:** snapshot hợp đồng bất biến sau tích hợp `origin/develop` (`868a3437`) và `f4a17807` tại commit nguồn `8e41b714b7611897cf7eae2cd24f5a4ff96d6b2e`, file `src/Api/openapi.json` ([raw snapshot](https://raw.githubusercontent.com/hhh10234/hqscare-server/8e41b714b7611897cf7eae2cd24f5a4ff96d6b2e/src/Api/openapi.json)).
> **Kế thừa lịch sử snapshot:** thay thế snapshot trước merge `origin/develop` tại commit `66f1177e2dd96485c8ce0b18a01f188f69232712` (SHA-256 `69051024A3619EFAA0E76F55B26DD3AD7C2D30FCBA5AE2234FD6EF2DBB740246`, 2,307,059 byte, 143 operation, 72 request body operation) và snapshot ban đầu tại commit `19263329fb8d7f6d5aecd3acce7a44f3a44e42e6` (SHA-256 `5728A514A0EDE23BCBFD4217514CC73F3CDF96FEE57A0EC67879C697C43A5F0F`, 1,904,521 byte, 120 operation).
> **`openapi.json` SHA-256:** `59C1A3290A54FF1FBC1080127146A189BD550A1257D1C650C61EA05901131EA1` (2,308,300 byte, 143 operation, 72 request body operation) — FE chỉ `api:sync` từ snapshot khi hash khớp và đã duyệt cập nhật pin.
> **Điều kiện hiệu lực:** tại lúc mở PR, UC-049 chưa nằm trên `develop`; publication này có hiệu lực trên `develop` khi PR chứa snapshot trên được merge và file hợp đồng sau merge được xác minh khớp hash. Nếu tích hợp làm thay đổi bytes hợp đồng, phải chốt lại commit nguồn/hash ngay trong PR trước merge. Publication không chứng nhận deployment, runtime, FE System Test hoặc UAT.

- ➕ **ADDED** 3 endpoint (`CropSeasonsController`, chỉ `OrchardOwner`, kiểm tra quyền sở hữu `ownerId == currentUser.Id`, trả `404 CropSeason.NotFound` nếu không khớp hoặc không tồn tại):

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `POST /api/crop-seasons/{id}/care-plan/adjustments` | `CropSeasons_AdjustCarePlan` | 200 `AdjustCarePlanResponseDto` |
  | `GET /api/crop-seasons/{id}/care-plan` | `CropSeasons_GetSeasonalCarePlan` | 200 `SeasonalCarePlanDetailDto` |
  | `GET /api/crop-seasons/{id}/care-plan/adjustments` | `CropSeasons_GetCarePlanAdjustments` | 200 `PagedAdjustmentsDto` |

  - `POST /api/crop-seasons/{id}/care-plan/adjustments`: nhận `AdjustCarePlanRequestDto` (`required`: `careActionId`, `adjustedRule`, `reason`, `effectiveDate`, `rowVersion`; tuỳ chọn: `newCycleIntervalDays`, `newOneTimeDate`), hỗ trợ `Recurring`, `OneTime`, và `Instructions-only`; dùng optimistic concurrency `RowVersion` (409 `Common.ConcurrencyConflict`) và atomic drain các pending cũ hơn (`<= 50` items, `> 50` trả 409 `CropSeason.AdjustmentBacklogPending`).
  - `GET /api/crop-seasons/{id}/care-plan`: pure read-only, hard limit tối đa 200 mốc `ExpectedCare` trong active stage (`> 200` trả 409 `CropSeason.CarePlanReadLimitExceeded`, không cắt xén ngầm); `isOverdue` tính theo ngày hiện tại giờ Việt Nam (`Asia/Ho_Chi_Minh`).
  - `GET /api/crop-seasons/{id}/care-plan/adjustments`: keyset cursor pagination (`ORDER BY EffectiveDate DESC, Id DESC`), query `limit` (mặc định 20, trong `1..50`) và `cursor` (Base64 opaque token `(EffectiveDate, Id)`), `hasMore == false => nextCursor == null`.
- ➕ **ADDED — DTOs (7 schemas mới, không có enum công khai mới):**
  - `AdjustCarePlanRequestDto`, `AdjustCarePlanResponseDto`
  - `SeasonalCarePlanDetailDto`, `SeasonalCarePlanActiveStageDto`, `SeasonalCarePlanExpectedCareItemDto`
  - `PagedAdjustmentsDto`, `CarePlanAdjustmentDto`
- ➕ **ADDED — mã lỗi (15 Domain + 11 Application):**
  - **Domain (15):** `CropSeason.NoCarePlan` (404), `CropSeason.AdjustmentAlreadyExistsForDate` (400), `CropSeason.BackdatedAdjustmentConflict` (409), `CropSeason.AdjustmentChainBlocked` (409), `CropSeason.AdjustmentBacklogPending` (409), `CropSeason.CarePlanReadLimitExceeded` (409), `CropSeason.InvalidAdjustmentPayload` (400), `CropSeason.TargetStageMismatch` (400), `CropSeason.InvalidCycleIntervalDays` (400), `CropSeason.OneTimeDateNotAllowedForRecurring` (400), `CropSeason.CycleIntervalNotAllowedForOneTime` (400), `CropSeason.AppliedTimestampRequired` (400), `CropSeason.InvalidAdjustmentStatusTransition` (409), `CropSeason.InvalidFailureErrorCode` (400), `CropSeason.AdjustmentOrderViolation` (409).
  - **Application validation (11):** `CropSeason.CareActionId.Required`, `CropSeason.AdjustedRule.Required`, `CropSeason.AdjustedRule.TooLong`, `CropSeason.Reason.Required`, `CropSeason.Reason.TooLong`, `CropSeason.EffectiveDate.Required`, `CropSeason.NewCycleIntervalDays.Positive`, `CropSeason.NewOneTimeDate.InvalidValue`, `CropSeason.AdjustmentPayload.MutuallyExclusive`, `CropSeason.Limit.OutOfRange`, `CropSeason.Cursor.InvalidFormat`.
  - Tổng catalog sau integration: 869 unique codes, 865 non-G6 (Domain 388, Application 467, Api 10) (phần thêm từ UC-049 giữ nguyên 26 mã lỗi: 15 Domain + 11 Application; PR #52 từ `origin/develop` thêm 2 Domain + 1 Application; snapshot ban đầu trước integration là 765 mã non-G6).
- **Schema dùng chung:** Không có breaking change trên các endpoint hoặc schema hiện có từ UC-049; hợp nhất hoàn chỉnh 143 operations (117 base + 23 develop FE-01 + 3 UC-049, đã gồm cập nhật PR #52), 72 request body operations, 7 DTO schemas của UC-049 và catalog 869 mã trong `x-error-catalog`.
- **FE:** chạy `npm run api:sync` khi hash khớp; thêm bản dịch 26 mã lỗi mới.

### 2026-11-26 — Công bố Snapshot Hợp đồng API (develop)

- **Publication (develop snapshot):** Hợp nhất các PR #59 (FE07), PR #64 (UC007–009 email verified / reset link qua SMTP) và PR #65 + PR #66 (FE-02 nền hợp đồng đầu ra, nhu cầu, cam kết, phân bổ, giao nhận và tệp đính kèm UC023–032) tại merge commit [`822c472e3895e7c2f6dffcc17188225574044ae4`](https://github.com/hhh10234/hqscare-server/commit/822c472e3895e7c2f6dffcc17188225574044ae4), source commit [`2a4a45db7a8d2af473dbab3039a4008a27dbf9a6`](https://github.com/hhh10234/hqscare-server/commit/2a4a45db7a8d2af473dbab3039a4008a27dbf9a6).
- **Schema hợp nhất (`src/Api/openapi.json`):** **2697685 raw bytes**, SHA-256 `96644F657BD1E351B36AE7841150840671A01BCF075AB8F1281C3A02F409E78D`; [schema source bất biến](https://github.com/hhh10234/hqscare-server/blob/2a4a45db7a8d2af473dbab3039a4008a27dbf9a6/src/Api/openapi.json), [raw schema source](https://raw.githubusercontent.com/hhh10234/hqscare-server/2a4a45db7a8d2af473dbab3039a4008a27dbf9a6/src/Api/openapi.json).
- **Các snapshot trung gian (lịch sử merge PR):**
  - PR #64 (UC007–009): merge commit [`50180a635479e19c06b295c560c060a117106139`](https://github.com/hhh10234/hqscare-server/commit/50180a635479e19c06b295c560c060a117106139), source commit [`07855b5eb72fd987049fe074291a330e9307a7e9`](https://github.com/hhh10234/hqscare-server/commit/07855b5eb72fd987049fe074291a330e9307a7e9) — **2303550 raw bytes**, SHA-256 `665CB20477439982052DCE622A9FBB4F859C7FBDEBE3678D594997F3C4CECB8F`.
  - PR #59 (FE07): merge commit [`b0cfcd63bb50948801a50a522a914802acb35db3`](https://github.com/hhh10234/hqscare-server/commit/b0cfcd63bb50948801a50a522a914802acb35db3), source commit [`17d2a98dff2dd3d82bf50c1021becc90f77602d4`](https://github.com/hhh10234/hqscare-server/commit/17d2a98dff2dd3d82bf50c1021becc90f77602d4) — **2250142 raw bytes**, SHA-256 `65B22453FC987746172EC6F3D766275E713C1060B3E4579A50DA8C80EB345A12`.

### 2026-11-26 — ADDED: hoàn tất hợp đồng đầu ra (UC-031)

- ➕ **ADDED** `POST /api/output-contracts/{id}/complete` (`OutputContracts_Complete`), chỉ HTX. Body:
  `rowVersion`, `handoverDate`, `buyerDeliveries[{contractItemId, quantity}]` (đủ mọi mặt hàng), `finalUploadIds[]` (upload `FinalDeliveryReceipt` có `targetContractId` = hợp đồng),
  `primaryFinalUploadId` (thuộc `finalUploadIds`), `uploadRowVersions{uploadId: rowVersion}`. 200 → `OutputContractDetailDto`.
  Lỗi: 400 validation (8 mã mới bên dưới, `OutputContract.UploadRowVersions.InvalidValue`), 400 `OutputContract.ContractCompletionConditionsNotMet` (thiếu accepted / còn lô chờ QC / thiếu mặt hàng),
  `OutputContract.BuyerDeliveryExceedsAcceptedQuantity`, `Attachment.InvalidUploadPurpose`, `Attachment.UploadExpired`; 404 `OutputContract.NotFound`, `Attachment.UploadNotFound`;
  409 `OutputContract.ContractAlreadyCompleted`, `Common.ConcurrencyConflict`, `Attachment.UploadConflict`. Không chặn `handoverDate` trước ngày ký.
- ➕ **ADDED** `OutputContractDetailDto` (cả `GET /api/output-contracts/{id}` và response tạo/hoàn tất): `completedAt` (date-time?), `primaryAttachmentId` (uuid?), `finalAttachmentIds` (uuid[]).
  Hợp đồng Open: null / null / []. `GET` sắp `finalAttachmentIds` theo `uploadedAt` rồi `id`; response hoàn tất giữ thứ tự `finalUploadIds` của request.
- 🔧 **CHANGED** `AttachmentMetadataDto.isPrimary` (phần 6) nay `true` cho chứng từ bàn giao chính của hợp đồng đã hoàn tất.
- Mã validation mới: `OutputContract.RowVersion.Required`, `OutputContract.HandoverDate.Required`, `OutputContract.HandoverDate.InFuture`, `OutputContract.BuyerDeliveries.Required`,
  `OutputContract.BuyerDeliveries.InvalidValue`, `OutputContract.FinalUploadIds.Required`, `OutputContract.FinalUploadIds.InvalidValue`, `OutputContract.PrimaryFinalUploadId.NotInFinalUploads`.
- Migration mới `AddOutputContractCompletion` (cột `CompletedAt`, `PrimaryFinalAttachmentId` + FK `Attachments`, CHECK hợp đồng Open không có hai cột này). Additive, FE cũ không hỏng.

### 2026-11-26 — ADDED: danh sách và tải tệp đính kèm hợp đồng đầu ra

- ➕ **ADDED** `GET /api/output-contracts/{id}/attachments` (`OutputContracts_GetAttachments`), chỉ HTX: phân trang `pageNumber` (mặc định 1), `pageSize` (mặc định 20, tối đa 100) → `PaginatedListOfAttachmentMetadataDto`.
  `AttachmentMetadataDto`: `id`, `documentKind` (`Commercial` | `FinalDeliveryReceipt`), `fileName`, `contentType`, `fileSize`, `uploadedAt`, `isPrimary`.
  Chỉ tệp hợp đồng thương mại và biên bản bàn giao cuối; sắp theo `uploadedAt` rồi `id`. `isPrimary` hiện luôn `false` (phần UC-031 sẽ đặt giá trị thật).
  Hợp đồng không có → 404 `OutputContract.NotFound`.
- ➕ **ADDED** `GET /api/output-contracts/{id}/attachments/{attachmentId}/content` (`OutputContracts_GetAttachmentContent`), chỉ HTX: 200 `application/octet-stream`,
  `Content-Disposition: attachment` (tên tệp gốc, UTF-8), `Content-Length`, `X-Content-Type-Options: nosniff`, `Cache-Control: no-store, private`.
  Tệp không thuộc hợp đồng hoặc không có → 404 `Attachment.NotFound` (không đọc storage); object trong storage mất → 404 `Attachment.ContentNotFound`; lỗi storage khác → 500 `Common.UnexpectedError`.
  Không trả URL/SAS/khóa storage.
- Mã lỗi mới: `Attachment.NotFound`, `Attachment.ContentNotFound` (Domain), `Attachment.Id.Required` (validation). Additive, FE cũ không hỏng.

### 2026-11-26 — ADDED: mặt hàng thông báo nhu cầu có loại quả / giống / đơn vị / hạng

- ➕ **ADDED** `SupplyRequestItemDto` (trong `GET /api/supply-requests`, `GET /api/supply-requests/{id}` cho HTX và chủ vườn, và trong response create/update/publish):
  `fruitTypeId` (uuid), `fruitTypeName`, `varietyId` (uuid, nullable), `varietyName` (nullable), `unitId` (uuid), `unitName`, `unitCode`, `grade` (nullable).
  Tên lấy theo **danh mục hiện tại** (đổi tên danh mục thì response đổi theo). Không thêm đơn giá, `requiredQuantity` hay người mua.
- Additive, FE cũ không hỏng. Nguồn: `.sdd/specs/feat-contract-fulfillment-api/AMENDMENT-v0.4.md` §1 (F1 tên hiện tại, F2 không trả `requiredQuantity`).

### 2026-11-24 — UC023 commercial claim (unpublished candidate)

- Existing POST `/api/output-contracts` accepts approved commercialUploadIds/uploadRowVersions workflow instead of throwing unsupported-claim500. Claim validates actor/scope, Commercial purpose, Staged status, expiry and original rowVersion; creates internal-key Attachment and tracked Claimed transition with audit in the same command UoW SQL save as contract/items/history. No cross-container copy, public Blob URL/SAS or standalone download endpoint. Existing response DTO unchanged.
- Expected upload failures documented as Attachment.UploadNotFound404, InvalidUploadPurpose/UploadExpired/InvalidFileContent400, UploadConflict409; SQL concurrency409 preserved. No-document creation remains supported. SQL43620Passed, unit43221Passed, Architecture434319Passed; realAzure4392Passed includes HTTPupload/recovery→contractcreate→Attachment/Claimed persistence with BlobETag unchanged. These are partial candidate proofs, not full UC023 acceptance: deterministic claim-cleanup barrier, all required negative/fault cases and final frozen regression remain pending. No FE sync/publication/commit.

### 2026-11-23 — Staged contract document upload (unpublished candidate)

- POST `/api/contract-document-uploads` (`ContractDocumentUploads_Upload`): representative-only bounded multipart `file`, `purpose`, optional `targetContractId`; 201 safe staging receipt and Location. GET `/api/contract-document-uploads/{id}` (`ContractDocumentUploads_GetReceipt`): actor-scoped receipt, foreign/missing404. Receipt includes rowVersion, never storage key/URI/ETag/SAS. Limits/purpose/content validation follow amendment v0.3 §5–6.
- Route-local MVC form-value binding is disabled so the bounded reader receives the unconsumed request. Evidence369/371 preserve valid multipart400 failure;372 parser HTTP11Passed;373 real JWT HTTP + SQL ledger/audit + owned Azure byte roundtrip Passed. Losing staging CAS does not authorize Blob deletion. Lifecycle reconciliation/cleanup race/fault completeness remains pending; no commercial claim, UC031 completion or publication/FE sync implied.
- Exact staging catalog delta: six Attachment codes (UploadNotFound404, InvalidUploadPurpose400, UploadExpired400, UploadConflict409, InvalidFileContent400, UnsupportedFileType400), Api Storage.PayloadTooLarge413. Multipart metadata only for exact POST path; JSON endpoints unchanged. Architecture376304Passed after independent exact route/error oracle migration; old failure374/375 retained.

### 2026-11-23 — Real Azure storage adapter foundation (candidate)

- ApprovedInfrastructure SDKsAzure.Storage.Blobs12.30.2/Azure.Identity1.21.0 installed; separatelyapprovedAutoMappersecuritypatch15.1.4 restoredwithoutauditbypass. NewApplicationIContractFileStorage/InfrastructureAzureContractFileStorage, explicitAzureCliorManagedIdentityDIconfig andownedprefixguard, createonlyupload/conditionalETagdelete/privatebackendstream. NoHTTPattachmentroutes/claims/completionimplementedbythisentry.
- LiveAzure3592Passed inbothapprovedprivateQAcontainers, byteexactupload/read/deleteonlyuniqueownedtestblobs; no existingdata/IAM/resourceschanged. Contentvalidator3655Passed boundedOOXML/signature/filenamefoundation, morelimits/securitytestsneeded. UC023commercialclaim/UC031remainunimplementedpendingstagingCAS/APIintegration, notexternalpermissionblockedforapprovedscope. No FEsync/publication.

### 2026-11-22 — Durable FE02 notification dispatcher (candidate)

- AddedSQLdispatcher andhostedworker forcommittedSupplyRequestPublished/DeliveryRecordedledgerjobs: conditionalclaim, monotonicLeaseGeneration/owner/expiry fencing, bounded100recipientbatches, notification+recipientprogress+jobstatussingleSQLtransaction. Failedprocessing retainsdurableleaseintentforrecovery, noemail/SMS/newchannel. Eventagemetricstructuredlogs added, noSLAacceptanceclaim.
- AddedsafeUC086OrchardSupplyRequest/DeliveryLottargetDTOandwhitelist entries, currentpermissionchecks, nocommercialfields. SupplypublishHTTP→actualadapterProcess→ownerOpen200/foreign404verified343/346/348. DispatcherSQLfencing/reclaim/retry/twoprocessors andinactive-recipientskip/noaddedusersverified. Backgroundhostedscheduling/precommitfault/restart/multibatch/loadSLAstillpending;UC024PARTIAL.
- Existingtestfactorydisablesonlynewworkerforisolateddeterministictests; adaptersdrivenexplicitly, notproductionfake. No migration/newpackage/Frontend sync/publication.

### 2026-11-22 — UC030 supplementary request APIs (candidate)

- POST `/api/output-contracts/{id}/items/{itemId}/supplementary-requests` (SupplementaryRequests_Create,201batch+Locationcollection), GET `/api/supplementary-requests` (GetPaged) and `/{id}` (GetById), safe technicalDTO. HTXcreate/scopedownerreads, contractlock, existingD02calculator withper-requestDs/Ps, independentResponseInformation/Notes. Requiredquantityunchanged; audit+ownerNotificationatomic. No Azuredependency/newmigration/FEsync.
- NewSupplementaryRequest.QuantityExceedsRemaining400 andvalidationField.Required/InvalidValue. HTTP3032Passed;30916PassedinclOpenAPI14, injectedrollbackandconcurrentbatchesone201one400capcheck, no deterministicbarrierclaim. Build3080warnings/errors, Architecture307292Passed, App3101386Passed. Handler/validatorunitandpendingQCSQLvectorcoverageincomplete, UC030PARTIAL.
- ExistingCommitment/SupplyRequestfixturesnowderivebusinessdatesfromsamecurrentfrozenclock; previousfixedpastclockattempt298causedJWT401 andwasretained. Retest30044Passed, no productionsecurity/deadlinerulechange.

### 2026-11-22 — UC028 Delivery and UC029 QC (candidate)

- Added POST `/api/orchards/{orchardId}/delivery-lots` (DeliveryLots_Create,201+Location), GET `/api/delivery-lots` (DeliveryLots_GetPaged), GET `/api/delivery-lots/{id}` (DeliveryLots_GetById), POST `/api/delivery-lots/{id}/inspect` (DeliveryLots_Inspect,200). Owner create, representative inspect, scoped safe reads for both. TechnicalDTO excludes buyer/price/documents; rowVersion base64. No FEsync/publication.
- Create trusted seasonal/orchard/harvest/supplementary context, fruit/variety compatibility and cumulative supplementary quota; no ordinary allocation cap or harvest deduction. Contracttransaction parentlock, audit and DeliveryRecorded SQLjob/recipientintent atomic. QC mass/state guards and stale409beforeInspected400, trustedinspector/time, ownerNotification samecommit. Worker delivery/UC086Delivery target not impliedcomplete.
- NewDomaincodes DeliveryLot.CropSeasonVarietyMismatch400 and DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota400; validation DeliveryLot.Field.Required/InvalidValue. Exact111operation/candidateguards updated; no migration. Builds282+0warnings/errors, validator2849Passed, HTTP29216Passed inclOpenAPI, Architecture291292Passed, App2931386Passed, HTTP295concurrentscope2Passedcompoundscenarios. Negative/fault/barrier/supplementquota coverage and fullregression pending; UC028/029PARTIAL.

### 2026-11-18 — Allocation Apply QA retest and safe target (candidate)

- RestoredapprovedSQL/RedisQA: HTTP2702Passed,27316PassedinclOpenAPI,2752Passed extendedscenario confirmation/stale/tampered/rowVersion/no-op/precommitrollback/concurrentApply one200one409; atomicallocation/audit/Notification persistenceverified. Compoundscenario counts are not exhaustivecases.
- Added ContractAllocation recordtarget whitelist and typed SafeContractAllocationDetailDto in SafeRecordDetailDto; rechecks currentorchardowner, foreignquerynull, commercialfieldsabsent. ActualUC086notificationopenHTTP stillpending. No frontend sync/publication. Snapshotexpiry/completeness/concurrencyreview/fullregression remain,UC027PARTIAL.

### 2026-11-18 — UC027 allocation apply (local unverified candidate)

- PUT `/api/output-contracts/{id}/allocations` (Allocations_Apply),200AllocationBatchResultDto. Serverprotected snapshot/currentstate+contractrowVersion checkundercontractlock; confirmation409 whenrequired, stale/tampered409SnapshotStale. Patchpreservesomittedpairs; no-op avoidsaudit/notification; changedallocation/history/Notificationrows sameUoW. SafeUC086notificationtarget/expiry/fullsnapshotconcurrencyreview pending.
- Apply HTTP NOT VERIFIED:266assemblysetupfailedSQLQAconnection, MSSQL$SQLEXPRESS stopped; OSrefusedauthorizedservice-start. NoApplysuccessclaim.267build0warnings/errors,268Architecture292Passed,269Application1377Passed. NewcatalogSnapshotStale/ConfirmationRequired409 andContractAllocation.Apply.InvalidValuefield. No newmigration/FEsync/publication,UC027PARTIAL.

### 2026-11-17 — UC027 allocation preview (candidate)

- POST `/api/output-contracts/{id}/allocations/preview` (Allocations_Preview), representativeonly,200typedAllocationPreviewDto(contractId,rowVersion,snapshotToken,pairs,warnings). Inputpairs patch preservesomittedallocations, activecommitments used forwarnings, zerosallowed. SerializableSQLread transaction, purpose-scopedDataProtectiontokenprotectsserverstatesnapshot/patch, no clienthash trust. HTTP2602Passed pluscalculator2563Passed; Apply notimplemented, expiry/keyrotation/multi-instanceoperationalverificationpending. No allocation/auditwrite frompreview; noFEsync/publication, UC027PARTIAL.

### 2026-11-17 — Completed contract status correction (candidate)

- BREAKING runtime correction per approved FE02SPEC: OutputContract.ContractAlreadyCompleted now ErrorType.Conflict/HTTP409 rather than erroneous400Validation. Errorcode unchanged, metadata regenerated. Reproducer247expected409failedactual400; fixedcatalog248, retest249all38HTTP/OpenAPIpassed, Architecture250292Passed. No businessguard/constraint loosened; no publication/FEsync implied.

### 2026-11-17 — Commitment critical guards (candidate)

- Domain OutputCommitment.QuantityPrecisionInvalid400 rejects decimal(18,4) overflow/scale without mutation; positive guard unchanged. Mutation context pins acquired contract identity and refuses a different post-lock resolved parent with Common.ConcurrencyConflict409. No route/schema migration changes.
- HTTP24018Passed includes deterministic pre-lock submitbarrier one201/one409 and revise/withdrawprecommitrollback preservingquantity/token/history. Domain2383Passed,validator2378Passed; remaininghandler/aggregate/lifecycleverification not impliedcomplete. Candidate only.

### 2026-11-17 — UC026 HTX commitment reads (candidate)

- GET `/api/output-contracts/{id}/commitments` (ContractCommitments_GetPaged), GET same`/summary` (ContractCommitments_GetSummary), CooperativeRepresentativeonly, owner403. Active-only SQL projections, filtersitem/orchard,paging; per-item/unit required/committed/shortage/surplus/provisional, withdrawnexcluded, nojoinmultiplication. Missingparent/foreignitem404OutputContract.NotFound. No newcatalogcode, no migration, no FEsync/publication.
- HTTP22614Passed includescurrentcommitmentmutations/ownerreads and HTXpositiveaggregate/role/filter checks; additionalmulti-item/provisional/concurrency/fault/unitcoveragepending, UC025/026PARTIAL.

### 2026-11-17 — UC025 commitment mutations (candidate)

- POST `/api/orchards/{orchardId}/output-commitments` (Commitments_Submit,201batch+Locationcollection), PUT `/api/orchards/{orchardId}/output-commitments/{id}` (Commitments_Revise,200token/detail), POST samepath`/withdraw` (Commitments_Withdraw,200token/deletedAt). Owneronly, JWTownership/Activeorchard/Published/Open/deadline checked under parentcontracttransaction; batchsinglecontract. No FE sync/publication.
- FilteredactivepairSQLindex maps409OutputCommitment.AlreadyCommitted; withdrawalpreservesID/quantity/history, historicaldetail200/activecollectionexcluded; stale409 beforewithdrawn400. Newvalidationitemsrequired/invalidvalue,rowversionrequired/updateinvalidvalue. ExactcandidateOpenAPI mappingsadded. HTTP21510Passed,21726Passed inclOpenAPI,22113Passed includesrevise/stale/withdraw/history; fault/barrier/handlerunit/HTXsummaryverification stillpending. No migration; UC025/026PARTIAL.

### 2026-11-17 — UC025 owner commitment reads (candidate)

- Added GET `/api/orchards/{orchardId}/output-commitments` (Commitments_GetPaged) and GET `/api/orchards/{orchardId}/output-commitments/{id}` (Commitments_GetById), OrchardOwner only. Actor fromJWT, ownership404; active-only list with optional supplyRequestItemId and standardpaging, historicalwithdrawn detail retains quantity/deletedAt/token. No commercial fields inDTO.
- Added Domain catalog OutputCommitment.AlreadyWithdrawn400; Domain Withdraw retains quantity/history and prevents revise/reactivation of withdrawn ID (not yet a mutation endpoint). Added validation OutputCommitment.Id.Required and OutputCommitment.SupplyRequestItemId.Required. No schema/migration change; no submit/revise/withdraw API implied. HTTP2056Passed; candidate notpublished/FE synced, UC025PARTIAL.

### 2026-11-17 — UC024 Draft mutations and publish snapshot (candidate)

- Added POST `/api/output-contracts/{id}/supply-requests` (SupplyRequests_Create,201+Location), PUT `/api/supply-requests/{id}` (SupplyRequests_Update,200detail/token), POST `/api/supply-requests/{id}/publish` (SupplyRequests_Publish,200detail/token), representative only. Child parent resolved before transaction without tracking then reloaded under contract lock; Open/token/Draft guards. No frontend sync/publication.
- User-approved narrow amendment: update item optional id preserves existing identity, omitted rows remain, nullid adds, no deletion. Updates force root rowversion progression even when only items change. Snapshot job and distinct active nondeleted owner recipients of Active orchards persisted in same transaction as publish/history; worker delivery/SLA remains unimplemented/unverified.
- New validation8 codes in SupplyRequestValidationCodes (code/notes/items/deadline/token), Domain OrchardSupplyRequest.ResponseDeadlineExpired400. HTTP create/publish167 and update170 passed targeted, full mutated-source regression and fault/recipient race coverage still pending; UC024 PARTIAL. SQL eligibility uses mapped string Active, audit uses supported StatusChange action; failed attempts retained.

### 2026-11-17 — UC024 safe supply request reads (local candidate)

- ➕ **ADDED:** `GET /api/supply-requests` (`SupplyRequests_GetPaged`) and `GET /api/supply-requests/{id}` (`SupplyRequests_GetById`), typed safe technical DTO with base64 rowVersion/items and standard items/metadata page. Representative reads Draft/Published; owner reads Published only while currently owning an Active orchard. Missing/ineligible detail404 `OrchardSupplyRequest.NotFound`; anonymous401; role protection enforced. DTO excludes buyer/price/documents structurally.
- ➕ **ADDED:** validation `OrchardSupplyRequest.Id.Required`, `OrchardSupplyRequest.Status.InvalidValue`; existing paging codes reused. Stable SQL paging/projection. HTTP and exact OpenAPI targeted retest147 passed; Architecture148 passed. No publish/create/update endpoint or recipient worker is implied; UC024 PARTIAL. Candidate only, no frontend sync/publication.

### 2026-11-16 — UC023 create/detail and delivery information (local candidate)

- ➕ **ADDED:** `POST /api/output-contracts` (`OutputContracts_Create`, 201 typed `OutputContractDetailDto` + resolvable Location) and `GET /api/output-contracts/{id}` (`OutputContracts_GetById`, 200 detail). Both require CooperativeRepresentative; owner receives403, anonymous401; missing detail404. No FE sync/publication implied.
- POST supports the approved no-commercial-document branch. Commercial upload claim/storage is **not implemented**: nonempty upload IDs fail before any business write via sanitized global500; they are never ignored or treated as linked files. UC023 remains PARTIAL until storage and runtime verification complete.
- Request includes code/buyer/calendar dates/notes/items and commercialUploadIds/uploadRowVersions. Response includes contract/item fields and post-save base64 rowVersion; no actor accepted from request. Reference checks batched; contract/items/ChangeHistory saved atomically through existing UoW; exact SQL unique index maps409 `OutputContract.CodeAlreadyExists`. Existing endpoints unchanged.
- ➕ **ADDED:** thirteen `OutputContractValidationCodes` field codes, Domain duplicate code above; generated OpenAPI and exact mappings are candidate only. HTTP/SQL creation tests and acceptance status must be read from evidence, not inferred from schema.
- Delivery foundation: explicit required DeliveryInformation max1000, two Domain errors DeliveryLot.DeliveryInformationRequired/TooLong. New migration20261116154227 backfills legacy marker, removes temporary default and refuses destructive downgrade; standalone seeded SQL test passed. No UC028 API implied.

### 2026-11-16 — FE02 supplementary required information (local candidate)

- ➕ **ADDED — Domain catalog only:** `SupplementaryRequest.ResponseInformationRequired` and `SupplementaryRequest.ResponseInformationTooLong` (400). New Domain factory calls require explicit nonblank response information, at most 500 characters. No UC030 endpoint is exposed by this foundation slice.
- Persistence mapping requires `ResponseInformation` nvarchar(500), without an insert default. New migration `20261116143512_AddSupplementaryResponseInformation` backfills legacy rows with `N/A - Migrated Baseline`, drops the temporary database default and refuses destructive downgrade. Applied only to the explicitly authorized disposable SQL integration database; seeded upgrade, real-text round-trip, absent-default and missing-column insert rejection passed twice (evidence102/103) after correcting a migration SQL syntax defect (evidence100 preserved). No dev/shared database application, frontend publication or acceptance is implied.

### 2026-11-16 — UC032 owner supply contributions (candidate, chờ review)

- ➕ **ADDED:** `GET /api/orchards/{orchardId}/supply-contributions`, operationId `OrchardSupplyContributions_GetPaged`, chỉ `OrchardOwner`; actor từ JWT, query kiểm `OwnerId` hiện tại. Missing/foreign orchard cùng404 `MemberOrchard.NotFound`; representative không được tự dùng owner endpoint (403).
- Optional `itemId`, `pageNumber`1, `pageSize`20(max100); trả `PaginatedList<OrchardSupplyContributionDto>` với safe technical IDs/unit/deadline và independent commitment/allocation/delivered/accepted/rejected/pending của đúng orchard, không buyer/price/value/files hoặc item-global remaining. Filter item không tham gia200empty; stable SQL paging theo itemId; summary/HTX endpoints giữ nguyên.
- Không thêm mã lỗi catalog; reuse orchard/item/paging validation, ProblemDetails cho lỗi. Candidate chưa nghiệm thu toàn FE02, chưa producer mutation/Azure/FE acceptance; cần review/source publication trước FE sync.

### 2026-11-16 — UC032 paginated contract contributions (candidate, chờ review)

- ➕ **ADDED:** `GET /api/output-contracts/{id}/fulfillment`, operationId `Fulfillment_GetContributions`, chỉ `CooperativeRepresentative`; optional `itemId`, `orchardId`, `pageNumber` (default1), `pageSize` (default20,max100). Trả `PaginatedList<ContractFulfillmentContributionDto>` chỉ items/metadata, mỗi cặp contract item/vườn một row, sort hai IDs ổn định; aggregate independent commitment/allocation/delivery/QC qua các supply items, không nhân do joins. Withdrawn-only không còn đóng góp active không sinh row; allocation0 vẫn có row.
- Không gán item-wide remaining thành nghĩa vụ riêng từng vườn; DTO không có buyer/price/commercial files. Missing contract/foreignitem404 OutputContract.NotFound; filter vườn không tham gia200empty; malformed/empty filters/paging400,401/403 như summary. Không thêm mã lỗi catalog; tái dùng validation codes hiện hữu.
- **Candidate:** read-only endpoint chưa là nghiệm thu toàn UC032/FE02; owner contribution/mutations/Azure và FE acceptance vẫn riêng. Changelog này không thay source/schema review hoặc deployment.

### 2026-11-16 — UC032 fulfillment summary (candidate, chờ review)

- ➕ **ADDED:** `GET /api/output-contracts/{id}/fulfillment/summary?itemId=...`, operationId `Fulfillment_GetSummary`, chỉ `CooperativeRepresentative`. Trả typed `FulfillmentSummaryDto` (contractId/status/rowVersion/items), số lượng độc lập theo contract item/unit, accepted/rejected chỉ từ Inspected, pending từ Delivered, remaining không âm và overdue theo ngày VN. Không trả một tổng gộp khác đơn vị.
- ➕ **ADDED — validation:** `OutputContract.Id.Required`, `ContractItem.Id.Required`; missing contract/foreign item trả404 `OutputContract.NotFound`, thiếuJWT401, sairole403, lỗiProblemDetails. GET không thay đổi dữ liệu.
- **Candidate:** chưa công bố FE/deployment hoặc nghiệm thu toàn UC032; collection đóng góp/owner endpoint và mutation UC023–031 chưa được thêm bởi entry này. FE sync từ OpenAPI sau reviewer chấp nhận đúng source/schema; không tự coi seeded integration là producer E2E.

### 2026-11-15 — FE-02 Domain completion guards (candidate, chưa có API UC031)

- ➕ **ADDED — catalog:** `OutputContract.FinalHandoverDocumentRequired` (400) khi Domain completion thiếu/null/blank chứng từ cuối; `OutputContract.BuyerDeliveryExceedsAcceptedQuantity` (400) khi một item bàn giao cho buyer vượt QC accepted của chính item đó. Guards kiểm hết trước mutation; không bù chéo quantities giữa items.
- **Chưa công bố endpoint:** đây là delta Domain theo SPEC API amendment v0.3/D08; UC031 request/response, Azure claim và endpoint chưa triển khai. Không suy OpenAPI catalog entry là API đã dùng được hoặc FE đã sync. Không đổi mã/status hiện hữu `OutputContract.ContractAlreadyCompleted` trong bước này.

### 2026-11-26 — BREAKING: UC009 reset-access gửi link một lần qua SMTP, bỏ mật khẩu tạm (PR #64)

- **Publication:** PR #64 đã merge vào `develop` tại merge commit [`50180a635479e19c06b295c560c060a117106139`](https://github.com/hhh10234/hqscare-server/commit/50180a635479e19c06b295c560c060a117106139), source commit [`07855b5eb72fd987049fe074291a330e9307a7e9`](https://github.com/hhh10234/hqscare-server/commit/07855b5eb72fd987049fe074291a330e9307a7e9). Schema intermediate: **2303550 raw bytes**, SHA-256 `665CB20477439982052DCE622A9FBB4F859C7FBDEBE3678D594997F3C4CECB8F`.
- 💥 **BREAKING** `POST /api/orchard-owners/{id}/reset-access` (`Users_ResetOrchardOwnerAccess`): response **200 body rỗng** (bỏ `ResetOrchardOwnerAccessResponseDto.temporaryPassword`).
  Request giữ `{ identityVerified=true, reason, rowVersion }`. Hệ thống gửi link một lần tới **email đã xác minh** của chủ vườn; HTX không nhận link, token hay mật khẩu.
  Gửi thành công: bật `MustChangePassword`, thu hồi phiên cũ, xóa khóa/bộ đếm đăng nhập; mật khẩu hiện tại **không** đổi. Link chỉ dùng được sau khi reset commit.
  Lỗi mới: 409 **`User.ContactEmailNotVerified`** (email chưa xác minh); **503 `User.AccessResetDeliveryFailed`** (SMTP không nhận — không thu hồi phiên, không đổi cờ, không audit, link bị hủy).
- ➕ **ADDED** `POST /api/auth/access-reset/confirm` (`Auth_ConfirmAccessReset`), anonymous, rate limit IP policy mới `AccessResetConfirm` (mặc định 10/60 s):
  body `{ token, newPassword }` (`token` lấy từ link `{Frontend:BaseUrl}/auth/reset-access?token=…`). 200 body rỗng: lưu mật khẩu mới, tắt `MustChangePassword`, thu hồi phiên, xóa khóa.
  Lỗi: 400 `Auth.AccessResetToken.Required`/`Auth.AccessResetToken.InvalidFormat`, mã policy `User.NewPassword.*`, `User.NewPassword.SameAsCurrent` (link vẫn dùng lại được);
  400 **`User.InvalidAccessResetToken`** cho mọi link không dùng được (sai/hết hạn 30 phút/đã dùng/bị reset mới thay/mật khẩu đã đổi đường khác/tài khoản Inactive); 409; 429.
- ➕ **ADDED** mã HTTP **503** trong hợp đồng lỗi (`ErrorType.Unavailable`, ProblemDetails như mọi lỗi).
- ⚙️ **Cấu hình bắt buộc mới** `Frontend:BaseUrl` (biến môi trường `Frontend__BaseUrl`): URL tuyệt đối, **HTTPS** trừ host loopback; thiếu/sai → app dừng khởi động nêu tên khóa.
  Dev đặt trong `appsettings.Development.json` hoặc User Secrets, ví dụ `http://localhost:4200`.
- Tài khoản còn mật khẩu tạm cũ: không phát thêm; đăng nhập vẫn từ chối mật khẩu tạm đã dùng (R4a).
- FE: trang `/auth/reset-access?token=` gọi endpoint confirm; màn reset của HTX không còn hiển thị mật khẩu.
- Nguồn: `.sdd/specs/feat-srs-account-onboarding/DELTA-UC007-009-VERIFIED-EMAIL-SMTP.md` §5; R1–R4 (a) duyệt 2026-11-26.

### 2026-11-26 — BREAKING: UC007 HTX không đổi email trực tiếp; đổi email qua xác minh của chủ vườn

- 💥 **BREAKING** `PUT /api/orchard-owners/{id}` (`Users_UpdateOrchardOwner`): bỏ `email` khỏi `UpdateOrchardOwnerRequest` (chỉ còn `fullName`, `phoneNumber`,
  `rowVersion`). Client cũ vẫn gửi `email` thì **bị bỏ qua** (không lỗi, không áp dụng). Không còn lỗi `User.Email.*` và `User.EmailAlreadyExists` ở endpoint này;
  audit chỉ còn `FullName`/`PhoneNumber`.
- ➕ **ADDED** `POST /api/orchard-owners/{id}/email-change` (`Users_RequestOrchardOwnerEmailChange`), role `CooperativeRepresentative`: body `{ email, reason, rowVersion }`
  (`rowVersion` của chủ vườn). 200 body rỗng; mã 6 số gửi tới **email mới**; email hiện tại vẫn dùng được tới khi chủ vườn xác nhận. Thay mã đổi email đang chờ của
  chủ vườn. Lỗi: 400 `User.Email.*`, `User.Reason.Required`/`User.Reason.TooLong` (≤500), `User.RowVersion.Required`, `User.Id.Required`; 403 `User.CannotModifyNonOrchardOwner`;
  404 `User.NotFound`; 409 `Common.ConcurrencyConflict`, `User.AccountInactive` (chủ vườn Inactive), **`User.EmailUnchanged`** (mã mới: email mới trùng email hiện tại),
  `User.EmailAlreadyExists`, `User.EmailChangeCooldown` (60 s/chủ vườn). SMTP lỗi → 500, mã không dùng được, không audit.
- 🔧 **CHANGED** chủ vườn xác nhận bằng `POST /api/account/recovery-email/confirm` hiện có `{ email, code, rowVersion }` (`rowVersion` hiện tại từ `/me`). Mã do HTX khởi tạo
  bind theo tài khoản + email mới (không theo `rowVersion`, vì đăng nhập làm đổi `rowVersion`); mã chủ vườn tự yêu cầu vẫn bind thêm `rowVersion`. Thành công: email đổi,
  `emailVerified=true`; audit actor = chủ vườn, `newValues` có `InitiatedBy` (ID HTX).
- 🔧 **CHANGED** mô tả `User.AccountInactive` thành chung "tài khoản phải Active cho thao tác này" (áp dụng unlock và email-change; mã và HTTP không đổi).
- FE: form sửa chủ vườn phải bỏ ô email và thêm thao tác "Đổi email" (lý do bắt buộc) gọi endpoint mới; màn hồ sơ chủ vườn dùng luồng xác nhận recovery-email hiện có.
- Nguồn: `.sdd/specs/feat-srs-account-onboarding/DELTA-UC007-009-VERIFIED-EMAIL-SMTP.md` §3.

### 2026-11-25 — ADDED: trạng thái email đã xác minh

- ➕ **ADDED** `POST /api/account/email-verification/request` (`Account_RequestEmailVerification`): body `{ rowVersion }`. Gửi mã 6 số tới **email hiện tại**
  của tài khoản (client không chọn email). 200 body rỗng. Lỗi: 400 `User.RowVersion.Required`; 404 `User.NotFound`; 409 `Common.ConcurrencyConflict`,
  `User.EmailAlreadyVerified`, `User.EmailVerificationCooldown` (60 s/tài khoản); 429 (chung policy `RecoveryEmailRequest` theo IP). SMTP lỗi → 500, mã không dùng được.
- ➕ **ADDED** `POST /api/account/email-verification/confirm` (`Account_ConfirmEmailVerification`): body `{ code, rowVersion }` (`code` 6 chữ số). 200 body rỗng,
  `rowVersion` đổi (đọc lại `/me`). Lỗi: 400 `User.Code.Required`/`User.Code.InvalidFormat`/`User.RowVersion.Required`, `User.InvalidEmailVerificationCode`
  (sai/hết hạn 10 phút/quá 5 lần/sai binding tài khoản-email-version); 404; 409 `Common.ConcurrencyConflict`, `User.EmailAlreadyVerified`; 429 (policy `RecoveryEmailConfirm`).
  Cả hai endpoint bị chặn 403 khi tài khoản đang phải đổi mật khẩu. Mã xác minh tách biệt với mã đổi email UC-005.
- ➕ **ADDED** trường `emailVerified` (boolean, bắt buộc) trong `UserProfileDto` (`GET /api/account/me`) và `OrchardOwnerDto` (`GET /api/orchard-owners`, `GET /api/orchard-owners/{id}`).
  Dữ liệu cũ = `false`. Email đổi bằng bất kỳ đường nào → `false`; UC-005 đổi email bằng mã → `true`. Không trả thời điểm xác minh.
- 🔧 **CHANGED** `POST /api/account/recovery-email/confirm`: thành công nay đánh dấu email mới đã xác minh; audit `changedFields` = `Email,EmailVerifiedAt`.
- 🔧 **CHANGED** `PUT /api/orchard-owners/{id}`: đổi email xóa trạng thái xác minh (endpoint sẽ bỏ trường `email` ở thay đổi UC-007 sau).
- DB: migration `AddUserEmailVerifiedAt` thêm cột `Users.EmailVerifiedAt` (datetimeoffset, null), không cập nhật dữ liệu.
- Nguồn: `.sdd/specs/feat-srs-account-onboarding/DELTA-UC007-009-VERIFIED-EMAIL-SMTP.md` §2.

### 2026-11-25 — BREAKING: UC008 bắt buộc lý do cả khi kích hoạt lại

- 💥 **BREAKING** `PUT /api/orchard-owners/{id}/status` (`Users_ToggleOrchardOwnerStatus`): `reason` nay **bắt buộc cho cả `isActive=true` và `isActive=false`**
  (thay quy tắc ngày 2026-11-09 chỉ bắt buộc khi vô hiệu hóa). Vắng/null/rỗng/chỉ khoảng trắng → 400 `Common.ValidationFailed`, mục `validationErrors`
  `reason` = `User.Reason.Required`; > 500 ký tự → `User.Reason.TooLong`. Không đổi trạng thái, không audit, không bump `rowVersion`.
- Schema `ToggleOrchardOwnerStatusRequest`: `reason` thuộc `required`, kiểu `string` (không còn nullable), `minLength 1`, `maxLength 500`.
- Các quy tắc khác giữ nguyên (stale 409 trước no-op, `User.StatusAlreadySet`, 403 non-owner, vô hiệu hóa thu hồi phiên).
- FE: dialog kích hoạt phải bắt buộc nhập lý do và luôn gửi `reason` (đúng FE SPEC `feat-orchard-owners-fe` FE-OWNER-005).
- Nguồn: `.sdd/specs/feat-srs-account-onboarding/DELTA-UC007-009-VERIFIED-EMAIL-SMTP.md` §4.

### 2026-11-25 — FE07: sửa yield-by-grade và bổ sung dữ liệu drilldown (PR #59)

- 💥 **BREAKING** Response so sánh mùa vụ bỏ `yieldMetrics.totalGradeAKg`, `totalGradeBKg`, `totalGradeCKg`, `totalRejectedKg`: tên grade do chủ vườn cấu hình, không phải category A/B/C hoặc kết quả QC. FE dùng `gradeDistributions` theo `gradeId`/`gradeName`, `totalKg` và `percentage`; `totalActualYieldKg` vẫn bao gồm toàn bộ harvest, không trừ QC rejected.
- 💥 **BREAKING** Task detail bổ sung `workInstructions`, `targetScope`, các target ID, `targetPlantsCount`, `targetPlantIds`, `materials` và `detailCollectionLimit`. Materials gồm planned/reserved/actual và returned/damaged/lost; actual nullable không được hiển thị thành zero đã xác nhận. Hai collection giới hạn 100, tổng số giữ ở `targetPlantsCount`/`materialsCount`; không suy collection đã đầy đủ nếu count lớn hơn số phần tử. Ownership và HTX không được đọc private task giữ nguyên.
- 💥 **BREAKING** Overview HTX `outputContracts.items` thêm `deliveryDeadline` từ ngày hết hạn hợp đồng; `contractDate` vẫn là ngày ký và accepted fulfillment giữ nguồn QC.
- **Publication:** PR #59 đã merge vào `develop` tại merge commit [`b0cfcd63bb50948801a50a522a914802acb35db3`](https://github.com/hhh10234/hqscare-server/commit/b0cfcd63bb50948801a50a522a914802acb35db3), source commit [`17d2a98dff2dd3d82bf50c1021becc90f77602d4`](https://github.com/hhh10234/hqscare-server/commit/17d2a98dff2dd3d82bf50c1021becc90f77602d4). Bổ sung metadata ngày 2026-11-26, không đổi schema; lấy `src/Api/openapi.json` và changelog tại cùng publication ref bất biến do Navigator bàn giao. Đây là công bố contract, **không** xác nhận deployment/runtime hoặc FE E2E.
- **Schema snapshot (`src/Api/openapi.json`):** **2250142 raw bytes**, SHA-256 `65B22453FC987746172EC6F3D766275E713C1060B3E4579A50DA8C80EB345A12`; [schema source bất biến](https://github.com/hhh10234/hqscare-server/blob/17d2a98dff2dd3d82bf50c1021becc90f77602d4/src/Api/openapi.json), [raw schema source](https://raw.githubusercontent.com/hhh10234/hqscare-server/17d2a98dff2dd3d82bf50c1021becc90f77602d4/src/Api/openapi.json).

### 2026-11-24 — BREAKING: tạo tài khoản chủ trước, tạo vườn chọn chủ có sẵn

- `POST /api/orchard-owners` bỏ `orchardId` khỏi request, tạo tài khoản độc lập; response `orchardId` nullable và trả null khi tạo. Giữ 201 + Location, validation tài khoản và yêu cầu đổi mật khẩu ban đầu. Không còn các lỗi kiểm tra vườn tại operation này.
- `POST /api/member-orchards-register` bắt buộc `targetOwnerId` của tài khoản OrchardOwner Active chưa có vườn; tạo vườn và audit atomic, giữ response shape. Thêm 400 `MemberOrchard.TargetOwnerId.Required`, 404 `User.NotFound`, 409 `MemberOrchard.OwnerInactive`/`MemberOrchard.OwnerAlreadyAssigned`; unique race giữ `Common.UniqueConstraintViolation`.
- `GET /api/orchard-owners` thêm `availableOnly` boolean mặc định false; true lọc Active/chưa xóa/chưa gắn bất kỳ vườn nào tại SQL trước phân trang. Quyền HTX và actor từ JWT giữ nguyên; không thay schema/migration hoặc dữ liệu cũ.
- Hướng dẫn FE: `docs/owner-first-orchard-fe-handoff.md`. Đây là thay đổi source local; kết quả kiểm chứng trong hồ sơ task, không thông báo deploy hoặc FE end-to-end.

### 2026-12-03 — UC-014 campaign fields và migration (người dùng đã xác nhận apply thành công)

- 💥 **BREAKING** POST tạo campaign yêu cầu `registrationStartDate` mới; thiếu/null trả `InputCampaign.RegistrationStartDate.Required`, sau deadline trả `.OutOfRange`. `expectedDeliveryDate` cấp campaign tùy chọn, độc lập ngày dự kiến giao của từng CampaignItem khi chốt mua.
- 💥 **BREAKING theo quy tắc response của repo** CampaignSummaryDto/CampaignDetailDto thêm `campaignCode`, `registrationStartDate`, `expectedDeliveryDate`; ngày legacy có thể null. Mã server sinh bất biến dạng `IC-` + ID N uppercase (35 ký tự); search danh sách hỗ trợ cả mã. FE phải sync OpenAPI và bổ sung trường form/date picker.
- ➕ **ADDED** `InputCampaign.RegistrationNotStarted` và `InputCampaign.InvalidRegistrationPeriod`. Đăng ký/khôi phục/sửa/rút demand trước ngày bắt đầu bị từ chối; legacy start null giữ hành vi cũ. Email/thông báo diễn đạt đã công bố, không mặc định đang nhận đăng ký.
- ➕ **ADDED** migration `AddInputCampaignRegistrationDetails`: backfill mã từ ID trước NOT NULL/UNIQUE, hai ngày legacy để null, CHECK khoảng đăng ký. Đợt scaffold chỉ tạo migration/script để review; sau đó người dùng xác nhận đã chạy migration thành công trên DB của mình. DB test riêng của agent hiện chưa truy cập được instance (error 26), chưa nghiệm thu SQL/FE E2E.

### 2026-12-03 — FE-01 review follow-ups (đang triển khai, chưa nghiệm thu)

- ➕ **ADDED** GET `/api/input-campaigns/{campaignId}/demand-summary/export` (`InputCampaigns_ExportDemandSummary`), chỉ HTX, tải CSV UTF-8 toàn bộ summary theo batch; thành công `text/csv`, lỗi ProblemDetails.
- ➕ **ADDED** `/api/input-documents/{targetType}/{targetId}`: POST upload JSON `{fileName, content}` với content base64 (tối đa 10 MiB sau decode), trả 201 metadata và Location; GET phân trang `pageNumber/pageSize`. GET `/{id}` tải file riêng tư. TargetType chỉ `InputCampaign`, `SupplierDelivery`, `InputHandover`; HTX upload/đọc, owner chỉ đọc handover thuộc vườn mình. Không trả đường dẫn storage.
- 🔧 **CHANGED** Publish tạo notification trong ứng dụng và xếp email best-effort sau commit; không đổi response. Email có thể mất khi restart/hàng đợi đầy/SMTP lỗi, không làm publish thất bại. Dùng SMTP hiện có, không thêm schema/package.
- 🔧 **CHANGED** UC-022 nhận khác đơn vị khi PurchasePackage khớp code/tên đơn vị campaign; dùng ConversionFactor để đổi số lượng/đơn giá và bảo toàn thành tiền. Cùng đơn vị vẫn dùng hệ số 1. Không đổi request/response hoặc schema; mapping không xác định vẫn trả `InputHandover.IncompatibleInventoryItem`.
- 🔧 **CHANGED** JOB-01 đóng đăng ký quá hạn theo ngày Việt Nam, giữ kiểm tra deadline tại API; UC-014 không nằm trong đợt này.
- ➕ **ADDED** Catalog lỗi/validation `CoordinationDocument.*`. Cần cấu hình `CoordinationDocuments:RootPath` tuyệt đối, ngoài content root; không có fallback công khai. FE cần sync OpenAPI mới và bổ sung tải file/upload JSON base64; backend chưa tự sửa repo FE.

### 2026-11-17 — QuocAnh sau merge develop: hợp nhất InputProducts UC-067 và FE-01

- 🔧 **CHANGED** Khôi phục đầy đủ 6 API InputProducts từ develop `85f8e45` sau merge `65e160c`; kết thúc trạng thái tạm gỡ hai GET của entry chuẩn bị merge bên dưới. Giữ URL/operationId của develop, DTO có `rowVersion` base64 và tìm kiếm mở rộng theo brand/manufacturer/activeIngredient.
- Loại bỏ mapping, DI và registry đọc trùng; bỏ Compile Remove liên quan InputProducts. Hợp nhất catalog/matrices của API danh mục, kho/chi phí và 23 operation điều phối FE-01; regenerate OpenAPI từ code tích hợp thay vì chọn riêng snapshot một nhánh.
- FE sync client từ đúng revision hợp nhất được bàn giao; hướng dẫn: [FE-01 InputProducts migration](docs/fe01-input-products-develop-migration.md). Không suy ra trạng thái deploy hoặc nghiệm thu runtime từ việc có contract local.

### 2026-11-17 — QuocAnh: gỡ InputProducts trùng để nhận implementation UC-067 từ develop

- 💥 **BREAKING — snapshot chuẩn bị merge:** gỡ `GET /api/input-products` (`InputProducts_GetPaged`) và `GET /api/input-products/{id}` (`InputProducts_GetById`) cùng implementation đọc riêng của QuocAnh. Người phụ trách sẽ merge develop để nhận lại hai API cùng URL/operationId và bộ quản trị UC-067; task này không tự merge.
- 💥 **BREAKING — snapshot trung gian:** gỡ validation codes `InputProduct.Id.Required`, `InputProduct.Category.TooLong`, `InputProduct.Status.InvalidValue` do implementation trùng khai báo. Develop cung cấp lại catalog InputProducts sau merge; giữ các lỗi Domain đang được campaign/kho dùng.
- Contract đích đối chiếu develop `85f8e45`: DTO thêm `rowVersion` base64; tìm kiếm mở rộng sang brand/manufacturer/activeIngredient; sort productName → manufacturer → id. API điều phối campaign/demand/allocation/delivery/handover giữ nguyên.
- FE **không sync hoặc deploy snapshot trung gian**. Sau merge, backend sinh và kiểm chứng OpenAPI hợp nhất rồi FE sync client. Không chọn riêng OpenAPI của develop làm hợp đồng cuối vì thiếu API điều phối QuocAnh. Hướng dẫn: [FE-01 InputProducts migration](docs/fe01-input-products-develop-migration.md).

### 2026-11-14 — InputCoordination: required pagination object validation

- ➕ **ADDED** `Common.Page.Required`: các query danh sách InputCoordination từ chối đối tượng `Page` null tại Application validation. HTTP controller vẫn tạo đối tượng phân trang từ query parameters như trước; không thay đổi route hoặc response shape. Validation các field con giữ nguyên mã lỗi và property path.

### 2026-11-10 — FE-01: Campaign, demand, allocation and handover API (chưa nghiệm thu runtime)

- ➕ **ADDED** 23 operations: campaign list/detail/items/create/publish; own/all demands, summary, allocations, register/update/withdraw, confirm purchase/set allocations; supplier delivery list/detail/lines/create; handover list/detail/lines/create/confirm. Routes, operationIds, inputs và các DTO nằm trong generated `src/Api/openapi.json`; hướng dẫn tích hợp tại `docs/fe01-api-handoff.md`.
- ➕ **ADDED** 89 validation codes và 7 domain codes cho reference/state/offer/allocation/mapping/receipt bounds và confirm lặp. Tạo mới trả 201 + Location + id; mutation khác 200 body rỗng; lỗi ProblemDetails theo operation metadata. Catalog trạng thái cũ được giữ nguyên.
- Campaign/demand/handover `version` là snapshot token base64 tám byte từ audit hiện hữu, không phải cột SQL mới; inventory dùng rowVersion đã có. Viết theo campaign được điều phối qua transaction/parent lock; xác nhận nhận hàng cùng movements/stock/WAC/audit. Đây là mô tả implementation, chưa có bằng chứng test concurrency hoặc SQL runtime.
- Không tạo/sửa migration, snapshot hoặc schema; không chạy database. Withdrawal dùng RequestedQuantity=0 và lịch sử; mapping dùng InventoryMovements.SourceReferenceId tới handover line. Giá 0/nhận 0 theo hợp đồng mới, không đổi semantics nhập kho package cũ.
- Người dùng yêu cầu bỏ qua test ở đợt này; chỉ build/sinh contract, chưa công bố CI/test/deploy/FE sync đã đạt. FE sync client từ revision bàn giao khi người dùng chọn, không tự dùng bản đang deploy như bằng chứng có các routes này.

### 2026-11-09 — FE-01: InputProduct read API (đang triển khai)

- ➕ **ADDED** `GET /api/input-products` (`InputProducts_GetPaged`): danh mục vật tư chuẩn, role `CooperativeRepresentative` hoặc `OrchardOwner`. Filter `searchTerm` tìm tên (trim, tối đa 100), `category` so khớp category sau trim (tối đa 50), `status` Active/Inactive; pageNumber mặc định 1, pageSize mặc định 20, miền 1–100. Sort ProductName ASC, Id ASC. Trả 200, items + metadata.
- ➕ **ADDED** `GET /api/input-products/{id}` (`InputProducts_GetById`): cùng quyền, trả 200 `InputProductDto` hoặc 404 `InputProduct.NotFound`. DTO gồm id/productName/category/purchasePackage/brand/manufacturer/activeIngredient/status; không có code/unit/conversionFactor.
- ➕ **ADDED** validation codes `InputProduct.Id.Required`, `InputProduct.Category.TooLong`, `InputProduct.Status.InvalidValue`. Errors theo ProblemDetails hiện hữu; invalid query 400, thiếu JWT 401, sai role 403.
- Chưa nghiệm thu runtime/publication/FE sync. Sau khi OpenAPI của thay đổi này được kiểm chứng và bàn giao, FE sinh lại client từ đúng revision bằng quy trình sync hiện có.

### 2026-11-13 — UC-077 View Material Consumption Report: báo cáo tiêu hao vật tư theo mùa vụ / zone / vật tư / kỳ

> Endpoint này **chưa có trên `develop`** (cùng nhánh `feat/uc067-shared-input-product-catalog` với UC-067…076, YC-FE-01).
> **`openapi.json` SHA-256:** `6B908EF87EA747645E0874F4A08B8D573D54EA65E7E738D22A79BAE59A410902` (1,843,808 byte, 117 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. Mục này bao toàn bộ hợp đồng tới thời điểm bàn giao.

- ➕ **ADDED** 1 endpoint chỉ đọc (FE-05 Inventory & Cost):

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `GET /api/orchards/{orchardId}/material-consumption` | `MaterialConsumption_Get` | 200 `MaterialConsumptionReportDto` |

  - Quyền: chỉ `OrchardOwner`, vườn của chính mình; vườn người khác hoặc không tồn tại → 404 `MemberOrchard.NotFound`; HTX → 403; chỉ đọc.
  - Query: **mọi bộ lọc tuỳ chọn**, kết hợp AND: `cropSeasonId`, `zoneId`, `inventoryItemId` (đích không tồn tại hoặc khác vườn → 404 `CropSeason.NotFound` / `Zone.NotFound` / `InventoryItem.NotFound`; vật tư là công cụ → 400 `InventoryItem.InvalidItemType`); `fromDate`/`toDate` (`yyyy-MM-dd`, tính cả hai đầu, có thể chỉ một đầu, `2000-01-01…2100-12-31`, `toDate ≥ fromDate` khi có cả hai); `pageNumber` (mặc định 1), `pageSize` (1–100, mặc định 20). Không bộ lọc = toàn bộ tiêu hao của vườn. Mùa vụ + zone không chứa mùa vụ đó → 200 rỗng.
  - DTO:
    - `MaterialConsumptionReportDto` (11 field): `{ cropSeasonId, zoneId, inventoryItemId, fromDate, toDate, hasConsumption, itemCount, taskCount, totalEstimatedCost, hasUnknownCostBasis, rows }`.
    - `MaterialConsumptionRowDto` (12 field): `{ inventoryItemId, itemName, itemStatus, inputProductId, stockUnitId, stockUnitCode, stockUnitName, quantityUsed, taskCount, estimatedCost, hasUnknownCostBasis, unknownCostQuantity }`.
    - `rows` là `PaginatedList` (`items` + `metadata`), một dòng một vật tư, thứ tự `itemName` rồi `inventoryItemId` tăng dần; `quantityUsed` theo đơn vị tồn kho của vật tư (`stockUnitCode`/`stockUnitName`); không có tổng số lượng giữa các vật tư.
  - Cách tính (SPEC §20.3–20.5): chỉ tiêu hao thực tế của task `Verified` (`TaskResources.ActualQuantityUsed > 0`), kỳ theo `executionDate` của task; chỉ vật tư `ConsumableMaterial`, kể cả `Retired`; không tính kế hoạch/đặt chỗ, task chưa nghiệm thu, công cụ, điều chỉnh kho hay movement `Consumption`. Tiền = lượng × đơn giá vốn lúc nghiệm thu; phần thiếu đơn giá → `hasUnknownCostBasis = true` và `unknownCostQuantity`, tổng vẫn là số cho phần biết giá. **Không làm tròn**; `totalEstimatedCost` bằng `consumableCost` của `OperationalCostSummary_Get` cùng vườn/kỳ (và cùng mùa vụ/zone).
  - Alt 3: không có tiêu hao → 200, `hasConsumption = false` (FE hiện thông báo "chưa có tiêu hao cho lựa chọn"); không 404.
  - **Ràng buộc FE-04:** tiêu hao chỉ phát sinh khi task được nghiệm thu (`Verified`); chưa có API nghiệm thu (UC-053…058) nên trên môi trường thật báo cáo hiện luôn rỗng.
  - **Lỗi:** 400 `Common.ValidationFailed` + 7 mã mới (`MaterialConsumption.OrchardId.Required`, `MaterialConsumption.CropSeasonId.InvalidValue`, `MaterialConsumption.ZoneId.InvalidValue`, `MaterialConsumption.InventoryItemId.InvalidValue`, `MaterialConsumption.FromDate.OutOfRange`, `MaterialConsumption.ToDate.OutOfRange`, `MaterialConsumption.ToDate.BeforeFromDate`), `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`, binding `Common.InvalidInputType` (uuid/ngày sai định dạng), `InventoryItem.InvalidItemType`; 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 `MemberOrchard.NotFound`, `CropSeason.NotFound`, `Zone.NotFound`, `InventoryItem.NotFound`.
- ➕ **ADDED — mã lỗi:** 7 mã validation. Tổng catalog 739 mã không tính 4 mã G6 (Domain 364, Application 365, Api 10).
- **Schema dùng chung:** đối chiếu `src/Api/openapi.json` với HEAD `d64b2f7` — chỉ **thêm** 3 schema `MaterialConsumptionReportDto`, `MaterialConsumptionRowDto`, `PaginatedListOfMaterialConsumptionRowDto`, 1 path, tag `MaterialConsumption` và 7 mã trong `x-error-catalog`; 252 schema có sẵn (gồm `InventoryItemStatus`, `PaginationMetadata`, `ProblemDetails`) và mọi path, profile lỗi khác **không đổi**. Không có enum công khai mới (`itemStatus` dùng `InventoryItemStatus` đã công khai từ UC-068).
- **FE:** chạy `npm run api:sync` khi hash khớp; thêm bản dịch 7 mã mới.


### 2026-11-12 — UC-076 View Operational Cost Summary: tổng hợp chi phí vận hành theo Task / Zone / Crop Season

> Endpoint này **chưa có trên `develop`** (cùng nhánh `feat/uc067-shared-input-product-catalog` với UC-067…075, YC-FE-01).
> **`openapi.json` SHA-256:** `4C6AB5802321F6538FBF018600142AB51DCDC7B4C264BE3F89BB3DFD9B666E5D` (1,822,745 byte, 116 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. Mục này bao toàn bộ hợp đồng tới thời điểm bàn giao.

- ➕ **ADDED** 1 endpoint chỉ đọc (FE-05 Inventory & Cost):

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `GET /api/orchards/{orchardId}/operational-cost-summary` | `OperationalCostSummary_Get` | 200 `OperationalCostSummaryDto` |

  - Quyền: chỉ `OrchardOwner`, vườn của chính mình: vườn người khác hoặc không tồn tại → 404 `MemberOrchard.NotFound` (không phân biệt hai trường hợp); HTX → 403; chỉ đọc (`IQuery`, không thay đổi dữ liệu).
  - Query: `scope` (bắt buộc, `Task` | `Zone` | `CropSeason`), `fromDate`/`toDate` (bắt buộc, `yyyy-MM-dd`, tính cả hai đầu, `2000-01-01…2100-12-31`, `toDate ≥ fromDate`, không giới hạn độ dài kỳ), `targetId` (tuỳ chọn; đích không tồn tại hoặc khác vườn → 404 `CareTask.NotFound` / `Zone.NotFound` / `CropSeason.NotFound` theo `scope`), `pageNumber` (mặc định 1), `pageSize` (1–100, mặc định 20).
  - DTO:
    - `OperationalCostSummaryDto` (12 field): `{ scope, targetId, fromDate, toDate, hasCostData, allocated, unallocated, directExpensesByCategory, toolPurchaseSpending, toolPurchaseCount, hasUnknownToolPurchaseAmount, rows }`.
    - `CostBreakdownDto` (9 field): `{ consumableCost, laborCost, directExpenses, estimatedOperationalCost, taskCount, unrecordedLaborTaskCount, hasUnknownConsumableCost, hasUnrecordedLaborCost, hasInconsistentAttribution }`.
    - `CostSummaryRowDto` (21 field): `{ targetId, taskType, taskStatus, executionDate, zoneId, zoneCode, zoneName, cropSeasonId, cropSeasonName, cropSeasonStatus, startDate, endDate, consumableCost, laborCost, directExpenses, estimatedOperationalCost, taskCount, unrecordedLaborTaskCount, hasUnknownConsumableCost, hasUnrecordedLaborCost, hasInconsistentAttribution }`.
    - `CategoryAmountDto` (2 field): `{ category, amount }`.
    - `rows` là `PaginatedList` (`items` + `metadata`), field nhãn không thuộc scope là `null`, thứ tự dòng theo SPEC §19.2 (Task: `executionDate` giảm dần rồi `targetId` giảm dần; Zone: `zoneName` tăng dần rồi `targetId` tăng dần; CropSeason: `startDate` giảm dần rồi `targetId` giảm dần).
  - Cách tính (tóm tắt SPEC §19.3–19.5):
    - Nguồn và ngày lọc từng nguồn: tiêu hao vật tư thực tế lấy từ `TaskResources` của task `Verified`, `ActualQuantityUsed > 0`, tiền = `ActualQuantityUsed × CostBasisAtPosting`, lọc `CareTask.ExecutionDate ∈ [fromDate, toDate]`; nhân công task lấy từ task `Completed` hoặc `Verified`, tiền = `TotalLaborCost` (null = chưa ghi), lọc `CareTask.ExecutionDate ∈ [fromDate, toDate]`; chi phí vận hành trực tiếp lấy từ `OperationalExpenses`, tiền = `Amount`, lọc `ExpenseDate ∈ [fromDate, toDate]`; tiền mua công cụ riêng lấy từ `InventoryMovements` loại `ToolPurchase`, tiền = `Amount` (null = không biết số tiền), lọc `MovementDate` theo biên ngày Việt Nam (`[startOfVietnamDay(fromDate), startOfVietnamDay(toDate + 1 ngày))`).
    - Bảng quy chi phí rút gọn: Task `Completed`/`Verified` T quy về T (Task scope), Zone của T (Zone scope), mùa vụ của T (CropSeason scope); chi phí gắn Task T quy về T, Zone của T, mùa vụ của T; chi phí gắn Zone Z quy về Z ở Zone scope; chi phí gắn Crop Season S quy về `S.ZoneId` ở Zone scope và S ở CropSeason scope; chi phí không liên kết đưa vào `unallocated`.
    - `unallocated`: là `null` khi có `targetId`. Khi không có `targetId`, bất biến `allocated + unallocated` (từng thành phần tiền, `taskCount`, `unrecordedLaborTaskCount`) bằng nhau ở cả 3 scope.
    - `estimatedOperationalCost = consumableCost + laborCost + directExpenses`; nhận giá trị `null` khi `hasUnknownConsumableCost` hoặc `hasInconsistentAttribution`. Nhân công chưa ghi chỉ đếm (`unrecordedLaborTaskCount`, cờ `hasUnrecordedLaborCost`), không làm ước tính thành null.
    - **Không làm tròn** số tiền ở backend (giữ nguyên độ chính xác để khớp dashboard; FE định dạng VND).
    - Tiền mua công cụ riêng (`toolPurchaseSpending` null khi có khoản không biết số tiền, kèm `hasUnknownToolPurchaseAmount`), không cộng vào ước tính (GBR-99).
  - Alt 4: không có chi phí → 200, `hasCostData = false` (FE hiện thông báo "chưa có chi phí"); không 404.
  - **Ràng buộc FE-04:** tiêu hao vật tư chỉ phát sinh khi task được nghiệm thu (`Verified`); chưa có API Start/ReportCompletion/Verify (UC-053…058) nên trên môi trường thật `consumableCost` hiện luôn 0.
  - **Lỗi:** 400 `Common.ValidationFailed` + 9 mã mới (`OperationalCostSummary.OrchardId.Required`, `OperationalCostSummary.Scope.Required`, `OperationalCostSummary.Scope.InvalidValue`, `OperationalCostSummary.TargetId.InvalidValue`, `OperationalCostSummary.FromDate.Required`, `OperationalCostSummary.ToDate.Required`, `OperationalCostSummary.FromDate.OutOfRange`, `OperationalCostSummary.ToDate.OutOfRange`, `OperationalCostSummary.ToDate.BeforeFromDate`), `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`, binding `Common.InvalidInputType`; 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 bốn mã ở trên (`MemberOrchard.NotFound`, `CareTask.NotFound`, `Zone.NotFound`, `CropSeason.NotFound`).
- ➕ **ADDED — enum công khai mới:**
  - `CostSummaryScope` (`Task`, `Zone`, `CropSeason`).
  - `CropSeasonStatus` (`Active`, `Closed`) — lần đầu xuất hiện trên một DTO công khai (`CostSummaryRowDto.cropSeasonStatus`).
- ➕ **ADDED — mã lỗi:** 9 mã validation. Tổng catalog 732 mã không tính 4 mã G6 (Domain 364, Application 358, Api 10).
- **Schema dùng chung:** không schema, enum hay operation có sẵn nào đổi (so `openapi.json` với commit `2129c4b`: chỉ thêm 1 operation, 7 schema `CategoryAmountDto`, `CostBreakdownDto`, `CostSummaryRowDto`, `CostSummaryScope`, `CropSeasonStatus`, `OperationalCostSummaryDto`, `PaginatedListOfCostSummaryRowDto`, 9 mã trong `x-error-catalog` và tag `OperationalCostSummary`). `CostSummaryRowDto` dùng lại enum công khai `CareTaskType`, `CareTaskStatus` có sẵn, không thêm giá trị. Schema `CropSeasonStatus` có `null` trong `enum` (`["Active", "Closed", null]`) vì enum xuất hiện lần đầu từ property nullable — cùng quy ước với `ToolStatus` đã bàn giao ở UC-073. Request cũ không bị ảnh hưởng.
- **FE:** chạy `npm run api:sync` khi hash khớp; thêm bản dịch 9 mã mới, nhãn `CostSummaryScope` và `CropSeasonStatus`.

### 2026-11-11 — UC-075 Record Direct Operational Expense: ghi và xem chi phí vận hành trực tiếp

> Endpoint này **chưa có trên `develop`** (cùng nhánh `feat/uc067-shared-input-product-catalog` với UC-067…074, YC-FE-01).
> **`openapi.json` SHA-256:** `9E34F3BC0F701E43DD753406B1FB3EE2695A0DACDABD01D2A6951FEB27BF28C6` (1,796,620 byte, 115 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. Mục này bao toàn bộ hợp đồng tới thời điểm bàn giao.

- ➕ **ADDED** 3 endpoint (FE-05 Inventory & Cost):

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `POST /api/orchards/{orchardId}/operational-expenses` | `OperationalExpenses_Create` | 201 + `Location` + `CreateOperationalExpenseResponseDto { id }` |
  | `GET /api/orchards/{orchardId}/operational-expenses` | `OperationalExpenses_GetList` | 200 `PaginatedList<OperationalExpenseDto>` |
  | `GET /api/orchards/{orchardId}/operational-expenses/{expenseId}` | `OperationalExpenses_GetById` | 200 `OperationalExpenseDto` |

  Chỉ `OrchardOwner`, chỉ vườn của chính mình: vườn người khác hoặc không tồn tại → 404 `MemberOrchard.NotFound` (không phân biệt hai trường hợp); HTX → 403.
  - Body POST `CreateOperationalExpenseRequest`: `{ expenseDate, amount, category, note, relatedCareTaskId, relatedZoneId, relatedCropSeasonId }`. `expenseDate` (`yyyy-MM-dd`, bắt buộc, không chặn ngày tương lai, không đặt cận dưới); `amount` (bắt buộc, `> 0`, `≤ 9999999999999999.99`, tối đa 2 chữ số thập phân, **không làm tròn**); `category` (`ExpenseCategory`, bắt buộc); `note` (tuỳ chọn, tối đa 500 ký tự sau trim, rỗng/khoảng trắng thành null); các trường liên kết tuỳ chọn, gửi `Guid.Empty` bị từ chối. **Tối đa một** liên kết Task/Zone/Crop Season (§18.4, gửi ≥ 2 → 400 `OperationalExpense.RelatedTarget.MultipleNotAllowed`). Liên kết không tồn tại hoặc thuộc vườn khác → 404 với mã của đích (`CareTask.NotFound`, `Zone.NotFound`, `CropSeason.NotFound`). Task liên kết ở trạng thái `Cancelled` → 409 `OperationalExpense.RelatedCareTaskCancelled` (các trạng thái khác `Scheduled`, `InProgress`, `Completed`, `Verified` đều được). Mùa vụ `Active` và `Closed` đều được liên kết. Không có `rowVersion` trong request (tạo mới). Thành công trả 201 Created + header `Location: /api/orchards/{orchardId}/operational-expenses/{id}` + `CreateOperationalExpenseResponseDto { id }`.
  - Query GET danh sách: `fromDate`, `toDate` (`yyyy-MM-dd`, tuỳ chọn, so trực tiếp trên `expenseDate`, tính cả hai đầu, trong khoảng `2000-01-01 … 2100-12-31`, `toDate ≥ fromDate`), `category` (tuỳ chọn, `ExpenseCategory`), `pageNumber` (mặc định 1), `pageSize` (1–100, mặc định 20). Thứ tự: `expenseDate` giảm dần, rồi `id` giảm dần làm khoá phụ.
  - `OperationalExpenseDto` 13 field: `{ id, expenseDate, amount, category, note, relatedCareTaskId, relatedCareTaskType, relatedCareTaskExecutionDate, relatedZoneId, relatedZoneName, relatedCropSeasonId, relatedCropSeasonName, rowVersion }`. `rowVersion` có sẵn cho sửa/xoá sau này (chưa có endpoint sửa/xoá). GET chi tiết chi phí không tồn tại hoặc thuộc vườn khác → 404 `OperationalExpense.NotFound`.
  - **Lỗi** (ProblemDetails): 400 `Common.ValidationFailed` với `validationErrors[].code` ∈ 15 mã validation mới (`OperationalExpense.OrchardId.Required`, `OperationalExpense.Id.Required`, `OperationalExpense.ExpenseDate.Required`, `OperationalExpense.Amount.Required`, `OperationalExpense.Amount.OutOfRange`, `OperationalExpense.Category.Required`, `OperationalExpense.Category.InvalidValue`, `OperationalExpense.Note.TooLong`, `OperationalExpense.RelatedCareTaskId.InvalidValue`, `OperationalExpense.RelatedZoneId.InvalidValue`, `OperationalExpense.RelatedCropSeasonId.InvalidValue`, `OperationalExpense.RelatedTarget.MultipleNotAllowed`, `OperationalExpense.FromDate.OutOfRange`, `OperationalExpense.ToDate.OutOfRange`, `OperationalExpense.ToDate.BeforeFromDate`), `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`; binding `Common.InvalidJsonFormat`/`Common.InvalidInputType`; 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 `MemberOrchard.NotFound`, `CareTask.NotFound`, `Zone.NotFound`, `CropSeason.NotFound`, `OperationalExpense.NotFound`; 409 `OperationalExpense.RelatedCareTaskCancelled`; 415 `Common.UnsupportedMediaType` (chỉ POST).
  - Postcondition (§18.7): chi phí gắn mùa vụ Active hiện trong `GET /api/dashboards/orchard-operational`; gắn mùa vụ hoặc task có mùa vụ hiện trong `GET /api/dashboards/records/CropSeason/{seasonId}`; chi phí chỉ gắn Zone hoặc không gắn **chưa** vào tổng hợp nào (chờ UC-076).
- ➕ **ADDED — enum công khai mới:** `ExpenseCategory` (`Transport`, `ExternalService`, `EquipmentRental`, `Other`).
- ➕ **ADDED — mã lỗi:** 15 mã validation + 7 mã Domain (6 mã `OperationalExpense.RelatedZoneRequired`, `ZoneMismatch`, `CrossOrchardZone`, `RelatedCropSeasonRequired`, `CropSeasonMismatch`, `CropSeasonOrchardUnverifiable` trước đây đã được Domain trả về nhưng chưa có trong catalog; qua API không tới được vì handler trả 404 trước) + `OperationalExpense.RelatedCareTaskCancelled`. Tổng catalog 723 mã không tính 4 mã G6 (Domain 364, Application 349, Api 10).
- **Schema dùng chung:** không schema, enum hay operation có sẵn nào đổi (so `openapi.json` với commit `0fc00e4`: chỉ thêm 3 operation, 5 schema `CreateOperationalExpenseRequest`, `CreateOperationalExpenseResponseDto`, `ExpenseCategory`, `OperationalExpenseDto`, `PaginatedListOfOperationalExpenseDto`, 22 mã trong `x-error-catalog` và tag `OperationalExpenses`). `OperationalExpenseDto.relatedCareTaskType` dùng lại enum công khai `CareTaskType` có sẵn, không thêm giá trị. Request cũ không bị ảnh hưởng.
- **FE:** chạy `npm run api:sync` khi hash khớp; thêm bản dịch các mã mới và nhãn `ExpenseCategory`.

### 2026-11-11 — YC-FE-01 (UC-074): danh sách công việc đã thực hiện của vườn + hợp nhất `develop` (CareTask management #45)

> Endpoint này **chưa có trên `develop`** (cùng nhánh `feat/uc067-shared-input-product-catalog` với UC-067…074, nhánh đã merge `develop` `749c049`).
> **`openapi.json` SHA-256:** `F5D895402BC1FA6EF4CF65543126B0796EFFBE61F77DF3B0481945C991A89958` (1,747,580 byte, 112 operation) — FE chỉ `api:sync` khi hash file nguồn trùng giá trị này. Mục này bao toàn bộ hợp đồng tới thời điểm bàn giao (UC-067…074, YC-FE-01 và các API đã có trên `develop`).

- ➕ **ADDED** 1 endpoint chỉ đọc (FE-05 Inventory & Cost):

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `GET /api/orchards/{orchardId}/care-tasks/executed` | `CareTasks_GetExecutedTasks` | 200 `PaginatedList<ExecutedCareTaskDto>` |

  Quyền: chỉ `OrchardOwner`, chỉ vườn của mình (vườn người khác/không tồn tại → 404 `MemberOrchard.NotFound`, không phân biệt), HTX → 403.
  - Query: `status` (`Completed` | `Verified`; bỏ trống = cả hai), `laborCostRecorded` (`true` = đã ghi kể cả 0 đồng, `false` = chưa ghi; bỏ trống = tất cả), `fromDate`/`toDate` (`yyyy-MM-dd`, so trên `executionDate`, tính cả hai đầu, `2000-01-01…2100-12-31`), `pageNumber` (mặc định 1), `pageSize` (1–100, mặc định 20).
  - Thứ tự: `completedAt` giảm dần, rồi `taskId` giảm dần.
  - `ExecutedCareTaskDto` 21 field `{ taskId, taskType, status, executionMethod, targetScope, executionDate, completedAt, verifiedAt, cropSeasonId, cropSeasonName, zoneId, zoneCode, zoneName, rowId, rowCode, rowName, plantId, plantPositionCode, targetPlantCount, workerCount, totalLaborCost }`; `totalLaborCost = null` là **chưa ghi**, `0` là đã ghi 0 đồng; FE tự ghép nhãn đối tượng từ vùng/hàng/vị trí cây/số cây (backend không trả chuỗi nhãn); không có tên/điện thoại nhân công, không `rowVersion` — trước khi PUT chi phí FE gọi `CareTasks_GetLaborCost` để lấy `rowVersion` mới nhất.
  - **Lỗi** (ProblemDetails): 400 `Common.ValidationFailed` với `validationErrors[].code` ∈ `CareTask.OrchardId.Required`, `CareTask.Status.InvalidValue`, `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`, `CareTask.FromDate.OutOfRange`, `CareTask.ToDate.OutOfRange`, `CareTask.FromDate.GreaterThanToDate`, `Common.InvalidInputType` (giá trị sai kiểu); 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 `MemberOrchard.NotFound`.
- ➕ **ADDED — mã lỗi:** 2 mã validation `CareTask.FromDate.OutOfRange`, `CareTask.ToDate.OutOfRange` (tổng catalog sau khi hợp nhất `develop`: 701 mã không tính 4 mã G6). `CareTask.Status.InvalidValue` (có sẵn từ #45) nay cũng báo khi `status` không phải `Completed`/`Verified` trên endpoint này.
- 🔧 **CHANGED — hợp nhất `develop`:** UC-074 giữ nguyên path và operationId (`CareTasks_GetLaborCost`, `CareTasks_RecordLaborCost`); controller dùng chung class `CareTasksController` với API #45 (`/api/care-tasks…`). Hai cặp mã cùng nghĩa cùng tồn tại (không đổi mã nào): `CareTask.OrchardId.Required` (UC-074, YC-FE-01) / `CareTask.MemberOrchardId.Required` (#45); `CareTask.RowVersion.InvalidFormat` (UC-074) / `CareTask.RowVersion.Invalid` (#45) — FE dịch cả bốn.
- **Schema dùng chung:** không schema có sẵn nào đổi (so `openapi.json` với commit merge `0606f8d`: chỉ thêm path `/api/orchards/{orchardId}/care-tasks/executed`, schema `ExecutedCareTaskDto`, `PaginatedListOfExecutedCareTaskDto` và 2 mã). Thay đổi duy nhất trên phần đã có: mô tả điều kiện của mã `CareTask.Status.InvalidValue` trong `x-error-catalog` (hiện cả trong mô tả lỗi 400 của `GET /api/care-tasks`) — chỉ là văn bản tài liệu, request cũ không bị ảnh hưởng. Không có thay đổi schema dùng chung kiểu `MovementSourceType` (UC-073).
- **FE:** chạy `npm run api:sync` khi hash khớp; thêm bản dịch 2 mã mới.

### 2026-11-11 — UC-074 Record Task Labor Cost: ghi và sửa tổng chi phí nhân công của công việc

> Endpoint này **chưa có trên `develop`** (cùng nhánh `feat/uc067-shared-input-product-catalog` với UC-067…073); đây là 2 endpoint đầu tiên của CareTask.

- ➕ **ADDED** 2 endpoint (FE-05 Inventory & Cost; bảng `CareTasks` thêm cột `LaborCostNote`):

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `GET /api/orchards/{orchardId}/care-tasks/{taskId}/labor-cost` | `CareTasks_GetLaborCost` | 200 `TaskLaborCostDto` |
  | `PUT /api/orchards/{orchardId}/care-tasks/{taskId}/labor-cost` | `CareTasks_RecordLaborCost` | 200, body rỗng |

  Chỉ `OrchardOwner`, chỉ vườn của chính mình: vườn người khác hoặc không tồn tại → 404 `MemberOrchard.NotFound` (không phân biệt); task không tồn tại hoặc khác vườn → 404 `CareTask.NotFound`. HTX → 403. Nhân công không có cách nào xem chi phí.
  - `TaskLaborCostDto` 12 field `{ taskId, taskType, status, executionMethod, executionDate, startedAt, completedAt, verifiedAt, workers, totalLaborCost, laborCostNote, rowVersion }`; `workers[]` = `{ workerId, name, joinedAt, completedAt }` xếp theo `joinedAt` (không có số điện thoại); "khoảng thời gian làm" = `startedAt` → `completedAt` (ISO 8601 UTC); `totalLaborCost = null` nghĩa là **chưa ghi**, `0` là đã ghi 0 đồng; GET trả 200 cho mọi trạng thái task (FE bật/tắt nút theo `status`).
  - Body PUT `{ totalLaborCost, laborCostNote, correctionReason, rowVersion }`: `totalLaborCost` bắt buộc, `0 … 9999999999999999.99`, tối đa 2 chữ số thập phân, **không làm tròn**; `laborCostNote` tuỳ chọn ≤ 500 ký tự sau trim; `correctionReason` bắt buộc **khi task đã có chi phí** (kể cả số nhập lúc nghiệm thu), bỏ qua khi ghi lần đầu, ≤ 500 ký tự; `rowVersion` 8 byte base64. Chỉ task `Completed`/`Verified`. Sửa mà số tiền và ghi chú đều không đổi → 400. Sau PUT, FE gọi lại GET để lấy `rowVersion` mới. Số cũ được lưu trong lịch sử thay đổi (chưa có API xem lịch sử).
  - **Lỗi** (ProblemDetails): 400 `Common.ValidationFailed` với `validationErrors[].code` ∈ 8 mã `CareTask.OrchardId.Required`, `CareTask.Id.Required`, `CareTask.TotalLaborCost.Required`, `CareTask.TotalLaborCost.OutOfRange`, `CareTask.LaborCostNote.TooLong`, `CareTask.CorrectionReason.TooLong`, `CareTask.RowVersion.Required`, `CareTask.RowVersion.InvalidFormat` (GET chỉ 2 mã đầu); 400 `CareTask.LaborCostCorrectionReasonRequired`, `CareTask.LaborCostUnchanged`, `CareTask.InvalidLaborCost`; binding `Common.InvalidJsonFormat`/`Common.InvalidInputType`; 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 như trên; 409 `CareTask.LaborCostNotAllowed` (task chưa thực hiện hoặc đã huỷ), `Common.ConcurrencyConflict`; 415 `Common.UnsupportedMediaType` (chỉ PUT).
- ➕ **ADDED — enum công khai mới:** `CareTaskExecutionMethod` (`Personal`, `Worker`).
- ➕ **ADDED — mã lỗi:** 4 mã Domain + 8 mã validation (tổng catalog 652 mã: Domain 348, Application 294, Api 10).
- **FE:** chạy `npm run api:sync` sau khi hợp đồng được bàn giao; thêm bản dịch 12 mã lỗi mới và nhãn cho `CareTaskExecutionMethod`.

### 2026-11-10 — UC-073 View Inventory Status and Movement History: xem lịch sử biến động kho

> Endpoint này **chưa có trên `develop`** (cùng nhánh `feat/uc067-shared-input-product-catalog` với UC-067/068/069/070/071/072).

- ➕ **ADDED** 1 endpoint chỉ đọc (FE-05 Inventory & Cost). Chỉ cho `OrchardOwner`, và chỉ trên **vườn của chính mình**: vườn của người khác hoặc không tồn tại → 404 `MemberOrchard.NotFound` (không phân biệt hai trường hợp); mặt hàng không tồn tại hoặc không thuộc vườn → 404 `InventoryItem.NotFound`.

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `GET /api/orchards/{orchardId}/inventory-items/{itemId}/movements` | `InventoryItems_GetMovements` | 200 `PaginatedList<InventoryMovementDto>` |

  - Query string: `fromDate`, `toDate` (`yyyy-MM-dd`, tuỳ chọn, **ngày theo giờ Việt Nam, tính cả hai đầu**, trong khoảng `2000-01-01`…`2100-12-31`, `toDate ≥ fromDate`; bỏ cả hai = toàn bộ lịch sử), `pageNumber` (mặc định 1), `pageSize` (1–100, mặc định 20).
  - Thứ tự: tăng dần theo `movementDate`, rồi `id` làm khoá phụ để phân trang ổn định.
  - `InventoryMovementDto`: gồm 13 field `{ id, movementType, movementDate, quantity, packageQuantity, unitPrice, amount, sourceType, sourceReferenceId, fromToolStatus, toToolStatus, reason, note }`. `movementDate` là ISO 8601 UTC (FE tự hiển thị theo múi giờ); `quantity` của `Adjustment` là delta **có dấu**, loại khác là số dương (FE suy chiều tăng/giảm từ `movementType`); `unitPrice`, `amount`, `packageQuantity`, `reason`, `note`, `fromToolStatus`, `toToolStatus` có thể null tuỳ loại.
  - Tình trạng kho (tồn / giữ chỗ / khả dụng / 5 pool, thiếu hụt, tồn âm) dùng lại 2 GET UC-068, **không đổi**: FE tự cảnh báo khi `availableQuantity < 0` (thiếu hụt) hoặc `onHandQuantity < 0` (tồn âm); danh sách rỗng = `metadata.totalCount = 0`.
  - **Lỗi** (ProblemDetails): 400 `Common.ValidationFailed` với `validationErrors[].code` ∈ `InventoryItem.OrchardId.Required`, `InventoryItem.Id.Required`, `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`, `InventoryItem.FromDate.OutOfRange`, `InventoryItem.ToDate.OutOfRange`, `InventoryItem.ToDate.BeforeFromDate`, `Common.InvalidInputType` (ngày/số sai định dạng); 401 `Auth.Unauthorized`; 403 `Auth.Forbidden` (role khác `OrchardOwner`); 404 `MemberOrchard.NotFound`, `InventoryItem.NotFound`.
- ➕ **ADDED — enum công khai mới:** `MovementType` (`Receipt`, `ToolPurchase`, `Reservation`, `Release`, `Consumption`, `Return`, `Adjustment`, `ToolStatusChange`) và `ToolStatus` (`Available`, `Reserved`, `InUse`, `Damaged`, `Lost`, `Retired` — chỉ dùng ở DTO đọc; request UC-072 vẫn dùng `ToolStatusTransitionPool`).
- ➕ **ADDED — mã lỗi:** 3 mã validation `InventoryItem.FromDate.OutOfRange`, `InventoryItem.ToDate.OutOfRange`, `InventoryItem.ToDate.BeforeFromDate` (tổng catalog 640 mã: Domain 344, Application 286, Api 10).
- 🔧 **CHANGED — schema sinh tự động:** schema dùng chung `MovementSourceType` trong `openapi.json` không còn phần tử `null` trong `enum` (vì nay có field không-null `InventoryMovementDto.sourceType` dùng nó). `sourceType` của request nhập kho UC-069 vẫn nullable như cũ qua `oneOf [null, MovementSourceType]`; hành vi runtime không đổi.
- **FE:** chạy `npm run api:sync` sau khi hợp đồng được bàn giao; thêm bản dịch cho 3 mã lỗi mới và nhãn hiển thị cho các giá trị của `MovementType`, `ToolStatus`.

### 2026-11-10 — UC-072 Record Tool Status Change: chuyển trạng thái số lượng công cụ

> Endpoint này **chưa có trên `develop`** (cùng nhánh `feat/uc067-shared-input-product-catalog` với UC-067/068/069/070/071).

- ➕ **ADDED** 1 endpoint mới (FE-05 Inventory & Cost; bảng `InventoryItems`, `InventoryMovements` và `ChangeHistories` đã có, không đổi schema). Chỉ cho `OrchardOwner`, và chỉ trên **vườn của chính mình**: vườn của người khác hoặc không tồn tại → 404 `MemberOrchard.NotFound` (không phân biệt hai trường hợp); mặt hàng không tồn tại hoặc không thuộc vườn → 404 `InventoryItem.NotFound`.

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `POST /api/orchards/{orchardId}/inventory-items/{itemId}/tool-status-changes` | `InventoryItems_RecordToolStatusChange` | 200, body rỗng |

  - Thành công trả 200 body rỗng; FE tải lại thông tin mặt hàng qua endpoint GET UC-068 để nhận 5 pool số lượng (`availableQuantity`, `reservedQuantity`, `damagedQuantity`, `lostQuantity`, `retiredQuantity`) và `rowVersion` mới.
  - Request body `RecordToolStatusChangeRequest`: `{ quantity, fromStatus, toStatus, note?, rowVersion }`. `quantity` (số nguyên dương, bắt buộc trong miền 1..Int32.MaxValue; số thập phân, chuỗi hoặc vượt `int` → 400 `Common.InvalidInputType`), `fromStatus` và `toStatus` (chuỗi enum `ToolStatusTransitionPool` gồm 4 giá trị: `Available`, `Damaged`, `Lost`, `Retired`; chuỗi khác như `Reserved`, `InUse` hoặc giá trị lạ → 400 `Common.InvalidInputType`, giá trị số ngoài enum → 400 `...InvalidValue`), `note` (tuỳ chọn, tối đa 500 ký tự sau trim; khoảng trắng thành null), `rowVersion` (base64 string, bắt buộc đúng 8 byte token). Không nhận thời điểm từ request (server dùng giờ hiện tại `TimeProvider.GetUtcNow()`). Không nhận trường actor, route IDs, các pool tồn kho hay giá từ body.
  - Ma trận 7 cặp hợp lệ: `Available → Damaged`, `Available → Lost`, `Available → Retired`, `Damaged → Available`, `Damaged → Retired`, `Lost → Available`, `Lost → Retired`. Cặp khác trong 4 trạng thái (`Damaged ↔ Lost`, `Retired → *`, `from = to`) → 400 `InventoryItem.InvalidTransition`. Pool nguồn không đủ số lượng chuyển → 400 `InventoryItem.InsufficientSourcePool`. Pool `Reserved` chỉ do công việc chăm sóc thay đổi, không mở qua endpoint này. **`Lost → Available` là chuyển mới** (tìm lại được công cụ). Chỉ áp dụng cho công cụ (`ReusableTool`); vật tư tiêu hao (`ConsumableMaterial`) trả 400 `InventoryItem.InvalidItemType`. Mặt hàng đã ngưng dùng (`Retired`) trả 409 `InventoryItem.ItemRetired` (phải kích hoạt lại qua UC-068 trước khi chuyển trạng thái); chuyển số lượng vào pool `Retired` không làm thay đổi trạng thái item (`InventoryItem.Status`).
  - Ghi đúng 1 bản ghi `InventoryMovements` (MovementType `ToolStatusChange`, SourceType `StockCorrection`, Quantity = quantity, FromToolStatus và ToToolStatus theo giá trị tương ứng; Reason, UnitPrice, Amount để null), không tính chi phí/khấu hao (GBR-99). Lưu nguyên tử (atomic): cập nhật 2 cột pool của `InventoryItem`, thêm 1 bản ghi `InventoryMovements` và ghi `ChangeHistory` (kèm IP client trên cột riêng `ClientIp`, ADR-022) trong cùng một transaction. Concurrency conflict hoặc replay cùng `rowVersion` trả 409 `Common.ConcurrencyConflict`.
  - **Lỗi** (ProblemDetails): 400 `Common.ValidationFailed` với `validationErrors[].code` ∈ `InventoryItem.OrchardId.Required`, `InventoryItem.Id.Required`, `InventoryItem.RowVersion.Required|InvalidFormat`, `InventoryItem.Quantity.Required|OutOfRange`, `InventoryItem.FromStatus.Required|InvalidValue`, `InventoryItem.ToStatus.Required|InvalidValue`, `InventoryItem.Note.TooLong` (`fromStatus`/`toStatus` không thuộc enum dạng chuỗi → 400 `Common.InvalidInputType` (binding) — mã `InvalidValue` áp dụng cho giá trị số ngoài enum); 400 `InventoryItem.InvalidItemType`, `InventoryItem.InvalidTransition`, `InventoryItem.InsufficientSourcePool`, `InventoryItem.ToolStatusValueOutOfRange`; 401 `Auth.Unauthorized`; 403 `Auth.Forbidden` (role khác `OrchardOwner`); 404 `MemberOrchard.NotFound`, `InventoryItem.NotFound`; 409 `Common.ConcurrencyConflict`, `InventoryItem.ItemRetired`; 415 `Common.UnsupportedMediaType`.
- ➕ **ADDED — mã lỗi:** 1 mã nghiệp vụ `InventoryItem.ToolStatusValueOutOfRange` và 4 mã validation `InventoryItem.FromStatus.Required`, `InventoryItem.FromStatus.InvalidValue`, `InventoryItem.ToStatus.Required`, `InventoryItem.ToStatus.InvalidValue` (tổng catalog 637 mã: Domain 344, Application 283, Api 10); ➕ **ADDED enum schema:** `ToolStatusTransitionPool`.
- **FE:** chạy `npm run api:sync` sau khi hợp đồng được bàn giao; thêm bản dịch cho các mã lỗi mới và nhãn hiển thị cho 4 giá trị của `ToolStatusTransitionPool`.

### 2026-11-10 — UC-071 Record Stock Adjustment: kiểm kê điều chỉnh tồn kho vật tư

> Endpoint này **chưa có trên `develop`** (cùng nhánh `feat/uc067-shared-input-product-catalog` với UC-067/068/069/070).

- ➕ **ADDED** 1 endpoint mới (FE-05 Inventory & Cost; bảng `InventoryItems`, `InventoryMovements` và `ChangeHistories` đã có, không đổi schema). Chỉ cho `OrchardOwner`, và chỉ trên **vườn của chính mình**: vườn của người khác hoặc không tồn tại → 404 `MemberOrchard.NotFound` (không phân biệt hai trường hợp); mặt hàng không tồn tại hoặc không thuộc vườn → 404 `InventoryItem.NotFound`.

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `POST /api/orchards/{orchardId}/inventory-items/{itemId}/adjustments` | `InventoryItems_RecordStockAdjustment` | 200, body rỗng |

  - Thành công trả 200 body rỗng; FE tải lại thông tin mặt hàng qua endpoint GET UC-068 để nhận `onHandQuantity`, `availableQuantity` và `rowVersion` mới.
  - Request body `RecordStockAdjustmentRequest`: `{ physicalQuantity, reason, note?, rowVersion }`. `physicalQuantity` (số lượng kiểm kê thực tế, bắt buộc trong miền 0..99999999999999.9999, tối đa 4 chữ số thập phân có nghĩa, cho phép giá trị 0), `reason` (chuỗi enum `StockAdjustmentReason` gồm 7 giá trị: `CountDifference`, `Spoilage`, `Damaged`, `Lost`, `UnrecordedPriorUsage`, `DataEntryCorrection`, `Other`), `note` (tuỳ chọn, tối đa 500 ký tự sau trim; bắt buộc không rỗng khi `reason = Other`), `rowVersion` (base64 string, bắt buộc đúng 8 byte token). Không nhận ngày kiểm kê từ request (server dùng giờ hiện tại `TimeProvider.GetUtcNow()`). Không nhận trường actor, route IDs, tồn kho hay đơn giá từ body.
  - Chỉ áp dụng cho vật tư tiêu hao (`ConsumableMaterial`); công cụ (`ReusableTool`) trả 400 `InventoryItem.InvalidItemType` (kiểm kê công cụ thuộc UC-072). Mặt hàng đã ngưng dùng (`Retired`) trả 409 `InventoryItem.ItemRetired` (phải kích hoạt lại qua UC-068 trước khi điều chỉnh).
  - Nghiệp vụ kho và giá trị: gán tồn kho `onHandQuantity = physicalQuantity`, ghi đúng 1 bản ghi `InventoryMovements` (MovementType `Adjustment`, SourceType `StockCorrection`, Quantity = delta = physical − OnHand cũ, khác 0 (âm hoặc dương); Reason lưu mã enum, Note trim). Số kiểm kê bằng tồn hiện tại → 400 `InventoryItem.AdjustmentNoChange`, không ghi gì. Nếu delta > 0 và mặt hàng đã có `weightedAverageCost` (WAC), định giá phần chênh lệch tăng: `UnitPrice = WAC`, `Amount = Round(delta * WAC, 2, ToEven)`; ngược lại nếu delta > 0 nhưng WAC null hoặc delta <= 0 thì `UnitPrice` và `Amount` để null. WAC và `reservedQuantity` không đổi trong mọi trường hợp; cho phép tồn kho hoặc khả dụng (`availableQuantity`) âm theo GBR-91 nếu số kiểm kê nhỏ hơn số đang giữ chỗ. Không tạo `OperationalExpense`, chi phí task hay bút toán chi phí.
  - Lưu nguyên tử (atomic): cập nhật `InventoryItem`, thêm 1 bản ghi `InventoryMovements` và ghi `ChangeHistory` (kèm IP client trên cột riêng `ClientIp`, ADR-022) trong cùng một transaction. Concurrency conflict hoặc replay cùng `rowVersion` trả 409 `Common.ConcurrencyConflict`.
  - **Lỗi** (ProblemDetails): 400 `Common.ValidationFailed` với `validationErrors[].code` ∈ `InventoryItem.OrchardId.Required`, `InventoryItem.Id.Required`, `InventoryItem.RowVersion.Required|InvalidFormat`, `InventoryItem.PhysicalQuantity.Required|OutOfRange`, `InventoryItem.Reason.Required|InvalidValue`, `InventoryItem.Note.TooLong`, `InventoryItem.Note.RequiredForOtherReason` (`reason` không thuộc enum → 400 `Common.InvalidInputType` (binding) — `InventoryItem.Reason.InvalidValue` chỉ còn cho giá trị số ngoài enum); 400 `InventoryItem.InvalidItemType`, `InventoryItem.AdjustmentValueOutOfRange`, `InventoryItem.AdjustmentNoChange`; 401 `Auth.Unauthorized`; 403 `Auth.Forbidden` (role khác `OrchardOwner`); 404 `MemberOrchard.NotFound`, `InventoryItem.NotFound`; 409 `Common.ConcurrencyConflict`, `InventoryItem.ItemRetired`; 415 `Common.UnsupportedMediaType`.
- ➕ **ADDED — mã lỗi:** 2 mã nghiệp vụ `InventoryItem.AdjustmentValueOutOfRange`, `InventoryItem.AdjustmentNoChange` và 5 mã validation `InventoryItem.PhysicalQuantity.Required`, `InventoryItem.PhysicalQuantity.OutOfRange`, `InventoryItem.Reason.Required`, `InventoryItem.Reason.InvalidValue`, `InventoryItem.Note.RequiredForOtherReason` (tổng catalog 632 mã: Domain 343, Application 279, Api 10); ➕ **ADDED enum schema:** `StockAdjustmentReason`.
- **FE:** chạy `npm run api:sync` sau khi hợp đồng được bàn giao; thêm bản dịch cho các mã lỗi mới và nhãn hiển thị cho 7 giá trị của `StockAdjustmentReason`.

### 2026-11-09 — Sửa `availableQuantity` của vật tư trong GET kho vườn (UC-068) + ClientIp cho audit nhập kho (UC-069)

> Không đổi shape: `openapi.json` giữ nguyên. Cùng nhánh `feat/uc067-shared-input-product-catalog`.

- 🔧 **CHANGED — giá trị trả về:** `GET /api/orchards/{orchardId}/inventory-items` (`InventoryItems_GetItems`) và
  `GET /api/orchards/{orchardId}/inventory-items/{itemId}` (`InventoryItems_GetItem`): với `itemType = ConsumableMaterial`,
  `availableQuantity` giờ bằng `onHandQuantity − reservedQuantity` (có thể âm khi giữ chỗ vượt tồn). Trước đây trường này luôn
  trả `0` cho vật tư vì lấy nhầm pool khả dụng của công cụ. Với `ReusableTool` giá trị không đổi (pool công cụ khả dụng).
- 🔧 **CHANGED — audit nội bộ:** `POST …/inventory-items/{itemId}/receipts` (`InventoryItems_RecordMaterialReceipt`) ghi IP client
  vào cột riêng `ChangeHistories.ClientIp` (ADR-022), như UC-070. Không đổi request/response.
- **FE:** không cần `api:sync` vì shape không đổi; màn hình kho hiển thị đúng khả dụng của vật tư sau khi BE cập nhật.

### 2026-11-09 — UC-070 Record Tool Purchase: ghi nhận mua công cụ thực tế của vườn

> Endpoint này **chưa có trên `develop`** (cùng nhánh `feat/uc067-shared-input-product-catalog` với UC-067/068/069).

- ➕ **ADDED** 1 endpoint mới (FE-05 Inventory & Cost; bảng `InventoryItems`, `InventoryMovements` và `ChangeHistories` đã có, không đổi schema). Chỉ cho `OrchardOwner`, và chỉ trên **vườn của chính mình**: vườn của người khác hoặc không tồn tại → 404 `MemberOrchard.NotFound` (không phân biệt hai trường hợp); mặt hàng không tồn tại hoặc không thuộc vườn → 404 `InventoryItem.NotFound`.

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `POST /api/orchards/{orchardId}/inventory-items/{itemId}/tool-purchases` | `InventoryItems_RecordToolPurchase` | 200, body rỗng |

  - Thành công trả 200 body rỗng; FE tải lại thông tin mặt hàng qua endpoint GET UC-068 để nhận `availableQuantity` và `rowVersion` mới.
  - Request body `RecordToolPurchaseRequest`: `{ purchasedAt, quantity, amount, note?, rowVersion }`. `purchasedAt` (ISO 8601 offset, bắt buộc, không được ở tương lai và không nhận `DateTimeOffset.MinValue`, chuẩn hoá UTC khi lưu `InventoryMovement.MovementDate`; cho phép ghi lùi ngày nhưng không hồi tố), `quantity` (số nguyên dương, bắt buộc trong miền 1..Int32.MaxValue), `amount` (tổng tiền chi tiêu, bắt buộc trong miền 0..9999999999999999.99, tối đa 2 chữ số thập phân có nghĩa, cho phép giá trị 0), `note` (tuỳ chọn, tối đa 500 ký tự), `rowVersion` (base64 string, bắt buộc đúng 8 byte token). Không nhận trường actor, route IDs, đơn giá, hệ số quy đổi, các pool tồn kho hoặc nguồn hàng từ body (nguồn hàng được server cố định là `PrivatePurchase`, `sourceReferenceId: null`).
  - Chỉ áp dụng cho công cụ (`ReusableTool`); vật tư tiêu hao (`ConsumableMaterial`) trả 400 `InventoryItem.InvalidItemType`. Mặt hàng đã ngưng dùng (`Retired`) trả 409 `InventoryItem.ItemRetired` (phải kích hoạt lại qua UC-068 trước khi ghi nhận mua).
  - Thuật toán số học và bảo toàn tổng tiền: tổng chi tiêu `amount` là giá trị có thẩm quyền (authoritative canonical total). Hệ thống chia `amount / quantity` với toàn bộ độ chính xác decimal (`rawUnitPrice`) để kiểm tra `decimal.Round(quantity * rawUnitPrice, 2, ToEven) == amount` trước khi ghi nhận. Đơn giá lưu trong `InventoryMovement.UnitPrice` theo thang decimal(18,4) của cơ sở dữ liệu chỉ mang tính chất tham khảo/thông tin; không bao giờ tính lại tổng tiền từ đơn giá đã làm tròn này. Vi phạm miền giá trị lưu trữ hoặc kiểm tra bảo toàn số học trả 400 `InventoryItem.ToolPurchaseValueOutOfRange`.
  - Nghiệp vụ kho và chi phí: chỉ tăng duy nhất pool `availableQuantity`; không thay đổi `onHandQuantity`, `weightedAverageCost` (WAC), hay 4 pool công cụ còn lại (`reservedQuantity`, `damagedQuantity`, `lostQuantity`, `retiredQuantity`). Không tạo `OperationalExpense`, khấu hao, hay chi phí công việc.
  - Lưu nguyên tử (atomic): cập nhật `availableQuantity` của `InventoryItem`, thêm 1 bản ghi `InventoryMovements` (MovementType `ToolPurchase`), và ghi `ChangeHistory` (kèm IP client trên cột riêng) trong cùng một transaction. Concurrency conflict hoặc replay cùng `rowVersion` trả 409 `Common.ConcurrencyConflict`.
  - **Lỗi** (ProblemDetails): 400 `Common.ValidationFailed` với `validationErrors[].code` ∈ `InventoryItem.OrchardId.Required`, `InventoryItem.Id.Required`, `InventoryItem.RowVersion.Required|InvalidFormat`, `InventoryItem.PurchasedAt.Required|OutOfRange`, `InventoryItem.Quantity.Required|OutOfRange`, `InventoryItem.Amount.Required|OutOfRange`, `InventoryItem.Note.TooLong`; 400 `InventoryItem.InvalidItemType`, `InventoryItem.InvalidToolQuantity`, `InventoryItem.InvalidToolPrice`, `InventoryItem.ToolPurchaseValueOutOfRange`; 401 `Auth.Unauthorized`; 403 `Auth.Forbidden` (role khác `OrchardOwner`); 404 `MemberOrchard.NotFound`, `InventoryItem.NotFound`; 409 `Common.ConcurrencyConflict`, `InventoryItem.ItemRetired`; 415 `Common.UnsupportedMediaType`.
- ➕ **ADDED — mã lỗi:** 1 mã nghiệp vụ `InventoryItem.ToolPurchaseValueOutOfRange` và 6 mã validation `InventoryItem.PurchasedAt.Required`, `InventoryItem.PurchasedAt.OutOfRange`, `InventoryItem.Quantity.Required`, `InventoryItem.Quantity.OutOfRange`, `InventoryItem.Amount.Required`, `InventoryItem.Amount.OutOfRange` (tổng catalog 625 mã: Domain 341, Application 274, Api 10).
- **FE:** chạy `npm run api:sync` sau khi hợp đồng được bàn giao; thêm bản dịch cho các mã lỗi mới.

### 2026-11-09 — Hòa giải hợp đồng Inventory khi merge develop vào feature branch (UC-068 / UC-069 / Issue #38)

- 🔧 **CHANGED / HARMONIZED — Inventory API Contract:**
  - **Giữ hợp đồng GET canonical của UC-068:** Duy trì các endpoint đọc danh sách `GET /api/orchards/{orchardId}/inventory-items` (`InventoryItems_GetItems`) và chi tiết `GET /api/orchards/{orchardId}/inventory-items/{itemId}` (`InventoryItems_GetItem`) với `InventoryItemDto` chuẩn (chứa `orchardId`, weightedAverageCost `WAC`, các pool công cụ, và `rowVersion` dạng byte[] / base64 string). Không tạo endpoint GET trùng lặp; các client của Issue #38 sử dụng `InventoryItems_GetItems` và `InventoryItems_GetItem` thay vì các operationId `InventoryItems_GetPaged` và `InventoryItems_GetById`.
  - **Tách DTO create-local riêng biệt (`LocalInventoryItemDto`):** Giữ hai endpoint tạo vật tư và công cụ cục bộ từ develop: `POST /api/orchards/{orchardId}/inventory-items/materials` (`InventoryItems_CreateLocalMaterial`) và `POST /api/orchards/{orchardId}/inventory-items/tools` (`InventoryItems_CreateLocalTool`), trả về 201 Created với `LocalInventoryItemDto` (chứa các trường `memberOrchardId`, `stockUnitCode`, `materialAvailableQuantity` và deferred `rowVersion` sau commit). Header `Location` trỏ về route GET chi tiết canonical `/api/orchards/{orchardId}/inventory-items/{id}`.
  - **Thống nhất phân loại lỗi StockUnitInactive (HTTP 409 Conflict):** Mã lỗi nghiệp vụ `InventoryItem.StockUnitInactive` được phân loại nhất quán là `Error.Conflict` (HTTP 409) cho toàn bộ các thao tác inventory (bao gồm cả hai endpoint tạo local mới). Metadata OpenAPI và ProblemDetails tương ứng trả về HTTP 409 Conflict thay vì 400.

### 2026-11-08 — UC-069 Record Material Stock Receipt: ghi nhận nhập kho vật tư thực tế

> Endpoint này **chưa có trên `develop`** (cùng nhánh `feat/uc067-shared-input-product-catalog` với UC-067/068).

- ➕ **ADDED** 1 endpoint mới (FE-05 Inventory & Cost; bảng `InventoryItems`, `InventoryMovements` và `ChangeHistories` đã có, không đổi schema). Chỉ cho `OrchardOwner`, và chỉ trên **vườn của chính mình**: vườn của người khác hoặc không tồn tại → 404 `MemberOrchard.NotFound` (không phân biệt hai trường hợp); mặt hàng không tồn tại hoặc không thuộc vườn → 404 `InventoryItem.NotFound`.

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `POST /api/orchards/{orchardId}/inventory-items/{itemId}/receipts` | `InventoryItems_RecordMaterialReceipt` | 200, body rỗng |

  - Thành công trả 200 body rỗng; FE tải lại thông tin mặt hàng qua endpoint GET UC-068 để cập nhật tồn kho, WAC và `rowVersion` mới.
  - Request body `RecordMaterialStockReceiptRequest`: `{ receivedAt, packageQuantity, packagePrice, sourceType, note?, rowVersion }`. `receivedAt` (ISO 8601 offset, bắt buộc, không được ở tương lai và không nhận `DateTimeOffset.MinValue`, chuẩn hoá UTC khi lưu `InventoryMovement.MovementDate`), `packageQuantity` (số lượng gói, bắt buộc > 0, tối đa 4 chữ số thập phân, trong miền decimal(18,4)), `packagePrice` (đơn giá/gói, bắt buộc > 0, tối đa 4 chữ số thập phân, trong miền decimal(18,4)), `sourceType` (chỉ chấp nhận `PrivatePurchase`, từ chối các nguồn khác hoặc ngoài enum; luồng bàn giao HTX phải qua UC-022), `note` (tuỳ chọn, tối đa 500 ký tự), `rowVersion` (base64 string, bắt buộc đúng 8 byte). Không nhận trường actor, route IDs, hệ số quy đổi, tồn kho, WAC hoặc tổng tiền từ body.
  - Chỉ áp dụng cho vật tư tiêu hao (`ConsumableMaterial`); công cụ (`ReusableTool`) trả 400 `InventoryItem.InvalidItemType`. Mặt hàng đã ngưng dùng (`Retired`) trả 409 `InventoryItem.ItemRetired` (phải kích hoạt lại qua UC-068 trước khi nhập kho).
  - Thuật toán WAC tính theo quy tắc bình quân gia quyền tại thời điểm ghi nhận (prospective): ghi nhận muộn không hồi tố hoặc tính lại chi phí các care task đã chốt.
  - Tiền kiểm số học bảo vệ miền giá trị: lượng quy đổi, tồn kho sau nhập, WAC cuối phải nằm trong miền decimal(18,4) với lượng quy đổi không mất chính xác ở scale 4; tổng tiền sau làm tròn ToEven phải nằm trong miền decimal(18,2). Vi phạm trả 400 `InventoryItem.ReceiptValueOutOfRange`.
  - Lưu nguyên tử (atomic): cập nhật tồn kho/WAC của `InventoryItem`, thêm `InventoryMovement` (MovementType `Receipt`), và ghi `ChangeHistory` trong cùng một transaction. Concurrency conflict hoặc replay cùng `rowVersion` trả 409 `Common.ConcurrencyConflict`.
  - **Lỗi** (ProblemDetails): 400 `Common.ValidationFailed` với `validationErrors[].code` ∈ `InventoryItem.OrchardId.Required`, `InventoryItem.Id.Required`, `InventoryItem.RowVersion.Required|InvalidFormat`, `InventoryItem.ReceivedAt.Required|OutOfRange`, `InventoryItem.PackageQuantity.Required|OutOfRange`, `InventoryItem.PackagePrice.Required|OutOfRange`, `InventoryItem.SourceType.Required|InvalidValue`, `InventoryItem.Note.TooLong`; 400 `InventoryItem.InvalidItemType`, `InventoryItem.InvalidConversionFactor`, `InventoryItem.InvalidReceiptPrice`, `InventoryItem.ReceiptValueOutOfRange`; 401 `Auth.Unauthorized`; 403 `Auth.Forbidden` (role khác `OrchardOwner`); 404 `MemberOrchard.NotFound`, `InventoryItem.NotFound`; 409 `Common.ConcurrencyConflict`, `InventoryItem.ItemRetired`; 415 `Common.UnsupportedMediaType`.
- ➕ **ADDED — mã lỗi:** 1 mã nghiệp vụ `InventoryItem.ReceiptValueOutOfRange` và 9 mã validation `InventoryItem.*` ở trên (tổng catalog 556 mã: Domain 332, Application 214, Api 10).
- **FE:** chạy `npm run api:sync` sau khi nhánh được merge; thêm bản dịch cho các mã mới.

### 2026-11-06 — UC-068 Manage Orchard Inventory Items: danh mục vật tư và công cụ của vườn

> Các endpoint này **chưa có trên `develop`** (cùng nhánh `feat/uc067-shared-input-product-catalog` với UC-067).

- ➕ **ADDED** 5 endpoint mới (FE-05 Inventory & Cost; bảng `InventoryItems` đã có, không đổi schema). Tất cả chỉ cho `OrchardOwner`,
  và chỉ trên **vườn của chính mình**: vườn của người khác hoặc không tồn tại → 404 `MemberOrchard.NotFound` (không phân biệt hai trường hợp).

  | Method + route | operationId | Thành công |
  | --- | --- | --- |
  | `GET /api/orchards/{orchardId}/inventory-items` | `InventoryItems_GetItems` | 200 `PaginatedList<InventoryItemDto>` |
  | `GET /api/orchards/{orchardId}/inventory-items/{itemId}` | `InventoryItems_GetItem` | 200 `InventoryItemDto` |
  | `POST /api/orchards/{orchardId}/inventory-items` | `InventoryItems_CreateItem` | 201 `{ id }` + `Location: /api/orchards/{orchardId}/inventory-items/{id}` |
  | `PUT /api/orchards/{orchardId}/inventory-items/{itemId}` | `InventoryItems_UpdateItem` | 200, body rỗng |
  | `PUT /api/orchards/{orchardId}/inventory-items/{itemId}/status` | `InventoryItems_UpdateItemStatus` | 200, body rỗng |

  - `InventoryItemDto`: `{ id, orchardId, itemType, itemName, stockUnitId, stockUnitName, inputProductId, inputProductName, purchasePackage,
    conversionFactor, onHandQuantity, reservedQuantity, availableQuantity, damagedQuantity, lostQuantity, retiredQuantity, weightedAverageCost,
    status, rowVersion }`. `itemType` là `ConsumableMaterial` | `ReusableTool`; `status` là `Active` | `Retired`; số lượng/hệ số/WAC là JSON number
    (decimal 18,4); `inputProductId`, `inputProductName`, `purchasePackage`, `weightedAverageCost` có thể `null`. Số lượng và WAC chỉ đọc (do các UC
    nhập kho/kiểm kê sau này cập nhật); mặt hàng mới có số lượng 0 và WAC `null`.
  - Danh sách: query `pageNumber` (≥ 1), `pageSize` (1–100, mặc định 20), `searchTerm` (≤ 100, tìm trong tên), `itemType`, `status`. Sắp xếp theo tên.
    Mặt hàng `Retired` vẫn trả về khi không lọc.
  - Tạo: body `{ itemType, itemName, stockUnitId, inputProductId?, purchasePackage?, conversionFactor? }`. Sửa: `{ itemName, stockUnitId,
    inputProductId?, purchasePackage?, conversionFactor?, rowVersion }` (PUT thay toàn bộ: không gửi `conversionFactor` = 1, không gửi
    `inputProductId` = bỏ gắn). Đổi trạng thái: `{ isActive, rowVersion }` (`false` = ngưng dùng, `true` = dùng lại). Không có xoá.
  - **Vật tư** (`ConsumableMaterial`) có thể là hàng tự mua (không gắn) hoặc gắn một sản phẩm dùng chung (`inputProductId`); không gửi
    `conversionFactor` thì mặc định `1`. **Công cụ** (`ReusableTool`) không được gắn sản phẩm, không có quy cách mua, hệ số chỉ được là `1`
    → 400 `InventoryItem.InvalidItemType`. Loại (`itemType`) không đổi được sau khi tạo.
  - Chỉ gắn **mới** sản phẩm `Active` và chọn **mới** đơn vị `Active`; mặt hàng đã gắn sản phẩm / dùng đơn vị trước khi chúng ngưng dùng vẫn giữ
    và vẫn sửa được các trường khác. Mỗi sản phẩm chỉ gắn cho **một** mặt hàng trong vườn (kể cả mặt hàng đã ngưng dùng — FE nên gợi ý dùng lại
    mặt hàng cũ). Đơn vị tồn kho không đổi được khi mặt hàng đã có biến động kho. Mặt hàng `Retired` phải dùng lại trước khi sửa.
  - **Lỗi** (ProblemDetails): 400 `Common.ValidationFailed` với `validationErrors[].code` ∈ `InventoryItem.OrchardId.Required`,
    `InventoryItem.Id.Required`, `InventoryItem.ItemType.Required|InvalidValue`, `InventoryItem.ItemName.Required|TooLong` (150),
    `InventoryItem.StockUnitId.Required`, `InventoryItem.InputProductId.InvalidValue` (GUID rỗng), `InventoryItem.PurchasePackage.TooLong` (100),
    `InventoryItem.ConversionFactor.OutOfRange` (> 0, ≤ 99999999999999.9999, tối đa 4 chữ số thập phân), `InventoryItem.RowVersion.Required|InvalidFormat`,
    `InventoryItem.IsActive.Required`, `InventoryItem.Status.InvalidValue`, `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`,
    `Common.SearchTerm.TooLong`; 400 `InventoryItem.InvalidItemType`; 401 `Auth.Unauthorized`; 403 `Auth.Forbidden` (role khác `OrchardOwner`);
    404 `MemberOrchard.NotFound`, `InventoryItem.NotFound`, `Unit.NotFound`, `InputProduct.NotFound`; 409 `Common.ConcurrencyConflict`,
    `InventoryItem.ProductAlreadyMapped`, `InventoryItem.InputProductInactive`, `InventoryItem.StockUnitInactive`, `InventoryItem.UnitCannotBeChanged`,
    `InventoryItem.ItemRetired`, `InventoryItem.AlreadyRetired`, `InventoryItem.AlreadyActive`; 415.
- ➕ **ADDED — mã lỗi:** 5 mã nghiệp vụ `InventoryItem.AlreadyActive`, `ItemRetired`, `ProductAlreadyMapped`, `InputProductInactive`,
  `StockUnitInactive` và 14 mã validation `InventoryItem.*` ở trên (catalog trong `openapi.json` sau khi hợp nhất với UC-037 #31: 546 mã).
- **FE:** chạy `npm run api:sync` sau khi nhánh được merge; thêm bản dịch cho các mã mới.

### 2026-11-05 — UC-067 Manage Shared Input Product Catalog: danh mục sản phẩm vật tư dùng chung

> Các endpoint này **chưa có trên `develop`** (đang ở nhánh `feat/uc067-shared-input-product-catalog`).

- ➕ **ADDED** 6 endpoint mới (FE-05 Inventory & Cost; bảng `InputProducts` đã có, không đổi schema):

  | Method + route | operationId | Quyền | Thành công |
  | --- | --- | --- | --- |
  | `GET /api/input-products` | `InputProducts_GetPaged` | `CooperativeRepresentative`, `OrchardOwner` | 200 `PaginatedList<InputProductDto>` |
  | `GET /api/input-products/{id}` | `InputProducts_GetById` | `CooperativeRepresentative`, `OrchardOwner` | 200 `InputProductDto` |
  | `POST /api/input-products` | `InputProducts_Create` | `CooperativeRepresentative` | 201 `{ id }` + `Location: /api/input-products/{id}` |
  | `PUT /api/input-products/{id}` | `InputProducts_Update` | `CooperativeRepresentative` | 200, body rỗng |
  | `PUT /api/input-products/{id}/status` | `InputProducts_UpdateStatus` | `CooperativeRepresentative` | 200, body rỗng |
  | `DELETE /api/input-products/{id}?rowVersion=` | `InputProducts_Delete` | `CooperativeRepresentative` | 200, body rỗng |

  - `InputProductDto`: `{ id, productName, category, purchasePackage, brand, manufacturer, activeIngredient, status, rowVersion }`;
    `status` là `Active` | `Inactive`, `rowVersion` base64. `brand`, `manufacturer`, `activeIngredient` có thể `null`.
  - Danh sách: query `pageNumber` (≥ 1), `pageSize` (1–100), `searchTerm` (≤ 100, tìm trong tên, hãng, nhà sản xuất, hoạt chất),
    `category` (≤ 50, khớp chính xác sau trim), `status`. Sắp xếp theo tên, nhà sản xuất. Sản phẩm `Inactive` vẫn trả về khi không lọc.
  - Tạo: body `{ productName, category, purchasePackage, brand?, manufacturer?, activeIngredient? }`. Sửa: cùng 6 trường + `rowVersion`.
    Đổi trạng thái: `{ isActive, rowVersion }` (`false` = ngưng dùng, `true` = áp dụng lại). Xoá: `rowVersion` (base64) ở query.
    Chữ được trim; trường tuỳ chọn để trống thành `null`.
  - **Trùng:** cùng `productName` và `manufacturer` (kể cả sản phẩm đã ngưng dùng; hai sản phẩm cùng không có nhà sản xuất cũng là
    trùng) → 409 `InputProduct.NameAlreadyExists`. Cùng tên khác nhà sản xuất được phép.
  - **Xoá** chỉ khi sản phẩm chưa được chiến dịch gom mua hay kho vườn nào dùng; đang dùng → 409 `InputProduct.InUse` — FE nên gợi ý
    **ngưng dùng** thay vì xoá. Ngưng dùng giữ nguyên các tham chiếu cũ.
  - **Lỗi** (ProblemDetails): 400 `Common.ValidationFailed` với `validationErrors[].code` ∈ `InputProduct.ProductName.Required|TooLong`,
    `InputProduct.Category.Required|TooLong`, `InputProduct.PurchasePackage.Required|TooLong`, `InputProduct.Brand.TooLong`,
    `InputProduct.Manufacturer.TooLong`, `InputProduct.ActiveIngredient.TooLong`, `InputProduct.Id.Required`,
    `InputProduct.RowVersion.Required|InvalidFormat`, `InputProduct.IsActive.Required`, `InputProduct.Status.InvalidValue`,
    `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`, `Common.SearchTerm.TooLong`; 401 `Auth.Unauthorized`; 403
    `Auth.Forbidden` (Chủ vườn gọi endpoint ghi); 404 `InputProduct.NotFound`; 409 `Common.ConcurrencyConflict` (rowVersion cũ), `Common.UniqueConstraintViolation` (hiếm: Create/Update tranh chấp ghi mà
    không xác định được bản ghi trùng),
    `InputProduct.NameAlreadyExists`, `InputProduct.InUse`, `InputProduct.AlreadyActive`, `InputProduct.AlreadyInactive`; 415.
- ➕ **ADDED — mã lỗi:** 2 mã nghiệp vụ `InputProduct.NameAlreadyExists`, `InputProduct.InUse` và 14 mã validation `InputProduct.*` ở trên
  (catalog trong `openapi.json` sau khi hợp nhất với Zone map #28: 494 mã).
- **FE:** chạy `npm run api:sync` sau khi nhánh được merge; thêm bản dịch cho các mã mới.

### 2026-11-09 — Issue #36: CareTask Management API (Routine Care Tasks — Slice 1 Read & Slice 2 Mutations)

> **PRE-PUBLICATION CANDIDATE (SLICE 1 READ & SLICE 2 MUTATIONS):** Contract and implementation staged locally in worktree `D:\HQSCare_CareTask_Integration`. Publication takes effect only when the full feature PR containing Slice 1 & Slice 2 is merged into `develop`; this entry does not certify publication, production deployment, or FE synchronization.
> **Source Commit:** `1e272df07c45da819aedea6fe5b7c94ba5e3e44f` (Merge commit feat/issue-36-care-task-management-api containing exact schema artifact).
> **Candidate Schema (`src/Api/openapi.json` & `src/Api/HQSCare.Api.json`):** 1,471,576 raw bytes, SHA-256 `732D69F835914DEA2B72045DC1AB49FFACB83F12EED1A2B4A507C7D4B7D30149` (tổng hợp 95 operations, 72 paths gồm 7 operations / 6 paths CareTasks và 88 operations / 66 paths từ remote develop pin 8e464c0; 0 operation bị xóa/sửa đổi ngoài hợp đồng). Baseline checkpoint cũ (pre-merge 1209fe4): 1,386,287 raw bytes, SHA-256 `33CF4D57FA7387ED15ADF53BA9FDAB15B758D67CBFBDDC2C6D44EDE74C14F3F9`.
> **Verification Baseline (Slice 1 Read & Slice 2 Mutations):** Hoàn tất 49/49 pass x 2 lượt tuần tự trên live SQL Server fixture `CareTasksControllerTests` (logs 204 & 205), đo độ phủ 5 mutation handlers đạt 369/429 lines (86.01%) và query `CareTaskQueries.cs` đạt 98/98 lines (100.0%) (log 206). Hoàn tất 122/122 pass trên targeted CareTask Application unit tests (log 162), 237/237 pass trên Architecture tests (log 185b), 4/4 pass trên tracking offline tests (log 197). Khẳng định tính tất định qua 2 lượt generation thật riêng biệt với cache output độc lập (logs 229, 230, 231, 232, 233 và logs 587b, 588, 589, 590, 594).
> **Merged Verification:** Đạt 0 warning 0 error trên isolated build Release (log 627); đạt 1,334 Passed / 0 Failed / 1 Skipped (`Create_OwnedCrossOrchardMismatch_Returns400CrossOrchardExpense`) trên full integration suite `NUnit.NumberOfTestWorkers=0` (log 629); đạt 269/269 Passed trên Architecture tests (log 574); schema generator đạt tính tất định byte-identical qua 2 lượt độc lập logs 587b và 589 (không đo hai clean build toàn solution).

- ➕ **ADDED** Bổ sung 2 endpoints đọc và 5 endpoints ghi quản lý công việc chăm sóc định kỳ dành cho Chủ vườn (`OrchardOwner`):
  - **`GET /api/care-tasks`** (`CareTasks_GetPaged` — 200 OK): Truy vấn danh sách công việc phân trang kèm bộ lọc và chỉ báo quá hạn (`isOverdue`).
    * Yêu cầu xác thực vai trò `OrchardOwner`.
    * Query parameters:
      - `memberOrchardId` (GUID, **bắt buộc**): Vườn cần tra cứu công việc. Nếu thiếu hoặc rỗng trả về 400 Bad Request; nếu vườn không tồn tại hoặc thuộc chủ sở hữu khác trả về 404 Not Found (`MemberOrchard.NotFound`) nhằm che giấu quyền sở hữu per ADR-014.
      - `pageNumber` (int, mặc định 1; < 1 trả về 400 ValidationFailed).
      - `pageSize` (int, mặc định 10; < 1 hoặc > 100 trả về 400 ValidationFailed).
      - `status` (string enum, tùy chọn: `Scheduled`, `InProgress`, `Completed`, `Verified`, `Cancelled`).
      - `taskType` (string enum, tùy chọn: `RoutineCare`, `Corrective`).
      - `zoneId` (GUID, tùy chọn).
      - `cropSeasonId` (GUID, tùy chọn).
      - `fromDate` (date `yyyy-MM-dd`, tùy chọn).
      - `toDate` (date `yyyy-MM-dd`, tùy chọn; nếu `fromDate > toDate` trả về 400 ValidationFailed).
      - `isOverdueOnly` (bool, mặc định `false`): Lọc chỉ lấy các công việc quá hạn tại ngày hiện tại theo giờ Việt Nam.
    * Sắp xếp ổn định (stable tie-breaking) theo `ExecutionDate ASC, Id ASC` (`uniqueidentifier`).
    * Trả về `PaginatedListOfCareTaskSummaryDto` gồm `items` và `metadata` (`pageNumber`, `pageSize`, `totalCount`, `totalPages`, `hasPreviousPage`, `hasNextPage`).
  - **`GET /api/care-tasks/{id}`** (`CareTasks_GetById` — 200 OK): Truy vấn thông tin chi tiết toàn diện của công việc chăm sóc theo `id` (GUID trong route).
    * Yêu cầu xác thực vai trò `OrchardOwner`.
    * Nếu task không tồn tại hoặc thuộc về vườn của chủ sở hữu khác, trả về **`404 Not Found`** (`CareTask.NotFound`) che giấu sự tồn tại per ADR-014.
    * Trả về `CareTaskDetailDto` bao gồm: thông tin cơ bản, phạm vi mục tiêu (`targetScope`, `targetZoneId`, `targetRowId`, `targetPlantId`, `specificPlantIds`), hướng dẫn công việc (`workInstructions`), ghi chú (`notes`), thông tin mùa vụ (`cropSeasonId`, `cropSeasonStageId`, `expectedCareId`), chỉ báo quá hạn `isOverdue`, danh sách định mức tài nguyên (`resources` thuộc kiểu `ResourceDto` phản ánh chính xác số lượng kế hoạch `plannedQuantity`, số lượng giữ chỗ `reservedQuantity`, cờ thiếu hụt `isShortage` và lượng thiếu hụt `shortageQuantity` theo công thức SPEC §3.2), và `rowVersion` (base64 token).
  - **`POST /api/care-tasks`** (`CareTasks_CreateRoutine` — 201 Created): Khởi tạo công việc chăm sóc định kỳ.
    * Yêu cầu xác thực vai trò `OrchardOwner`.
    * Request body (`CreateRoutineCareTaskRequestDto`):
      - Các trường bắt buộc (`required`): `targetScope`, `executionDate`, `executionMethod`, `cropSeasonId`, `cropSeasonStageId`.
      - Ràng buộc target IDs theo ngữ cảnh (`conditional`): khi `targetScope` là Zone yêu cầu `targetZoneId`; khi `targetScope` là Row yêu cầu `targetRowId` (tự động suy zone); khi `targetScope` là Plant yêu cầu `targetPlantId` (tự động suy row và zone, không bắt buộc gửi `targetZoneId` hay `targetRowId`); khi `targetScope` là SpecificPlants yêu cầu `targetZoneId` và `specificPlantIds` không rỗng (không trùng phần tử), theo đúng `CreateRoutineCareTaskCommandValidator.cs:15–49` và `CreateRoutineCareTaskCommandHandler.cs:84–151`.
      - Các trường tùy chọn: `expectedCareId`, `workInstructions`, `notes`.
      - Ma trận tài nguyên `plannedResources` (mỗi phần tử `PlannedResourceInputDto` bắt buộc có `inventoryItemId` và `plannedQuantity` decimal 18,4 > 0):
        * Khi không liên kết (`expectedCareId` null/omitted): `plannedResources` null hoặc omitted sẽ mặc định là mảng rỗng `[]` (không dùng tài nguyên kho).
        * Khi có liên kết (`expectedCareId` có giá trị): `plannedResources` omitted hoặc `null` sẽ kế thừa toàn bộ định mức mặc định từ ExpectedCare; nếu truyền mảng rỗng `[]` tường minh sẽ ghi đè không dùng tài nguyên; nếu truyền danh sách `[ ... ]` sẽ ghi đè định mức chỉ định.
    * Trả về Header `Location: /api/care-tasks/{id}` và body `CreateCareTaskResponseDto`: `id`, `status` (`Scheduled`), `shortageWarnings`, `rowVersion`.
  - **`PUT /api/care-tasks/{id}/details`** (`CareTasks_UpdateDetails` — 200 OK): Cập nhật chi tiết hướng dẫn công việc, ghi chú, phương thức thực hiện và danh sách tài nguyên định mức.
    * Request body (`UpdateCareTaskDetailsRequestDto`):
      - Các trường bắt buộc (`required`): `executionMethod`, `rowVersion` (bắt buộc để kiểm soát optimistic concurrency).
      - Các trường tùy chọn: `workInstructions`, `notes`.
      - Ma trận tài nguyên `plannedResources`:
        * omitted hoặc `null`: giữ nguyên danh sách tài nguyên hiện tại của task (không thay đổi tài nguyên).
        * `[]` (mảng rỗng): xóa toàn bộ tài nguyên đã kế hoạch và giải phóng giữ chỗ kho.
        * `[ ... ]` (danh sách không rỗng): thay thế toàn bộ danh sách tài nguyên cũ bằng danh sách mới.
    * Trả về `UpdateCareTaskDetailsResponseDto`: `id`, `shortageWarnings`, `rowVersion`.
  - **`PATCH /api/care-tasks/{id}/notes`** (`CareTasks_UpdateNotes` — 200 OK): Cập nhật nhanh ghi chú công việc.
    * Request body (`UpdateCareTaskNotesRequestDto`): `notes` (tùy chọn), `rowVersion` (bắt buộc `required`).
    * Trả về `UpdateCareTaskNotesResponseDto`: `id`, `notes`, `rowVersion`.
  - **`PATCH /api/care-tasks/{id}/reschedule`** (`CareTasks_Reschedule` — 200 OK): Dời ngày thực hiện công việc.
    * Request body (`RescheduleCareTaskRequestDto`): `newExecutionDate` (bắt buộc `required`, không ở quá khứ theo giờ VN), `reason` (tùy chọn), `rowVersion` (bắt buộc `required`).
    * Trả về `RescheduleCareTaskResponseDto`: `id`, `executionDate`, `rowVersion` (đúng 3 trường per SPEC §4.2; lưu ý: trường ngày trả về là `executionDate`, trong khi request body là `newExecutionDate`).
  - **`POST /api/care-tasks/{id}/cancel`** (`CareTasks_Cancel` — 200 OK): Hủy bỏ công việc chăm sóc chưa hoàn thành và tự động giải phóng toàn bộ tài nguyên giữ chỗ.
    * Request body (`CancelCareTaskRequestDto`): `cancellationReason` (bắt buộc `required`, tối đa 500 ký tự), `rowVersion` (bắt buộc `required`).
    * Trả về `CancelCareTaskResponseDto`: `id`, `status` (`Cancelled`), `cancellationReason`, `rowVersion`.

- **Bảo mật, Quyền hạn & Multi-tenancy**:
  - Toàn bộ 7 endpoints xác thực qua JWT (`ICurrentUser.Id`).
  - Phân định rõ ràng: Danh tính người gọi chỉ lấy từ JWT token, không dùng param định danh người dùng.
  - Phản hồi bảo mật: Tuyệt đối không để lộ token lời mời nhân công (`invitationToken`), địa chỉ IP client, hay các trường audit nội bộ.
  - Xử lý lỗi toàn diện: Mọi nhánh lỗi 400, 401, 403, 404, 409, 415 trả về RFC 9457 `application/problem+json` theo `ProblemDetails`. Khắc phục xung đột đồng thời qua HTTP 409 Conflict (`Common.ConcurrencyConflict`).

### 2026-11-09 — G6 operation errors (candidate, chưa nối HTTP)

> **CANDIDATE ARTIFACT:** Regenerate từ isolated build sau khi hợp nhất `origin/develop` (`5ea9597`); chỉ thêm đúng bốn catalog entries dưới đây cùng phạm vi UC005–009. Snapshot `src/Api/openapi.json`: 1.354.753 bytes, SHA-256 `3d926e0124f87dc31c338598a9e678354bedc3177e743a1649713b5d12ef5c16`. Chưa phát hành cho FE, chưa xác nhận header/idempotency HTTP đã triển khai; không dùng snapshot này làm contract accepted.

- ➕ **ADDED — catalog điều phối:** `SecurityOperation.BindingConflict` (409, key khác binding, không tiết lộ operation), `SecurityOperation.Pending` (409, đang chạy/Unknown/không claim được), `SecurityOperation.CredentialAlreadyIssued` (409, không phát lại mật khẩu tạm), `SecurityOperation.NotAuthorized` (403, caller thiếu vai trò representative). Adapter vẫn đang triển khai; entry không xác nhận endpoint hiện đã yêu cầu header, contract đã công bố, FE đã sync hoặc G6 đã đạt gate.

### 2026-11-08 — UC005–009: canonical owner APIs và hồ sơ cơ bản (candidate, chưa phát hành)

> **PUBLICATION STATUS:** Candidate trên baseline `3290bf8110b78d13ba24d58939261e0d1b81d5f7`; chưa phải contract đã công bố cho FE. `src/Api/openapi.json` đã được sinh lại bằng generator với cache riêng. Hai lượt full regression liên tiếp đạt 3.078 test/lượt, gồm 244 ArchitectureTests, không fail/skip (evidence 194/195 trong plan `2026-11-03-uc005-uc007-review-fixes`); lượt root check-constraints 199 cũng đạt cùng số test. Các kết quả này không thay cho review hoàn chỉnh, G6 durable audit hoặc FE acceptance; không chứng nhận release/deployment. Mọi entry official bên dưới được giữ nguyên.

- 💥 **BREAKING — route/operationId:** quản lý tài khoản chủ vườn chỉ dùng các operation sau, yêu cầu vai trò `CooperativeRepresentative`:

  | Method | Route | operationId | Thành công |
  | --- | --- | --- | --- |
  | POST | `/api/orchard-owners` | `Users_CreateOrchardOwner` | 201, `CreateOrchardOwnerResponseDto` + `Location` |
  | GET | `/api/orchard-owners` | `Users_GetOrchardOwnersPaged` | 200, `PaginatedListOfOrchardOwnerDto` |
  | GET | `/api/orchard-owners/{id}` | `Users_GetOrchardOwnerById` | 200, `OrchardOwnerDto` |
  | PUT | `/api/orchard-owners/{id}` | `Users_UpdateOrchardOwner` | 200, body rỗng |
  | PUT | `/api/orchard-owners/{id}/status` | `Users_ToggleOrchardOwnerStatus` | 200, body rỗng |
  | POST | `/api/orchard-owners/{id}/unlock` | `Users_UnlockOrchardOwner` | 200, body rỗng |
  | POST | `/api/orchard-owners/{id}/reset-access` | `Users_ResetOrchardOwnerAccess` | 200, `ResetOrchardOwnerAccessResponseDto` |

  Gỡ generic `GET /api/users`, `GET /api/users/{id}`, `PUT /api/users/{id}/status`, `DELETE /api/users/{id}` và đường tạo cũ `POST /api/users/orchard-owners`; không giữ alias. DELETE không có operation thay thế. Phạm vi candidate hiện theo bảng nghiệp vụ UC005–009 người dùng chốt lại: đã bổ sung reset-access trả mật khẩu tạm và email-change/verification; các luồng có kiểm chứng integration nhưng chưa được nghiệm thu toàn bộ do các gate còn mở.

- 💥 **BREAKING — login:** `POST /api/auth/login` nhận `identifier` (username hoặc email) thay cho `username`. Mã validation của field là `User.Identifier.Required`, `.TooShort`, `.TooLong`, `.InvalidFormat`; `User.Username.*` vẫn áp dụng khi tạo tài khoản. `AuthResponseDto` trả `role` và `mustChangePassword` cùng access/refresh token và expiry; login/refresh phản ánh gate hiện hành. Candidate bổ sung `Users.MustChangePassword`, set khi tạo owner và clear cùng transaction đổi mật khẩu; gate đọc OR giữa SQL và key Redis tương thích trạng thái cũ. Không backfill bắt đổi cho mọi user cũ. Migration đã được fixture áp dụng trên DB integration disposable, targeted reset/gate runtime đạt; full regression đã đạt như mốc trên; chưa áp dụng DB dev/production hoặc chứng nhận deployment.

- 💥 **BREAKING — UC005:** `PUT /api/account/me` chỉ sửa `fullName`, `phoneNumber`, bắt buộc `rowVersion` base64; thiếu/null/rỗng trả 400 `User.RowVersion.Required`, stale trả 409 `Common.ConcurrencyConflict` trước khi xét no-op. Chủ vườn phải có phone (`User.PhoneNumber.Required`); representative có thể để trống/null. Phone trùng người khác trả 409 `User.PhoneNumberAlreadyExists`. No-op hợp lệ không ghi audit hoặc tăng rowVersion. Response thành công là 200 body rỗng; đọc lại `GET /api/account/me` để lấy token mới. `UserProfileDto` bổ sung `rowVersion`, `mustChangePassword`, `orchardId`, `orchardName`, `orchardAddress` (các trường vườn nullable và chỉ đọc); không sửa email/liên kết vườn qua PUT. Gate đổi mật khẩu chặn profile PUT bằng 403 `Auth.Forbidden`.

- ➕ **ADDED — UC005 recovery email verification:** `POST /api/account/recovery-email/request` (`Account_RequestRecoveryEmailChange`) nhận `email`, `rowVersion`; gửi mã tới địa chỉ mới, chưa đổi email trong SQL. `POST /api/account/recovery-email/confirm` (`Account_ConfirmRecoveryEmailChange`) nhận thêm `code` gồm 6 chữ số; chỉ mã hợp lệ mới thay email và ghi audit. Cả hai yêu cầu JWT, chịu gate đổi mật khẩu và trả 200 body rỗng khi thành công; đọc lại profile sau confirm để lấy version mới. Email trim/lowercase, kiểm required/format/độ dài/duplicate. Mã bind actor + email mới + rowVersion, hết hạn sau 10 phút, tối đa 5 lần sai; cooldown gửi 60 giây trả 409 `User.EmailChangeCooldown`. Mã sai/hết hạn/đã dùng/sai binding trả 400 `User.InvalidEmailChangeCode`; version cũ trả 409 trước consume. Bất kỳ cập nhật User (kể cả login hoặc UC007) làm thay version thì cần mã mới. SMTP lỗi không activate mã; SQL lưu lỗi sau consume không đổi email/audit nhưng mã không phục hồi, phải yêu cầu mã mới sau cooldown. Không cam kết SQL–Redis–SMTP atomic, không thêm current-password, old-mailbox approval hoặc cờ EmailVerified chặn recovery legacy/UC006/UC007. Mã validation mới: `User.Code.Required`, `User.Code.InvalidFormat`. Hai action có policy IP riêng: `RecoveryEmailRequest` mặc định 5 request/60 giây, `RecoveryEmailConfirm` mặc định 10 request/60 giây; cấu hình qua `RateLimiting:Policies:<tên policy>:PermitLimit` và `WindowSeconds`, mỗi giá trị phải >=1, cấu hình sai dừng startup. Vượt quota trả 429 ProblemDetails `Common.TooManyRequests` kèm `Retry-After`, không gửi SMTP hoặc lưu thay đổi. Fixed-window limiter theo IP và theo instance, không phải quota phân tán; cooldown theo actor và cap5 của challenge vẫn độc lập.

- 🔧 **CHANGED — recovery compatibility:** mã password-reset mới được bind nội bộ với User.Id + SQL rowVersion lúc worker gửi, không chỉ với địa chỉ email. Email chuyển sang tài khoản khác hoặc thay đổi rồi quay lại không làm mã cũ có hiệu lực; mọi cập nhật User (kể cả login) vô hiệu mã đang chờ, cần request lại sau cooldown. API request/confirm không đổi shape/status. Mã đã phát bởi phiên bản cũ cũng bị từ chối sau rollout; cần triển khai đồng bộ worker/API (không rolling mixed-version), chờ/drain worker cũ trước khi công bố. Không backfill EmailVerified hoặc chặn recovery contact do representative nhập. Không cam kết hủy thư đã gửi khi contact đổi đồng thời; binding ngăn mã stale đặt lại mật khẩu, SQL rowVersion chặn lưu cạnh tranh.

- 💥 **BREAKING — UC006/007:** tạo chủ vườn yêu cầu `username`, `email`, `fullName`, `phoneNumber`, `initialPassword`, `orchardId`. Vườn phải Active và chưa có chủ; trả 409 `MemberOrchard.AlreadyInactive` hoặc `MemberOrchard.AlreadyHasOwner` khi không hợp lệ. `Location` là `/api/orchard-owners/{id}`. Response tạo chỉ có `id`, `username`, `email`, `fullName`, `phoneNumber`, `role`, `orchardId`; đọc detail để lấy rowVersion. Cập nhật chủ vườn nhận `fullName`, `phoneNumber`, `email`, `rowVersion` đều bắt buộc; representative thay recovery email trực tiếp, không OTP và không yêu cầu tài khoản Active. Email trim/lowercase, kiểm định dạng/độ dài bằng `User.Email.*`; email trùng trả 409 `User.EmailAlreadyExists`. Ghi audit các field thực sự đổi, không chuyển vườn. Thiếu version trả 400; stale trả 409 trước no-op; phone trùng trả 409 `User.PhoneNumberAlreadyExists`. List/detail chỉ quản lý role OrchardOwner; list phân trang bằng `pageNumber`/`pageSize`, không có `searchTerm`. DTO đọc có thông tin vườn, rowVersion và `effectiveStatus` (`Active`/`Inactive`/`Locked`).

- 💥 **BREAKING — UC008:** status body gồm `isActive` bắt buộc hiện diện và khác null (`User.IsActive.Required`), `reason` chỉ bắt buộc khi `isActive=false` (`User.Reason.Required`); kích hoạt lại có thể thiếu/null/rỗng. Nếu có, lý do tối đa 500 ký tự (`User.Reason.TooLong`). `rowVersion` bắt buộc. Stale trả 409 trước khi xét trạng thái; đúng version nhưng cùng trạng thái trả **409 `User.StatusAlreadySet`**, không audit/version bump. Target không phải chủ vườn trả 403 `User.CannotModifyNonOrchardOwner`. Vô hiệu hóa thu hồi phiên; kích hoạt không tự xóa khóa Redis. Thành công không trả rowVersion mới trong body: client đọc lại detail.

- ➕ **ADDED — UC009 unlock-only:** body chỉ có `reason` bắt buộc, tối đa 500 ký tự. Target inactive trả 409 `User.AccountInactive`; không có lock tạm thời trả 409 `User.AccountNotLocked` và không xóa failure counter. Unlock có điều kiện xóa lock/counter trong một Redis operation; không đổi hash mật khẩu, SQL IsActive hoặc password-change gate. **G6 còn mở:** durable intent/idempotency/SQL outcome chưa hoàn tất; không có cam kết SQL–Redis atomic hoặc exactly-once.

- ➕ **ADDED — UC009 reset-access (đã kiểm chứng integration, G6 còn mở):** body gồm `identityVerified=true`, `reason` bắt buộc tối đa 500 ký tự và `rowVersion` base64. Thiếu/false xác nhận danh tính trả 400 `User.IdentityVerified.Required`; target không phải chủ vườn trả 403, không tồn tại trả 404, inactive hoặc stale trả 409. Response 200 không cache (`Cache-Control: no-store`) chỉ chứa `temporaryPassword`, chỉ được trả sau SQL commit; không có endpoint lấy lại mật khẩu đã cấp. Reset thay hash, thu hồi phiên, lưu yêu cầu đổi mật khẩu và audit không chứa credential. Mật khẩu tạm chỉ đăng nhập thành công một lần; phiên đó phải đổi mật khẩu trước khi dùng nghiệp vụ. Mỗi login thành công cập nhật User row để kiểm concurrency với reset/deactivate, nên login cạnh tranh có thể nhận 409. Unlock/counter Redis được xử lý sau commit; lỗi sau commit không rollback SQL và không trả credential thành công. Nếu mất response hoặc lỗi unlock, representative đọc version mới và thực hiện reset mới; không tuyên bố exactly-once hoặc SQL–Redis atomic. Migration temporary-state đã áp dụng trên DB integration disposable; targeted tests có race/persistence đạt. Hai lượt full regression đã đạt; chưa áp dụng dev/production và chưa hoàn tất G6 durable outcome.

- ➕ **ADDED — read support:** `GET /api/member-orchards/available` (`MemberOrchards_GetAvailable`), chỉ representative, trả 200 danh sách phân trang vườn Active chưa có chủ để chọn khi tạo tài khoản. Không đổi Register/by-id/list/status hoặc schema nghiệp vụ UC010 official (`address`, nullable `approximateArea` theo m², `contactInformation`).

- **Security/release gates:** G2 hiện là xác minh email mới của UC005 và kiểm tương thích recovery khi contact thay đổi, không phải blanket verified-contact policy; UC007 thay email trực tiếp theo spec. G2/G3 đã có targeted integration và nằm trong các lượt full regression đạt nêu trên; điều này không tự đóng gate hay thay thế review. G6 durable unlock outcome còn mở. Đây là mô tả candidate đang làm, không phải nghiệm thu toàn bộ các gate. FE chỉ sync từ snapshot OpenAPI cùng source pin được công bố sau nghiệm thu; không dùng schema isolated hoặc entry này làm bản phát hành.

### 2026-11-08 — Issue #38: Local Inventory Item API (Material & Tool)

> **PUBLICATION STATUS:** Contract and implementation accepted by Backend Navigator. Publication takes effect only when the feature PR containing this source commit and immutable metadata is merged into `develop`; this does not certify deployment, production operations, FE synchronization or E2E behavior.
> **Source Commit:** [`0a194b2b561865529ab73a16d3ba04e3ddb0ae98`](https://github.com/hhh10234/hqscare-server/commit/0a194b2b561865529ab73a16d3ba04e3ddb0ae98), based on `develop` commit `348f9eeb24e32494382db888d35b4ee4c5d4fc86`; [immutable schema](https://github.com/hhh10234/hqscare-server/blob/0a194b2b561865529ab73a16d3ba04e3ddb0ae98/src/Api/openapi.json), [raw schema](https://raw.githubusercontent.com/hhh10234/hqscare-server/0a194b2b561865529ab73a16d3ba04e3ddb0ae98/src/Api/openapi.json). Source and publication metadata are delivered in the same feature PR; the source commit's changelog is the pre-publication candidate, not this final metadata entry.
> **Schema (`src/Api/openapi.json`):** 1,269,464 raw bytes, SHA-256 `D71C386A250B0EFFC6701EA1B2768259C6318478F68CA5E7918A5D7D7B7B88D3` (xác nhận tính tất định qua 2 lượt generation build sạch tuần tự; bổ sung 4 operations, 4 paths mới, 6 schemas mới, 16 mã lỗi mới trong catalog gồm 1 business code `InventoryItem.StockUnitInactive` và 15 validation codes, 0 operation bị xóa/sửa đổi).
> **Verification Baseline:** Hoàn tất 30/30 pass trên live SQL fixture `InventoryItemsIntegrationTests`, 20/20 pass trên `OpenApiContractIntegrationTests` và `OpenApiDiskArtifactTests` (gồm PipelineDriftCheck). Business logic code coverage đã nghiệm thu: Application 382/386 lines (98.96%), 44/50 branches; `InventoryItemQueries` 113/115 lines (98.26%), 9/10 branches; `InventoryItemsController` 36/36 lines (100%), 4/4 branches. Hoàn tất 1,107/1,107 pass Application unit tests, 528/528 pass Domain unit tests, 237/237 pass Architecture tests.

- ➕ **ADDED** Bổ sung 4 endpoints quản lý danh mục vật tư tiêu hao và công cụ tái sử dụng nội bộ vườn (Local Inventory Items - Consumable Material & Reusable Tool):
  - **`POST /api/orchards/{orchardId}/inventory-items/materials`** (`InventoryItems_CreateLocalMaterial` — 201 Created): Khởi tạo vật tư tiêu hao nội bộ vườn (`ConsumableMaterial`). Yêu cầu xác thực vai trò `OrchardOwner`. Request body (`CreateLocalMaterialRequest`): `itemName` (1-150 ký tự), `stockUnitId` (GUID đơn vị tính hợp lệ, tồn tại và Active), `conversionFactor` (decimal 18,4, > 0; nếu omitted mặc định là `1.0`, nếu truyền `null` trả về 400 ValidationFailed), `purchasePackage` (optional string, tối đa 100 ký tự). Trả về `Location` header (`/api/orchards/{orchardId}/inventory-items/{id}`) và body `InventoryItemDto` gồm: `id`, `memberOrchardId`, `itemType` (`ConsumableMaterial`), `itemName`, `stockUnitId`, `stockUnitCode`, `stockUnitName`, `conversionFactor`, `purchasePackage`, `onHandQuantity` (0.0000), `reservedQuantity` (0.0000), `availableQuantity` (0.0000), `materialAvailableQuantity` (0.0000), `status` (`Active`), `rowVersion` (base64 token).
  - **`POST /api/orchards/{orchardId}/inventory-items/tools`** (`InventoryItems_CreateLocalTool` — 201 Created): Khởi tạo công cụ tái sử dụng nội bộ vườn (`ReusableTool`). Yêu cầu xác thực vai trò `OrchardOwner`. Request body (`CreateLocalToolRequest`): `itemName` (1-150 ký tự), `stockUnitId` (GUID đơn vị tính). (Lưu ý: công cụ không có `conversionFactor`, không có `purchasePackage`, không có `description`). Trả về `Location` header và body `InventoryItemDto` với `itemType = "ReusableTool"`, các trường số lượng khởi tạo 0.0000, `conversionFactor = 1.0000`, `purchasePackage = null`, `status = "Active"`, `rowVersion`.
  - **`GET /api/orchards/{orchardId}/inventory-items/{id}`** (`InventoryItems_GetById` — 200 OK): Truy vấn chi tiết vật tư/công cụ theo `id` trong phạm vi vườn `orchardId`. Trả về `InventoryItemDto`.
  - **`GET /api/orchards/{orchardId}/inventory-items`** (`InventoryItems_GetPaged` — 200 OK): Truy vấn danh sách vật tư/công cụ phân trang theo `orchardId` với các query parameters tùy chọn: `searchTerm` (tìm theo tên, tối đa 100 ký tự), `itemType` (`ConsumableMaterial` hoặc `ReusableTool`), `status` (`Active` hoặc `Retired`), `pageNumber` (>= 1, mặc định 1; không clamp âm/0 -> 400), `pageSize` (1-100, mặc định 20; không clamp -> 400). Sắp xếp ổn định (stable ordering) theo `ItemName ASC, Id ASC`. Trả về `PaginatedListOfInventoryItemDto` gồm `items` và `metadata` (`pageNumber`, `pageSize`, `totalCount`, `totalPages`, `hasPreviousPage`, `hasNextPage`).

- **Bảo mật, Quyền hạn & Multi-tenancy**:
  - Toàn bộ 4 endpoints xác thực danh tính qua JWT (`ICurrentUser.Id`).
  - Kiểm tra quyền sở hữu vườn: `MemberOrchard.OwnerId == currentUser.Id`. Nếu vườn thuộc về chủ sở hữu khác hoặc không tồn tại, trả về **`404 Not Found`** (`MemberOrchard.NotFound`) masking per ADR-014.
  - Kiểm tra phạm vi tài nguyên (Item-scoping): Nếu `id` vật tư/công cụ không thuộc về `orchardId` trong route, trả về **`404 Not Found`** (`InventoryItem.NotFound`).

- **Đặc tả nghiệp vụ & Toàn vẹn dữ liệu**:
  - Vật tư/công cụ tạo mới luôn khởi tạo persistence với số lượng bằng 0 (`currentStock = 0.0000`) và `weightedAverageCost = null` (chưa có nghiệp vụ nhập kho; WAC không được expose ra DTO).
  - Đơn vị tính (`stockUnitId`) không tồn tại trả về **`404 Not Found`** (`Unit.NotFound`); đơn vị tính đã bị vô hiệu hóa (`IsActive == false`) trả về **`400 Bad Request`** (`InventoryItem.StockUnitInactive`).
  - Toàn bộ thao tác ghi (`CreateLocalMaterial`, `CreateLocalTool`) được ghi nhận chủ động vào `ChangeHistories` (ADR-021) trong cùng database transaction của Unit of Work, ghi nhận IP người gọi vào cột `ClientIp` (ADR-011, ADR-022).

### 2026-11-08 — Issue #37: Crop Season Management & Seasonal Care Plan (UC-047/UC-048)

> **PUBLICATION STATUS:** Contract and implementation accepted by Backend Navigator. Publication takes effect only when the feature PR containing this source commit and immutable metadata is merged into `develop`; this does not certify deployment, production operations, FE synchronization or E2E behavior.
> **Source Commit:** [`d50c04d328a0bd31b6c45dab8e5a923032d724ea`](https://github.com/hhh10234/hqscare-server/commit/d50c04d328a0bd31b6c45dab8e5a923032d724ea), based on `develop` commit `3290bf8110b78d13ba24d58939261e0d1b81d5f7`; [immutable schema](https://github.com/hhh10234/hqscare-server/blob/d50c04d328a0bd31b6c45dab8e5a923032d724ea/src/Api/openapi.json), [raw schema](https://raw.githubusercontent.com/hhh10234/hqscare-server/d50c04d328a0bd31b6c45dab8e5a923032d724ea/src/Api/openapi.json). Source and publication metadata are delivered in the same feature PR; the source commit's changelog is the pre-publication candidate, not this final metadata entry.
> **Schema (`src/Api/openapi.json`):** 1,219,434 raw bytes, SHA-256 `9030ec87db189c770070480e99e14460c4e5284e8eb1e586bcfd5ea2121faa58` (xác nhận tính tất định qua 2 lượt generation build sạch tuần tự; bổ sung 4 operations, 3 paths mới, 9 schemas mới, 17 mã lỗi mới trong `x-error-catalog.codes`, 0 operation bị xóa/sửa đổi).
> **Verification Baseline:** Hoàn tất 33/33 pass, 1 skipped (cross-orchard expense) trên integration fixture `CropSeasonsControllerTests` qua 2 lượt pass tuần tự. Business logic code coverage đạt line >= 80% (CreateCropSeasonCommandHandler.Handle 84.04%, ApplySeasonalCarePlanCommandHandler.Handle 85.47%, GetCropSeasonsPagedQueryHandler.Handle 100%, GetCropSeasonDetailQueryHandler.Handle 100%). Hoàn tất 1,050/1,050 pass Application tests, 237/237 pass Architecture tests.

- ➕ **ADDED** Bổ sung 4 endpoints quản lý Mùa vụ và Kế hoạch chăm sóc mùa vụ (Crop Season & Seasonal Care Plan Management):
  - **`POST /api/crop-seasons`** (`CropSeasons_Create` — 201 Created): Khởi tạo mùa vụ mới cho khu vực (`zoneId`), giống cây (`varietyId`) và quy trình vòng đời cơ sở (`baselineLifecycleId`). Yêu cầu xác thực vai trò `OrchardOwner`. Trả về `Location` header (`/api/crop-seasons/{id}`) và body gồm các trường: `id`, `seasonName`, `status` (`Active`), `startDate`, `endDate` (ngày kết thúc dự kiến theo input hoặc `null` nếu không cung cấp), `initialSeasonalStageId`, `baselineLifecycleId`, `rowVersion` (base64 committed token).
  - **`GET /api/crop-seasons`** (`CropSeasons_GetPaged` — 200 OK): Truy vấn danh sách mùa vụ phân trang theo `memberOrchardId` (bắt buộc) và các bộ lọc tùy chọn (`zoneId`, `varietyId`, `status`, `pageNumber`, `pageSize`). Trả về cấu trúc `PaginatedListOfCropSeasonSummaryDto` gồm `items` và `metadata` (`pageNumber`, `pageSize`, `totalCount`, `totalPages`).
  - **`POST /api/crop-seasons/{id}/care-plan`** (`CropSeasons_ApplyCarePlan` — 200 OK): Áp dụng kế hoạch chăm sóc mùa vụ cho mùa vụ đang hoạt động. Yêu cầu xác thực vai trò `OrchardOwner`. Request body gồm `rowVersion` (bắt buộc, concurrency token); `oneTimeDates` (optional dictionary theo điều kiện SPEC, map `careActionId` -> ngày cụ thể cho công việc chăm sóc OneTime); `expectedReviewDates` (optional dictionary, map **baseline `SeasonalStage.Id`** thuộc current lifecycle stage của baseline lifecycle đã ghim -> ngày đánh giá dự kiến cho giai đoạn tương ứng, lấy qua detail quy trình vòng đời đã ghim `GET /api/variety-lifecycles/{id}`, **không dùng actual `CropSeasonStage.Id`** từ response `activeStage`/`stages`; các giai đoạn không cung cấp key trong map sẽ tự động tính theo ngày kết thúc giai đoạn hoặc `StartDate + 30` ngày). Trả về `ApplySeasonalCarePlanResponseDto` gồm `cropSeasonId`, `planId`, `lifecycleVersion`, `appliedDate`, `activeStage` (`stageId`, `stageName`, `stageOrder`, `status`, `expectedReviewDate`, `expectedCares`), `warnings` (danh sách cảnh báo), `rowVersion` mới.
  - **`GET /api/crop-seasons/{id}`** (`CropSeasons_GetById` — 200 OK): Truy vấn thông tin chi tiết toàn diện của mùa vụ theo `id`. Trả về `CropSeasonDetailDto` gồm thông tin mùa vụ, khu vực, giống cây, quy trình vòng đời cơ sở (`baselineLifecycleId`, `baselineLifecycleVersion`), cờ `hasCarePlan`, danh sách toàn bộ các giai đoạn mùa vụ (`stages`) kèm công việc chăm sóc dự kiến (`expectedCares`), và `rowVersion`.

- **Bảo mật & Phân quyền Multi-tenancy**:
  - Toàn bộ 4 endpoints xác thực actor qua JWT (`ICurrentUser.Id`).
  - Kiểm tra quyền sở hữu `MemberOrchard.OwnerId == currentUser.Id`. Trường hợp tài nguyên thuộc về vườn khác hoặc không tồn tại, hệ thống luôn trả về **`404 Not Found`** (`CropSeason.NotFound` hoặc `MemberOrchard.NotFound`) nhằm bảo vệ sự riêng tư tài nguyên (ADR-014).

- **Kiểm soát tương tranh lạc quan & Toàn vẹn dữ liệu (Optimistic Concurrency & Data Integrity)**:
  - Khi áp dụng kế hoạch chăm sóc (`POST /api/crop-seasons/{id}/care-plan`), client bắt buộc truyền `rowVersion` lấy từ `GET /api/crop-seasons/{id}` hoặc `POST /api/crop-seasons`. Nếu `rowVersion` bị lệch hoặc có thao tác cạnh tranh cập nhật mùa vụ đồng thời, hệ thống trả về **`409 Conflict`** (`Common.ConcurrencyConflict`).
  - Ngăn chặn áp dụng nhiều kế hoạch cho cùng một mùa vụ: Trả về **`409 Conflict`** (`CropSeason.CarePlanAlreadyApplied`) khi mùa vụ đã có kế hoạch chăm sóc. Đảm bảo toàn vẹn qua unique index `UQ_SeasonalCarePlan_CropSeason`.
  - Mùa vụ đã đóng (`Closed`) bị từ chối áp dụng kế hoạch chăm sóc với **`400 Bad Request`** (`CropSeason.SeasonNotActive`).

### 2026-11-08 — Issue #34: Create and Update Variety Lifecycle Version (UC-045/UC-046)

> **PUBLICATION STATUS:** Contract and implementation accepted by Backend Navigator. Publication takes effect only when the feature PR containing this source commit and immutable metadata is merged into `develop`; this does not certify deployment, production operations, FE synchronization or E2E behavior.
> **Source Commit:** [`fbdf23859302d437ce7a758c1af7ecf377bf437c`](https://github.com/hhh10234/hqscare-server/commit/fbdf23859302d437ce7a758c1af7ecf377bf437c), based on `develop` commit `e6b0ed577e9ea8dc526837d13d308a13b8dac968`; [immutable schema](https://github.com/hhh10234/hqscare-server/blob/fbdf23859302d437ce7a758c1af7ecf377bf437c/src/Api/openapi.json), [raw schema](https://raw.githubusercontent.com/hhh10234/hqscare-server/fbdf23859302d437ce7a758c1af7ecf377bf437c/src/Api/openapi.json). Source and publication metadata are delivered in the same feature PR; the source commit's changelog is the pre-publication candidate, not this final metadata entry.
> **Schema (`src/Api/openapi.json`):** 1,152,721 raw bytes, SHA-256 `c70d1ebea40148c0c7c21b56ed575b2b05b9b66de6754c811dd308a492a7170c` (khớp byte-exact Candidate 017; bổ sung 6 operations, 0 DELETE).
> **Verification Baseline:** Hoàn tất 19/19 tests pass `VarietyLifecycleIntegrationTests` (log 019), 83/83 pass unit tests & code coverage >= 80% line/branch cho các tệp nghiệp vụ VarietyLifecycle (`017b`), 100% pass Domain (528/528), Application (1010/1010), Architecture (237/237) tests.

- ➕ **ADDED** Bổ sung 6 endpoints quản lý quy trình vòng đời giống cây trồng (Variety Lifecycle Management):
  - **`POST /api/variety-lifecycles`** (`VarietyLifecycles_Create` - 201 Created): Tạo mới phiên bản V1 vòng đời cho giống cây (`varietyId`). Yêu cầu xác thực vai trò `OrchardOwner`. Trả về `Location` header và body gồm 6 trường: `id`, `varietyId`, `version = 1`, `effectiveDate`, `isCurrent = true`, `rowVersion` (base64 committed token); toàn bộ cây quy trình chi tiết (`stages`, `seasonalStages`, `careActions`) được tra cứu qua `GET /api/variety-lifecycles/{id}`.
  - **`GET /api/variety-lifecycles`** (`VarietyLifecycles_GetPaged` - 200 OK): Danh sách tóm tắt các vòng đời giống cây phân trang (`pageNumber`, `pageSize`, `varietyId`).
  - **`GET /api/variety-lifecycles/current`** (`VarietyLifecycles_GetCurrentByVariety` - 200 OK): Chi tiết quy trình vòng đời phiên bản hiện hành (`isCurrent == true`) theo query parameter `varietyId`.
  - **`GET /api/variety-lifecycles/{id}`** (`VarietyLifecycles_GetById` - 200 OK): Chi tiết toàn bộ cây quy trình phiên bản vòng đời theo `id` (hỗ trợ cả phiên bản hiện hành và phiên bản lịch sử để phục vụ tra cứu kế hoạch mùa vụ).
  - **`PUT /api/variety-lifecycles/{id}`** (`VarietyLifecycles_Update` - 200 OK): Cập nhật quy trình vòng đời bằng cách tạo phiên bản kế tiếp bất biến (`immutable version transition`: V(n) -> V(n+1)), chuyển `isCurrent` của phiên bản cũ thành `false`, thiết lập phiên bản mới là `isCurrent = true`. Ghi nhận lịch sử `ChangeHistories` với `Action = "Update"`.
  - **`GET /api/variety-lifecycles/{id}/versions`** (`VarietyLifecycles_GetVersions` - 200 OK): Danh sách lịch sử tất cả các phiên bản của giống cây gắn với `id` được chỉ định (sắp xếp giảm dần theo `version`).

- **Bảo mật & Multi-tenancy**:
  - Toàn bộ các endpoints xác thực actor qua `ICurrentUser.Id`.
  - Kiểm tra quyền sở hữu `MemberOrchard.OwnerId == currentUser.Id`. Nếu tài nguyên thuộc về vườn khác hoặc không tồn tại, hệ thống luôn trả về **`404 Not Found`** ProblemDetails masking per ADR-014 nhằm bảo vệ tuyệt đối sự riêng tư và bảo mật tài nguyên.

- **Ngữ nghĩa Concurrency & Hợp đồng**:
  - `UpdateVarietyLifecycleRequest`: Gồm các trường bắt buộc `effectiveDate`, `rowVersion`, `stages`; trường `reason` là optional (`nullable string`, tối đa 500 ký tự) không bắt buộc người dùng nhập lý do cập nhật.
  - Kiểm soát tương tranh lạc quan (Optimistic Concurrency Control): Client truyền `rowVersion` nhận được từ GET detail/current vào PUT request. Trường hợp xung đột `rowVersion` hoặc có giao dịch khác vừa cập nhật thành công, hệ thống trả về **`409 Conflict`** (`Common.ConcurrencyConflict`).
  - Ngăn chặn cập nhật qua route lịch sử: Gọi `PUT /api/variety-lifecycles/{id}` vào một phiên bản không còn là hiện hành (`isCurrent == false`) sẽ bị chặn với **`409 Conflict`** (`VarietyLifecycle.CannotUpdateHistoricalVersion`).

### 2026-11-07 — Issue #32: Update Plant Information (UC-038)

> **PUBLICATION STATUS:** Contract and implementation accepted by Backend Navigator. Publication takes effect only when the feature PR containing this source commit and immutable metadata is merged into `develop`; this does not certify deployment, production operations, FE synchronization or E2E behavior.
> **Source Commit:** [`55c79bae2f0516efcca10829c4f1ed3c0c70f338`](https://github.com/hhh10234/hqscare-server/commit/55c79bae2f0516efcca10829c4f1ed3c0c70f338), based on `develop` commit `1642004a96a22b8a3351cc1b7073559de6b100c7`; [immutable schema](https://github.com/hhh10234/hqscare-server/blob/55c79bae2f0516efcca10829c4f1ed3c0c70f338/src/Api/openapi.json), [raw schema](https://raw.githubusercontent.com/hhh10234/hqscare-server/55c79bae2f0516efcca10829c4f1ed3c0c70f338/src/Api/openapi.json). Source and publication metadata are delivered in the same feature PR; the source commit's changelog is the pre-publication candidate, not this final metadata entry.
> **Schema (`src/Api/openapi.json`):** 1,056,474 raw bytes, SHA-256 `6ef9d8a7e24e9adb453c328857927df9a0ca0ef8f8d47bdd07cbc34b5c62ff3c` (xác nhận tính tất định qua 2 lượt generation sạch tại `131-navigator-contract-r10-review.txt`). Thêm 1 operation `Plants_UpdateInformation` (tổng 69 operations, 51 paths, 159 schemas).
> **Verification Baseline:** Hoàn tất 1,015/1,015 tests pass toàn bộ suite `HQSCare.Api.IntegrationTests` (log 139), 33/33 pass `OrchardSearchQueriesIntegrationTests` (log 136), 28/28 pass `PlantDetailQueriesIntegrationTests` (log 137), và 14/14 pass targeted `AuditIpRetentionWorkerTests` & `CoordinatorTests` sau khi hoàn tất barrier timer synchronization (log 148). Authoritative changed business coverage đạt 338/376 executable lines (89.89%), 103/122 branches lower-bound (84.43% >= 80%, log 132).
> **Tài liệu vận hành liên kết:** Xem runbook bảo lưu và dọn dẹp địa chỉ IP tại [`docs/audit-ip-retention-runbook.md`](docs/audit-ip-retention-runbook.md) và đặc tả hợp nhất SPEC `feat-orchard-spatial` §17.

- ➕ **ADDED** Bổ sung endpoint cập nhật thông tin cây trồng: **`PUT /api/plants/{id}`** (`Plants_UpdateInformation`):
  - **Chức năng**: Cho phép chủ sở hữu vườn cập nhật thông tin giống cây (`varietyId`), ngày trồng (`plantingDate`) và ghi chú (`notes`) của một cây trồng đang hoạt động (`active only`, `LifecycleStatus == PlantLifecycleStatus.Active`). Cây ở trạng thái kết thúc (terminal: `Dead`, `Removed`) bị từ chối với **`409 Conflict`** (`Plant.CannotChangeTerminalPlant`).
  - **Phân quyền & Bảo mật**: Yêu cầu xác thực vai trò `OrchardOwner`. Cây không tồn tại, vườn không thuộc quyền sở hữu của người gọi, hoặc người gọi chưa được gán vườn đều trả về **`404 Not Found`** (`Plant.NotFound` hoặc `MemberOrchard.NotFound`) nhằm tránh rò rỉ sự tồn tại của tài nguyên. Vườn ở trạng thái `Inactive` trả về **`409 Conflict`** (`MemberOrchard.OrchardInactive`).
  - **Mô hình Hợp đồng D1 (`GET 17 fields -> PUT 4 fields snapshot -> Response 10 fields`)**:
    - Client đọc thông tin chi tiết đầy đủ 17 trường từ `GET /api/plants/{id}` (`Plants_GetById`, UC-043), bao gồm `location.positionId` (`plantPositionId`), `varietyId`, `plantingDate`, `notes`, và `rowVersion` (chuỗi base64 8 bytes của SQL Server `rowversion`).
    - **Request body (`UpdatePlantInformationRequest`) chỉ gồm 4 trường**:
      ```json
      {
        "varietyId": "uuid",
        "plantingDate": "yyyy-MM-dd",
        "notes": "string | null",
        "rowVersion": "base64-string-8-bytes"
      }
      ```
    - **Response body (`PlantInformationDto`) gồm 10 trường** (`200 OK`):
      ```json
      {
        "id": "uuid",
        "plantPositionId": "uuid",
        "varietyId": "uuid",
        "plantingDate": "yyyy-MM-dd",
        "notes": "string | null",
        "lifecycleStatus": "Active",
        "statusEffectiveDate": "yyyy-MM-dd",
        "statusReason": "string | null",
        "replacesPlantId": "uuid | null",
        "rowVersion": "base64-string-8-bytes"
      }
      ```
  - **Quy tắc trường dữ liệu & Bất biến nghiệp vụ (SPEC §17)**:
    - `notes`: Cho phép gửi `null`, chuỗi rỗng hoặc bỏ qua (omitted) để xóa ghi chú; chuỗi được `Trim()`, rỗng hoặc omitted tự động chuẩn hóa thành `null`. Giới hạn độ dài tối đa 500 ký tự (`Plant.Notes.TooLong`).
    - `plantingDate`: Bắt buộc (`Plant.PlantingDate.Required`), không được là ngày tương lai theo giờ Việt Nam (`Plant.PlantingDate.InFuture`). Khi cây `Active` có `StatusEffectiveDate` bằng `PlantingDate` cũ, hệ thống tự động đồng bộ ngày hiệu lực theo ngày trồng mới; trường hợp legacy hai ngày khác nhau, ngày trồng mới không được vượt quá `StatusEffectiveDate` hiện tại (`Plant.StatusEffectiveDateBeforePlantingDate`). Nếu cây có cây tiền nhiệm (`replacesPlantId`), ngày trồng mới không được trước `StatusEffectiveDate` của cây tiền nhiệm (`Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate`).
    - `varietyId`: Bắt buộc (`Plant.VarietyId.Required`). Cho phép đổi sang giống khác loại quả (`crossFruitType` được phép theo SPEC §17). Nếu `varietyId` không đổi so với DB hiện tại, giống ở trạng thái Inactive vẫn được chấp nhận (`unchanged inactive allowed`). Nếu đổi sang giống mới khác với DB, giống mới bắt buộc phải tồn tại và đang hoạt động (`Variety.NotFound`, `Variety.Inactive`).
  - **Kiểm soát Đồng thời Lạc quan & Concurrency Token**:
    - Yêu cầu bắt buộc `rowVersion` (chuỗi base64 của đúng 8 bytes, mã lỗi `Plant.RowVersion.Required`, `Plant.RowVersion.InvalidFormat`).
    - Server đối soát giá trị gốc `OriginalValue` của concurrency token với cơ sở dữ liệu. Nếu token bị cũ/lỗi thời (stale), server trả về **`409 Conflict`** với mã chuẩn **`Common.ConcurrencyConflict`**.
  - **Thứ tự ưu tiên Stale Detection trước No-Op**:
    - Kiểm tra tính tươi mới của `rowVersion` được thực thi **TRƯỚC** khi đánh giá no-op. Nếu client gửi payload trùng khớp với DB hiện tại nhưng đi kèm token cũ, server vẫn từ chối với `409 Conflict` (`Common.ConcurrencyConflict`) để bảo đảm client nhận biết trạng thái đã phân kỳ.
  - **Xử lý No-Op (Idempotent 200 OK)**:
    - Nếu token tươi mới và toàn bộ payload (`varietyId`, `plantingDate`, `notes`) sau khi chuẩn hóa trùng khớp tuyệt đối với dữ liệu hiện tại trong cơ sở dữ liệu (Exact Equality No-Op): server trả về `200 OK` với `PlantInformationDto` hiện tại, không ghi bản ghi audit `ChangeHistory` mới và không tăng `rowversion` của entity.
  - **Audit Trail & Bảo mật Địa chỉ IP (ADR-021 & ADR-022)**:
    - Khi có đột biến dữ liệu thực sự, hệ thống tự động ghi nhận một bản ghi `ChangeHistory` (`Action = "Update"`, `EntityName = "Plant"`) trong cùng transaction cơ sở dữ liệu với `ActorType = ActorType.User`.
    - Thu thập địa chỉ IP client chuẩn (canonical IP) từ kết nối mạng hoặc từ proxy tin cậy (loại bỏ headers giả mạo không tin cậy), lưu vào cột mới `ClientIp` (nullable varchar(45)). Dữ liệu IP được quản lý vòng đời bởi background retention worker và dọn sạch sau 30 ngày (xem runbook).
  - **Phản hồi**: `200 OK` (`PlantInformationDto`), `400 Bad Request` (`Common.ValidationFailed`), `401 Unauthorized`, `403 Forbidden`, `404 Not Found` (`Plant.NotFound`), `409 Conflict` (`Common.ConcurrencyConflict`, `Plant.CannotChangeTerminalPlant`, `Variety.Inactive`, `MemberOrchard.OrchardInactive`), `415 Unsupported Media Type`.

- 💥 **BREAKING** Cập nhật bắt buộc concurrency token trên **`POST /api/plants/{id}/status-changes`** (`Plants_ChangeStatus`, UC-039):
  - **Bắt buộc trường `rowVersion`**: Request body (`ChangePlantStatusRequest`) nay yêu cầu bắt buộc trường `rowVersion` (chuỗi base64 biểu diễn đúng 8 bytes).
  - Client không gửi hoặc gửi `null` sẽ bị từ chối với **`400 Bad Request`** (`validationErrors[].code = "Plant.RowVersion.Required"`).
  - Gửi chuỗi không đúng định dạng base64 hoặc không đủ 8 bytes sẽ bị từ chối với **`400 Bad Request`** (`validationErrors[].code = "Plant.RowVersion.InvalidFormat"`).
  - Khi token không khớp với DB hiện tại, trả về **`409 Conflict`** (`Common.ConcurrencyConflict`).

- 💥 **BREAKING** Cập nhật ma trận concurrency token có điều kiện trên **`POST /api/plants/positions/{positionId}/replacements`** (`Plants_Replace`, active UC-040):
  - **Ma trận Concurrency Token có điều kiện**:
    - Khi thay thế cây tại vị trí đang có cây hoạt động (`currentPlantId` khác `null`): trường `rowVersion` của cây cũ là **bắt buộc** trong request body (`Plant.RowVersion.Required`, `Plant.RowVersion.InvalidFormat`).
    - Khi thay thế tại vị trí trống / cây đã kết thúc (`currentPlantId` là `null`): trường `rowVersion` không được cung cấp; nếu gửi sẽ bị từ chối với **`400 Bad Request`** (`Plant.RowVersion.NotAllowed`).
  - **Thứ tự ưu tiên kiểm tra (Validation Precedence)**:
    - Kiểm tra `currentPlantId` được thực thi trước kiểm tra `rowVersion`.
  - **Tách biệt độc lập giữa Plant RowVersion và Task Token**:
    - Trường `rowVersion` kiểm soát tính đồng thời của bản ghi cây trồng (`Plant`), hoàn toàn độc lập với trường `confirmedOpenTasksVersion` (chuỗi tối đa 64 ký tự của tác vụ mở, mã lỗi `Plant.ConfirmedOpenTasksVersion.TooLong`). Hai token phục vụ hai mục đích bảo vệ độc lập và không thể dùng thay thế cho nhau.

### 2026-11-07 — PR20 integration: UC-042 / UC-043

> **PUBLICATION STATUS:** Integrated implementation and contract accepted by Backend Navigator. Publication takes effect only when this PR, including the immutable source pin, is merged into `develop`; this does not certify deployment or FE synchronization.
> **Source Commit:** [`b4548604a4ed17d5816d283cc43528c6edcef489`](https://github.com/hhh10234/hqscare-server/commit/b4548604a4ed17d5816d283cc43528c6edcef489), integrated with `develop` commit `986e90c8010021d53a926845c63fe8cca95fafa7`; [immutable schema](https://github.com/hhh10234/hqscare-server/blob/b4548604a4ed17d5816d283cc43528c6edcef489/src/Api/openapi.json), [raw schema](https://raw.githubusercontent.com/hhh10234/hqscare-server/b4548604a4ed17d5816d283cc43528c6edcef489/src/Api/openapi.json). Source and publication metadata are delivered in the same PR20.
> **Verification:** Two sequential full solution runs each passed 2,536 tests (Domain 493, Application 864, Architecture 237, API 942); independent final build: zero warnings/errors. Changed executable coverage: 731/733 lines (99.73%), 112/112 branch paths (100%). SQL bounds/counts/projection and ownership/role/target/cap/order/collation mutations verified red → exact restoration → green. Historical failed attempts were retained; no FE/runtime deployment claim.
> **Schema (`src/Api/openapi.json`):** 1,035,338 raw bytes, SHA-256 `bec352abdc0d98088247769a73ecfdd8e067afe3f89fe698e9333cf498b7250d`. Zero drift across 2 independent generation runs.
> **Integrated snapshot:** 68 operations (65 baseline upstream + 3 added), 51 paths (48 baseline + 3 added), 157 schemas (137 baseline + 20 added). All 65 baseline operations preserved with identical operationIds, parameters, and responses.

- ➕ **ADDED (candidate, chưa phát hành):** ba GET `OrchardMap_Search`, `Plants_GetById`, `Plants_GetPositionHistory`; tham chiếu hiện hành SPEC §15 (Search), §16 (Detail/History), giữ UC-037 ở §14.
- Timeline trạng thái là suy dựng từ record, không phải audit events: historical terminal vẫn có Active tại plantingDate và terminal tại effectiveDate; cùng ngày terminal đứng trước. Các reads/counts chạy tuần tự, không cam kết transactional snapshot.
- UC-038 dùng full GET detail làm nguồn đọc/version (`location.positionId`), không thêm GET snapshot trùng. UC-039 required token 8 byte và UC-040 conditional `currentPlantId`/token theo SPEC §16.8 phải được triển khai/kiểm ở tích hợp UC-038; PR20 không mở null-token bypass.

### 2026-11-06 — Issue #29: Register Plants to PlantPositions (UC-037)

> **PUBLICATION STATUS:** Contract snapshot accepted by Backend Navigator. Publication takes effect when the feature PR containing this source commit and metadata is merged into `develop`; this does not certify deployment, FE synchronization, or E2E behavior.
> **Source Commit:** [`37c32447aea13b51a19f2c00c1a29d7627a311f7`](https://github.com/hhh10234/hqscare-server/commit/37c32447aea13b51a19f2c00c1a29d7627a311f7), based on `develop` commit `a7ad3edba4ccc0df4398515ce42083ad9e36773b`.
> **Schema (`src/Api/openapi.json`):** 996623 raw bytes, SHA-256 `d21bb6029acd190dd360a024b8378eaf4f14c1fa00e20b312f286162fedadd0e`; [immutable schema](https://github.com/hhh10234/hqscare-server/blob/37c32447aea13b51a19f2c00c1a29d7627a311f7/src/Api/openapi.json), [raw schema](https://raw.githubusercontent.com/hhh10234/hqscare-server/37c32447aea13b51a19f2c00c1a29d7627a311f7/src/Api/openapi.json). Adds `Plants_RegisterPlants`; existing operations and schemas remain unchanged.
> **Verification:** Domain 493, Application 824, Architecture 237 passed; UC-037 API/SQL fixture 28 passed twice; existing lifecycle/stale-request regression 39 passed twice. Build: zero warnings/errors. Changed-source coverage: 708/791 lines (89.51%), at least 148/158 branches (93.67%, conservative merge). Initial failing test/build attempts were retained and corrected; no claim that the entire API suite, FE, deployment or E2E was verified.

- ➕ **ADDED** Bổ sung endpoint đăng ký cây trồng vào các vị trí cây trong vườn: **`POST /api/orchards/{orchardId}/plants/registrations`** (`Plants_RegisterPlants`):
  - **Quyền truy cập:** `Authorize(Roles = Roles.OrchardOwner)`. Chỉ chủ sở hữu vườn được phép thực hiện; vườn không tồn tại hoặc không thuộc quyền sở hữu trả `404 Not Found` (`MemberOrchard.NotFound`).
  - **Cơ chế khóa phân tán:** Thực thi dưới `ISpatialCommand` sử dụng `sp_getapplock` độc quyền trên tài nguyên `Orchard_Spatial_{orchardId:N}` với thời gian chờ nhận khóa tối đa 5000ms (lock acquisition timeout, không phải transaction deadline), đảm bảo tính tuần tự hoá cho các command hợp tác cùng tham gia khóa trong phạm vi vườn. Các thao tác cập nhật độc lập không triển khai `ISpatialCommand` không tham gia khóa này mà dựa trên kiểm tra trạng thái và chỉ mục duy nhất của cơ sở dữ liệu.
  - **Hai chế độ đăng ký (`mode`)**:
    - `SelectedPositions`: Nhận danh sách 1..500 GUID vị trí cây (`positionIds`) phân bố trên các luống trong vườn. Yêu cầu `zoneId` và `rowId` phải là `null`.
    - `AllEmptyInRow`: Đăng ký toàn bộ vị trí trống trong một luống xác định bởi `zoneId` và `rowId`. Yêu cầu `positionIds` phải là `null`.
  - **Quy tắc trường dữ liệu và giá trị mặc định (SPEC §14)**:
    - `plantingDate`: Trường ngày trồng dạng `yyyy-MM-dd`, bắt buộc theo quy tắc kiểm thực nghiệp vụ FluentValidation (trả `400 Bad Request` với mã `Plant.PlantingDate.Required` khi bị bỏ qua hoặc truyền `null`). Không được là ngày trong tương lai theo giờ Việt Nam (`Plant.PlantingDate.InFuture`).
    - `initialStatus`: Tùy chọn; mặc định là `Active` nếu bị bỏ qua hoặc nhận `null`. Khi là `Active`, `statusEffectiveDate` bắt buộc phải trùng khớp với `plantingDate` (hoặc tự động lấy giá trị `plantingDate` nếu không truyền), và `statusReason` không được cung cấp (`Plant.StatusReason.NotAllowed`). Khi `initialStatus` mang giá trị khác `Active`, `statusEffectiveDate` và `statusReason` là bắt buộc.
    - Chuẩn hoá chuỗi văn bản: Các trường văn bản (`statusReason`, `notes`) được chuẩn hoá tự động (`Trim()`, chuỗi rỗng chuyển thành `null`). Giới hạn độ dài tối đa 500 ký tự.
  - **Hợp đồng Phản hồi (`201 Created` — `RegisterPlantsResponseDto`)**:
    - Trả về `{"registeredCount": n, "registeredPlantIds": [...], "registeredPositionIds": [...], "skippedOccupiedCount": m, "skippedOccupiedPositionIds": [...]}`.
    - Danh sách `registeredPositionIds` được sắp xếp tăng dần theo `PositionId`. Danh sách `registeredPlantIds` được căn chỉnh theo cùng thứ tự chỉ số tương ứng 1:1 với `registeredPositionIds` (không sắp xếp độc lập). Danh sách `skippedOccupiedPositionIds` được sắp xếp tăng dần theo `PositionId` độc lập.
  - **Quy tắc phân loại và xử lý xung đột (RFC 9457 ProblemDetails)**:
    - **Policy 2A (Whole-batch Conflict)**: Nếu bất kỳ vị trí ứng viên nào từng có lịch sử trồng cây trước đó (`HasAnyHistory && !IsOccupied`), hệ thống từ chối toàn bộ lô với **`409 Conflict`** (`Plant.PositionRequiresReplacement`), trả kèm extension `requiresReplacementPositionIds: Guid[]` để bảo vệ luồng thay thế cây UC-040.
    - **Tất cả vị trí đã có cây**: Trả **`409 Conflict`** (`Plant.AllPositionsOccupied`).
    - **Vị trí hỗn hợp (chưa xác nhận)**: Khi có cả vị trí trống và vị trí đã có cây đang hoạt động, hệ thống trả **`409 Conflict`** (`Plant.OccupiedPositionsConfirmationRequired`) kèm `occupiedCount`, `remainingEmptyCount`, `occupiedPositionIds` và token xác nhận `confirmationSnapshotToken` (chuỗi 43 ký tự Base64Url SHA-256 từ snapshot chuẩn hoá UTF-8).
    - **Xác nhận với Snapshot Token**: Gửi `confirmRemaining = true` và `confirmationSnapshotToken` hợp lệ để đăng ký các vị trí trống còn lại và bỏ qua các vị trí đã có cây. Nếu dữ liệu thay đổi so với thời điểm snapshot, trả **`409 Conflict`** (`Plant.StaleConfirmationSnapshot`) với `staleSnapshotReason = "SnapshotMismatch"`.
    - **Giới hạn số lượng**: Chế độ `AllEmptyInRow` áp dụng cơ chế đếm nhanh `COUNT_BIG` và truy vấn cận 501 phần tử (`bounded 501 sentinel probe`). Nếu vượt quá 500 vị trí, trả **`400 Bad Request`** (`Plant.BatchSizeExceeded`).
    - **Luống không có vị trí**: Trả **`400 Bad Request`** (`Plant.RowHasNoPositions`).
    - **Ràng buộc duy nhất cơ sở dữ liệu**: Chỉ mục có lọc `UQ_Plants_ActivePlant_Per_Position` trên `Plants(PlantPositionId)` WHERE `LifecycleStatus = 'Active'` được ánh xạ thành `409 Conflict` (`Plant.ActivePlantAlreadyExistsAtPosition`).
  - **Audit Trail (ADR-021)**: Mỗi cây được tạo mới tự động sinh một bản ghi `ChangeHistory` tương ứng (`Action = "Create"`, `ActorType = ActorType.User`) trong cùng giao dịch cơ sở dữ liệu.

### 2026-11-06 — Issue #27: Complete Zone Map Reads & Server-Generated Zone Codes

> **PUBLICATION STATUS:** Contract snapshot approved by Backend Navigator. Publication takes effect when the feature PR containing this source commit and metadata is merged into `develop`; this does not certify deployment, FE synchronization, or E2E behavior.
> Branch `feat/issue-27-zone-map-api`, Issue [#27](https://github.com/hhh10234/hqscare-server/issues/27), approved Zone SPEC v1.0.0; integrated with `develop` commit `38037021d5f2a38eafbb7466f1408cec42abdefe` (FE-07 and UC-035/036 preserved).
> **Source Commit:** [`fa9ab9b56515fa018df52ab8fdd8f348ed54a07d`](https://github.com/hhh10234/hqscare-server/commit/fa9ab9b56515fa018df52ab8fdd8f348ed54a07d).
> **Schema (`src/Api/openapi.json`):** 950681 raw bytes, SHA-256 `0ebbd2bc6a73c96337446256db5c61f4d21898a1e6daf20ed2a803408b9d0477`; [immutable schema](https://github.com/hhh10234/hqscare-server/blob/fa9ab9b56515fa018df52ab8fdd8f348ed54a07d/src/Api/openapi.json), [raw schema](https://raw.githubusercontent.com/hhh10234/hqscare-server/fa9ab9b56515fa018df52ab8fdd8f348ed54a07d/src/Api/openapi.json).
> **Integrated snapshot:** 64 operations (63 upstream + `Orchards_GetAllZones`). Existing upstream operations/schemas only change at `Orchards_CreateZone`/`CreateZoneRequest` as documented below.
> **Verification:** Domain 488, Application 748, Architecture 236, API 806 passed across successful integrated project runs; targeted Zone SQL suite 56 passed; independent Navigator build 0 warnings/errors. The first API run had 805 passed/1 failed during Redis host bootstrap before the race request; the subsequent full API run passed without source/config changes. Redis timeout root cause remains undetermined; no reliability fix or runtime availability claim. New Zone unique-conflict mapping coverage: 7/7 lines, 6/6 branches; complete-read method: 100% lines, 81.818% branches.

- 💥 **BREAKING** Cập nhật hợp đồng và điều kiện lỗi của **`POST /api/orchards/{orchardId}/zones`** (`Orchards_CreateZone`):
  - **Thay đổi Schema Request (`CreateZoneRequest`)**:
    - Trường `zoneCode` chuyển từ **bắt buộc (`required`, non-null `string`)** sang **tùy chọn và cho phép `null` (`nullable: true`, loại khỏi mảng `required` của `CreateZoneRequest`)**.
    - Các trường `zoneName` và `zonePolygon` tiếp tục bắt buộc như cũ.
  - **Ngữ nghĩa 5 trạng thái đầu vào của `zoneCode`**:
    - **Không gửi thuộc tính `"zoneCode"` (omitted) hoặc gửi `"zoneCode": null`**: Server tự động cấp phát mã nội bộ theo định dạng `ZN-` + 32 ký tự hex in hoa từ GUID mới (`^ZN-[0-9A-F]{32}$`, độ dài cố định 35 ký tự ASCII) trong phạm vi khoá `ISpatialCommand` của vườn và trả `201 Created` (`ZoneDto`). *(Thay đổi hành vi so với trước đây vốn trả `400 Zone.ZoneCode.Required`).*
    - **Gửi chuỗi rỗng `""` hoặc toàn khoảng trắng `"   "`**: Vẫn bị từ chối với **`400 Bad Request`** (`validationErrors[].code = "Zone.ZoneCode.Required"`), không tự chuyển sang chế độ tự sinh mã.
    - **Gửi mã nhập tay hợp lệ (non-blank string)**: Giữ nguyên hành vi `Trim().ToUpperInvariant()`, kiểm tra độ dài tối đa 50 ký tự sau `Trim()` (`400 Zone.ZoneCode.TooLong`), và kiểm tra trùng mã trong cùng vườn (`409 Zone.ZoneCodeAlreadyExists`, bao gồm cả ánh xạ xung đột chỉ mục duy nhất `IX_Zones_MemberOrchardId_ZoneCode` tại `UnitOfWork`).
    - **Gửi sai kiểu JSON (ví dụ số/mảng/object cho `zoneCode`)**: Giữ nguyên hành vi lỗi model-binding `400 Bad Request` (`Common.InvalidInputType`), không tự ép kiểu thành chuỗi mã.
  - **Mã lỗi `409 Conflict` mới bổ sung trên `Orchards_CreateZone`**:
    - `Zone.ZoneCodeAllocationFailed` (409, `ProblemDetails.errorCode`): Khi cả 5 lần thử ứng viên mã tự sinh liên tiếp trong phạm vi vườn đều trùng với mã đã tồn tại; hệ thống dừng ngay, không thêm `Zone` và không ghi `ChangeHistory`.

- ➕ **ADDED** Bổ sung endpoint đọc danh sách phân khu đầy đủ phục vụ Map Workspace: **`GET /api/orchards/{orchardId}/zones/all`** (`Orchards_GetAllZones`):
  - **Chức năng & Hợp đồng Phản hồi (`200 OK` — `ZoneMapListDto`)**:
    - Trả về `ZoneMapListDto` có duy nhất trường `items: ZoneDto[]` chứa toàn bộ phân khu của vườn thuộc chủ sở hữu hiện hành, sắp xếp xác định tại SQL Server theo `ZoneCode` tăng dần rồi `Id` tăng dần.
    - Mỗi phần tử `ZoneDto` giữ nguyên `id`, `orchardId`, `zoneCode`, `zoneName`, `zonePolygon` (bảo toàn vòng ngoài, mọi vòng lỗ khoét nội bộ `interior rings`, điểm đóng vòng `closure points`, giá trị `double` gốc và thứ tự `[longitude, latitude]`) và `rowVersion` base64 riêng của từng phân khu.
    - Khi vườn thuộc chủ sở hữu nhưng chưa có phân khu nào (kể cả khi vườn chưa cấu hình `Boundary`), trả `200 OK` với `{"items":[]}`.
    - Các endpoint hiện hữu `GET /api/orchards/{orchardId}/zones` (phân trang mặc định `pageNumber = 1`, `pageSize = 10`), `GET /api/orchards/{orchardId}/zones/{zoneId}` và `GET /api/orchardmap` giữ nguyên hoàn toàn hợp đồng và hành vi.
  - **Giới hạn phòng vệ tài nguyên độc lập & Mã lỗi**:
    - Áp dụng 3 giới hạn phòng vệ độc lập, bao gồm cả giá trị biên (`<=` hợp lệ, `>` trả **`409 Conflict`** với `ProblemDetails.errorCode = "Zone.MapReadLimitExceeded"`):
      1. Tổng số phân khu trong vườn: tối đa **`250`** (`COUNT_BIG`).
      2. Tổng số cặp tọa độ đa giác (`STNumPoints()` cộng trên kiểu 64-bit `bigint`, gồm vòng ngoài, mọi lỗ khoét nội bộ và điểm đóng vòng): tối đa **`20.000`** điểm.
      3. Độ dài biểu diễn JSON UTF-8 của toàn bộ phản hồi `ZoneMapListDto` theo `JsonOptions` hiệu dụng của MVC: tối đa **`1.572.864` byte (`1,5 MiB`)**.
    - Các mã phản hồi khai báo trên `Orchards_GetAllZones`: `200 OK` (`ZoneMapListDto`), `400 Bad Request` (`Zone.OrchardId.Required` khi `orchardId` là `Guid.Empty`), `401 Unauthorized`, `403 Forbidden`, `404 Not Found` (`MemberOrchard.NotFound` khi vườn không tồn tại hoặc không thuộc `OrchardOwner` hiện hành; chuỗi không khớp route `{orchardId:guid}` trả `404` chuẩn của framework), `409 Conflict` (`Zone.MapReadLimitExceeded`).

### 2026-11-05 — Tích hợp FE-07 với UC-035/UC-036 (PR #25)

- Snapshot hợp nhất có **63 operations**, giữ nguyên 11 operations FE-07 và các operations luống/vị trí cây từ `develop`. OpenAPI được regenerate từ controllers hợp nhất; contract/error mapping được kiểm cả hai chiều.
- **Publication:** có hiệu lực khi PR #25 được merge vào `develop`; lấy `src/Api/openapi.json` và changelog tại cùng commit bất biến do Navigator bàn giao. Đây là công bố contract, **không** xác nhận deployment/runtime hoặc FE E2E.
- **Dependency FE-07 chưa có:** endpoint liệt kê đầy đủ lịch sử vụ mùa theo Zone cho picker UC-085. Endpoint compare nhận 2–20 season IDs nhưng không cung cấp danh sách lựa chọn; không coi dashboard giới hạn/phân trang là danh sách lịch sử đầy đủ.

### 2026-11-05 — FE-07: Monitoring & Reporting (UC-083–UC-087)

- ➕ **ADDED** 11 API endpoints cho giám sát và báo cáo tác nghiệp:
  | Nhóm nghiệp vụ | Endpoint | Phương thức | Quyền |
  | --- | --- | --- | --- |
  | UC-083 Bảng tác nghiệp vườn | `/api/dashboards/orchard-operational` | GET | Authenticated (Orchard Owner) |
  | UC-083 Chỉ số phân trang vườn | `/api/dashboards/orchard-operational/indicators/{indicator}` | GET | Authenticated (Orchard Owner) |
  | UC-084 Bảng điều phối HTX | `/api/dashboards/cooperative-coordination` | GET | `CooperativeRepresentative` |
  | UC-084 Chỉ số phân trang HTX | `/api/dashboards/cooperative-coordination/indicators/{indicator}` | GET | `CooperativeRepresentative` |
  | UC-083/084 Chi tiết bản ghi an toàn | `/api/dashboards/records/{recordType}/{recordId}` | GET | Authenticated (theo quyền sở hữu) |
  | UC-085 So sánh vụ mùa cùng Zone | `/api/zones/{zoneId}/crop-seasons/compare` | GET | Authenticated (Owner của Zone) |
  | UC-086 Danh sách thông báo | `/api/notifications` | GET | Authenticated |
  | UC-086 Mở thông báo an toàn | `/api/notifications/{id}/open` | POST | Authenticated (Owner của thông báo) |
  | UC-087 Xem trước tóm tắt sản lượng | `/api/crop-seasons/{cropSeasonId}/production-summary/preview` | GET | Authenticated (Owner của vụ) |
  | UC-087 Công bố tóm tắt sản lượng | `/api/crop-seasons/{cropSeasonId}/production-summary/publish` | POST | Authenticated (Owner của vụ) |
  | UC-087 Xem tóm tắt sản lượng đã công bố | `/api/crop-seasons/{cropSeasonId}/production-summary` | GET | Authenticated (Owner hoặc HTX) |

- **Bảo mật & Quyền riêng tư:**
  - Danh tính người dùng luôn lấy từ JWT qua `ICurrentUser.Id`.
  - Nghiệp vụ vườn (UC-083, UC-085, UC-087 preview/publish) kiểm tra quyền sở hữu `MemberOrchard.OwnerId == currentUser.Id`; không thuộc sở hữu trả 404 để tránh lộ thông tin tài nguyên.
  - HTX chỉ thấy tóm tắt sản lượng đã được công bố tự nguyện; không thấy doanh thu, chi phí, hoặc bản ghi tác nghiệp nội bộ của vườn thành viên.
  - Mở thông báo (UC-086): Target không thuộc quyền hoặc không tồn tại đều trả trạng thái đồng nhất `Unavailable`, không rò rỉ oracle tồn tại.
- ➕ **ADDED — Mã lỗi mới:**
  - `Notification.NotFound`
  - `Dashboard.NotFound`, `Dashboard.OrchardNotFound`
  - `SeasonProductionSummary.NotFound`, `SeasonProductionSummary.NoHarvestRecords`, `SeasonProductionSummary.AlreadyPublished`
  - Validation codes: `Notification.Id.Required`, `Dashboard.Indicator.Invalid`, `Dashboard.RecordType.Invalid`, `Dashboard.RecordIdRequired`, `CropSeason.ZoneId.Required`, `CropSeason.SeasonIds.Required`, `CropSeason.SeasonIds.MinimumSeasonsRequired`, `CropSeason.SeasonIds.MaximumSeasonsExceeded`, `CropSeason.SeasonIds.DuplicateSeasonsNotAllowed`, `SeasonProductionSummary.CropSeasonId.Required`.

### 2026-11-05 — UC-036: Cấu hình Vị trí Cây trồng trong Luống (Plant Position Configuration)

> **TRẠNG THÁI CÔNG BỐ (PUBLICATION STATUS):** Snapshot hợp đồng UC-036 đã chốt ở source commit bất biến dưới đây. **Có hiệu lực công bố khi feature PR chứa source commit và metadata này được merge vào `develop`**; trước merge chưa coi là contract đã tích hợp. Không chứng nhận deployment hoặc FE sync/E2E.
> Nhánh `feat/uc036-plant-position-configuration`, Issue [#24](https://github.com/hhh10234/hqscare-server/issues/24), nền `develop` commit `a4b63d355d5830ab1c7c74ea3447fe360424b73f`.
> **Source Commit:** [`ea611d373639eb7e3f4cefa9e78c1004ce966e4a`](https://github.com/hhh10234/hqscare-server/commit/ea611d373639eb7e3f4cefa9e78c1004ce966e4a).
> **Schema (`src/Api/openapi.json`):** 808.919 raw bytes, SHA-256 `7df69598f07b92c18e436a2ff546d9fc0885d1800890371083584891b736948f`; [schema bất biến](https://github.com/hhh10234/hqscare-server/blob/ea611d373639eb7e3f4cefa9e78c1004ce966e4a/src/Api/openapi.json), [raw schema](https://raw.githubusercontent.com/hhh10234/hqscare-server/ea611d373639eb7e3f4cefa9e78c1004ce966e4a/src/Api/openapi.json).
> **Snapshot OpenAPI Hợp nhất:** **52 operations**, **31 operations có request body**, thêm 4 operations UC-036 so với nền UC-035. Không đổi/xoá operation hoặc schema component hiện hữu khi so sánh nội dung JSON với base `a4b63d3`; consumer cũ không bắt buộc chuyển sang routes UC-036. Các giới hạn và no-reduction bên dưới áp dụng cho operations mới, không đổi UC-035/Zone.
> **Kiểm chứng:** Hai lượt regression đầy đủ độc lập, mỗi lượt **2.087 tests PASS** (236 Architecture, 483 Domain, 661 Application, 707 API). Coverage unique source lines của 10 file Application logic UC-036: **919/1.017 = 90,36%** theo strict policy. Các delta kiểm thử SQL/cancellation và PATCH lookup sau đó có build/targeted verification; lượt cuối **13 unit + 28 integration PASS**, build độc lập Navigator **0 warning/error**. Không gọi các targeted runs là full regression mới; không suy coverage sang layer ngoài scope đo.

- ➕ **ADDED** Bổ sung 4 endpoints mới cho Cấu hình Vị trí Cây trồng (`PlantPosition`) trong Luống (`PlantingRow`) theo Feature SPEC UC-036, ADR-020 (NetTopologySuite Point SRID 4326), ADR-014, ADR-016, ADR-017, ADR-018:
  - **`POST /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/preview`** (`PlantPositions_PreviewPositions`):
    - **Chức năng**: Đọc snapshot nhất quán (read-only snapshot) của phân khu, luống và các vị trí hiện hữu, tính toán toạ độ ứng viên và sinh token bảo vệ đồng thời `layoutSnapshotToken` (Base64Url SHA-256 43 ký tự) mà không tạo đột biến dữ liệu.
    - **Phân quyền & Bảo mật**: Yêu cầu xác thực vai trò `OrchardOwner` sở hữu vườn. Trả `404 Not Found` nếu không tìm thấy vườn/phân khu/luống hoặc không thuộc sở hữu của chủ vườn.
    - **Quy tắc nghiệp vụ**: Hỗ trợ 2 chế độ: `Generate` (tái sinh toàn bộ $N$ vị trí) và `Append` (bổ sung $K$ vị trí sau điểm neo cuối). Kiểm tra tính bao hàm phân khu (`zonePolygon.Covers(point)`), ngân sách tài nguyên kỹ thuật (tham số `count` là bắt buộc với tối đa 500 vị trí / request, giới hạn tách biệt 2.000 vị trí hiện hữu / tổng output tối đa, 200 đỉnh luống, 500 đỉnh phân khu).
    - **Phản hồi**: `200 OK` (`PlantPositionPreviewResponse`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict`, `415 Unsupported Media Type`.
  - **`POST /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions`** (`PlantPositions_ConfigurePositions`):
    - **Chức năng**: Thực thi cấu hình bố cục vị trí cây trồng trên luống kèm mã tiêu hoá `layoutSnapshotToken`.
    - **Điều phối đồng thời & Toàn vẹn**: Tham gia `SpatialTransactionBehaviour` và advisory lock SQL Server `Orchard_Spatial_{orchardId:N}`. Tái kiểm tra tính tươi mới của cấu hình so với token (`PlantPosition.LayoutStale` 409).
    - **Xử lý No-op & Đột biến**:
      * Nếu toạ độ tính toán trùng khớp tuyệt đối với toạ độ hiện hữu (Exact Equality No-op): trả về `200 OK` với `actionTaken = "Unchanged"` và 0 bản ghi audit `ChangeHistory`.
      * Nếu có đột biến (tạo mới hoặc cập nhật tại chỗ toạ độ): trả về `201 Created` với `actionTaken = "Created"` hoặc `"Updated"` và ghi nhận `ChangeHistory` tương ứng.
    - **Phản hồi**: `200 OK` / `201 Created` (`ConfigurePlantPositionsResponse`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict`, `415 Unsupported Media Type`.
  - **`PATCH /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/{positionId}`** (`PlantPositions_CorrectPositionCoordinates`):
    - **Chức năng**: Hiệu chỉnh thủ công toạ độ của một vị trí cây trồng đơn lẻ.
    - **Điều phối đồng thời**: Kiểm soát đồng thời lạc quan qua `RowVersion` của chính vị trí (`PlantPosition.ConcurrencyConflict` 409).
    - **Quy tắc nghiệp vụ**: Toạ độ mới phải nằm trong ranh giới đa giác phân khu sở tại (`PlantPosition.NotWithinZonePolygon` 400). Nếu toạ độ hiệu chỉnh trùng khớp tuyệt đối toạ độ hiện hữu (Exact Coordinate Equality No-op), trả về `200 OK` và không ghi nhận audit. Nếu toạ độ thay đổi, cập nhật toạ độ và ghi nhận `ChangeHistory` (`Action = "Update"`).
    - **Phản hồi**: `200 OK` (`PlantPositionResponse`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict`, `415 Unsupported Media Type`.
  - **`GET /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions`** (`PlantPositions_GetPositions`):
    - **Chức năng**: Truy vấn danh sách toàn bộ vị trí cây trồng thuộc luống sắp xếp ổn định theo `PositionCode` tăng dần.
    - **Phân quyền & Bảo mật**: Yêu cầu xác thực vai trò `OrchardOwner`. Trả `404 Not Found` nếu không thuộc sở hữu của chủ vườn.
    - **Phản hồi**: `200 OK` (`PlantPositionListResponse`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict`.
  - **Danh mục mã lỗi và ánh xạ (Error Catalog & Mapping)**:
    - **Domain Error Codes (ProblemDetails `errorCode`)**:
      * `PlantPosition.NotFound` (404)
      * `PlantPosition.NotWithinZonePolygon` (400)
      * `PlantPosition.LayoutStale` (409)
      * `PlantPosition.CannotRegenerateWithPlants` (409)
      * `PlantPosition.ReductionNotSupported` (409)
      * `PlantPosition.RowLengthExhausted` (409)
      * `PlantPosition.ConcurrencyConflict` (409)
      * `PlantPosition.ResourceBudgetExceeded` (409)
      * `MemberOrchard.NotFound` (404)
      * `MemberOrchard.OrchardInactive` (409)
      * `Zone.NotFound` (404)
      * `PlantingRow.NotFound` (404)
    - **Application Validation Codes (`validationErrors[].code`)**:
      * `PlantPosition.OrchardId.Required`
      * `PlantPosition.ZoneId.Required`
      * `PlantPosition.RowId.Required`
      * `PlantPosition.PositionId.Required`
      * `PlantPosition.Mode.Required`
      * `PlantPosition.Mode.Invalid`
      * `PlantPosition.Mode.AppendRequiresExistingPositions`
      * `PlantPosition.Count.OutOfRange`
      * `PlantPosition.LayoutSnapshotToken.Required`
      * `PlantPosition.LayoutSnapshotToken.InvalidFormat`
      * `PlantPosition.Coordinates.Required`
      * `PlantPosition.Coordinates.InvalidLongitude`
      * `PlantPosition.Coordinates.InvalidLatitude`
      * `PlantPosition.RowVersion.Required`
      * `PlantPosition.RowVersion.InvalidFormat`

### 2026-11-05 — UC-035: Quản lý Luống cây trong Phân khu Vườn (Planting Rows Management) [CHƯA PHÁT HÀNH / UNPUBLISHED CANDIDATE]

> **TRẠNG THÁI CÔNG BỐ (PUBLICATION STATUS):** **Chưa phát hành / Chưa công bố (UNPUBLISHED CANDIDATE)**. Mục này mô tả hợp đồng API của UC-035 dựa trên mã nguồn controller, DTO, OpenAPI và catalog mã lỗi đã được nghiệm thu kỹ thuật.
> Hợp đồng này nằm trên nhánh feature `feat/uc035-planting-row-integration` (Issue [#19](https://github.com/hhh10234/hqscare-server/issues/19)), xây dựng trên nền `develop` commit `37610c2a56152111644c20a179e3b38ddae725c1`. Hợp đồng **có hiệu lực công bố chính thức khi feature PR chứa source commit được merge vào `develop`**; hiện tại nhánh tính năng **chưa merge** vào `develop`.
> **Source Commit:** [`0da1eb85cfbeaa03abce6ade1634586ddf7982e1`](https://github.com/hhh10234/hqscare-server/commit/0da1eb85cfbeaa03abce6ade1634586ddf7982e1)
> **Schema Hợp đồng (`src/Api/openapi.json`):** Kích thước 730.131 bytes, raw SHA-256 `2d1c338ba67535620a3500d1033a242517a93843e953d2312a90655212ae3b1a`, blob bất biến tại [`openapi.json` at 0da1eb8](https://github.com/hhh10234/hqscare-server/blob/0da1eb85cfbeaa03abce6ade1634586ddf7982e1/src/Api/openapi.json).
> **Snapshot OpenAPI Hợp nhất:** Cây hợp nhất gồm **48 operations** (28 operations có request body). Snapshot kế tiếp này bao gồm cả 20 operations danh mục và vườn thành viên từ PR #4 (UC-010/011/012/013) đã được tích hợp trên `develop` nhưng chưa công bố snapshot trước đó, cùng 5 operations mới của UC-035 (không quy đổi/claim UC-035 chỉ có 5 operations so với snapshot cũ 23 operations).
> **Kết quả Kiểm chứng Kỹ thuật:** Đạt **1.968 / 1.968 tests PASS** toàn bộ solution hai lượt liên tiếp độc lập (thỏa mãn `.rules/nunit.md:124`), trong đó tập hợp con 21 integration tests của UC-035 nằm trong 679 tests tích hợp của solution (không cộng trùng). Thông báo này không chứng nhận API đang deploy trên môi trường máy chủ sản xuất.

- ➕ **ADDED** Bổ sung 5 endpoints mới cho Quản lý Luống cây (`PlantingRow`) trong Phân khu (`Zone`) theo Feature SPEC UC-035 APPROVED, ADR-020 (NetTopologySuite LineString SRID 4326), ADR-014, ADR-016, ADR-017, ADR-018:
  - **`GET /api/orchards/{orchardId}/zones/{zoneId}/rows`** (`PlantingRows_GetRows`):
    - **Chức năng**: Lấy danh sách các luống cây thuộc phân khu vườn có hỗ trợ phân trang (`pageNumber`, `pageSize`). Sắp xếp ổn định theo `RowCode` tăng dần rồi `Id`.
    - **Phân quyền & Bảo mật**: Yêu cầu xác thực vai trò `OrchardOwner`. Áp dụng kiểm tra quyền sở hữu vườn (`MemberOrchard.OwnerId == currentUser.Id`); nếu vườn không thuộc sở hữu hoặc phân khu không tồn tại / không thuộc vườn, trả về `404 Not Found` (không làm lộ tài nguyên).
    - **Phản hồi**: `200 OK` (`PaginatedList<PlantingRowDto>`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`.
  - **`POST /api/orchards/{orchardId}/zones/{zoneId}/rows`** (`PlantingRows_CreateRow`):
    - **Chức năng**: Tạo mới một luống cây trong phân khu.
    - **Quy tắc nghiệp vụ & Bất biến không gian**:
      * Mã luống `RowCode` được chuẩn hóa tự động (`Trim().ToUpperInvariant()`) và phải là duy nhất trong cùng phân khu (`PlantingRow.RowCodeAlreadyExists` 409).
      * Hình học đường luống `RowLineGeometry`: Bắt buộc là GeoJSON `LineString` hợp lệ theo RFC 7946 (SRID 4326 WGS84), có tối thiểu 2 điểm tọa độ (`PlantingRow.InsufficientPoints` 400), không rỗng/không tự cắt bất hợp lệ (`PlantingRow.InvalidGeometry` 400).
      * Ràng buộc hình học phân cấp: Đường luống phải nằm trọn vẹn bên trong đa giác của phân khu cha (`Zone.ZonePolygon.Covers(rowLine)` per GBR-35, UC-035 step 4; vi phạm trả `PlantingRow.NotWithinZonePolygon` 400).
      * Điều phối đồng thời không gian: Tham gia pipeline `SpatialTransactionBehaviour` và advisory lock SQL Server `Orchard_Spatial_{orchardId:N}` để ngăn chặn xung đột topology đồng thời giữa co hẹp phân khu và tạo luống (phantom containment).
    - **Phản hồi**: `201 Created` (`PlantingRowDto`, kèm header `Location: /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict`, `415 Unsupported Media Type`.
  - **`GET /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}`** (`PlantingRows_GetRow`):
    - **Chức năng**: Lấy thông tin chi tiết một luống cây theo ID.
    - **Phân quyền & Bảo mật**: Yêu cầu vai trò `OrchardOwner` sở hữu vườn. Trả `404 Not Found` nếu không tìm thấy hoặc tài nguyên không thuộc vườn của chủ vườn.
    - **Phản hồi**: `200 OK` (`PlantingRowDto`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`.
  - **`PUT /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}`** (`PlantingRows_UpdateRow`):
    - **Chức năng**: Cập nhật tên và hình học đường luống cây. Mã luống `RowCode` là bất biến (không cho phép sửa qua PUT).
    - **Quy tắc nghiệp vụ & Bất biến không gian**:
      * Concurrency Token: Yêu cầu bắt buộc `RowVersion` trong request body để kiểm soát xung đột đồng thời lạc quan mức hàng đơn lẻ (`Common.ConcurrencyConflict` 409).
      * Toàn vẹn không gian: Đường luống mới phải tiếp tục nằm trọn vẹn trong phân khu cha (`PlantingRow.NotWithinZonePolygon` 400).
      * Bảo toàn vị trí gốc cây (`PlantPositions`) hiện hữu: Giữ nguyên ID, tọa độ và quan hệ luống (Row membership) của mọi gốc cây hiện có; tuyệt đối không tự ý di chuyển hay tái tạo positions (GBR-39, UC-035 alt flow 1.1).
      * Đánh giá khoảng cách trắc địa (`FarPositions`): Sử dụng thuật toán đo trắc địa elipsoid WGS84 (Karney / GeographicLib.NET) kết hợp solver branch-and-bound để tính khoảng cách ngắn nhất từ từng vị trí gốc cây tới đường luống mới.
      * Ngưỡng cảnh báo: Xác định nghiêm ngặt `distance > 2.0m` (`threshold = 2.0m`), đúng 2.0m không coi là xa (`distance <= 2.0m`).
      * Làm tròn hiển thị: Giá trị khoảng cách `distanceMeters` trong kết quả được làm tròn 4 chữ số thập phân (`MidpointRounding.AwayFromZero`).
      * Giới hạn tính toán & Timeout: Được bảo vệ bởi ngân sách tính toán nội bộ (ngân sách tài nguyên tối đa 60.000 primitive calls, 25.000 iterations; timebox 10.0 giây cooperative, không cam kết SLA phản hồi / không hard preemption). Nếu vượt quá ngân sách tài nguyên hoặc quá thời gian xử lý, server trả về `500 Internal Server Error` với mã lỗi Domain `PlantingRow.DistanceCalculationFailed`.
    - **Phản hồi**: `200 OK` (`UpdatePlantingRowResponseDto` chứa thông tin luống kèm cờ `hasFarPositions: boolean` và danh sách `farPositions: FarPlantPositionDto[]`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict`, `415 Unsupported Media Type`, `500 Internal Server Error`.
  - **`DELETE /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}`** (`PlantingRows_DeleteRow`):
    - **Chức năng**: Xóa một luống cây khỏi phân khu.
    - **Concurrency Token**: Truyền token `rowVersion` qua query parameter `?rowVersion={token}` (bắt buộc mã hóa URI).
    - **Ràng buộc bảo vệ xóa (`CanDelete`)**:
      * Chặn xóa nếu luống còn vị trí gốc cây: Trả về `409 Conflict` với mã lỗi `PlantingRow.CannotDeleteWithPositions` (GBR-13, GBR-35, UC-035 alt flow 1.2).
      * Chặn xóa nếu luống có lịch sử vận hành chuyên môn: Trả về `409 Conflict` với mã lỗi `PlantingRow.CannotDeleteWithHistory` nếu có tham chiếu từ `CareTasks`, `Findings`, hoặc `InspectionResults`.
      * Ghi nhận Audit: Luống không còn vị trí cây và không có lịch sử vận hành được phép xóa ngay cả khi đã có bản ghi audit `ChangeHistory` (Create/Update); khi xóa hệ thống chủ động ghi bản ghi Delete audit trong cùng database transaction nguyên tử (ADR-021, Phương án 2 chốt ngày 2026-10-31).
    - **Phản hồi**: `200 OK` (body rỗng), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict`.
  - **Danh mục mã lỗi và ánh xạ (Error Catalog & Mapping)**:
    - **Domain Error Codes (trả trong ProblemDetails `errorCode`)**:
      * `PlantingRow.NotFound` (404)
      * `PlantingRow.InvalidGeometry` (400)
      * `PlantingRow.InvalidSrid` (400)
      * `PlantingRow.InsufficientPoints` (400)
      * `PlantingRow.NotWithinZonePolygon` (400)
      * `PlantingRow.CannotDeleteWithPositions` (409)
      * `PlantingRow.CannotDeleteWithHistory` (409)
      * `PlantingRow.RowCodeAlreadyExists` (409)
      * `PlantingRow.DistanceCalculationFailed` (500)
      * `MemberOrchard.NotFound` (404)
      * `Zone.NotFound` (404)
      * `Common.ConcurrencyConflict` (409)
    - **Application Validation Codes (trả trong `validationErrors[].code` với ProblemDetails `Common.ValidationFailed` 400)**:
      * `PlantingRow.OrchardId.Required`
      * `PlantingRow.ZoneId.Required`
      * `PlantingRow.RowId.Required`
      * `PlantingRow.RowCode.Required`
      * `PlantingRow.RowCode.TooLong`
      * `PlantingRow.RowName.Required`
      * `PlantingRow.RowName.TooLong`
      * `PlantingRow.RowLineGeometry.Required`
      * `PlantingRow.RowLineGeometry.InvalidFormat`
      * `PlantingRow.RowVersion.Required`
      * `PlantingRow.RowVersion.InvalidFormat`

### 2026-11-03 — UC-010/011/012/013: danh mục và vườn thành viên, sửa review PR #4

- ➕ **ADDED** Ghi nhận 20 operations đã triển khai trong PR; đây là contract chưa phát hành, không thay thế snapshot công bố bất biến ngày 2026-10-31. Không đổi tên operationId hiện có.

  | Tài nguyên | Đọc | Tạo | Cập nhật | Trạng thái |
  | --- | --- | --- | --- | --- |
  | Loại quả | `GET /api/fruit-types`, `GET /api/fruit-types/{id}` | `POST /api/fruit-types` | `PUT /api/fruit-types/{id}` | `PUT /api/fruit-types/{id}/status` |
  | Đơn vị | `GET /api/units`, `GET /api/units/{id}` | `POST /api/units` | `PUT /api/units/{id}` | `PUT /api/units/{id}/status` |
  | Giống cây | `GET /api/varieties`, `GET /api/varieties/{id}` | `POST /api/varieties` | `PUT /api/varieties/{id}` | `PUT /api/varieties/{id}/status` |
  | Vườn thành viên | `GET /api/member-orchards`, `GET /api/member-orchards/{id}` | `POST /api/member-orchards-register` | `PUT /api/member-orchards/{id}` | `PUT /api/member-orchards/{id}/status` |

- **Quyền:** nhóm danh mục đọc dành cho các vai trò được controller cho phép; ghi dành cho `CooperativeRepresentative`. Nhóm `/api/member-orchards` và đăng ký vườn dành cho `CooperativeRepresentative`; actor audit luôn từ JWT. Token thiếu/sai trả 401; thiếu quyền trả 403.
- **Request/response:** tên JSON camelCase, status là chuỗi, `rowVersion` là base64. Đọc trả 200; danh sách dùng `items` + `metadata`. Tạo danh mục trả 201 + `Location` và `{ id }`; đăng ký vườn trả 201 + `Location` và `{ id, orchardCode, orchardName, address, approximateArea, contactInformation, status }`. Cập nhật thông tin/trạng thái trả 200 body rỗng.
  - `FruitTypeDto` và `UnitDto`: `{ id, code, name, description, status, rowVersion }`.
  - `VarietyDto`: `{ id, fruitTypeId, fruitTypeName, code, name, description, status, rowVersion }`.
  - `MemberOrchardDetailDto`: `{ id, orchardCode, orchardName, address, approximateArea, contactInformation, status, rowVersion }`.
  - Tạo danh mục nhận `code`, `name`, `description`; tạo giống thêm `fruitTypeId`. Mã được trim/uppercase; tên được trim. Cập nhật danh mục nhận `name`, `description`, `rowVersion`; cập nhật trạng thái nhận `isActive`, `rowVersion`.
  - Đăng ký vườn nhận `orchardCode`, `orchardName`, `address`, `approximateArea`, `contactInformation`; vườn mới Active, chưa gán chủ và chưa có ranh giới. Cập nhật hành chính nhận `orchardName`, `address`, `approximateArea`, `contactInformation`, `rowVersion`. Đổi trạng thái nhận `isActive`, `rowVersion`, `reason`; ngưng vườn phải có lý do.
  - Phân trang, bộ lọc và giới hạn trường lấy từ schema từng query trong `src/Api/openapi.json`. Lỗi trả ProblemDetails; 400 cho input/validation, 404 khi tài nguyên không có, 409 cho duplicate/concurrency, 415 cho media type không hỗ trợ. Không đổi success codes của contract đã công bố.
- 💥 **BREAKING — sửa từ chối yêu cầu:** `PUT /api/member-orchards/{id}` có property `boundaryPolygon` nay trả **403 `Orchard.BoundaryModificationForbidden`** thay vì bỏ qua property rồi cập nhật hành chính. Áp dụng cả giá trị `null` và tên property khác hoa/thường. Không thay đổi dữ liệu hoặc lịch sử khi bị từ chối; không dùng endpoint này để sửa hình học. Payload sai cú pháp hoặc sai các trường hành chính vẫn chịu model binding/validation 400.
- 🔧 **CHANGED:** đăng ký vườn trả `Location: /api/member-orchards/{id}`; FE có thể GET URI này lấy detail và `rowVersion`. Header `Location` được expose qua CORS.
- 🔧 **CHANGED:** tên FruitType duy nhất ở persistence bằng index `IX_FruitTypes_Name`, bao gồm bản ghi inactive. Cạnh tranh khác code/cùng tên trả 409 `FruitType.NameAlreadyExists`, không commit thêm entity/history. Migration mới chỉ thêm unique index; nếu dữ liệu hiện có trùng tên thì phải xử lý có chủ đích trước khi áp dụng, không tự xoá dữ liệu.
- ➕ **ADDED — mã lỗi:** so với snapshot công bố trong mục 2026-10-31, PR bổ sung các mã sau (metadata/status/location đầy đủ trong `x-error-catalog`):
  - FruitType: `FruitType.Code.Required`, `FruitType.Code.TooLong`, `FruitType.CodeAlreadyExists`, `FruitType.Description.TooLong`, `FruitType.Id.Required`, `FruitType.IsActive.Required`, `FruitType.Name.Required`, `FruitType.Name.TooLong`, `FruitType.NameAlreadyExists`, `FruitType.RowVersion.InvalidFormat`, `FruitType.RowVersion.Required`, `FruitType.Status.InvalidValue`.
  - MemberOrchard: `MemberOrchard.Address.Required`, `MemberOrchard.Address.TooLong`, `MemberOrchard.ApproximateArea.OutOfRange`, `MemberOrchard.CodeAlreadyExists`, `MemberOrchard.ContactInformation.TooLong`, `MemberOrchard.Id.Required`, `MemberOrchard.IsActive.Required`, `MemberOrchard.OrchardCode.Required`, `MemberOrchard.OrchardCode.TooLong`, `MemberOrchard.OrchardName.Required`, `MemberOrchard.OrchardName.TooLong`, `MemberOrchard.Reason.Required`, `MemberOrchard.Reason.TooLong`, `MemberOrchard.Status.InvalidValue`.
  - Orchard: `Orchard.BoundaryModificationForbidden`.
  - Unit: `Unit.Code.Required`, `Unit.Code.TooLong`, `Unit.CodeAlreadyExists`, `Unit.Description.TooLong`, `Unit.Id.Required`, `Unit.IsActive.Required`, `Unit.Name.Required`, `Unit.Name.TooLong`, `Unit.NameAlreadyExists`, `Unit.RowVersion.InvalidFormat`, `Unit.RowVersion.Required`, `Unit.Status.InvalidValue`.
  - Variety: `Variety.Code.Required`, `Variety.Code.TooLong`, `Variety.CodeAlreadyExists`, `Variety.Description.TooLong`, `Variety.FruitTypeId.Required`, `Variety.Id.Required`, `Variety.IsActive.Required`, `Variety.Name.Required`, `Variety.Name.TooLong`, `Variety.NameAlreadyExists`, `Variety.RowVersion.InvalidFormat`, `Variety.RowVersion.Required`, `Variety.Status.InvalidValue`.
- **FE:** sau khi thay đổi được merge và chọn đúng revision contract, chạy `npm run api:sync`; bổ sung xử lý mã 403 mới và không gửi `boundaryPolygon` trong luồng cập nhật hành chính. Mục này không tuyên bố deployment hoặc E2E đã đạt.

### 2026-11-02 — UC-043 View Plant Details and History: chi tiết và lịch sử cây

> Hai endpoint này **chưa có trên `develop`** (đang ở nhánh `feat/uc40-record-plant-replacement`).

- ➕ **ADDED** Endpoint mới `GET /api/plants/{id}` (operationId `Plants_GetById`; UC-043 theo SPEC `feat-orchard-spatial` §16 sau hợp nhất UC037/042/043):
  - **Chức năng**: Chủ vườn xem thông tin hiện tại của một cây cùng lịch sử trạng thái, lịch sử thay cây tại vị trí và lịch sử chăm sóc,
    khắc phục, kiểm tra, finding nhắm vào cây — trong một request. Chỉ đọc. Header `Location` của `Plants_Replace`
    (`/api/plants/{id}`) nay mở được bằng endpoint này.
  - **Phân quyền**: chỉ role `OrchardOwner`. Cây của vườn khác, cây không tồn tại, hoặc người gọi chưa được gán vườn → **404
    `Plant.NotFound`** (không 403, không lộ sự tồn tại). Vườn `Inactive` vẫn xem được.
  - **Phản hồi `200 OK`** — `PlantDetailDto`:
    ```json
    {
      "id": "uuid",
      "rowVersion": "AAAAAAAAB9E=",
      "location": { "positionId": "uuid", "positionCode": 1, "rowId": "uuid", "rowCode": "ROW-01", "rowName": "…",
                    "zoneId": "uuid", "zoneCode": "ZN-01", "zoneName": "…", "location": { "type": "Point", "coordinates": [106.15, 10.15] } },
      "varietyId": "uuid", "varietyCode": "VR-01", "varietyName": "…",
      "plantingDate": "2025-01-10", "lifecycleStatus": "Dead", "isEnded": true,
      "statusEffectiveDate": "2026-09-01", "statusReason": "…", "notes": null, "replacesPlantId": null,
      "statusHistory": [{ "status": "Dead", "effectiveDate": "2026-09-01", "reason": "…" },
                        { "status": "Active", "effectiveDate": "2025-01-10", "reason": null }],
      "positionHistory": [{ "plantId": "uuid", "varietyId": "uuid", "varietyCode": "VR-02", "varietyName": "…", "plantingDate": "2026-10-01",
                            "lifecycleStatus": "Active", "statusEffectiveDate": "2026-10-01", "statusReason": null, "replacesPlantId": "uuid" }],
      "positionHistoryCount": 2,
      "linkedHistory": {
        "careTasks": [{ "id": "uuid", "taskType": "RoutineCare", "targetScope": "Plant", "status": "Completed", "executionDate": "2026-08-20",
                        "completedAt": "2026-08-20T09:00:00+00:00", "verifiedAt": null, "careType": "Fertilizing", "findingId": null }],
        "careTaskCount": 3,
        "correctiveTasks": [], "correctiveTaskCount": 0,
        "inspections": [{ "id": "uuid", "inspectionDate": "2026-08-15", "result": "AbnormalityFound", "notes": "…" }],
        "inspectionCount": 1,
        "findings": [{ "id": "uuid", "recordedDate": "2026-08-15", "status": "Resolved", "description": "…", "resolvedDate": "2026-08-30",
                       "inspectionResultId": "uuid" }],
        "findingCount": 1,
        "harvestHistoryAvailable": false
      }
    }
    ```
    - `rowVersion`: base64 của SQL Server `rowversion` 8 byte. PR20 chỉ bổ sung đường đọc; chưa thay request của `Plants_ChangeStatus`/`Plants_Replace` và chưa hoàn tất write concurrency. Khi tích hợp UC-038, UC-039 phải nhận token 8 byte bắt buộc; UC-040 áp dụng ma trận `currentPlantId`/token có điều kiện của SPEC §16.8, không có null-token bypass. FE giữ nguyên token đã đọc.
    - Dependency UC-038: dùng duy nhất full GET detail 17 trường này làm nguồn đọc/version, lấy vị trí qua `location.positionId`; không thêm GET snapshot trùng route. PUT UC-038 có thể giữ snapshot 10 trường và deferred committed version theo quyết định đã duyệt; compatibility/FE sync phải được kiểm ở task UC-038, không được suy là đã đạt từ PR20.
    - `isEnded` = `lifecycleStatus` khác `Active` (UC-043 alt 2.1: cây đã kết thúc vẫn xem được, kèm trạng thái/ngày/lý do kết thúc).
    - `statusHistory`: dựng từ chính bản ghi cây — `Active` tại ngày trồng, và trạng thái kết thúc tại `statusEffectiveDate` nếu có. **Mới nhất
      trước.** Luôn có ít nhất một phần tử.
    - `positionHistory`: mọi cây từng ở vị trí (kể cả cây đang xem), **mới nhất trước** — cây `Active` đầu tiên, rồi theo ngày kết thúc, ngày
      trồng. `replacesPlantId` của từng cây cho phép vẽ chuỗi thay cây.
    - `linkedHistory`: chỉ bản ghi **nhắm thẳng vào cây** — task có `targetPlantId` hoặc chọn cây trong `SpecificPlants`, lần kiểm tra
      phạm vi `Plant`, finding phạm vi `Plant`. Bản ghi cấp Row/Zone và bản ghi của cây trước ở cùng vị trí **không** có. Mọi trạng thái (kể cả
      `Cancelled`, `Verified`, `Resolved`). Mới nhất trước (theo `executionDate` / `inspectionDate` / `recordedDate`).
    - **Giới hạn**: mỗi danh sách (`positionHistory`, `careTasks`, `correctiveTasks`, `inspections`, `findings`) tối đa **50** phần tử mới
      nhất; `*Count` là **tổng số** — bị cắt khi `*Count` lớn hơn số phần tử. Không phân trang.
    - `harvestHistoryAvailable` luôn `false`: bản ghi thu hoạch chỉ gắn Zone + mùa vụ, không tách được theo cây. FE hiện "chưa hỗ trợ
      lịch sử thu hoạch theo cây".
    - **Chưa có lịch sử** (UC-043 alt 4): `200`, các danh sách `linkedHistory` rỗng, `*Count` = 0 — FE hiện "chưa có lịch sử".
  - **Lỗi** (ProblemDetails): `400` `Common.ValidationFailed` + `validationErrors[].code` `Plant.Id.Required` (id rỗng
    `00000000-…`); `401` `Auth.Unauthorized`; `403` `Auth.Forbidden` (không phải `OrchardOwner`); `404` `Plant.NotFound`. id không phải uuid
    → `404` `Common.EndpointNotFound` (ràng buộc route).
- ➕ **ADDED** Endpoint mới `GET /api/plants/positions/{positionId}/history` (operationId `Plants_GetPositionHistory`):
  - **Chức năng**: lịch sử thay cây của một vị trí — dùng khi vị trí **không còn cây `Active`** (bản đồ `GET /api/orchardmap` trả
    `currentPlant: null`), nên FE không có id cây để gọi `Plants_GetById`.
  - **Phản hồi `200 OK`** — `PlantPositionHistoryDto` `{ "location": { …như trên… }, "plants": [ …như positionHistory… ], "plantCount": 1 }`;
    cùng thứ tự và giới hạn 50 như `positionHistory`. Vị trí chưa từng có cây → `200`, `plants: []`, `plantCount: 0`.
  - **Phân quyền / lỗi**: như trên; vị trí của vườn khác hoặc không tồn tại → `404` `PlantPosition.NotFound`; id rỗng → `400`
    `Plant.PlantPositionId.Required`.
- **Không có mã lỗi mới** (catalog giữ 377 mã); số operations tăng từ 24 lên 26.
- Schema mới: `PlantDetailDto`, `PlantPositionHistoryDto`, `PlantLocationDto`, `PlantStatusHistoryItemDto`, `PlantPositionHistoryItemDto`,
  `PlantLinkedHistoryDto`, `PlantTaskHistoryItemDto`, `PlantInspectionHistoryItemDto`, `PlantFindingHistoryItemDto`; enum mới trong schema
  (chuỗi): `CareTaskType` (`RoutineCare` | `Corrective`), `CareTaskTargetScope` (`Zone` | `Row` | `Plant` | `SpecificPlants`), `CareTaskStatus`
  (`Scheduled` | `InProgress` | `Completed` | `Verified` | `Cancelled`), `InspectionOutcome` (`NoAbnormality` | `AbnormalityFound`), `FindingStatus`
  (`OpenMonitoring` | `UnderTreatment` | `Resolved`).
- FE: chạy `npm run api:sync` sau khi nhánh này được merge.

### 2026-10-31 — UC-042 Search and Locate Orchard Objects: endpoint tìm và định vị đối tượng trong vườn

> Endpoint này **chưa có trên `develop`** (đang ở nhánh `feat/uc40-record-plant-replacement`).

- ➕ **ADDED** Endpoint mới `GET /api/orchardmap/search` (operationId `OrchardMap_Search`; UC-042 theo SPEC `feat-orchard-spatial` §15 sau hợp nhất UC037/042/043):
  - **Chức năng**: Chủ vườn tìm Zone, Luống, Vị trí cây và Cây trong **vườn của mình** theo từ khoá và/hoặc tiêu chí, rồi định vị kết quả trên
    bản đồ. Kết quả mang sẵn hình học GeoJSON nên **không có endpoint "locate" riêng** — FE zoom/tô sáng bằng hình học trong kết quả. Chỉ đọc.
  - **Phân quyền**: chỉ role `OrchardOwner`. Vườn luôn suy ra từ người gọi (JWT). `zoneId`/`rowId`/`varietyId` của vườn khác hoặc không tồn
    tại **không** báo lỗi — chỉ là bộ lọc không khớp gì (200, danh sách rỗng).
  - **Tham số query** (đều tuỳ chọn, nhưng phải có **ít nhất một tiêu chí**: `searchTerm` khác rỗng, hoặc `zoneId`/`rowId`/`varietyId`, hoặc
    `lifecycleStatuses`; tên không phân biệt hoa thường, `openapi.json` ghi dạng PascalCase như `GET /api/orchardmap`):
    - `searchTerm` — tối đa 100 ký tự, được trim. Khớp **chữ của chính đối tượng**: Zone theo mã/tên, Luống theo mã/tên, Vị trí theo số vị
      trí (chỉ khi từ khoá là số nguyên), Cây theo mã/tên giống. Tìm "ROW-01" chỉ ra Luống ROW-01, không ra các vị trí/cây trong luống
      (muốn vậy dùng `rowId`). Không phân biệt hoa thường; tên **không phân biệt dấu** ("buoi" ra "Bưởi Diễn", "duong" ra "Đường"); `%`, `_`
      là ký tự thường.
    - `zoneId`, `rowId`, `varietyId` — uuid.
    - `lifecycleStatuses` — lặp lại: `?lifecycleStatuses=Removed&lifecycleStatuses=Ended`. Giá trị: `Active` | `Dead` | `Removed` | `Ended`.
      Nhãn UI "Removed/Ended" nên gửi cả `Removed` và `Ended`. Bỏ trống = mọi trạng thái (cây đã kết thúc vẫn tìm được).
    - `objectTypes` — lặp lại; `Zone` | `Row` | `Position` | `Plant`. Bỏ trống = cả 4 loại. Không tính là tiêu chí.
  - **Tiêu chí áp dụng theo loại** — tiêu chí không áp dụng cho một loại thì loại đó rỗng:
    | Loại | `searchTerm` | `zoneId` | `rowId` | `varietyId`, `lifecycleStatuses` |
    | --- | --- | --- | --- | --- |
    | Zone | mã, tên | ✅ | ❌ | ❌ |
    | Row | mã, tên | ✅ | ✅ | ❌ |
    | Position | số vị trí | ✅ | ✅ | ❌ |
    | Plant | mã, tên giống | ✅ | ✅ | ✅ |
  - **Phản hồi `200 OK`** — `MapSearchResultDto`:
    ```json
    {
      "hasBoundary": true,
      "zones": [{ "id": "uuid", "zoneCode": "ZN-01", "zoneName": "…", "polygon": { "type": "Polygon", "coordinates": [[[…]]] } }],
      "rows": [{ "id": "uuid", "zoneId": "uuid", "zoneCode": "ZN-01", "rowCode": "ROW-01", "rowName": "…",
                 "line": { "type": "LineString", "coordinates": [[106.12, 10.12], [106.28, 10.28]] } }],
      "positions": [{ "id": "uuid", "zoneId": "uuid", "zoneCode": "ZN-01", "rowId": "uuid", "rowCode": "ROW-01", "positionCode": 1,
                      "location": { "type": "Point", "coordinates": [106.15, 10.15] },
                      "currentPlant": { "id": "uuid", "varietyId": "uuid", "varietyName": "…", "lifecycleStatus": "Active", "plantingDate": "2026-09-30" } }],
      "plants": [{ "id": "uuid", "zoneId": "uuid", "zoneCode": "ZN-01", "rowId": "uuid", "rowCode": "ROW-01",
                   "positionId": "uuid", "positionCode": 1, "varietyId": "uuid", "varietyCode": "VR-01", "varietyName": "…",
                   "lifecycleStatus": "Removed", "plantingDate": "2025-01-10", "statusEffectiveDate": "2026-09-01",
                   "location": { "type": "Point", "coordinates": [106.15, 10.15] } }],
      "truncatedTypes": []
    }
    ```
    - Hình học: GeoJSON geometry `[kinh độ, vĩ độ]`, cùng kiểu với `GET /api/orchardmap`. Cây (kể cả đã kết thúc) định vị tại điểm của vị
      trí của nó; một vị trí có thể có nhiều cây (lịch sử thay cây) — cây `Active` đứng trước.
    - **Giới hạn**: mỗi loại tối đa **200** kết quả, sắp ổn định theo mã (Zone → Luống → số vị trí). Vượt → loại đó có trong
      `truncatedTypes`; FE nên đề nghị thu hẹp tiêu chí. Không phân trang, không trả tổng số.
    - **Không có kết quả**: `200` với 4 danh sách rỗng (không phải 404) — FE hiện MSG-43 và giữ nguyên tiêu chí.
    - **Vườn chưa có ranh giới**: `200`, `hasBoundary: false`, danh sách rỗng — FE hiện MSG-42 (cấu hình ranh giới trước).
  - **Lỗi** (ProblemDetails):
    - `400 Bad Request` (`errorCode` `Common.ValidationFailed`): không có tiêu chí → `validationErrors[].code` `OrchardMap.SearchTerm.Required`
      (`field` `searchTerm`); từ khoá quá 100 ký tự → `Common.SearchTerm.TooLong`; giá trị số ngoài enum →
      `OrchardMap.LifecycleStatuses.InvalidValue` / `OrchardMap.ObjectTypes.InvalidValue`; tên enum sai (vd. `Diseased`) hoặc uuid sai dạng →
      `Common.InvalidInputType`.
    - `401 Unauthorized`: `Auth.Unauthorized`. `403 Forbidden`: `Auth.Forbidden` (đăng nhập nhưng không phải `OrchardOwner`).
    - `404 Not Found`: `MemberOrchard.NotFoundForOwner` (người gọi chưa được gán vườn).
  - **Bổ sung mã lỗi vào `x-error-catalog`**: Application 3 mã `OrchardMap.SearchTerm.Required`, `OrchardMap.LifecycleStatuses.InvalidValue`,
    `OrchardMap.ObjectTypes.InvalidValue`. Catalog tăng từ 374 lên 377 mã (Application 70 → 73); số operations tăng từ 23 lên 24.
  - Schema mới: `MapSearchResultDto`, `MapSearchZoneDto`, `MapSearchRowDto`, `MapSearchPositionDto`, `MapSearchPlantDto`, enum
    `OrchardObjectType`; dùng lại `MapPlantDto` và các `GeoJson*Dto`.
  - FE: chạy `npm run api:sync` sau khi nhánh này được merge.

### 2026-10-31 — UC-039/UC-040: xác nhận task đang mở bằng phiên bản; `reason` tuỳ chọn (review lần 2 PR #13)

> Hai endpoint dưới **chưa có trên `develop`** (chỉ ở nhánh PR #13). Chỉ FE đã sync `openapi.json` từ nhánh đó bị ảnh hưởng.

- 💥 **BREAKING** `Plants_ChangeStatus` và `Plants_Replace` — **`confirmedOpenTaskIds: uuid[]` bị bỏ**, thay bằng
  **`confirmedOpenTasksVersion: string | null`** (tuỳ chọn, tối đa 64 ký tự):
  - Lý do: danh sách id tối đa 500 phần tử và server không cộng dồn giữa các lần gửi, nên cây có hơn 500 task đang mở không bao giờ
    xác nhận xong.
  - `409 Plant.OpenTasksNotConfirmed` nay có 3 extension:
    - `openTasks`: tối đa 100 task đang mở đầu tiên (sắp theo `executionDate`, rồi `id`), mỗi phần tử
      `{ id, taskType, targetScope, status, executionDate }` như cũ. Nay luôn gồm **mọi** task đang mở (không còn lọc bỏ task đã xác nhận).
    - `openTaskCount`: tổng số task đang mở nhắm vào cây (có thể lớn hơn 100).
    - `openTasksVersion`: phiên bản của **toàn bộ** tập task đang mở — chuỗi 64 ký tự hex HOA. FE coi là chuỗi mờ, không tự tính.
  - FE: nhận 409 → hiện `openTaskCount` và danh sách `openTasks` (thêm "và N task khác" khi `openTaskCount` lớn hơn số phần tử) →
    người dùng xác nhận → gửi lại request với `confirmedOpenTasksVersion` = `openTasksVersion` vừa nhận.
  - Server tính lại phiên bản lúc xử lý. Còn task đang mở mà phiên bản khác (có task được tạo hoặc bị đóng sau lúc cảnh báo) hoặc
    không gửi → lại 409 với dữ liệu mới, không thay đổi gì. Cây không còn task đang mở → `confirmedOpenTasksVersion` bị bỏ qua.
  - Ảnh hưởng client đã sync entry 2026-10-30: `confirmedOpenTaskIds` bị bỏ qua (server không chặn property lạ) → cây còn task đang
    mở thì luôn nhận 409.
  - `400`: mã validation `Plant.ConfirmedOpenTaskIds.TooLong` → **`Plant.ConfirmedOpenTasksVersion.TooLong`** (chuỗi dài hơn 64 ký tự).
- 🔧 **CHANGED** `Plants_Replace` — schema `ReplacePlantRequest`: **`reason` không còn trong `required`** (`openapi.json` nay khớp
  SPEC; server vốn đã nhận body không có `reason`). `required` = `currentPlantId`, `varietyId`, `plantingDate`. Cây cũ còn `Active`
  mà thiếu `reason` vẫn `400 Plant.StatusReasonRequired`.
- `currentPlantId` vẫn `required` (kiểu `uuid | null`): FE **luôn gửi**, `null` khi vị trí không còn cây `Active` (đính chính entry
  2026-10-30 bên dưới).
- **`x-error-catalog`**: Application đổi `Plant.ConfirmedOpenTaskIds.TooLong` → `Plant.ConfirmedOpenTasksVersion.TooLong`. Tổng giữ
  nguyên 354 mã; số operations giữ nguyên 16.

### 2026-10-31 — Công bố hợp đồng API Quản lý Ranh giới và Phân khu Vườn (UC-033 & UC-034) [PUBLISHED CONTRACT]

- **TRẠNG THÁI CÔNG BỐ (PUBLICATION STATUS):** Navigator duyệt công bố snapshot dưới đây ngày 2026-10-31 theo yêu cầu người dùng để FE issue #11 tiếp tục tích hợp. Mục này thay thế thông báo candidate/UNPUBLISHED trước đây; publication có hiệu lực khi bản cập nhật CHANGELOG này được merge vào `develop`.
  - **Nguồn bất biến:** [PR #17](https://github.com/hhh10234/hqscare-server/pull/17) đã merge vào `develop`; commit nguồn `138b3dc573e441aa93b073056373ea0324a0e522`.
  - **OpenAPI:** [src/Api/openapi.json tại commit nguồn](https://github.com/hhh10234/hqscare-server/blob/138b3dc573e441aa93b073056373ea0324a0e522/src/Api/openapi.json); [raw download](https://raw.githubusercontent.com/hhh10234/hqscare-server/138b3dc573e441aa93b073056373ea0324a0e522/src/Api/openapi.json).
  - **Định danh raw bytes:** 434409 bytes; SHA-256 `5AEDF000316E9EC442E9BF1C7CDD741F83B38BBFB8E958B840D24277550BA549`; 23 operations / 17 paths / 374 error codes. Đây là toàn bộ contract tích hợp tại commit nguồn, gồm 7 endpoints UC-033/034 và phần UC-039/040 đã có trên `develop`.
  - **FE `api:sync`:** Sau khi bản cập nhật CHANGELOG này đã merge, gỡ blocker thiếu publication BE của UC-033/034 và dùng đúng snapshot/kiểm SHA-256 ở trên theo quy trình FE. Không dùng working tree, đầu nhánh di động hoặc hash candidate cũ `2BF1…`; không suy thành quyền sửa/Git hoặc bỏ các gate riêng của FE.
  - **Giới hạn:** Công bố contract không chứng nhận API đang deploy đúng commit, dữ liệu/prerequisites orchard registration/owner assignment đã sẵn sàng, FE integration/E2E đã PASS hoặc tự cấp quyền runtime. CI trước merge của PR #17 xanh với build 0 warning/error và 1559 tests passed, 0 failed/0 skipped; đây không phải bằng chứng deploy/E2E.
- ➕ **ADDED** Bổ sung 7 endpoints mới cho Quản lý Ranh giới Vườn (`MemberOrchard`) và Phân khu (`Zone`) theo SPEC `feat-orchard-boundary-zones-api` v1.0.1 APPROVED, ADR-020 (NetTopologySuite geometry SRID 4326), ADR-014, ADR-018:
  - **`GET /api/orchards/{orchardId}/boundary`** (`Orchards_GetBoundary`):
    - **Chức năng**: Lấy thông tin ranh giới địa lý hiện tại của vườn thành viên. Nếu vườn chưa thiết lập ranh giới, trả về `200 OK` với body là object `BoundaryDto` có `orchardId`, `boundary: null`, và `rowVersion: "<base64 token>"` để phục vụ concurrency token cho lần cấu hình đầu tiên (không phải body null).
    - **Phản hồi**: `200 OK` (`BoundaryDto`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`.
  - **`POST /api/orchards/{orchardId}/boundary`** (`Orchards_ConfigureBoundary`):
    - **Chức năng**: Thiết lập lần đầu hoặc hiệu chỉnh ranh giới địa lý vườn theo chuẩn GeoJSON Polygon (SRID 4326). Kiểm tra toàn vẹn không gian: vườn phải ở trạng thái Active (`MemberOrchard.BoundaryRequiresActiveOrchard` 409); ranh giới mới không được loại trừ các phân khu (`Zone`) hiện hữu (`MemberOrchard.ZonesOutsideCorrectedBoundary` 400).
    - **Khoá đồng thời**: Sử dụng `RowVersion` optimistic concurrency và SQL Server advisory lock (`sp_getapplock` `Orchard_Spatial_{orchardId:N}`).
    - **Phản hồi**: `200 OK` (`BoundaryDto`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict`, `415 Unsupported Media Type`.
  - **`GET /api/orchards/{orchardId}/zones`** (`Orchards_GetZones`):
    - **Chức năng**: Lấy danh sách phân khu của vườn hỗ trợ phân trang (`pageNumber`, `pageSize`). Sắp xếp ổn định theo `ZoneCode` rồi `Id`. (Không hỗ trợ `searchTerm`).
    - **Phản hồi**: `200 OK` (`PaginatedList<ZoneDto>`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`.
  - **`POST /api/orchards/{orchardId}/zones`** (`Orchards_CreateZone`):
    - **Chức năng**: Tạo mới phân khu trong vườn. Bắt buộc vườn đã có ranh giới (`Zone.OrchardBoundaryRequired` 409), đa giác phân khu nằm hoàn toàn trong ranh giới vườn (`Zone.NotWithinOrchardBoundary` 400), và không giao cắt chồng lấn với bất kỳ phân khu hiện hữu nào của vườn (`Zone.OverlapsWithExistingZone` 409). Mã phân khu là duy nhất trong phạm vi vườn (`Zone.ZoneCodeAlreadyExists` 409).
    - **Phản hồi**: `201 Created` (`ZoneDto`, `Location: /api/orchards/{orchardId}/zones/{zoneId}`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict`, `415 Unsupported Media Type`.
  - **`GET /api/orchards/{orchardId}/zones/{zoneId}`** (`Orchards_GetZone`):
    - **Chức năng**: Lấy thông tin chi tiết một phân khu theo ID.
    - **Phản hồi**: `200 OK` (`ZoneDto`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`.
  - **`PUT /api/orchards/{orchardId}/zones/{zoneId}`** (`Orchards_UpdateZone`):
    - **Chức năng**: Cập nhật tên và toạ độ phân khu. Bắt buộc vườn đã có ranh giới (`Zone.OrchardBoundaryRequired` 409); đa giác mới nằm trong ranh giới vườn (`Zone.NotWithinOrchardBoundary` 400); không chồng lấn các phân khu khác (`Zone.OverlapsWithExistingZone` 409); và phải tiếp tục chứa trọn vẹn toàn bộ các luống cây hiện hữu của phân khu (`Zone.DoesNotContainAllPlantingRows` 400). Yêu cầu concurrency token `RowVersion` trong request body.
    - **Phản hồi**: `200 OK` (`ZoneDto`), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict`, `415 Unsupported Media Type`.
  - **`DELETE /api/orchards/{orchardId}/zones/{zoneId}`** (`Orchards_DeleteZone`):
    - **Chức năng**: Xoá phân khu. Concurrency token `rowVersion` được truyền qua query parameter `?rowVersion={token}` (bắt buộc URI-encode). Bảo vệ toàn vẹn dữ liệu: chặn xoá nếu phân khu có luống cây (`Zone.CannotDeleteWithRows` 409) hoặc có lịch sử phát sinh qua 9 thực thể Domain FK và `ChangeHistory` (`Zone.CannotDeleteWithHistory` 409).
    - **Phản hồi**: `200 OK` (body rỗng), `400 Bad Request`, `401 Unauthorized`, `403 Forbidden`, `404 Not Found`, `409 Conflict`.
  - **Danh mục mã lỗi và ánh xạ (Error Catalog & Mapping)**:
    - **Domain Error Codes (trả trong ProblemDetails `errorCode`)**:
      * `MemberOrchard.NotFound` (404)
      * `MemberOrchard.BoundaryRequiresActiveOrchard` (409)
      * `MemberOrchard.ZonesOutsideCorrectedBoundary` (400)
      * `Zone.NotFound` (404)
      * `Zone.OrchardBoundaryRequired` (409)
      * `Zone.NotWithinOrchardBoundary` (400)
      * `Zone.OverlapsWithExistingZone` (409)
      * `Zone.ZoneCodeAlreadyExists` (409)
      * `Zone.DoesNotContainAllPlantingRows` (400)
      * `Zone.CannotDeleteWithRows` (409)
      * `Zone.CannotDeleteWithHistory` (409)
      * `Common.ConcurrencyConflict` (409)
    - **Application Validation Codes (trả trong `validationErrors[].code` với ProblemDetails `Common.ValidationFailed` 400)**:
      * `MemberOrchard.OrchardId.Required`
      * `MemberOrchard.Boundary.Required`
      * `MemberOrchard.Boundary.InvalidFormat`
      * `MemberOrchard.RowVersion.Required`
      * `MemberOrchard.RowVersion.InvalidFormat`
      * `Zone.OrchardId.Required`
      * `Zone.ZoneId.Required`
      * `Zone.ZoneCode.Required`
      * `Zone.ZoneCode.TooLong`
      * `Zone.ZoneName.Required`
      * `Zone.ZoneName.TooLong`
      * `Zone.ZonePolygon.Required`
      * `Zone.ZonePolygon.InvalidFormat`
      * `Zone.RowVersion.Required`
      * `Zone.RowVersion.InvalidFormat`
    - **Đồng bộ SPEC:** SPEC v1.0.1 §5.4 đã được Navigator đồng bộ ngày 2026-10-31 theo catalog/validator/OpenAPI: mã validation 3 đoạn dùng `InvalidFormat` và `TooLong`. Không còn discrepancy tên mã validation nêu ở entry candidate cũ; các mã guard Domain 2 đoạn như `Zone.InvalidGeometry` giữ nguyên. Publication này không đổi hoặc rename mã lỗi trong source/artifact.

### 2026-10-30 — UC-041 Explore Orchard Map: endpoint bản đồ vườn

> Endpoint này **chưa có trên `develop`** (đang ở nhánh `feat/uc40-record-plant-replacement`, PR #13).

- ➕ **ADDED** Endpoint mới `GET /api/orchardmap` (operationId `OrchardMap_GetMap`; UC-041 theo SPEC `feat-orchard-spatial` v1.4.0,
  Mục 12):
  - **Chức năng**: Chủ vườn xem bản đồ **vườn của mình** — ranh giới, Zone, Luống, Vị trí cây (kèm cây `Active` hiện tại) — lọc theo
    lớp và vùng quan tâm, cùng chỉ báo vận hành trên từng đối tượng. Chỉ đọc.
  - **Phân quyền**: chỉ role `OrchardOwner`. Không có tham số chọn vườn — vườn luôn suy ra từ người gọi (JWT).
  - **Tham số query** (đều tuỳ chọn; tên không phân biệt hoa thường, `openapi.json` ghi dạng PascalCase):
    - `layers` — lặp lại để chọn nhiều lớp: `?layers=Zones&layers=Positions`. Giá trị: `Boundary` | `Zones` | `Rows` | `Positions`.
      Bỏ trống = cả 4 lớp. Lớp không chọn → `boundary: null` / danh sách rỗng.
    - `minLongitude`, `minLatitude`, `maxLongitude`, `maxLatitude` — khung chữ nhật vùng quan tâm (WGS 84, độ). Có thì phải đủ cả 4,
      kinh độ trong `[-180, 180]`, vĩ độ trong `[-90, 90]`, max > min. Chỉ trả Zone/Luống/Vị trí **giao** với khung; ranh giới luôn
      trả nguyên.
  - **Phản hồi `200 OK`** — `OrchardMapDto`:
    ```json
    {
      "orchardId": "uuid", "orchardCode": "ORC-01", "orchardName": "…", "status": "Active",
      "hasBoundary": true,
      "boundary": { "type": "Polygon", "coordinates": [[[106.0, 10.0], [106.5, 10.0], [106.5, 10.5], [106.0, 10.5], [106.0, 10.0]]] },
      "zones": [{ "id": "uuid", "zoneCode": "ZN-01", "zoneName": "…", "polygon": { "type": "Polygon", "coordinates": [[[…]]] },
                  "careAttentionCount": 0, "unresolvedFindingCount": 1 }],
      "rows": [{ "id": "uuid", "zoneId": "uuid", "rowCode": "ROW-01", "rowName": "…",
                 "line": { "type": "LineString", "coordinates": [[106.12, 10.12], [106.28, 10.28]] },
                 "careAttentionCount": 0, "unresolvedFindingCount": 0 }],
      "positions": [{ "id": "uuid", "rowId": "uuid", "positionCode": 1,
                      "location": { "type": "Point", "coordinates": [106.15, 10.15] },
                      "currentPlant": { "id": "uuid", "varietyId": "uuid", "varietyName": "…", "lifecycleStatus": "Active", "plantingDate": "2026-09-30" },
                      "careAttentionCount": 1, "unresolvedFindingCount": 1 }],
      "truncatedLayers": []
    }
    ```
    - Hình học là **đối tượng GeoJSON geometry** (RFC 7946): `{ type, coordinates }`, mỗi điểm `[kinh độ, vĩ độ]` — đưa thẳng vào
      Leaflet `L.geoJSON` / OpenLayers / MapLibre. **Lưu ý Leaflet `L.latLng` dùng thứ tự ngược `[vĩ độ, kinh độ]`.**
    - `currentPlant`: cây `Active` của vị trí; `null` = vị trí trống (cây đã kết thúc hoặc chưa trồng).
    - **Chỉ báo** (gắn đúng đối tượng mà task/Finding nhắm, **không cộng dồn** lên Zone/Luống cha — FE tự cộng nếu cần):
      `careAttentionCount` = số CareTask `Scheduled`/`InProgress` có ngày thực hiện ≤ hôm nay giờ VN (đến hạn + quá hạn);
      `unresolvedFindingCount` = số Finding chưa `Resolved`. Ở Vị trí, chỉ tính task/Finding nhắm cây `Active` của vị trí (gồm task
      `SpecificPlants`).
    - **Giới hạn mỗi lớp**: tối đa 500 Zone, 2 000 Luống, 5 000 Vị trí, sắp ổn định (mã Zone, mã Luống, số vị trí). Vượt giới hạn → lớp
      đó có tên trong `truncatedLayers` và chỉ trả đúng giới hạn; FE nên yêu cầu thu hẹp vùng (zoom vào). Không phân trang.
    - **Vườn chưa có ranh giới** (alt "No spatial data"): vẫn `200`, `hasBoundary: false`, `boundary: null`, 3 danh sách rỗng — FE hiện
      thông báo cấu hình ranh giới trước (UC-033). `hasBoundary` tách khỏi `boundary` vì `boundary` cũng `null` khi không chọn lớp
      `Boundary`.
  - **Lỗi** (ProblemDetails):
    - `400 Bad Request`: tên lớp sai / số sai kiểu → `errorCode` `Common.ValidationFailed`, `validationErrors[].code`
      `Common.InvalidInputType`; mã validation `OrchardMap.Layers.InvalidValue`, `OrchardMap.{MinLongitude|MinLatitude|MaxLongitude|MaxLatitude}.Required`
      (thiếu một bound khi đã gửi bound khác), `OrchardMap.{…}.OutOfRange` (ngoài khoảng hoặc max ≤ min).
    - `401 Unauthorized`: `Auth.Unauthorized`. `403 Forbidden`: `Auth.Forbidden` (đăng nhập nhưng không phải `OrchardOwner`).
    - `404 Not Found`: `MemberOrchard.NotFoundForOwner` (người gọi chưa được gán vườn).
  - **Bổ sung mã lỗi vào `x-error-catalog`**: Domain `MemberOrchard.NotFoundForOwner` (404); Application 9 mã `OrchardMap.*` ở trên.
    Catalog tăng từ 344 lên 354 mã (Domain 288 → 289, Application 46 → 55); số operations tăng từ 15 lên 16.
  - Schema mới: `OrchardMapDto`, `MapZoneDto`, `MapRowDto`, `MapPositionDto`, `MapPlantDto`, `GeoJsonPolygonDto`,
    `GeoJsonLineStringDto`, `GeoJsonPointDto`, enum `OrchardMapLayer`.

### 2026-10-30 — UC-039/UC-040: chặn yêu cầu dựa trên dữ liệu cũ (review PR #13)

> Hai endpoint dưới **chưa có trên `develop`** (chỉ ở nhánh PR #13). Chỉ FE đã sync `openapi.json` từ nhánh đó bị ảnh hưởng.

> `confirmedOpenTaskIds` của entry này đã được thay bằng `confirmedOpenTasksVersion` — xem entry 2026-10-31.

- 💥 **BREAKING** `POST /api/plants/positions/{positionId}/replacements` (`Plants_Replace`) — thêm trường **`currentPlantId`**:
  - **Request Body** mới: `{ "currentPlantId": "uuid" | null, "varietyId": "uuid", "plantingDate": "yyyy-MM-dd", "reason": "string" | null,
    "confirmedOpenTaskIds": ["uuid"] }`.
  - `currentPlantId` = id cây `Active` người dùng **đang thấy** ở vị trí; luôn gửi, `null` khi người dùng thấy vị trí không còn
    cây `Active`. Server so với cây hiện tại của vị trí:

    | Vị trí hiện có | `currentPlantId` | Kết quả |
    | --- | --- | --- |
    | chưa từng có cây | bất kỳ | `409 Plant.NoPlantToReplace` (như cũ) |
    | cây `Active` X | `X` | thay cây như cũ |
    | cây `Active` X | khác X hoặc `null` | **`409 Plant.CurrentPlantChanged`** |
    | chỉ cây đã kết thúc | `null` | thay cây như cũ (liên kết cây kết thúc gần nhất) |
    | chỉ cây đã kết thúc | có giá trị | **`409 Plant.CurrentPlantChanged`** |

  - **`409 Plant.CurrentPlantChanged`** (mã mới): cây ở vị trí đã đổi so với lúc người dùng xem (tab khác đã thay cây, đã kết thúc cây
    qua `Plants_ChangeStatus`, hoặc vừa trồng cây vào vị trí trống). Không có gì thay đổi. FE tải lại vị trí và hỏi lại người dùng.
    Server không tra `currentPlantId` trong DB, nên id không tồn tại/thuộc vị trí khác cũng nhận mã này (không lộ sự tồn tại).
  - Ảnh hưởng client cũ: không gửi `currentPlantId` → luôn `409 Plant.CurrentPlantChanged` khi vị trí còn cây `Active`.
- 💥 **BREAKING** `Plants_ChangeStatus` và `Plants_Replace` — **`confirmOpenTasks: bool` bị bỏ**, thay bằng
  **`confirmedOpenTaskIds: uuid[]`** (tuỳ chọn, thiếu/`null` = rỗng, tối đa 500 phần tử):
  - Server lấy các task đang mở của cây **không có** trong danh sách; còn task nào → `409 Plant.OpenTasksNotConfirmed`, extension
    `openTasks` **chỉ gồm các task chưa xác nhận** (tối đa 100; cây có hơn 100 task mở thì xác nhận theo từng đợt). Id thừa (task đã đóng)
    bị bỏ qua. Task tạo sau lúc cảnh báo phải được xác nhận lại.
  - FE: gửi lại đúng các `id` trong `openTasks` người dùng đã xem trong `confirmedOpenTaskIds`.
  - Ảnh hưởng client cũ: `confirmOpenTasks: true` bị bỏ qua (server không chặn property lạ) → cây còn task mở thì luôn nhận 409.
  - `400` thêm mã validation `Plant.ConfirmedOpenTaskIds.TooLong` (danh sách > 500 phần tử).
- 🔧 **CHANGED** (đính chính entry 2026-10-30 bên dưới): `Common.ConcurrencyConflict` / `Common.UniqueConstraintViolation` của
  `Plants_Replace` chỉ chặn **hai lần lưu đúng cùng lúc**; yêu cầu dựa trên dữ liệu đã cũ được chặn bằng `Plant.CurrentPlantChanged`.
  `rowVersion` vẫn chưa nhận từ client (cây hiện chỉ đổi trạng thái một lần nên `currentPlantId`/id trên route đủ thay thế).
- **Bổ sung mã lỗi vào `x-error-catalog`**: Domain `Plant.CurrentPlantChanged` (409); Application `Plant.ConfirmedOpenTaskIds.TooLong`
  (400). Catalog tăng từ 342 lên 344 mã (Domain 287 → 288, Application 45 → 46); số operations giữ nguyên 15.

### 2026-10-30 — UC-040 Record Plant Replacement: endpoint thay cây tại một vị trí

> Request body và luồng xác nhận task của entry này đã đổi — xem entry "chặn yêu cầu dựa trên dữ liệu cũ" bên trên.

- ➕ **ADDED** Endpoint mới `POST /api/plants/positions/{positionId}/replacements` (operationId `Plants_Replace`; UC-040 theo SPEC
  `feat-orchard-spatial` v1.2.0, Mục 11):
  - **Chức năng**: Chủ vườn thay cây tại một vị trí. Vị trí còn cây `Active` → cây cũ chuyển `Removed` với ngày kết thúc = ngày
    trồng cây mới và lý do; vị trí chỉ còn cây đã kết thúc → cây cũ giữ nguyên. Cây mới là cây `Active` duy nhất của vị trí, liên
    kết với cây cũ. Lịch sử thay đổi được lưu (ai làm, lúc nào, lý do).
  - **Phân quyền**: chỉ role `OrchardOwner`. Vị trí không tồn tại **hoặc thuộc vườn của người khác** đều trả `404` (không lộ sự
    tồn tại).
  - **Request Body**: `{ "varietyId": "uuid", "plantingDate": "yyyy-MM-dd", "reason": "string" | null, "confirmOpenTasks": false }`.
    `varietyId`, `plantingDate` bắt buộc. `reason` tối đa 500 ký tự; **bắt buộc khi vị trí còn cây `Active`** (thiếu → `400
    Plant.StatusReasonRequired`), bị bỏ qua khi cây cũ đã kết thúc. `confirmOpenTasks` mặc định `false`. "Hôm nay" tính theo giờ
    Việt Nam (UTC+7).
  - **Phản hồi**:
    - `201 Created`: body `{ "id": "uuid" }` (id cây mới), header `Location: /api/plants/{id}` (endpoint GET chi tiết cây sẽ có ở
      UC-043).
    - `400 Bad Request`: ProblemDetails. Mã validation (`validationErrors[].code`): `Plant.PlantPositionId.Required`,
      `Plant.VarietyId.Required`, `Plant.PlantingDate.Required`, `Plant.Reason.TooLong`. Mã nghiệp vụ (`errorCode`):
      `Plant.PlantingDateInFuture` (ngày trồng sau hôm nay giờ VN), `Plant.StatusReasonRequired` (vị trí còn cây Active mà thiếu lý
      do), `Plant.StatusEffectiveDateBeforePlantingDate` (ngày trồng mới trước ngày trồng của cây cũ đang Active),
      `Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate` (ngày trồng mới trước ngày kết thúc của cây cũ đã kết thúc).
    - `401 Unauthorized`: `Auth.Unauthorized`. `403 Forbidden`: `Auth.Forbidden` (đăng nhập nhưng không phải `OrchardOwner`).
    - `404 Not Found`: `PlantPosition.NotFound`, `Variety.NotFound`.
    - `409 Conflict`: `Plant.NoPlantToReplace` (vị trí chưa từng có cây — đăng ký cây mới thay vì thay cây),
      `Variety.Inactive` (giống đã ngưng), `MemberOrchard.OrchardInactive` (vườn ngưng hoạt động), `Plant.OpenTasksNotConfirmed`
      (xem dưới), `Common.ConcurrencyConflict`, `Common.UniqueConstraintViolation` (hai yêu cầu thay cây cùng vị trí lưu đồng thời).
    - `415 Unsupported Media Type`: `Common.UnsupportedMediaType`.
  - **Luồng xác nhận task đang mở**: chỉ áp dụng khi vị trí còn cây `Active`; cùng điều kiện và cùng extension **`openTasks`** như
    `Plants_ChangeStatus` (mục 2026-10-29 bên dưới). Gửi lại với `confirmOpenTasks: true` để thay cây; các task giữ nguyên.
  - **Chưa có `rowVersion`** trong request — sẽ bổ sung dạng tuỳ chọn (➕ ADDED) khi có API chi tiết cây (UC-043).
  - **Bổ sung mã lỗi vào `x-error-catalog`**: Domain `Plant.NoPlantToReplace` (409), `Variety.Inactive` (409); Application 3 mã
    `Plant.PlantPositionId.Required`, `Plant.VarietyId.Required`, `Plant.PlantingDate.Required`. Catalog tăng từ 337 lên 342 mã
    (Domain 285 → 287, Application 42 → 45); số operations tăng từ 14 lên 15.

### 2026-10-29 — UC-039 Change Plant Status: endpoint đổi trạng thái cây

> `confirmOpenTasks` của entry này đã được thay bằng `confirmedOpenTaskIds` — xem entry 2026-10-30 "chặn yêu cầu dựa trên dữ liệu cũ".

- ➕ **ADDED** Endpoint mới `POST /api/plants/{id}/status-changes` (operationId `Plants_ChangeStatus`; UC-039 theo SPEC
  `feat-orchard-spatial`, mục Application/API bổ sung 2026-10-29):
  - **Chức năng**: Chủ vườn ghi nhận một cây đang `Active` đã chết hoặc bị nhổ bỏ, kèm ngày hiệu lực và lý do. Lịch sử thay
    đổi được lưu (ai đổi, lúc nào, lý do); vị trí cây được giải phóng để trồng cây thay thế.
  - **Phân quyền**: chỉ role `OrchardOwner`. Cây không tồn tại **hoặc thuộc vườn của người khác** đều trả `404` (không lộ sự
    tồn tại).
  - **Request Body**:
    `{ "newStatus": "Dead" | "Removed", "effectiveDate": "yyyy-MM-dd", "reason": "string", "confirmOpenTasks": false }`.
    `newStatus`, `effectiveDate`, `reason` bắt buộc; `reason` tối đa 500 ký tự; `confirmOpenTasks` mặc định `false`.
    Schema enum `PlantLifecycleStatus` liệt kê 4 giá trị (`Active`, `Dead`, `Removed`, `Ended`) nhưng endpoint **chỉ nhận
    `Dead` hoặc `Removed`** — giao diện "Removed/Ended" gửi `Removed`. "Hôm nay" tính theo giờ Việt Nam (UTC+7).
  - **Phản hồi**:
    - `200 OK`: body rỗng.
    - `400 Bad Request`: ProblemDetails. Mã validation (`validationErrors[].code`): `Plant.Id.Required`,
      `Plant.NewStatus.Required`, `Plant.NewStatus.InvalidValue`, `Plant.EffectiveDate.Required`, `Plant.Reason.Required`,
      `Plant.Reason.TooLong`. Mã nghiệp vụ (`errorCode`): `Plant.StatusEffectiveDateBeforePlantingDate` (ngày hiệu lực trước
      ngày trồng), `Plant.StatusEffectiveDateInFuture` (ngày hiệu lực sau hôm nay giờ VN).
    - `401 Unauthorized`: `Auth.Unauthorized`. `403 Forbidden`: `Auth.Forbidden` (đăng nhập nhưng không phải `OrchardOwner`).
    - `404 Not Found`: `Plant.NotFound`.
    - `409 Conflict`: `Plant.CannotChangeTerminalPlant` (cây đã kết thúc), `MemberOrchard.OrchardInactive` (vườn ngưng hoạt
      động), `Plant.OpenTasksNotConfirmed` (xem dưới), `Common.ConcurrencyConflict`.
    - `415 Unsupported Media Type`: `Common.UnsupportedMediaType`.
  - **Luồng xác nhận task đang mở (`Plant.OpenTasksNotConfirmed`)**: nếu cây còn task chăm sóc/khắc phục đang mở
    (`Scheduled`, `InProgress` hoặc `Completed` chưa `Verified`) nhắm thẳng vào cây và request không gửi
    `confirmOpenTasks: true`, API trả `409` kèm extension **`openTasks`** trong ProblemDetails — mảng tối đa 100 phần tử, mỗi
    phần tử `{ "id": "uuid", "taskType": "RoutineCare" | "Corrective", "targetScope": "Zone" | "Row" | "Plant" | "SpecificPlants",
    "status": "Scheduled" | "InProgress" | "Completed", "executionDate": "yyyy-MM-dd" }`. FE hiển thị danh sách, người dùng xác
    nhận rồi gửi lại cùng request với `confirmOpenTasks: true`. Các task giữ nguyên trạng thái. Extension `openTasks` **không**
    có trong schema `ProblemDetails` của OpenAPI — FE dùng shape mô tả ở đây.
  - **Chưa có `rowVersion`** trong request (chưa API nào trả `rowVersion` của cây). Sẽ bổ sung dạng tuỳ chọn (➕ ADDED) khi có
    API chi tiết cây (UC-043).
  - **Bổ sung mã lỗi vào `x-error-catalog`**: Domain `Plant.OpenTasksNotConfirmed` (409), `MemberOrchard.OrchardInactive`
    (409); Application 6 mã `Plant.*.*` ở trên. Catalog tăng từ 329 lên 337 mã (Domain 283 → 285, Application 36 → 42);
    số operations tăng từ 13 lên 14.

### 2026-10-29 — Công bố snapshot hợp đồng cho FE: password-reset và error catalog

- **Nguồn được phép tiêu thụ:** `src/Api/openapi.json` từ repo `hhh10234/hqscare-server`, đã có trên `develop` tại commit nguồn đầy đủ `0c76214035dddd5b314972fd6850d69f250a261e`.
  - OpenAPI bất biến: https://github.com/hhh10234/hqscare-server/blob/0c76214035dddd5b314972fd6850d69f250a261e/src/Api/openapi.json
  - **SHA-256 của bytes gốc:** `A5D060011E62B5D0079F0E8D0C2D0FF269C100FF5D794D3311C96795FE0264D6`.
  - **Quy mô snapshot:** 289739 bytes; **13 operations**; `x-error-catalog.version` = `1.0`, **329 mã lỗi**, **11 profiles**. Đây là tổng hợp tại commit nguồn này; các con số tăng theo từng task ở các mục cũ không phải tổng hiện hành.
- **Phạm vi password-reset:** hai operation `Auth_RequestPasswordReset` (`POST /api/auth/password-reset/request`, thành công `202 Accepted`, body rỗng) và `Auth_ConfirmPasswordReset` (`POST /api/auth/password-reset/confirm`, thành công `200 OK`, body rỗng). Phản hồi `202` không xác nhận email đã được gửi. Request lỗi trả ProblemDetails; các mã đặc thù gồm `Auth.InvalidPasswordResetCode` (401), `Auth.PasswordResetCode.Required` và `Auth.PasswordResetCode.InvalidFormat` (400). Chi tiết request/response và error mapping lấy từ chính OpenAPI ở commit nguồn, cùng mục password-reset bên dưới.
- **Phạm vi catalog:** công bố toàn bộ `x-error-catalog` và metadata ánh xạ lỗi trong snapshot, bao gồm mã password-reset và các nhóm Domain đã tích hợp; không có nghĩa mỗi mã catalog đều có endpoint đang phục vụ. Không thêm endpoint Domain hoặc đổi schema/hành vi API trong lần bổ sung thông tin công bố này.
- **Cách đối chiếu phía FE:** lấy bytes từ commit nguồn bất biến, kiểm SHA-256 trước khi parse hoặc chuẩn hoá newline, rồi đối chiếu mục công bố này trong CHANGELOG đã merge. Không dùng working tree BE hoặc PR chưa merge làm nguồn hợp đồng đã phát hành. Commit bổ sung CHANGELOG khác commit nguồn OpenAPI; lần bổ sung này không regenerate hoặc sửa `openapi.json`.
- **Giới hạn xác nhận:** đây là xác nhận snapshot hợp đồng để FE đồng bộ, không phải chứng nhận deployment, integration tests hoặc CI đã xanh. PR #9 về CI/deterministic newline chưa merge không thuộc snapshot này; khi một thay đổi OpenAPI mới được merge, cần công bố hash mới để FE đối chiếu lại, không giữ hash cũ bằng cách sửa schema.


- ➕ **ADDED** Hai endpoint mới `POST /api/auth/password-reset/request` và `POST /api/auth/password-reset/confirm` (UC 1.3: Khôi phục mật khẩu bằng Email theo SPEC `feat-auth-account` v0.12 §10):
  - **`POST /api/auth/password-reset/request`**:
    - **Chức năng**: Tiếp nhận yêu cầu đặt lại mật khẩu qua email. Áp dụng quy tắc phản hồi đồng nhất (uniform response) để chống enumeration và bảo vệ danh tính tài khoản.
    - **Rate Limit**: Áp dụng policy `auth-password-reset-request` (5 requests / 60 seconds theo IP).
    - **Request Body**: `{ "email": "string" }` (bắt buộc, email hợp lệ, tối đa 256 ký tự).
    - **Phản hồi**:
      - `202 Accepted`: Body rỗng (`Content-Length: 0`) cho mọi request hợp lệ cú pháp, không phân biệt tài khoản tồn tại, trạng thái hoạt động hay kết quả xử lý gửi mail nền.
      - `400 Bad Request`: ProblemDetails với mã lỗi validation `User.Email.Required`, `User.Email.InvalidFormat`, `User.Email.TooLong`.
      - `409 Conflict`: ProblemDetails với mã lỗi `Common.ConcurrencyConflict` hoặc `Common.UniqueConstraintViolation`.
      - `415 Unsupported Media Type`: ProblemDetails khi Content-Type khác `application/json`.
      - `429 Too Many Requests`: ProblemDetails với mã lỗi `Common.TooManyRequests` khi vượt giới hạn tần suất.
  - **`POST /api/auth/password-reset/confirm`**:
    - **Chức năng**: Xác thực mã OTP 6 chữ số và đặt mật khẩu mới. Khi thành công, mật khẩu được cập nhật và toàn bộ phiên làm việc hiện hữu (access token / refresh token) của tài khoản bị thu hồi ngay lập tức qua Redis (`RevokeAllAsync`).
    - **Rate Limit**: Áp dụng policy `auth-password-reset-confirm` (10 requests / 60 seconds theo IP).
    - **Request Body**: `{ "email": "string", "code": "string", "newPassword": "string" }` (mã code 6 chữ số `^\d{6}$`; mật khẩu mới tối thiểu 8 ký tự đầy đủ 4 nhóm ký tự).
    - **Phản hồi**:
      - `200 OK`: Body rỗng khi xác thực và cập nhật mật khẩu thành công.
      - `400 Bad Request`: ProblemDetails khi vi phạm validation các trường.
      - `401 Unauthorized`: ProblemDetails với mã lỗi `Auth.InvalidPasswordResetCode` khi mã sai, hết hạn hoặc vượt quá 5 lần thử.
      - `409 Conflict`: ProblemDetails với mã lỗi `Common.ConcurrencyConflict`.
      - `415 Unsupported Media Type`: ProblemDetails khi Content-Type khác `application/json`.
      - `429 Too Many Requests`: ProblemDetails với mã lỗi `Common.TooManyRequests` khi vượt giới hạn tần suất.
  - **Bổ sung mã lỗi mới vào `x-error-catalog` trong `openapi.json`**:
    - Domain: `Auth.InvalidPasswordResetCode` (401).
    - Application: `Auth.PasswordResetCode.Required` (400), `Auth.PasswordResetCode.InvalidFormat` (400).
    - Tổng số mã lỗi catalog tăng từ 154 lên 157; số lượng operations tăng từ 11 lên 13.

- ➕ **ADDED** Bổ sung 57 mã lỗi Domain Đợt 7 (Chuỗi Cung Ứng Đầu Vào & Hợp Đồng Tiêu Thụ Đầu Ra - `feat-input-coordination` & `feat-contract-fulfillment`) vào `x-error-catalog` trong `openapi.json` theo ADR-003, ADR-016, ADR-017, các SPEC v1.0.0 APPROVED và Task T-20261020-domain-model-persistence:
  - **Danh mục mã lỗi Domain mới**: Bổ sung 57 mã lỗi chuẩn hoá có `[ErrorMetadata]` đầy đủ thuộc 13 aggregate roots/entities mới vào extension `x-error-catalog` tại root document của `src/Api/openapi.json` (tổng số mã lỗi catalog tăng lên 326; trong đó Domain tăng từ 225 lên 282 mã):
    - `InputCampaign`: `InputCampaign.NotFound` (404), `InputCampaign.InvalidOfferedQuantity` (400), `InputCampaign.CannotPublishWithoutItemsOrValidDeadline` (400), `InputCampaign.CampaignNotOpen` (400), `InputCampaign.RegistrationDeadlineExpired` (400), `InputCampaign.CampaignNotReadyForPurchase` (400), `InputCampaign.CampaignAlreadyClosed` (409), `InputCampaign.ContextResolutionFailed` (400).
    - `CampaignItem`: `CampaignItem.NotFound` (404), `CampaignItem.PurchasedQuantityAndPriceRequired` (400), `CampaignItem.AllocationExceedsPurchasedQuantity` (400), `CampaignItem.ContextResolutionFailed` (400).
    - `InputDemand`: `InputDemand.NotFound` (404), `InputDemand.QuantityMustBePositive` (400), `InputDemand.NegativeAllocatedQuantity` (400), `InputDemand.DemandAlreadySubmitted` (409).
    - `SupplierDelivery`: `SupplierDelivery.NotFound` (404), `SupplierDelivery.ExcessDeliveryNoteRequired` (400), `SupplierDelivery.ReceivedQuantityMustBePositive` (400), `SupplierDelivery.InvalidPriorReceivedQuantity` (400), `SupplierDelivery.ExcessReceiptConfirmationRequired` (400).
    - `InputHandover`: `InputHandover.NotFound` (404), `InputHandover.HandoverExceedsAllocation` (400), `InputHandover.HandoverExceedsAvailableStock` (400), `InputHandover.InvalidHandoverStatus` (409), `InputHandover.ReceivedQuantityRequired` (400), `InputHandover.DiscrepancyReasonRequired` (400).
    - `OutputContract`: `OutputContract.NotFound` (404), `OutputContract.ExpiryDatePrecedesSigning` (400), `OutputContract.ContractAlreadyCompleted` (409), `OutputContract.ContractCompletionConditionsNotMet` (400).
    - `ContractItem`: `ContractItem.NotFound` (404), `ContractItem.QualityCriteriaRequired` (400).
    - `OrchardSupplyRequest`: `OrchardSupplyRequest.NotFound` (404), `OrchardSupplyRequest.InvalidStatusTransition` (409).
    - `SupplyRequestItem`: `SupplyRequestItem.NotFound` (404), `SupplyRequestItem.ResponseDeadlineExceedsDelivery` (400), `SupplyRequestItem.QualityCriteriaRequired` (400).
    - `OutputCommitment`: `OutputCommitment.NotFound` (404), `OutputCommitment.ResponseDeadlineExpired` (400), `OutputCommitment.QuantityMustBePositive` (400).
    - `ContractAllocation`: `ContractAllocation.NotFound` (404), `ContractAllocation.NegativeAllocatedQuantity` (400).
    - `SupplementaryRequest`: `SupplementaryRequest.NotFound` (404), `SupplementaryRequest.ShortageConditionNotMet` (400), `SupplementaryRequest.AdditionalQuantityMustBePositive` (400).
    - `DeliveryLot`: `DeliveryLot.NotFound` (404), `DeliveryLot.OrchardNotEligibleForDelivery` (400), `DeliveryLot.ContextResolutionFailed` (400), `DeliveryLot.OriginOrchardMismatch` (400), `DeliveryLot.HarvestRecordMismatch` (400), `DeliveryLot.SupplementaryRequestMismatch` (400), `DeliveryLot.MassConservationViolation` (400), `DeliveryLot.RejectionReasonRequired` (400), `DeliveryLot.DeliveredQuantityMustBePositive` (400), `DeliveryLot.InvalidStatusForInspection` (400), `DeliveryLot.QualityResultRequired` (400).
  - **Tính tương thích ngược**: Hoàn toàn tương thích ngược (additive). Không thêm route API mới và không thay đổi schema phản hồi hiện hữu trong lượt triển khai ngoại tuyến này. Frontend có thể tra cứu các mã lỗi mới qua `x-error-catalog`.

- ➕ **ADDED** Bổ sung 84 mã lỗi Domain Đợt 6 (Thu hoạch, Phân hạng & Doanh thu vườn - `feat-harvest`) vào `x-error-catalog` trong `openapi.json` theo ADR-003, ADR-016, ADR-017, SPEC feat-harvest v1.0.0 APPROVED và Task T-20261020-domain-model-persistence:
  - **Danh mục mã lỗi Domain mới**: Bổ sung 84 mã lỗi chuẩn hoá có `[ErrorMetadata]` đầy đủ thuộc 4 aggregate roots và 2 child entities vào extension `x-error-catalog` tại root document của `src/Api/openapi.json` (tổng số mã lỗi catalog tăng lên 272; trong đó Domain tăng từ 144 lên 228 mã):
    - `HarvestGrade`: `HarvestGrade.NotFound` (404), `HarvestGrade.DuplicateName` (409), `HarvestGrade.InvalidStatusTransition` (409), `HarvestGrade.CannotDeleteReferenced` (409), `HarvestGrade.InvalidOrder` (400), `HarvestGrade.OrchardOwnershipMismatch` (404), `HarvestGrade.MemberOrchardIdRequired` (400), `HarvestGrade.VarietyIdRequired` (400), `HarvestGrade.GradeNameRequired` (400), `HarvestGrade.GradeNameExceedsLength` (400), `HarvestGrade.DescriptionExceedsLength` (400).
    - `HarvestRecord`: `HarvestRecord.NotFound` (404), `HarvestRecord.OrchardOwnershipMismatch` (404), `HarvestRecord.InvalidMassUnit` (400), `HarvestRecord.EnteredQuantityMustBePositive` (400), `HarvestRecord.EnteredQuantityScaleExceeded` (400), `HarvestRecord.EnteredQuantityExceedsAllowedRange` (400), `HarvestRecord.NormalizedQuantityOverflow` (400), `HarvestRecord.GradeQuantityMustBePositive` (400), `HarvestRecord.GradeQuantityScaleExceeded` (400), `HarvestRecord.GradeQuantityExceedsAllowedRange` (400), `HarvestRecord.DiscardedQuantityMustBeNonNegative` (400), `HarvestRecord.DiscardedQuantityScaleExceeded` (400), `HarvestRecord.DiscardedQuantityExceedsAllowedRange` (400), `HarvestRecord.AccumulationOverflow` (400), `HarvestRecord.ExceedsTotalHarvested` (400), `HarvestRecord.GradeCrossOrchardNotAllowed` (400), `HarvestRecord.GradeVarietyMismatch` (400), `HarvestRecord.RetiredGradeNotAllowedForNewSelection` (400), `HarvestRecord.ZoneMismatchCropSeason` (400), `HarvestRecord.CorrectionReasonRequired` (400), `HarvestRecord.SeasonClosed` (400), `HarvestRecord.CropSeasonIdRequired` (400), `HarvestRecord.CropSeasonRequired` (400), `HarvestRecord.CropSeasonIdMismatch` (400), `HarvestRecord.ZoneIdRequired` (400), `HarvestRecord.ZoneContextRequired` (400), `HarvestRecord.MeasurementUnitIdRequired` (400), `HarvestRecord.CorrectionReasonExceedsLength` (400).
    - `HarvestGradeQuantity`: `HarvestGradeQuantity.HarvestRecordIdRequired` (400), `HarvestGradeQuantity.HarvestGradeIdRequired` (400), `HarvestGradeQuantity.QuantityMustBePositive` (400), `HarvestGradeQuantity.QuantityScaleExceeded` (400), `HarvestGradeQuantity.QuantityExceedsAllowedRange` (400).
    - `RevenueTransaction`: `RevenueTransaction.NotFound` (404), `RevenueTransaction.AmountMustBeGreaterThanZero` (400), `RevenueTransaction.AmountScaleExceeded` (400), `RevenueTransaction.AmountExceedsAllowedRange` (400), `RevenueTransaction.TransactionDateRequired` (400), `RevenueTransaction.ZoneMismatchCropSeason` (400), `RevenueTransaction.GradeRetiredOrNotFound` (400), `RevenueTransaction.OrchardOwnershipMismatch` (404), `RevenueTransaction.CropSeasonIdRequired` (400), `RevenueTransaction.CropSeasonRequired` (400), `RevenueTransaction.CropSeasonIdMismatch` (400), `RevenueTransaction.ZoneIdRequired` (400), `RevenueTransaction.ZoneContextRequired` (400), `RevenueTransaction.HarvestGradeRequired` (400), `RevenueTransaction.HarvestGradeIdMismatch` (400), `RevenueTransaction.InvalidRevenueSource` (400), `RevenueTransaction.QuantityMustBePositive` (400), `RevenueTransaction.QuantityScaleExceeded` (400), `RevenueTransaction.QuantityExceedsAllowedRange` (400), `RevenueTransaction.UnitPriceMustBePositive` (400), `RevenueTransaction.UnitPriceScaleExceeded` (400), `RevenueTransaction.UnitPriceExceedsAllowedRange` (400), `RevenueTransaction.ReferenceExceedsLength` (400), `RevenueTransaction.NoteExceedsLength` (400).
    - `SeasonProductionSummary`: `SeasonProductionSummary.NotFound` (404), `SeasonProductionSummary.NoHarvestRecords` (400), `SeasonProductionSummary.AlreadyPublished` (400), `SeasonProductionSummary.PublisherUnauthorized` (403), `SeasonProductionSummary.CropSeasonIdRequired` (400), `SeasonProductionSummary.PublishedByUserIdRequired` (400), `SeasonProductionSummary.TotalYieldMustBePositive` (400), `SeasonProductionSummary.TotalYieldScaleExceeded` (400), `SeasonProductionSummary.TotalYieldExceedsAllowedRange` (400).
    - `SeasonProductionSummaryGrades`: `SeasonProductionSummaryGrades.SummaryIdRequired` (400), `SeasonProductionSummaryGrades.GradeIdRequired` (400), `SeasonProductionSummaryGrades.GradeNameRequired` (400), `SeasonProductionSummaryGrades.GradeNameExceedsLength` (400), `SeasonProductionSummaryGrades.QuantityMustBePositive` (400), `SeasonProductionSummaryGrades.QuantityScaleExceeded` (400), `SeasonProductionSummaryGrades.QuantityExceedsAllowedRange` (400).
  - **Tính tương thích ngược**: Hoàn toàn tương thích ngược (additive). Không thêm route API mới và không thay đổi schema phản hồi hiện hữu trong lượt triển khai ngoại tuyến này. Frontend có thể tra cứu các mã lỗi mới qua `x-error-catalog`.

- ➕ **ADDED** Bổ sung 34 mã lỗi Domain Đợt 5 (Công việc chăm sóc & Ghi nhận bất thường - `feat-care-task`) vào `x-error-catalog` trong `openapi.json` theo ADR-003, ADR-016, ADR-017 và Task T-20261020-domain-model-persistence:
  - **Danh mục mã lỗi Domain mới**: Bổ sung 34 mã lỗi chuẩn hoá có `[ErrorMetadata]` đầy đủ thuộc 4 aggregate roots mới và 1 aggregate cập nhật (`OperationalExpense`) vào extension `x-error-catalog` tại root document của `src/Api/openapi.json` (tổng số mã lỗi catalog tăng từ 154 lên 188; trong đó Domain tăng từ 110 lên 144 mã):
    - `CareTask`: `CareTask.NotFound` (404), `CareTask.InvalidStatusTransition` (409), `CareTask.ReworkReasonRequired` (400), `CareTask.CancellationReasonRequired` (400), `CareTask.TreatmentRequired` (400), `CareTask.CrossOrchardTarget` (400), `CareTask.InvitationNotAllowed` (400), `CareTask.InvitationInvalid` (400), `CareTask.PastExecutionDateNotAllowed` (400), `CareTask.DetailsLockedAfterStart` (400), `CareTask.CropSeasonRequired` (400), `CareTask.CropSeasonNotActive` (400), `CareTask.ToolQuantityMismatch` (400), `CareTask.InvalidResourceQuantity` (400), `CareTask.InvalidPlannedQuantity` (400), `CareTask.CompletionReportRequired` (400), `CareTask.DuplicateAssignment` (400), `CareTask.InsufficientMaterialReservation` (400), `CareTask.OnlyOwnerCanVerify` (403).
    - `Worker`: `Worker.NotFound` (404), `Worker.DuplicatePhoneInOrchard` (409), `Worker.InvalidPhone` (400).
    - `InspectionResult`: `Inspection.NotFound` (404), `Inspection.InvalidScope` (400), `Inspection.FutureDateNotAllowed` (400), `Inspection.CrossOrchardTarget` (400).
    - `Finding`: `Finding.NotFound` (404), `Finding.InvalidScope` (400), `Finding.AlreadyResolved` (409), `Finding.ObservationRequired` (400), `Finding.CrossOrchardTarget` (400).
    - `OperationalExpense`: `OperationalExpense.RelatedCareTaskRequired` (400), `OperationalExpense.CareTaskMismatch` (400), `OperationalExpense.CrossOrchardCareTask` (400).
  - **Tính tương thích ngược**: Hoàn toàn tương thích ngược (additive). Không thêm route API mới và không thay đổi schema phản hồi hiện hữu trong lượt triển khai ngoại tuyến này. Frontend có thể tra cứu các mã lỗi mới qua `x-error-catalog`.

- ➕ **ADDED** Bổ sung 28 mã lỗi Domain Đợt 4 (Quy trình mẫu & Kế hoạch mùa vụ thực tế - `feat-crop-season`) vào `x-error-catalog` trong `openapi.json` theo ADR-003, ADR-016, ADR-017 và Task T-20261020-domain-model-persistence:
  - **Danh mục mã lỗi Domain mới**: Bổ sung 28 mã lỗi chuẩn hoá có `[ErrorMetadata]` đầy đủ thuộc 2 aggregate roots vào extension `x-error-catalog` tại root document của `src/Api/openapi.json` (tổng số mã lỗi catalog tăng từ 126 lên 154; trong đó Domain tăng từ 82 lên 110 mã):
    - `VarietyLifecycle`: `VarietyLifecycle.NotFound` (404), `VarietyLifecycle.StagesRequired` (400), `VarietyLifecycle.SeasonalStagesRequired` (400), `VarietyLifecycle.DuplicateStageOrder` (400), `VarietyLifecycle.InvalidStageOrder` (400), `VarietyLifecycle.InvalidVersion` (400), `VarietyLifecycle.StageNameRequired` (400), `VarietyLifecycle.CareTypeRequired` (400), `VarietyLifecycle.InvalidRecurrenceRule` (400), `VarietyLifecycle.InvalidDefaultQuantity` (400), `VarietyLifecycle.CrossOrchardInventoryItem` (400).
    - `CropSeason`: `CropSeason.NotFound` (404), `CropSeason.SeasonNameRequired` (400), `CropSeason.InvalidDates` (400), `CropSeason.InitialSeasonalStageMismatch` (400), `CropSeason.ActiveSeasonAlreadyExists` (409), `CropSeason.SeasonNotActive` (400), `CropSeason.CarePlanAlreadyApplied` (409), `CropSeason.ActiveStageAlreadyExists` (409), `CropSeason.AdjustmentReasonRequired` (400), `CropSeason.CareActionNotFound` (404), `CropSeason.StageNotFound` (404), `CropSeason.InvalidStageTransition` (400), `CropSeason.UnfinishedTasksRemain` (400), `CropSeason.KeepReviewRequiresReasonAndNextDate` (400), `CropSeason.ObservationsRequired` (400), `CropSeason.OneTimeExpectedDateRequired` (400), `CropSeason.CrossOrchardExpense` (400).
  - **Tính tương thích ngược**: Hoàn toàn tương thích ngược (additive). Không thêm route API mới và không thay đổi schema phản hồi hiện hữu trong lượt triển khai ngoại tuyến này. Frontend có thể tra cứu các mã lỗi mới qua `x-error-catalog`.

- ➕ **ADDED** Bổ sung 17 mã lỗi Domain Đợt 3 (Kho vật tư & Chi phí vận hành trực tiếp - `feat-inventory-costing`) vào `x-error-catalog` trong `openapi.json` theo ADR-003, ADR-016, ADR-017 và Task T-20261020-domain-model-persistence:
  - **Danh mục mã lỗi Domain mới**: Bổ sung 17 mã lỗi chuẩn hoá có `[ErrorMetadata]` đầy đủ thuộc 2 aggregate vào extension `x-error-catalog` tại root document của `src/Api/openapi.json` (tổng số mã lỗi catalog tăng từ 109 lên 126; trong đó Domain tăng từ 65 lên 82 mã):
    - `InventoryItem`: `InventoryItem.NotFound` (404), `InventoryItem.NegativePhysicalCount` (400), `InventoryItem.AdjustmentReasonRequired` (400), `InventoryItem.UnitCannotBeChanged` (409), `InventoryItem.InsufficientSourcePool` (400), `InventoryItem.InvalidToolQuantity` (400), `InventoryItem.InvalidReceiptPrice` (400), `InventoryItem.InvalidConversionFactor` (400), `InventoryItem.ItemNameRequired` (400), `InventoryItem.AlreadyRetired` (409), `InventoryItem.InvalidItemType` (400), `InventoryItem.InvalidTransition` (400), `InventoryItem.InvalidToolPrice` (400).
    - `OperationalExpense`: `OperationalExpense.NotFound` (404), `OperationalExpense.InvalidAmount` (400), `OperationalExpense.CategoryRequired` (400), `OperationalExpense.DeferredTargetNotSupported` (400).
  - **Tính tương thích ngược**: Hoàn toàn tương thích ngược (additive). Không thêm route API mới và không thay đổi schema phản hồi hiện hữu trong lượt chuẩn bị Domain/Persistence này. Frontend có thể tra cứu mã lỗi mới qua `x-error-catalog`.


- 💥 **BREAKING** Giai đoạn 1B: Chuyển đổi định danh đăng nhập sang Username, hiện đại hoá Role và loại bỏ Public Registration theo SPEC feat-auth-account v0.9 và Task T-20261021-auth-evolution-identity-transition:
  - **Gỡ bỏ hoàn toàn `POST /api/auth/register`**: Endpoint đăng ký công khai đã bị gỡ bỏ khỏi API. Mọi request gửi tới route này sẽ nhận HTTP 404 EndpointNotFound theo RFC 9457.
  - **Chuyển đổi `POST /api/auth/login` sang Username**:
    - Request body của `POST /api/auth/login` thay đổi trường định danh từ `email` sang `username` (`{ "username": "string", "password": "string" }`).
    - Username là chuỗi chuẩn hoá không phân biệt hoa thường (`[a-z0-9_.-]`), độ dài 3–50 ký tự.
    - Trường `email` trong `UserDto` và `UserProfileDto` được giữ nguyên cho mục đích liên lạc, thông báo và khôi phục tài khoản.
  - **Hiện đại hoá vai trò (Roles)**:
    - Loại bỏ vai trò cũ `Admin` và `Customer`.
    - Thay thế bằng 2 vai trò nghiệp vụ nông nghiệp chính thức: `CooperativeRepresentative` (Đại diện HTX) và `OrchardOwner` (Chủ vườn).
    - Toàn bộ claim `role` trong JWT access token, trường `role` trong `AuthResponseDto`, `UserDto`, và `UserProfileDto` sử dụng hai định danh mới này.

- ➕ **ADDED** Endpoint mới `POST /api/users/orchard-owners` (UC-006: Tạo tài khoản chủ vườn và gán vườn):
  - **Chức năng**: Dành cho Đại diện HTX (`CooperativeRepresentative`) để tạo tài khoản mới cho chủ vườn với thông tin định danh và thông tin cá nhân, đồng thời gán nguyên tử quyền sở hữu vào một vườn thành viên chưa có chủ (`MemberOrchard.OwnerId = newUser.Id`) trong cùng một database transaction.
  - **Request Body**:
    - `username` (string, required, 3–50 ký tự, định dạng `^[a-z0-9_.-]+$`).
    - `email` (string, required, email hợp lệ, tối đa 256 ký tự).
    - `fullName` (string, required, tối đa 100 ký tự).
    - `phoneNumber` (string, optional, tối đa 20 ký tự, số điện thoại Việt Nam hợp lệ).
    - `initialPassword` (string, required, tối thiểu 8 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt).
    - `orchardId` (uuid, required, định danh của vườn thành viên chưa có chủ).
  - **Phản hồi**:
    - `201 Created` kèm `Location` header trỏ tới `/api/users/{id}` và body `CreateOrchardOwnerResponseDto` gồm `id`, `username`, `email`, `fullName`, `phoneNumber`, `role`, `orchardId`.
    - `400 Bad Request` ProblemDetails khi dữ liệu đầu vào không hợp lệ hoặc vi phạm định dạng.
    - `401 Unauthorized` ProblemDetails khi caller chưa xác thực.
    - `403 Forbidden` ProblemDetails khi caller không có vai trò `CooperativeRepresentative`.
    - `404 Not Found` ProblemDetails với mã lỗi `MemberOrchard.NotFound` khi `orchardId` không tồn tại.
    - `409 Conflict` ProblemDetails với các mã lỗi nghiệp vụ:
      - `User.UsernameAlreadyExists` khi username đã tồn tại trong hệ thống.
      - `User.EmailAlreadyExists` khi email đã tồn tại trong hệ thống.
      - `MemberOrchard.AlreadyHasOwner` khi vườn đã được gán chủ sở hữu trước đó.
      - `Common.ConcurrencyConflict` khi xảy ra xung đột đồng thời cập nhật vườn.
      - `Common.UniqueConstraintViolation` khi xảy ra xung đột duy nhất tại cơ sở dữ liệu.

- ➕ **ADDED** Bổ sung 20 mã lỗi Domain Đợt 1 (Master Data & Member Orchards) vào `x-error-catalog` trong `openapi.json` theo ADR-003, ADR-016, ADR-017 và Task T-20261020-domain-model-persistence:
  - **Danh mục mã lỗi Domain mới**: Bổ sung 20 mã lỗi chuẩn hoá thuộc 5 aggregate vào extension `x-error-catalog` tại root document của `src/Api/openapi.json` (tổng số mã lỗi tăng từ 51 lên 71; trong đó Domain tăng từ 12 lên 32 mã):
    - `MemberOrchard`: `MemberOrchard.NotFound` (404), `MemberOrchard.AlreadyHasOwner` (409), `MemberOrchard.InvalidBoundaryGeometry` (400), `MemberOrchard.InvalidBoundarySrid` (400), `MemberOrchard.AlreadyInactive` (409), `MemberOrchard.AlreadyActive` (409), `MemberOrchard.ReasonRequired` (400), `MemberOrchard.InvalidOwnerId` (400).
    - `FruitType`: `FruitType.NotFound` (404), `FruitType.AlreadyInactive` (409), `FruitType.AlreadyActive` (409).
    - `Variety`: `Variety.NotFound` (404), `Variety.AlreadyInactive` (409), `Variety.AlreadyActive` (409).
    - `Unit`: `Unit.NotFound` (404), `Unit.AlreadyInactive` (409), `Unit.AlreadyActive` (409).
    - `InputProduct`: `InputProduct.NotFound` (404), `InputProduct.AlreadyInactive` (409), `InputProduct.AlreadyActive` (409).
  - **Tính tương thích ngược**: Thay đổi hoàn toàn mang tính bổ sung (non-breaking, additive). Các route API hiện hữu, schema request/response, và các mã lỗi baseline giữ nguyên. Frontend có thể tra cứu mã lỗi mới qua `x-error-catalog`.


- ➕ **ADDED** Error Catalog và Error Mapping cho toàn bộ API theo ADR-003, ADR-016, ADR-017 và Task T-20261019-openapi-error-catalog (SHA-256 `src/Api/openapi.json`: `083C4CC971FAB88E70CAB2D4C38E17AF9F4806C76761D8370C71D0C4517F6EAE`, tăng từ baseline `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`):
  - **Danh mục mã lỗi gốc `x-error-catalog`**: Bổ sung extension `x-error-catalog` tại root document của `openapi.json` chứa 51 mã lỗi chính thức (12 Domain, 29 Application, 10 Api) và 11 profile chuẩn hoá. Mỗi mã lỗi gồm đầy đủ metadata ngữ nghĩa: `description`, `conditions`, `distinctions`, `defaultHttpStatus`, `defaultLocation` (`errorCode`, `validationErrorItem`, hoặc `both`).
  - **Ánh xạ mã lỗi từng operation (`x-error-codes` & `x-applied-profiles`)**: Toàn bộ 11 operations trên các phản hồi lỗi 4xx/5xx được bổ sung metadata cấu trúc `x-error-codes` (mỗi mục gồm `code`, `location`, `source`, `conditions`), danh sách `x-applied-profiles`, và phần mô tả Markdown chi tiết liệt kê các mã lỗi có thể xảy ra kèm vị trí xuất hiện trong payload ProblemDetails.
  - **Phản hồi HTTP 415 cho 7 endpoint có request body**: Bổ sung phản hồi lỗi chuẩn hoá HTTP 415 Unsupported Media Type (`application/problem+json` trỏ về `ProblemDetails`) cho 7 endpoint nhận body (`Auth_Register`, `Auth_Login`, `Auth_RefreshToken`, `Auth_Logout`, `Account_UpdateProfile`, `Account_ChangePassword`, `Users_UpdateStatus`).
  - **Tính tương thích ngược**: Thay đổi hoàn toàn mang tính bổ sung (additive). Schema dữ liệu 2xx, các route, HTTP methods, và cấu trúc DTO không thay đổi. Kiểu `errorCode` và `validationErrors[].code` giữ nguyên kiểu open string (`type: "string"`).
  - **Hướng dẫn Frontend**:
    - Chạy `npm run api:sync` để nạp `openapi.json` mới vào repo frontend.
    - Truy xuất mã lỗi validation qua trường `validationErrors[].code` (theo định nghĩa hợp đồng tại `src/Api/OpenApi/OpenApiContractDocumentTransformer.cs:43–52`); lưu ý thuộc tính `errors` là dictionary thông báo (`Record<string, string[]>`), không phải danh sách object chứa `errorCode`.
    - Đối với các lỗi form-level (mã có `defaultLocation: "both"` như `User.CannotDeactivateSelf`, `User.CannotDeleteSelf`, `User.InvalidCurrentPassword`), backend trả về cùng một mã lỗi tại cả hai vị trí: `problemDetails.errorCode` và phần tử `problemDetails.validationErrors[].code` với `field: ""` (theo `ResultExtensions.cs:63–77`).
    - Khuyến nghị fallback an toàn: Khi gặp mã lỗi chưa biết hoặc chưa hỗ trợ trong UI, hiển thị thông báo lỗi mặc định thân thiện thay vì làm gián đoạn luồng người dùng.

- 🔧 **CHANGED** ForwardedHeaders chỉ tin proxy khai báo trong `ForwardedHeaders:KnownProxies` theo ADR-018 mục 5 và Task CLEAN-03e (SHA-256 `src/Api/openapi.json`: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`):
  - **Trước đây**: khi đã cấu hình `KnownProxies`, request đến từ `127.0.0.1` dù không khai báo vẫn được tin; `X-Forwarded-For` của nó được dùng làm IP client trong security log và làm khoá rate limit theo IP.
  - **Hành vi mới**: chỉ các IP trong `KnownProxies` được tin. Header từ nguồn khác, kể cả loopback, bị bỏ qua; IP kết nối được dùng.
  - **Triển khai**: proxy chạy cùng máy (IIS, Nginx trên localhost) phải khai báo `127.0.0.1` hoặc `::1` trong `KnownProxies`; nếu không, mọi request mang IP loopback và dùng chung một hạn mức.
  - Schema OpenAPI (`src/Api/openapi.json`) giữ nguyên.

- 💥 **BREAKING** Chặn tràn số offset phân trang `GET /api/users` (GetUsersPaged) theo Task CLEAN-01:
  - **Từ chối HTTP 400 Bad Request khi offset vượt quá `int.MaxValue`**: Trước đây, `GetUsersPagedQueryValidator` chỉ kiểm tra `PageNumber >= 1` và `PageSize` trong khoảng `1..100`. Khi client gửi tham số `pageNumber` lớn (ví dụ `pageNumber=42949674` với `pageSize=100`, offset toán học là `4,294,967,300`), theo phân tích số học và code thì phép nhân 32-bit `(pageNumber - 1) * pageSize` bị tràn số thành giá trị nhỏ `4`; kiểm chứng probe runtime đã đo được request nhận HTTP 200 OK thay vì bị từ chối lỗi (trong khi chưa đo body dữ liệu cụ thể hay literal `OFFSET 4` trong SQL).
  - **Hành vi mới**: Khi `pageNumber` và `pageSize` thoả mãn `((long)pageNumber - 1) * pageSize > int.MaxValue`, request bị từ chối ngay tại tầng Application validator với HTTP 400 Bad Request ProblemDetails (`Content-Type: application/problem+json`), mã lỗi gốc `errorCode: "Common.ValidationFailed"`, và mảng `validationErrors` chứa phần tử `{ field: "pageNumber", code: "Common.PageNumber.OutOfRange", message: "Page number is too large for the specified page size." }`.
  - **Phòng thủ đa tầng tại Repository**: `UserRepository.GetPagedListAsync` bổ sung kiểm tra tham số (`pageNumber < 1`, `pageSize < 1`, `checked(((long)pageNumber - 1) * pageSize) > int.MaxValue`) và ném `ArgumentOutOfRangeException(nameof(pageNumber))` khi được gọi trực tiếp với offset vượt giới hạn `int.MaxValue`, bảo vệ database trước các lời gọi trực tiếp từ code nội bộ.
  - **Schema OpenAPI (`src/Api/openapi.json`)**: Giữ nguyên không đổi (SHA-256: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`). Frontend không cần đổi kiểu dữ liệu TypeScript nhưng cần xử lý mã lỗi validation `Common.PageNumber.OutOfRange` trên trường `pageNumber` khi người dùng nhập số trang quá lớn.

- 🔧 **CHANGED** Số điện thoại rỗng hoặc toàn khoảng trắng lưu `null` theo SPEC feat-auth-account v0.7 (§3, §5) và Task C-5b (SHA-256 `src/Api/openapi.json`: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`):
  - **Lưu `null` khi số điện thoại rỗng**: Khi người dùng đăng ký tài khoản (`POST /api/auth/register`) hoặc cập nhật hồ sơ cá nhân (`PUT /api/account/me`) với trường `phoneNumber` là chuỗi rỗng `""` hoặc chỉ chứa khoảng trắng `"   "`, giá trị được chuẩn hoá và lưu vào cơ sở dữ liệu là `null`. Khi truy vấn thông tin (`GET /api/account/me`), trường `phoneNumber` trả về giá trị `null` thay vì chuỗi rỗng `""` như trước.
  - Số điện thoại hợp lệ lưu như cũ.
  - Schema OpenAPI (`src/Api/openapi.json`) giữ nguyên (SHA-256: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`).

- 🔧 **CHANGED** Đồng bộ `type` của lỗi 415 về RFC 9457 theo Task C-5a (SHA-256 `src/Api/openapi.json`: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`):
  - Thuộc tính `type` trong response body ProblemDetails khi gặp lỗi HTTP 415 Unsupported Media Type đã được đồng bộ chuẩn hoá thành `"https://datatracker.ietf.org/doc/html/rfc9457"` (trước đó là link RFC 9110 do ASP.NET Core MVC tự sinh: `https://tools.ietf.org/html/rfc9110#section-15.5.16`). Đảm bảo toàn bộ 100% các mã lỗi HTTP (4xx và 5xx) đều có cùng giá trị `type` duy nhất là RFC 9457, độc lập với header `Accept` của client.
  - Schema OpenAPI (`src/Api/openapi.json`) giữ nguyên (SHA-256: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`).

- 🔧 **CHANGED** Kiểm tra cấu hình Rate Limiting và Known Proxies khi khởi động theo SPEC feat-auth-account v0.7 và Task C-5a:
  - **Rate Limiting Policies**: Đọc qua options với `IValidateOptions` và `ValidateOnStart()` cho các policy xác thực (`RateLimiting:Policies:Login:PermitLimit`, `RateLimiting:Policies:Login:WindowSeconds`, `RateLimiting:Policies:RefreshToken:PermitLimit`, `RateLimiting:Policies:RefreshToken:WindowSeconds`, `RateLimiting:Policies:Register:PermitLimit`, `RateLimiting:Policies:Register:WindowSeconds`). Mọi giá trị phải là số nguyên `>= 1` (mặc định giữ nguyên: 30/60 cho Login, 60/60 cho RefreshToken, 20/60 cho Register). Cấu hình nhỏ hơn 1 hoặc sai kiểu chuỗi (không thể chuyển đổi sang int) sẽ khiến ứng dụng dừng ngay lập tức tại bước kiểm tra khởi động trước khi migrate database, và thông báo lỗi nêu đích danh khoá cấu hình bị sai.
  - **Forwarded Headers Known Proxies**: Khai báo danh sách qua `ForwardedHeaders:KnownProxies`. Mỗi phần tử trong danh sách bắt buộc phải là một địa chỉ IP hợp lệ (IPv4 chuẩn 4 phần hoặc IPv6). Phần tử rỗng, địa chỉ IP sai định dạng (ví dụ `not-an-ip`, `10.0.0`, octal `010.0.0.1`) khiến ứng dụng dừng ngay lúc khởi động kèm thông báo chỉ rõ khoá và giá trị sai trong dấu nháy đơn (`'val'`). Nếu cấu hình giá trị đơn (scalar) thay vì danh sách, ứng dụng dừng và hướng dẫn cú pháp dạng mảng (ví dụ qua biến môi trường: `ForwardedHeaders__KnownProxies__0`). Khi không cấu hình proxy, middleware `UseForwardedHeaders` không được kích hoạt như trước.

- 💥 **BREAKING** FluentValidation là nguồn duy nhất cho "bắt buộc", sửa ChangePassword, bắt buộc `isActive` theo Task C-4 (SHA-256 `src/Api/openapi.json`: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A`):
  - **Tắt `[Required]` ngầm của ASP.NET Core MVC**: Bật cấu hình `options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true`. Khi request body JSON thiếu property chuỗi bắt buộc (ví dụ: `POST /api/auth/login` thiếu trường `email`), lỗi validation do FluentValidation trực tiếp xử lý và trả về mã lỗi 3 đoạn theo field (ví dụ: `field: "email"`, `code: "User.Email.Required"`, `message: "Email is required."`), thay vì mã 2 đoạn `Common.InvalidInput` của ASP.NET Core `[Required]`. Dọn dẹp hoàn toàn cơ chế lọc tên tham số action body (`bodyParamNames`, `IsBodyParamEntry`) trong `InvalidModelStateResponseFactory`. Các tham số query/route khi gửi giá trị rỗng (ví dụ `GET /api/users?pageNumber=`) tiếp tục trả về mã `Common.InvalidInput` (`"The value '' is invalid."`).
  - **Cô lập kiểm tra ChangePassword**: `ChangePasswordCommandValidator` tách riêng rule `NotEqual(x => x.CurrentPassword)` với điều kiện `.When(x => !string.IsNullOrEmpty(x.NewPassword))`. Khi `newPassword` thiếu hoặc rỗng, validation chỉ trả về các lỗi bắt buộc và chính sách mật khẩu, không còn kèm mã lỗi `User.NewPassword.SameAsCurrent` gây hiểu nhầm (khi thiếu `newPassword` chỉ trả `User.NewPassword.Required`; khi `newPassword` là chuỗi rỗng trả `User.NewPassword.Required` và 5 lỗi chính sách mật khẩu). Khi `newPassword` có giá trị và trùng với `currentPassword`, tiếp tục trả mã lỗi `User.NewPassword.SameAsCurrent`.
  - **Bắt buộc trường `isActive` (`PUT /api/users/{id}/status`)**: Chuyển `isActive` trong `UpdateUserStatusRequest` và `UpdateUserStatusCommand` sang kiểu `bool?` nullable và bổ sung rule `NotNull()` trong validator với mã `User.IsActive.Required` (`"Active status is required."`). Khi gửi request với body rỗng `{}` hoặc `{"isActive": null}`, API từ chối với HTTP 400 ProblemDetails và trạng thái hoạt động của user trong database được bảo vệ giữ nguyên (không bị vô hiệu hóa ngầm như trước). Gửi chuỗi không hợp lệ `{"isActive": "true"}` trả về HTTP 400 `Common.InvalidInputType`.
  - **Thay đổi Schema `openapi.json`**: Thuộc tính `UpdateUserStatusRequest.properties.isActive` đổi schema kiểu dữ liệu từ `"type": "boolean"` sang `"type": ["null", "boolean"]`, và vẫn nằm trong danh sách `required: ["isActive"]`. Mã băm SHA-256 mới của `src/Api/openapi.json`: `51616F57AAA2425C301199B7C0939F53378A23F44C173E05A5A02427932DF24A` (mã băm trước đó: `74CF22C08F3BF2FC6B75F1657CA78DFA2166030CA6FAE5808C32EE0CFEAA085F`).
  - **Đồng bộ phía Frontend**: Chạy `npm run api:sync` để cập nhật client TypeScript từ `openapi.json` mới; FE cần cập nhật xử lý mã lỗi validation khi thiếu field sang mã 3 đoạn (`User.*.Required`) thay vì `Common.InvalidInput`.

- 💥 **BREAKING** Hợp đồng lỗi và OpenAPI cho Frontend theo Task C-3 (SHA-256 `src/Api/openapi.json`: `74CF22C08F3BF2FC6B75F1657CA78DFA2166030CA6FAE5808C32EE0CFEAA085F`):
  - **operationId mới**: Toàn bộ 11 operation trong API được gắn `operationId` duy nhất theo định dạng `{Controller}_{Action}` (ví dụ: `Auth_Login`, `Auth_Register`, `Users_GetUsers`, `Account_GetMyProfile`) sinh tự động qua transformer `OpenApiOperationIdTransformer`. Thay đổi này làm đổi tên các hàm client API do FE sinh ra (đây là giả định dựa trên cơ chế sinh code client từ openapi.json của các công cụ như `ng-openapi-gen`; FE cần kiểm tra lại tên hàm thực tế sau khi sinh).
  - **Số nguyên chỉ nhận JSON number (Strict)**: Đồng bộ cấu hình `JsonNumberHandling.Strict` cho cả MVC (`AddJsonOptions`) và bộ sinh tài liệu OpenAPI (`ConfigureHttpJsonOptions`). Body JSON gửi số nguyên dạng chuỗi (ví dụ `{"n":"1"}`) sẽ bị từ chối bằng HTTP 400 `Common.InvalidInputType`. Loại bỏ hoàn toàn kiểu `string` khỏi các schema số nguyên trong `openapi.json` (`PaginationMetadata`, `ProblemDetails.status`, tham số query `PageNumber`, `PageSize`). Query string và route params vẫn nhận chuỗi số bình thường.

- ➕ **ADDED** Hợp đồng lỗi và OpenAPI cho Frontend theo Task C-3:
  - **Schema lỗi trong openapi.json**: Bổ sung đầy đủ 4 thuộc tính mở rộng vào schema `ProblemDetails`: `errorCode` (string), `traceId` (string), `errors` (object: string → string[]), `validationErrors` (array: `{ field, code, message }`). Mọi response lỗi 4xx/5xx khai báo media type duy nhất `application/problem+json` trỏ tới `#/components/schemas/ProblemDetails`.
  - **Lỗi framework ngoài controller bất kể Accept**: Bổ sung handler cho `UseStatusCodePages` và `CustomizeProblemDetails` để chuẩn hóa các lỗi framework ngoài controller: Route không tồn tại (404) trả về `Common.EndpointNotFound`, sai method HTTP (405) trả về `Common.MethodNotAllowed`, media type không hỗ trợ (415) trả về `Common.UnsupportedMediaType`. Tất cả đều trả Content-Type `application/problem+json`, `traceId` 32 ký tự hex W3C bất kể giá trị header `Accept` của client (kể cả khi không gửi `Accept`, gửi `text/plain`, `text/html`, `application/json` hay `application/problem+json`), có fallback `Common.UnexpectedError` (5xx) và `Common.InvalidInput` (4xx).
  - **CORS expose Retry-After**: Cấu hình CORS `FrontendPolicy` bổ sung `WithExposedHeaders("Retry-After")` trong khi vẫn duy trì `AllowCredentials`, cho phép client JavaScript/Angular đọc được header `Retry-After` khi nhận phản hồi HTTP 429 Too Many Requests.

- 🔧 **CHANGED** Hợp đồng lỗi và OpenAPI cho Frontend theo Task C-3:
  - **Media type trong openapi.json**: Khai báo `requestBody` và response 2xx có nội dung duy nhất `application/json` (loại bỏ `text/json`, `application/*+json`, `text/plain` khỏi hợp đồng tài liệu). Hành vi runtime giữ nguyên: vẫn chấp nhận `text/json` và `application/*+json` cho request body và trả về `application/json`.
  - **Đồng bộ phía Frontend**: Chạy `npm run api:sync` để tái tạo client TypeScript từ `openapi.json` (SHA-256: `74CF22C08F3BF2FC6B75F1657CA78DFA2166030CA6FAE5808C32EE0CFEAA085F`).

- 💥 **BREAKING** Chuẩn hoá định dạng đường dẫn thuộc tính và phân loại lỗi model binding theo ADR-016 §4:
  - Chuẩn hoá `field` trong `validationErrors` và key trong `errors` sang camelCase chuẩn bằng `PropertyPathNormalizer` (bỏ tiền tố JSON `$` / `$.`, camelCase từng phân đoạn, giữ nguyên chỉ số mảng: `$.Items[0].Name` → `items[0].name`, `$.Email` → `email`). Lỗi ở cấp toàn bộ body trả về `field: ""` thay vì `field: "$"`.
  - Luôn loại bỏ lỗi dư thừa mang tên tham số action `[FromBody]` (như `command: "The command field is required."` hoặc `request`), không đưa vào response; khi thiếu body hoặc body là JSON `null`, gán trường `field: ""` mang thông báo thiếu body.
  - Phân loại chính xác mã lỗi model binding trong `validationErrors[].code`:
    - JSON sai cú pháp: mã `Common.InvalidJsonFormat`, `field: ""`, giữ nguyên thông báo vị trí lỗi từ bộ phân tích JSON (không chứa tên kiểu .NET).
    - Giá trị sai kiểu (trong body JSON hoặc query string/route): mã `Common.InvalidInputType`, thông báo chuẩn hoá cố định `"The value has an invalid type."` (không còn làm lộ tên class .NET nội bộ).
    - Thiếu body hoặc JSON `null`: mã `Common.InvalidInput`, `field: ""`.
    - Còn lại (ví dụ body thiếu hẳn một property bắt buộc: `[Required]` ngầm của kiểu tham chiếu non-nullable): mã `Common.InvalidInput`, đường dẫn đã chuẩn hoá.
  - Hợp đồng `ProblemDetails` giữ nguyên cấu trúc, schema OpenAPI không đổi (`src/Api/openapi.json` giữ nguyên).
  - FE cần: Ánh xạ lỗi vào form theo tên trường camelCase thống nhất giữa lỗi model binding và FluentValidation; xử lý các mã lỗi 2 đoạn `Common.InvalidJsonFormat`, `Common.InvalidInputType`, `Common.InvalidInput` như thông báo chung hoặc thông báo trường.
- 🔧 **CHANGED** Thông báo khóa tài khoản tạm thời (`User.AccountLockedTemporarily` - HTTP 403 Forbidden) theo SPEC feat-auth-account v0.6 (§7):
  - Nội dung thông báo `title` trong ProblemDetails ghi số phút tương ứng với giá trị cấu hình `Security:Lockout:LockoutMinutes` (mặc định 15 phút, ví dụ: "Account is temporarily locked due to too many failed login attempts. Please try again after {minutes} minutes.") cho cả hai nhánh: khi vừa chạm ngưỡng khóa đăng nhập và khi gửi yêu cầu trong thời gian tài khoản đang bị khóa.
  - Mã lỗi định danh không đổi: `errorCode: "User.AccountLockedTemporarily"`.
- 🔧 **CHANGED** Thời hạn token cấu hình được qua `Auth:Tokens` theo SPEC feat-auth-account v0.6 (§7) (mặc định không đổi):
  - `Auth:Tokens:AccessTokenMinutes`: cấu hình thời hạn của access token (mặc định 15 phút, cho phép từ 1 đến 60 phút).
  - `Auth:Tokens:RefreshTokenDays`: cấu hình thời hạn của refresh token và thời gian sống (TTL) tương ứng của các key thu hồi token trên Redis (mặc định 7 ngày, cho phép từ 1 đến 30 ngày).
  - Hợp đồng `AuthResponseDto`, schema OpenAPI và giá trị mặc định được giữ nguyên.
- 🔧 **CHANGED** Kiểm tra cấu hình nghiêm ngặt khi ứng dụng khởi động (`ValidateOnStart`) theo SPEC feat-auth-account v0.6 §4, §7:
  - Ứng dụng dừng khởi động ngay lập tức nếu thiếu hoặc sai bất kỳ cấu hình nào sau đây: `Jwt:Key` (bắt buộc, base64 >= 32 byte), `Jwt:Issuer`, `Jwt:Audience`, `Auth:Tokens:AccessTokenMinutes` (1–60), `Auth:Tokens:RefreshTokenDays` (1–30), `Security:Lockout:MaxFailedAttempts` (>= 1), `Security:Lockout:FailureWindowMinutes` (>= 1), `Security:Lockout:LockoutMinutes` (>= 1), `RequestLogging:SlowRequestThresholdMilliseconds` (>= 1).
  - Thông báo dừng khởi động luôn chỉ rõ tên key cấu hình cụ thể bị sai; loại bỏ các giá trị tự động sửa lỗi (silent fallbacks).
- 🔧 **CHANGED** Thu hồi access token ngay lập tức và theo dõi phiên đăng nhập theo ADR-018 §8 và SPEC feat-auth-account v0.5:
  - Access token cấp mới bổ sung các claim `sid` (Session ID của phiên đăng nhập) và `iat_ms` (thời điểm cấp tính theo Unix milliseconds).
  - Thu hồi hiệu lực ngay lập tức: Access token bị từ chối bằng HTTP 401 Unauthorized ngay khi:
    - Người dùng đăng xuất qua `POST /api/auth/logout`: Thu hồi access token và refresh token của chính phiên đăng nhập đang gọi; các phiên đăng nhập khác của cùng tài khoản trên thiết bị khác vẫn hoạt động bình thường.
    - Đổi mật khẩu thành công qua `POST /api/account/change-password`: Thu hồi toàn bộ access token và refresh token trên mọi phiên đăng nhập của tài khoản; đổi mật khẩu xong FE về màn đăng nhập.
    - Quản trị viên vô hiệu hóa tài khoản (`PUT /api/users/{id}/status` với `isActive = false`) hoặc xóa mềm tài khoản (`DELETE /api/users/{id}`): Thu hồi toàn bộ access token và refresh token trên mọi phiên của tài khoản bị tác động.
    - Phát hiện refresh token cũ bị gửi lại (Token Reuse Detection) trên `POST /api/auth/refresh-token`: Thu hồi toàn bộ phiên đăng nhập của tài khoản.
  - Redis lỗi → endpoint cần đăng nhập trả 500 `Common.UnexpectedError`.
  - Tương thích ngược: Access token cũ lưu hành trước phiên bản này (thiếu claim `sid` hoặc `iat_ms`) sẽ nhận HTTP 401 Unauthorized. Phía Frontend chỉ cần thực hiện làm mới token qua `POST /api/auth/refresh-token` một lần để nhận cặp token mới.
  - Schema OpenAPI, route, HTTP method và shape response DTO không thay đổi (giữ nguyên hợp đồng `openapi.json`).
- ➕ **ADDED** Khai báo đầy đủ response lỗi OpenAPI (`[ProducesResponseType(typeof(ProblemDetails), ...)]`) cho các action theo ADR-003, ADR-014, ADR-018 và `.rules/api-contract.md`:
  - `POST /api/auth/login`: bổ sung HTTP 409 Conflict (nhánh dọn refresh token hết hạn có thể xung đột lưu qua UoW).
  - `POST /api/auth/logout`: bổ sung HTTP 400 Bad Request, 401 Unauthorized, 409 Conflict.
  - `GET /api/account/me`: bổ sung HTTP 401 Unauthorized.
  - `PUT /api/account/me`: bổ sung HTTP 401 Unauthorized, 404 Not Found, 409 Conflict.
  - `POST /api/account/change-password`: bổ sung HTTP 401 Unauthorized, 404 Not Found, 409 Conflict.
  - `GET /api/users`: bổ sung HTTP 401 Unauthorized.
  - `GET /api/users/{id}`: bổ sung HTTP 400 Bad Request, 401 Unauthorized, 403 Forbidden.
  - `PUT /api/users/{id}/status`: bổ sung HTTP 401 Unauthorized, 403 Forbidden, 409 Conflict.
  - `DELETE /api/users/{id}`: bổ sung HTTP 401 Unauthorized, 403 Forbidden, 409 Conflict.
  - Toàn bộ body lỗi khai báo chuẩn `ProblemDetails`. Thay đổi chỉ bổ sung metadata tài liệu OpenAPI, giữ nguyên mã/body thành công, route, HTTP method và toàn bộ hành vi xử lý của mọi action.
  - Phía Frontend: Chạy `npm run api:sync` để đồng bộ hợp đồng TypeScript types mới nhất từ `openapi.json`.
- ➕ **ADDED** Response HTTP 409 Conflict trên `POST /api/auth/refresh-token`:
  - Trả về ProblemDetails với `errorCode: "Common.ConcurrencyConflict"` khi có hai hoặc nhiều yêu cầu làm mới gửi đồng thời với cùng một refresh token (nhánh lưu sau nhận 409 qua optimistic concurrency).
  - Yêu cầu phía Frontend (SPEC auth §4): FE chỉ được có một lần làm mới đang chạy tại một thời điểm trên mọi tab (single-flight), lưu cặp token mới ở nơi mọi tab cùng đọc. Nhận 409 từ `refresh-token` thì không gửi lại token cũ mà chờ và dùng token do lần làm mới kia lưu. Gửi lại token cũ sau khi nó đã xoay vòng là reuse → mọi phiên của user bị thu hồi (§3).
- 🔧 **CHANGED** `traceId` trong ProblemDetails: Chuẩn hóa định dạng giá trị `traceId` trả về sang chuẩn W3C 32 ký tự hex (`Activity.Current.TraceId`, ví dụ `4bf92f3577b34da6a3ce929d0e0e4736`) thay vì chuỗi W3C Id đầy đủ (`00-…-…-00`). Schema OpenAPI không đổi (`traceId: string`).
- ➕ **ADDED** `User.CannotDeactivateSelf` (HTTP 400 Bad Request) trên `PUT /api/users/{id}/status`:
  - Chặn quản trị viên tự vô hiệu hóa tài khoản của chính mình (`id == currentUser.Id && !isActive`).
  - Trả về ProblemDetails với `errorCode: "User.CannotDeactivateSelf"`.

<!--
Ví dụ định dạng — xoá khi bắt đầu ghi thật:

### 2026-03-20
- 💥 **BREAKING** `GET /api/orders` — đổi `orderList` → `items` để thống nhất shape phân trang
  - FE cần: chạy `npm run api:sync`, sửa chỗ đọc `res.orderList`
  - Commit: abc1234
- ➕ **ADDED** `POST /api/orders/{id}/cancel` — huỷ đơn, trả 409 nếu đơn đã giao
- 🔧 **CHANGED** `OrderDto.note` — nới max length 200 → 500
-->

### 2026-09-24

- 💥 **BREAKING** `POST /api/auth/login`, `POST /api/auth/refresh-token` — Chuyển HTTP Status Code của 3 mã lỗi xác thực từ 400 (Bad Request) sang 401 (Unauthorized) theo ADR-018:
  - `User.InvalidCredentials` (khi email hoặc mật khẩu không đúng): trả 401 thay vì 400.
  - `Auth.InvalidRefreshToken` (khi refresh token không hợp lệ hoặc đã bị thu hồi): trả 401 thay vì 400.
  - `Auth.RefreshTokenReused` (khi phát hiện refresh token đã thu hồi bị gửi lại): trả 401 thay vì 400.
  - FE cần: Cập nhật HTTP interceptor / auth guard để xử lý mã 401 cho các trường hợp xác thực thất bại hoặc phiên hết hạn. Chuỗi mã lỗi trong trường `errorCode` của ProblemDetails được giữ nguyên.
- ➕ **ADDED** HTTP 429 Too Many Requests và mã lỗi `Common.TooManyRequests` — Áp dụng Rate Limiting bảo vệ các endpoint xác thực theo IP client (ADR-018):
  - `POST /api/auth/login` (mặc định 30 req / 60 giây)
  - `POST /api/auth/refresh-token` (mặc định 60 req / 60 giây)
  - `POST /api/auth/register` (mặc định 20 req / 60 giây)
  - Khi vượt hạn mức, API trả về HTTP 429 ProblemDetails (`type: https://datatracker.ietf.org/doc/html/rfc9457`, `errorCode: "Common.TooManyRequests"`) kèm header `Retry-After` (số giây cần chờ).
  - FE cần: Hiển thị thông báo phù hợp khi gặp lỗi 429 và có thể đọc header `Retry-After` để hiển thị thời gian chờ.
- 💥 **BREAKING** `validationErrors[].code` — Chuẩn hóa mã lỗi validation từng field sang định dạng 3 đoạn `{Aggregate}.{Field}.{Rule}` theo ADR-016 (trước đây trả về tên validator nội bộ của FluentValidation như `NotEmptyValidator`, `EmailValidator`).
  - FE cần: Cập nhật bảng dịch i18n tra cứu theo mã lỗi 3 đoạn mới. Các mã model binding do ASP.NET sinh (`Common.InvalidJsonFormat`, `Common.InvalidInputType`, `Common.InvalidInput`) vẫn giữ 2 đoạn.
  - Danh mục 26 mã lỗi validation mới được hỗ trợ:
    - `User.Email.Required`
    - `User.Email.InvalidFormat`
    - `User.Email.TooLong`
    - `User.Password.Required`
    - `User.Password.TooShort`
    - `User.Password.MissingUppercase`
    - `User.Password.MissingLowercase`
    - `User.Password.MissingDigit`
    - `User.Password.MissingSpecialChar`
    - `User.FullName.Required`
    - `User.FullName.TooLong`
    - `User.PhoneNumber.TooLong`
    - `User.PhoneNumber.InvalidFormat`
    - `User.CurrentPassword.Required`
    - `User.NewPassword.Required`
    - `User.NewPassword.TooShort`
    - `User.NewPassword.MissingUppercase`
    - `User.NewPassword.MissingLowercase`
    - `User.NewPassword.MissingDigit`
    - `User.NewPassword.MissingSpecialChar`
    - `User.NewPassword.SameAsCurrent`
    - `Auth.RefreshToken.Required`
    - `User.Id.Required`
    - `Common.PageNumber.OutOfRange`
    - `Common.PageSize.OutOfRange`
    - `Common.SearchTerm.TooLong`

### 2026-09-22

- ➕ **ADDED** `POST /api/auth/register` — Đăng ký tài khoản người dùng mới (vai trò mặc định Customer - tạm thời), trả về `201 Created` kèm id người dùng.
- ➕ **ADDED** `POST /api/auth/login` — Đăng nhập hệ thống, trả về `200 OK` kèm `AuthResponseDto` (`accessToken`, `refreshToken`, `expiresAt`, `role`). Khóa tài khoản 15 phút nếu nhập sai liên tiếp 5 lần.
- ➕ **ADDED** `POST /api/auth/refresh-token` — Làm mới cặp token với cơ chế xoay vòng (token rotation) và phát hiện token bị đánh cắp (reuse detection).
- ➕ **ADDED** `POST /api/auth/logout` — Đăng xuất, thu hồi refresh token của phiên hiện tại.
- ➕ **ADDED** `GET /api/account/me` — Lấy thông tin hồ sơ người dùng hiện tại từ JWT (`UserProfileDto`).
- ➕ **ADDED** `PUT /api/account/me` — Cập nhật thông tin cá nhân (`FullName`, `PhoneNumber`).
- ➕ **ADDED** `POST /api/account/change-password` — Đổi mật khẩu tài khoản và thu hồi toàn bộ refresh token khác của tài khoản đó.
- ➕ **ADDED** `GET /api/users` — [Admin] Xem danh sách người dùng phân trang `PaginatedList<UserDto>`.
- ➕ **ADDED** `GET /api/users/{id}` — [Admin] Xem thông tin chi tiết một người dùng.
- ➕ **ADDED** `PUT /api/users/{id}/status` — [Admin] Khóa hoặc kích hoạt lại tài khoản người dùng (`IsActive`).
- ➕ **ADDED** `DELETE /api/users/{id}` — [Admin] Xóa mềm người dùng (`Soft Delete`), cấm Admin tự xóa chính mình.
- 🔧 **CHANGED** `PaginatedList<T>`: Gom các trường thông tin phân trang (`pageNumber`, `pageSize`, `totalCount`, `totalPages`, `hasPreviousPage`, `hasNextPage`) vào object lồng `metadata` thay vì để phẳng ở root level (`{ items, metadata }`). FE đọc thông tin phân trang từ `res.metadata`.
- 🔧 **CHANGED** `OpenAPI`: Bổ sung `OpenApiOperationSecurityTransformer` tự động gắn `SecurityRequirement` (JWT Bearer) cho toàn bộ các endpoint yêu cầu `[Authorize]`, giúp Swagger UI hiển thị ổ khóa và gửi kèm Header Authorization chuẩn xác.

---

## Quy ước dành cho AI agent

Khi bạn sửa bất kỳ thứ gì thuộc các mục sau, **bắt buộc** thêm entry vào phần "Chưa phát hành":

- Tên hoặc kiểu của property trong DTO/response
- Thêm/xoá/đổi route endpoint
- Đổi mã lỗi hoặc điều kiện trả lỗi
- Đổi enum (thêm giá trị, đổi tên giá trị)
- Đổi field bắt buộc/không bắt buộc trong request

Không chắc thay đổi có breaking không → ghi vào, đánh dấu 💥, để người dùng quyết định.
Ghi thừa thì tốn 30 giây. Ghi thiếu thì FE hỏng lúc demo.
