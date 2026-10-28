# SPEC — Hợp Đồng Tiêu Thụ Đầu Ra & Kiểm Định Chất Lượng (Contract Fulfillment & QC - feat-contract-fulfillment)

> Version: 1.0.0 | Owner: Backend Team | Ngày: 2026-10-27  
> Status: APPROVED — Công bố theo Duyệt Navigator 2026-10-27 trong plan `T-20261020-domain-model-persistence` và review `BE-domain-batch7-spec-audit-contract-acceptance-2026-10-27.md`; kế thừa proposal §15.43 và nghiệm thu S1–S7/R1–R3/A1. Nội dung đặc tả được duyệt với dependency mở; không chứng nhận audit compliance, triển khai hoặc kiểm chứng runtime đã đạt.  
> Review: Nội dung đã được Navigator duyệt ngày 2026-10-27; task tổng giữ REVIEW, chưa cấp quyền triển khai. Commit: chưa thực hiện vì Git bị cấm trong lượt công bố này.  
> Ghi chú delta F6 (2026-10-27): Đồng bộ hợp đồng lỗi kiểm định QC theo quyết định người dùng đã chốt (`DeliveryLot.InvalidStatusForInspection` khi Status != Delivered và `DeliveryLot.QualityResultRequired` khi kết luận QC trống/whitespace). Delta SPEC đang chờ Navigator kiểm tra, chưa nghiệm thu triển khai; giữ nguyên Version 1.0.0 và nền APPROVED đã công bố trước đó.  

---

> ℹ️ **Phạm vi tài liệu:** Đây là bản đặc tả kỹ thuật cấp phân hệ (SPEC) cho phạm vi **Domain & Persistence** của 8 thực thể thuộc Phân hệ Hợp Đồng Tiêu Thụ Đầu Ra & Kiểm Định Chất Lượng (FE-02), bao gồm:
> - **Aggregate Root 1:** `OutputContract` (Hợp đồng tiêu thụ với doanh nghiệp thu mua / thương lái).
> - **Child Entity 1:** `ContractItem` (Mặt hàng quả theo hợp đồng tiêu thụ).
> - **Aggregate Root 2:** `OrchardSupplyRequest` (Thông báo nhu cầu thu mua phát chung tới các vườn).
> - **Child Entity 2:** `SupplyRequestItem` (Chi tiết mặt hàng quả cần thu mua trong thông báo).
> - **Associative Entity 3:** `OutputCommitment` (Cam kết sản lượng cung ứng của Vườn thành viên theo từng mặt hàng yêu cầu).
> - **Associative Entity 4:** `ContractAllocation` (Chỉ tiêu phân bổ sản lượng chính thức cho Vườn thành viên theo từng mặt hàng yêu cầu).
> - **Child Entity 5:** `SupplementaryRequest` (Yêu cầu bổ sung sản lượng bù phần thiếu hụt cho mặt hàng hợp đồng).
> - **Aggregate Root 3:** `DeliveryLot` (Lô hàng quả do vườn giao về điểm tập kết kèm kết quả kiểm định chất lượng QC).
>
> Toàn bộ các phần về MediatR CQRS Handlers, DTOs, AutoMapper Mapping Profiles, API Controllers, Background Jobs, và điều phối khóa đồng thời (concurrency locking) thuộc tầng Application orchestration được phân định rõ và hoãn lại cho các phase tiếp theo.

---

## 1. Bối cảnh & Mục tiêu

- **Bối cảnh:** Phân hệ Hợp đồng Tiêu thụ Đầu ra & Kiểm định Chất lượng (`feat-contract-fulfillment`) quản lý toàn bộ chuỗi mắt xích bao tiêu sản phẩm nông nghiệp của Hợp tác xã (HTX): từ khi ký kết hợp đồng thương mại với doanh nghiệp thu mua bên ngoài, phát thông báo nhu cầu thu mua tới các vườn thành viên, tiếp nhận cam kết sản lượng từ các vườn, phân bổ chỉ tiêu giao hàng chính thức, phát yêu cầu giao hàng bổ sung nếu có thiếu hụt sản lượng, đến việc tiếp nhận và kiểm định chất lượng (QC) từng lô hàng quả giao về kho tập kết của HTX trước khi bàn giao một lần cuối cùng cho người mua (tuân thủ `GBR-27`, `GBR-28`, `GBR-29`, `GBR-31`, `GBR-32`, `GBR-33`, và các use case `UC-023`, `UC-024`, `UC-025`, `UC-026`, `UC-027`, `UC-028`, `UC-029`, `UC-030`, `UC-031`, `UC-032`).
- **Kế thừa nền tảng đã nghiệm thu:** Kế thừa danh mục Loại quả `FruitTypes`, Giống cây `Varieties`, Đơn vị tính `Units`, Vườn thành viên `MemberOrchards`, Khu vực canh tác `Zones`, Mùa vụ `CropSeasons`, và Nhật ký thu hoạch `HarvestRecords` (Đợt 6).
- **Mục tiêu phân hệ FE-02:**
  1. **Quản lý Hợp Đồng Tiêu Thụ Đầu Ra (`OutputContract` & `ContractItem`):**
     - Quản lý hợp đồng thương mại ký với Người mua (`BuyerName` là đối tác thương mại ngoài).
     - Lưu trữ ngày ký (`SigningDate` kiểu `date`), ngày hết hạn (`ExpiryDate` kiểu `date`, bảo đảm invariant `ExpiryDate >= SigningDate`).
     - Mỗi hợp đồng gồm nhiều dòng mặt hàng (`ContractItem`). Mỗi dòng xác định: Loại quả bắt buộc (`FruitTypeId`), Giống cây tùy chọn (`VarietyId` nullable), Tiêu chuẩn chất lượng dạng văn bản bắt buộc (`QualityCriteria` NOT NULL, `nvarchar(1000)` per Quyết định A), Hạng quả thương mại (`Grade` nullable, `nvarchar(100)` per proposal P:20904), Sản lượng yêu cầu (`RequiredQuantity`), Đơn giá thỏa thuận (`AgreedUnitPrice >= 0` per proposal P:20906), Đơn vị tính (`UnitId`), Hạn giao hàng (`DeliveryDeadline` kiểu `date`), và Sản lượng thực giao cho người mua (`QuantityDeliveredToBuyer >= 0`).
     - **Bác bỏ Unique Index sai lầm:** Tuyệt đối không áp Unique Index trên `(OutputContractId, VarietyId)` để hỗ trợ hợp đồng có nhiều dòng cùng giống nhưng khác tiêu chuẩn chất lượng, khác hạng hoặc khác hạn giao hàng (`R5`).
     - **Vòng đời hợp đồng tối giản (Quyết định A):** Quản lý đúng 2 trạng thái: `Open` và `Completed`. Không mở rộng trạng thái `Terminated` khi chưa có đặc tả từ BMAD.
     - **Điều kiện Bàn Giao Cuối và Hoàn Tất Hợp Đồng (Single Final Buyer Handover per S3 & UC-031:397-401):**
       * Hợp đồng chỉ được chuyển sang `Completed` sau khi đã thực hiện một lần bàn giao cuối cho người mua (`Single Final Handover`).
       * Tại bước bàn giao cuối và hoàn tất hợp đồng, Domain & Persistence bắt buộc ghi nhận:
         1. Ngày bàn giao cuối (`HandoverDate` kiểu `date`, NOT NULL khi hoàn tất per proposal P:20819 và `UC-031:399`; không ép ràng buộc so ngày `HandoverDate >= SigningDate` tự thêm để tránh chặn các trường hợp backfill hợp lệ).
         2. Sản lượng thực tế bàn giao cho người mua trên từng dòng mặt hàng (`QuantityDeliveredToBuyer >= 0`).
         3. Tham chiếu liên kết hồ sơ/chứng từ bàn giao tổng thể (`FinalHandoverDocumentRef` nullable, liên kết hóa đơn/biên bản bàn giao).
         4. Toàn bộ các dòng mặt hàng đều đạt đủ sản lượng kiểm định đạt chuẩn: `SUM(DeliveryLot.AcceptedQuantity) >= RequiredQuantity`.
         5. Không còn bất kỳ lô hàng nào của hợp đồng đang ở trạng thái chờ kiểm định (`pending QC`, tức `Status == Delivered`).
       * Sau khi đã `Completed`, khóa bất biến hợp đồng và cấm tạo thêm bất kỳ lô hàng giao nào liên quan (`UC-031`).
  2. **Thông Báo Nhu Cầu & Cam Kết Cung Ứng (`OrchardSupplyRequest`, `SupplyRequestItem`, `OutputCommitment`):**
     - HTX phát thông báo nhu cầu thu mua chung tới toàn thể các vườn thành viên (`OrchardSupplyRequest` không mang `MemberOrchardId`).
     - Vòng đời thông báo nhu cầu: `Draft = 1` $\rightarrow$ `Published = 2` (kèm ngày phát hành `PublishedDate` kiểu `date`).
     - Mỗi thông báo chứa chi tiết từng mặt hàng (`SupplyRequestItem`) gắn với `ContractItemId`, có số lượng cần thu mua (`QuantityNeeded`), tiêu chuẩn chất lượng (`QualityCriteria` NOT NULL, `nvarchar(1000)`), hạn phản hồi cam kết (`ResponseDeadline` kiểu `date`), và hạn giao hàng (`DeliveryDeadline` kiểu `date`). Invariant bắt buộc: `ResponseDeadline <= DeliveryDeadline` (`R3`, `UC-024`).
     - **Cam Kết Sản Lượng & Quyền Điều Chỉnh/Rút (Revise & Withdraw per S2 & GBR-28):**
       * Vườn thành viên gửi cam kết sản lượng (`OutputCommitment`) độc lập theo từng `SupplyRequestItemId` trong thời hạn phản hồi (`CommitmentDate <= ResponseDeadline`, `UC-025`).
       * Trước khi hết hạn phản hồi (`current date <= ResponseDeadline`), Vườn thành viên có toàn quyền điều chỉnh số lượng cam kết (`revise`) hoặc rút lại cam kết (`withdraw`) (`GBR-28`, `UC-026`).
       * Mọi thao tác điều chỉnh hoặc rút cam kết phải được ghi nhận lịch sử biến động dữ liệu `ChangeHistory` trong cùng transaction per ADR-021.
  3. **Phân Bổ Chỉ Tiêu Sản Lượng (`ContractAllocation`):**
     - HTX phân bổ chỉ tiêu giao hàng chính thức (`AllocatedQuantity >= 0`) cho từng vườn thành viên theo từng `SupplyRequestItemId` (`UC-027`), kèm ngày phân bổ (`AllocationDate` kiểu `date`).
     - Khóa ngoại và chỉ mục duy nhất xác lập chuẩn xác trên cặp `(MemberOrchardId, SupplyRequestItemId)`.
     - **Khử bỏ trường lưu trữ trùng lặp (Quyết định A):** Không lưu trường counter `AcceptedQuantity` trên bảng `ContractAllocations` để loại trừ triệt để nguy cơ trôi lệch dữ liệu (data drift). Tiến độ giao hàng của từng vườn được tính toán trực tiếp thông qua `SUM(DeliveryLot.AcceptedQuantity)` của vườn đó.
  4. **Yêu Cầu Bổ Sung Hàng Bù Thiếu (`SupplementaryRequest`):**
     - Khi một dòng hợp đồng có nguy cơ hoặc thực tế bị thiếu hụt sản lượng đạt chuẩn so với mục tiêu (`AcceptedQuantity < RequiredQuantity`), HTX phát yêu cầu giao hàng bổ sung tới một vườn cụ thể (`UC-030`), kèm ngày yêu cầu (`RequestDate` kiểu `date`) và hạn giao hàng (`DeliveryDeadline` kiểu `date`).
     - **Bảo toàn mục tiêu hợp đồng:** Số lượng bổ sung (`AdditionalQuantity`) là lượng hàng giao bù để đủ mục tiêu ban đầu, tuyệt đối không cộng dồn làm tăng `RequiredQuantity` của hợp đồng (`R4`).
     - **Shortage Guard:** Nghiêm cấm tạo `SupplementaryRequest` nếu mặt hàng hợp đồng đã đủ sản lượng đạt chuẩn (`AcceptedQuantity >= RequiredQuantity`).
  5. **Giao Nhận Lô Hàng & Kiểm Định Chất Lượng QC (`DeliveryLot`):**
     - Vườn thành viên giao từng lô hàng quả (`DeliveryLot`) về điểm tập kết của HTX kèm thông tin xuất xứ mùa vụ (`CropSeasonId`), khu vực (`ZoneId`), và bản ghi thu hoạch nguồn tùy chọn (`HarvestRecordId` nullable) (`UC-028`).
     - **Điều Kiện Tiên Quyết Giao Hàng (Delivery Eligibility Precondition — Sửa G3):** Vườn thành viên chỉ được tạo lô giao hàng khi có `ContractAllocation` hợp lệ cho mặt hàng yêu cầu HOẶC có `SupplementaryRequest` đang mở (`Open`) thuộc đúng vườn và đúng mặt hàng hợp đồng.
     - **Ràng Buộc Xuất Xứ Nghiêm Ngặt & Context Validation (Cross-context Equality per S5 & R2):**
       * `CropSeason.ZoneId == DeliveryLot.ZoneId` (Mùa vụ canh tác phải thuộc đúng khu vực canh tác của lô hàng).
       * `CropSeason.Zone.MemberOrchardId == DeliveryLot.MemberOrchardId` (Khu vực và mùa vụ phải thuộc quyền sở hữu của vườn giao hàng).
       * Nếu có đính kèm bản ghi thu hoạch (`HarvestRecordId != null`): Bắt buộc `HarvestRecord.CropSeasonId == DeliveryLot.CropSeasonId` và `HarvestRecord.ZoneId == DeliveryLot.ZoneId`. Quyền sở hữu vườn của bản ghi thu hoạch được bảo đảm fail-closed qua thực thể context đã nạp: `CropSeason.ZoneId == DeliveryLot.ZoneId` và `CropSeason.Zone.MemberOrchardId == DeliveryLot.MemberOrchardId` (loại bỏ tham chiếu thuộc tính không tồn tại `HarvestRecord.MemberOrchardId` vì `HarvestRecord` chỉ chứa `CropSeasonId` và `ZoneId` per Batch 6).
       * Nếu giao theo diện bổ sung (`SupplementaryRequestId != null`): Bắt buộc `SupplementaryRequest.MemberOrchardId == DeliveryLot.MemberOrchardId`, `SupplyRequestItem.ContractItemId == SupplementaryRequest.ContractItemId`, và `SupplementaryRequest.Status == Open`.
     - **Cơ Chế Nạp Context Đáng Tin Cậy (Trusted Context Resolution — Sửa G3):** Tầng Application nạp context theo ID từ Persistence; Domain thẩm định các thực thể context theo nguyên tắc fail-closed (từ chối khi null hoặc mismatch ID), không tin cậy cờ boolean tự khai từ caller.
     - **Bảo Toàn Khối Lượng QC & Scale Guard Trước Mutation (QC Mass Conservation per S5 & R6):**
       * Trước khi thay đổi trạng thái hoặc gán giá trị kiểm định, hệ thống kiểm tra các điều kiện tiên quyết và tính toàn vẹn:
         1. Trạng thái lô hàng bắt buộc phải là `Delivered`: Nếu `DeliveryLot.Status != Delivered` (lô hàng đã ở trạng thái `Inspected` hoặc trạng thái không hợp lệ), hệ thống từ chối ngay lập tức với lỗi `DeliveryLotErrors.InvalidStatusForInspection` (HTTP 400), giữ nguyên vẹn toàn bộ dữ liệu lô hàng và kết quả QC đã có (bảo đảm tính bất biến, cấm kiểm định lại lần hai).
         2. Kết luận chất lượng kiểm định `QualityResult` bắt buộc không được để trống: Nếu `qualityResult` bị null, rỗng hoặc chỉ chứa khoảng trắng, hệ thống từ chối trước mutation với lỗi `DeliveryLotErrors.QualityResultRequired` (HTTP 400), giữ nguyên dữ liệu lô hàng.
         3. Kiểm tra guard scale $\le 4$ và phạm vi hợp lệ của `AcceptedQuantity` và `RejectedQuantity`. Nếu có bất kỳ vi phạm nào về scale, range, hoặc không thỏa mãn phương trình bảo toàn số học chính xác:
            $$\text{AcceptedQuantity} + \text{RejectedQuantity} == \text{DeliveredQuantity}$$
            hệ thống từ chối ngay lập tức với lỗi `DeliveryLotErrors.MassConservationViolation` (HTTP 400), trạng thái của `DeliveryLot` được **giữ nguyên vẹn ở `Delivered`**, tuyệt đối không thực hiện mutation dở dang.
       * Khi kiểm định hợp lệ: Chuyển trạng thái sang `Inspected`, ghi nhận kết luận chất lượng (`QualityResult` bắt buộc có nội dung), phân hạng quả thực tế (`Grade`), thời điểm kiểm định `InspectedAt` (UTC) và người kiểm định `InspectedBy`.
       * Nếu có sản lượng bị loại (`RejectedQuantity > 0`), bắt buộc phải ghi nhận lý do từ chối (`RejectionReason`) (`GBR-29`, `UC-029`).
       * **Accepted-only Fulfillment:** Chỉ sản lượng đạt chuẩn `AcceptedQuantity` được tính vào tiến độ thực hiện hợp đồng; sản lượng bị loại `RejectedQuantity` vẫn thuộc về tổng sản lượng thu hoạch của vườn (Batch 6) và không bị xóa bỏ.

---

## 2. Actor & Quyền

| Actor | Quyền hạn được phép trong nghiệp vụ |
| :--- | :--- |
| **Đại diện Hợp tác xã (`CooperativeRepresentative`)** | - Tạo hợp đồng tiêu thụ (`OutputContract`) với đầy đủ ngày ký, ngày hết hạn (`ExpiryDate >= SigningDate`), và các dòng mặt hàng (`ContractItem`) (`UC-023`).<br>- Phát hành thông báo nhu cầu thu mua (`OrchardSupplyRequest` chuyển sang `Published`, kèm `PublishedDate`) tới các vườn (`UC-024`).<br>- Phân bổ chỉ tiêu giao hàng chính thức (`ContractAllocation`, kèm `AllocationDate`) cho từng vườn (`UC-027`).<br>- Phát yêu cầu giao bù thiếu hụt (`SupplementaryRequest`, kèm `RequestDate`) cho vườn thành viên khi mặt hàng còn thiếu sản lượng (`UC-030`).<br>- Thực hiện kiểm định chất lượng (`Inspect`) lô hàng quả, ghi nhận sản lượng đạt/loại, kết luận QC (`QualityResult`), phân hạng (`Grade`), và lý do loại (`UC-029`).<br>- Thực hiện bàn giao cuối và đóng hoàn tất hợp đồng (`Complete`) khi đủ điều kiện nghiệm thu, ghi nhận `HandoverDate`, `QuantityDeliveredToBuyer`, và liên kết hồ sơ bàn giao (`UC-031`). |
| **Chủ vườn (`OrchardOwner`)** | - Xem thông báo nhu cầu thu mua (`OrchardSupplyRequest`) của HTX (lưu ý: Không được xem đơn giá thỏa thuận `AgreedUnitPrice` hay thông tin đối tác thương mại của hợp đồng).<br>- Gửi cam kết sản lượng cung ứng (`OutputCommitment`) cho vườn của mình trong thời hạn phản hồi (`UC-025`).<br>- Điều chỉnh hoặc rút cam kết sản lượng trước khi hết hạn phản hồi (`CommitmentDate <= ResponseDeadline`); ghi nhận `ChangeHistory` trong cùng transaction (ADR-021, `UC-026`).<br>- Xem chỉ tiêu phân bổ chính thức (`ContractAllocation`) và yêu cầu giao bù (`SupplementaryRequest`) gửi đích danh cho vườn mình.<br>- Tạo phiếu giao lô hàng quả (`DeliveryLot`) giao về điểm tập kết của HTX với đầy đủ xuất xứ khu vực, mùa vụ (`UC-028`).<br>- Xem kết quả kiểm định chất lượng (QC) của các lô hàng thuộc vườn mình (`UC-032`). |

**Bảo Mật Thương Mại (Commercial Secrecy per S6):**
- Thông tin hợp đồng thương mại (`BuyerName`, `AgreedUnitPrice`, tổng giá trị hợp đồng) là tài sản bảo mật của Ban quản trị HTX, phục vụ quản lý doanh thu và phân phối lợi nhuận chung.
- Vườn thành viên (Chủ vườn) chỉ tiếp cận thông báo nhu cầu thu mua (`OrchardSupplyRequest`) và các chi tiết kỹ thuật (`QuantityNeeded`, `QualityCriteria`, thời hạn giao nhận). Hệ thống tuyệt đối không công bố `AgreedUnitPrice` hay điều khoản thương mại của người mua cho các vườn trong các API/DTO hướng vườn.

**Actor KHÔNG thuộc phạm vi:**
- Người mua / Doanh nghiệp thu mua (`Buyer / Customer`): Là đối tác thương mại ngoài, không có tài khoản trong hệ thống; thông tin người mua lưu dưới dạng văn bản (`BuyerName`) trên hợp đồng.
- Người dùng chưa đăng nhập (Anonymous): Bị từ chối hoàn toàn (401 Unauthorized).

---

## 3. Yêu cầu chức năng (EARS)

### Luôn đúng (Ubiquitous)

- THE hệ thống SHALL tổ chức phân hệ FE-02 thành đúng **3 Aggregate Roots**, **3 Child Entities**, và **2 Associative Entities**:
  1. `OutputContract` (Aggregate Root, quản lý child entity `ContractItem`).
  2. `ContractItem` (Child entity gắn với `OutputContract`, quản lý child entity `SupplementaryRequest`).
  3. `OrchardSupplyRequest` (Aggregate Root, quản lý child entity `SupplyRequestItem`).
  4. `SupplyRequestItem` (Child entity gắn với `OrchardSupplyRequest`).
  5. `OutputCommitment` (Associative entity gắn với `MemberOrchardId` và `SupplyRequestItemId`).
  6. `ContractAllocation` (Associative entity gắn với `MemberOrchardId` và `SupplyRequestItemId`).
  7. `SupplementaryRequest` (Child entity gắn với `ContractItemId`, trỏ `MemberOrchardId`).
  8. `DeliveryLot` (Aggregate Root, trỏ `MemberOrchardId`, `SupplyRequestItemId`, `CropSeasonId`, `ZoneId`, `HarvestRecordId`, `SupplementaryRequestId`).
- THE hệ thống SHALL sử dụng `uniqueidentifier` (`Guid`, `ValueGeneratedNever`) cho toàn bộ Primary Key của 8 thực thể.
- THE hệ thống SHALL áp dụng độ chính xác số học chuẩn theo ADR-019:
  - `decimal(18,2)` cho các trường tiền tệ: `AgreedUnitPrice`.
  - `decimal(18,4)` cho toàn bộ các trường khối lượng và sản lượng quả: `RequiredQuantity`, `QuantityDeliveredToBuyer`, `QuantityNeeded`, `CommittedQuantity`, `AllocatedQuantity`, `AdditionalQuantity`, `DeliveredQuantity`, `AcceptedQuantity`, `RejectedQuantity`.
- THE hệ thống SHALL lưu trữ tiêu chuẩn chất lượng `QualityCriteria` dưới dạng văn bản bắt buộc `nvarchar(1000)` NOT NULL trên `ContractItem` và `SupplyRequestItem` (Quyết định A & S2).
- THE hệ thống SHALL phân định rõ ràng kiểu ngày và thời gian theo `.rules/datetime.md`:
  - Kiểu ngày nghiệp vụ thuần túy (`DateOnly` trong C# / `date` trong SQL Server) cho các mốc lịch: `SigningDate`, `ExpiryDate`, `HandoverDate`, `DeliveryDeadline`, `PublishedDate`, `ResponseDeadline`, `CommitmentDate`, `AllocationDate`, `RequestDate`, `DeliveryDate` (per proposal P:21022 và conceptual:310). Domain nhận ngày hiện tại từ ngoài, không tự mở background job.
  - Kiểu thời điểm UTC (`DateTimeOffset` trong C# / `datetimeoffset` trong SQL Server) cho audit tracking (`CreatedAt`, `ModifiedAt`), thời điểm nộp cam kết (`CommittedAt`), thời điểm giao hàng (`DeliveredAt`), và thời điểm kiểm định (`InspectedAt`).

### Theo sự kiện (Event-driven)

- WHEN Đại diện HTX tạo mới hợp đồng tiêu thụ, THE hệ thống SHALL khởi tạo `OutputContract` ở trạng thái `Open`, thiết lập `SigningDate` và `ExpiryDate` thỏa mãn `ExpiryDate >= SigningDate`, cùng danh mục các dòng `ContractItem` (`UC-023`).
- WHEN Đại diện HTX phát hành thông báo nhu cầu thu mua (`Publish`), THE hệ thống SHALL chuyển trạng thái `OrchardSupplyRequest` từ `Draft` sang `Published`, cập nhật `PublishedDate` kiểu `date`, với các dòng `SupplyRequestItem` liên kết với `ContractItemId` tương ứng và thỏa mãn invariant `ResponseDeadline <= DeliveryDeadline` (`UC-024`).
- WHEN Chủ vườn gửi cam kết sản lượng, THE hệ thống SHALL tạo `OutputCommitment` với `CommittedQuantity > 0`, `CommitmentDate` kiểu `date`, với điều kiện thời điểm cam kết không vượt quá hạn phản hồi của mặt hàng: `CommitmentDate <= ResponseDeadline` (`UC-025`).
- WHEN Chủ vườn điều chỉnh hoặc rút cam kết sản lượng (`Revise / Withdraw Commitment`), THE hệ thống SHALL cho phép cập nhật hoặc hủy cam kết với điều kiện `currentDate <= ResponseDeadline`, đồng thời ghi nhận bản ghi `ChangeHistory` trong cùng transaction per ADR-021 (`UC-026`).
- WHEN Đại diện HTX phân bổ chỉ tiêu, THE hệ thống SHALL tạo `ContractAllocation` với `AllocatedQuantity >= 0` (cho phép `= 0` đối với vườn không được giao chỉ tiêu) và ghi nhận `AllocationDate` kiểu `date` (`UC-027`).
- WHEN Đại diện HTX tạo yêu cầu giao hàng bổ sung, THE hệ thống SHALL tạo `SupplementaryRequest` ở trạng thái `Open` với `AdditionalQuantity > 0`, `RequestDate` kiểu `date`, gắn với `ContractItemId` và đích danh `MemberOrchardId`, với điều kiện `SUM(AcceptedQuantity) < RequiredQuantity` của `ContractItem` đó (`UC-030`, `Shortage Guard`).
- WHEN Chủ vườn tạo lô hàng giao (`DeliveryLot`), THE hệ thống SHALL khởi tạo ở trạng thái `Delivered` với `DeliveryDate` kiểu `date`, `DeliveredAt` kiểu `datetimeoffset`, `DeliveredQuantity > 0`, kiểm tra các điều kiện tiên quyết và ngữ cảnh kỹ thuật:
  - **Precondition (Sửa G3):** Vườn phải có `ContractAllocation` hợp lệ cho mặt hàng yêu cầu HOẶC có `SupplementaryRequest` đang `Open` thuộc đúng vườn và đúng `ContractItem`.
  - **Cross-context Equality (Sửa S5 & R2):** Mùa vụ `CropSeason` và Khu vực `Zone` phải thuộc đúng vườn giao hàng: `CropSeason.ZoneId == DeliveryLot.ZoneId` và `CropSeason.Zone.MemberOrchardId == DeliveryLot.MemberOrchardId`.
  - **Harvest Consistency (Sửa R2):** Nếu có đính kèm bản ghi thu hoạch (`HarvestRecordId != null`), bản ghi thu hoạch phải khớp đúng `CropSeasonId` và `ZoneId` của lô hàng (`HarvestRecord.CropSeasonId == DeliveryLot.CropSeasonId && HarvestRecord.ZoneId == DeliveryLot.ZoneId`), đồng thời ngữ cảnh mùa vụ và vùng trồng đã được xác thực thuộc đúng vườn giao hàng (`CropSeason.Zone.MemberOrchardId == DeliveryLot.MemberOrchardId`). Không tham chiếu thuộc tính không tồn tại `HarvestRecord.MemberOrchardId`.
  - **Supplementary Consistency (Sửa S5):** Nếu giao theo yêu cầu bổ sung (`SupplementaryRequestId != null`), bản ghi phải khớp đúng `MemberOrchardId`, đúng `ContractItemId` của mặt hàng, và đang ở trạng thái `Open`.
  - **Contract Open Guard:** Hợp đồng tiêu thụ `OutputContract` liên quan phải đang ở trạng thái `Open`.
- WHEN Nhân viên QC thực hiện kiểm định chất lượng lô hàng (`Inspect`), THE hệ thống SHALL kiểm tra các điều kiện tiên quyết và tính hợp lệ trước khi mutation:
  - Bắt buộc trạng thái lô hàng phải là `Delivered`: Nếu `DeliveryLot.Status != Delivered` (lô hàng đã ở trạng thái `Inspected` hoặc trạng thái không hợp lệ cho kiểm định), THE hệ thống SHALL từ chối ngay lập tức với lỗi `DeliveryLotErrors.InvalidStatusForInspection` (HTTP 400, ErrorCode payload), giữ nguyên vẹn toàn bộ dữ liệu lô hàng và kết quả QC đã có (tuyệt đối không cho phép kiểm định lại lần hai hoặc sửa đổi kết quả QC, bảo đảm tính bất biến).
  - Bắt buộc kết luận QC `QualityResult` không được để trống: Nếu `qualityResult` bị null, rỗng hoặc chỉ chứa khoảng trắng, THE hệ thống SHALL từ chối ngay lập tức trước khi mutation với lỗi `DeliveryLotErrors.QualityResultRequired` (HTTP 400, ErrorCode payload), giữ nguyên vẹn toàn bộ dữ liệu lô hàng.
  - Bắt buộc bảo toàn số lượng và scale: Nếu `AcceptedQuantity + RejectedQuantity != DeliveredQuantity` hoặc vi phạm scale $\le 4$/range số lượng: THE hệ thống SHALL từ chối ngay lập tức với lỗi `DeliveryLotErrors.MassConservationViolation` (HTTP 400, ErrorCode payload), giữ nguyên vẹn trạng thái lô hàng ở `Delivered` (không làm thay đổi dữ liệu dở dang).
  - Bắt buộc `RejectionReason` không được để trống nếu `RejectedQuantity > 0` (`UC-029`), nếu vi phạm từ chối với lỗi `DeliveryLotErrors.RejectionReasonRequired` (HTTP 400), giữ nguyên trạng thái `Delivered`.
  - Nếu kiểm định hợp lệ toàn diện: Chuyển trạng thái `DeliveryLot` từ `Delivered` sang `Inspected`, ghi nhận `AcceptedQuantity >= 0`, `RejectedQuantity >= 0`, kết luận QC `QualityResult` (chuỗi văn bản không rỗng), phân hạng `Grade`, thời điểm `InspectedAt` (UTC) và `InspectedBy`.
- WHEN Đại diện HTX thực hiện bàn giao cuối và đóng hoàn tất hợp đồng (`Complete Contract` per S3 & UC-031), THE hệ thống SHALL chuyển trạng thái `OutputContract` từ `Open` sang `Completed` khi thỏa mãn đồng thời:
  - Toàn bộ các dòng `ContractItem` đều đạt đủ sản lượng kiểm định đạt chuẩn: `SUM(DeliveryLot.AcceptedQuantity) >= RequiredQuantity`.
  - Không còn bất kỳ `DeliveryLot` nào của hợp đồng đang ở trạng thái `Delivered` (đã giải quyết 100% pending QC).
  - Đã ghi nhận ngày bàn giao cuối cho người mua: `HandoverDate` kiểu `date` bắt buộc không được null (NOT NULL per `UC-031:399`; không so sánh ngày).
  - Đã cập nhật sản lượng thực giao cho người mua trên từng dòng mặt hàng: `ContractItem.QuantityDeliveredToBuyer >= 0`.
  - Đã thiết lập liên kết hồ sơ/chứng từ bàn giao tổng thể (`FinalHandoverDocumentRef`).

### Theo trạng thái (State-driven)

- WHILE `OutputContract.Status == Open`, THE hệ thống SHALL cho phép phát hành thông báo thu mua, phân bổ chỉ tiêu, tạo yêu cầu bổ sung, và tiếp nhận lô hàng giao.
- WHILE `OutputContract.Status == Completed`, THE hệ thống SHALL khóa bất biến hợp đồng và cấm tạo mới bất kỳ `DeliveryLot` nào liên kết với hợp đồng đó (`UC-031`).
- WHILE `OrchardSupplyRequest.Status == Draft`, THE hệ thống SHALL cho phép cập nhật thông tin và danh mục mặt hàng yêu cầu.
- WHILE `OrchardSupplyRequest.Status == Published`, THE hệ thống SHALL cho phép các vườn thành viên nộp, sửa đổi, rút cam kết sản lượng trước hạn `ResponseDeadline`.
- WHILE `DeliveryLot.Status == Delivered`, THE hệ thống SHALL cho phép nhân viên QC kiểm đếm và thực hiện kiểm định chất lượng (bắt buộc kết luận QC `QualityResult` không được null, rỗng hoặc toàn khoảng trắng).
- WHILE `DeliveryLot.Status == Inspected` (hoặc `DeliveryLot.Status != Delivered`), THE hệ thống SHALL cấm kiểm định lại lần thứ hai hoặc sửa đổi các đại lượng kết quả QC (Bất biến); mọi yêu cầu kiểm định vi phạm trạng thái đều bị từ chối với lỗi `DeliveryLotErrors.InvalidStatusForInspection` (HTTP 400, ErrorCode payload) và giữ nguyên vẹn toàn bộ dữ liệu lô hàng.

### Xử lý lỗi & edge case (Unwanted) ★

- WHERE Tạo `OutputContract` có `ExpiryDate < SigningDate`, THE hệ thống SHALL từ chối với lỗi `OutputContractErrors.ExpiryDatePrecedesSigning`.
- WHERE `SupplyRequestItem.ResponseDeadline > SupplyRequestItem.DeliveryDeadline`, THE hệ thống SHALL từ chối với lỗi `SupplyRequestItemErrors.ResponseDeadlineExceedsDelivery`.
- WHERE `ContractItem.QualityCriteria` hoặc `SupplyRequestItem.QualityCriteria` bị để trống hoặc null, THE hệ thống SHALL từ chối với lỗi `ContractItemErrors.QualityCriteriaRequired`.
- WHERE Chủ vườn cam kết, sửa hoặc rút cam kết sau hạn phản hồi (`currentDate > ResponseDeadline`), THE hệ thống SHALL từ chối với lỗi `OutputCommitmentErrors.ResponseDeadlineExpired`.
- WHERE Tạo `SupplementaryRequest` khi mặt hàng hợp đồng đã đủ sản lượng đạt chuẩn (`AcceptedQuantity >= RequiredQuantity`), THE hệ thống SHALL từ chối với lỗi `SupplementaryRequestErrors.ShortageConditionNotMet`.
- WHERE Vườn thành viên tạo `DeliveryLot` khi KHÔNG CÓ CẢ chỉ tiêu phân bổ (`ContractAllocation`) lẫn yêu cầu bổ sung (`SupplementaryRequest`) hợp lệ, THE hệ thống SHALL từ chối với lỗi `DeliveryLotErrors.OrchardNotEligibleForDelivery` (Fail-Closed Delivery Precondition — Sửa G3).
- WHERE Thực thể context nạp vào bị null hoặc có sự sai lệch ID giữa các thực thể context (mismatch ID), THE hệ thống SHALL từ chối với lỗi `DeliveryLotErrors.ContextResolutionFailed` (Fail-Closed Context Validation — Sửa G3).
- WHERE `CropSeason.ZoneId != DeliveryLot.ZoneId` hoặc `CropSeason.Zone.MemberOrchardId != DeliveryLot.MemberOrchardId`, THE hệ thống SHALL từ chối với lỗi `DeliveryLotErrors.OriginOrchardMismatch` (Sửa S5 & R2).
- WHERE `DeliveryLot.HarvestRecordId` không khớp với `CropSeasonId` hoặc `ZoneId`, hoặc vùng trồng/mùa vụ liên kết không thuộc sở hữu của vườn giao hàng, THE hệ thống SHALL từ chối với lỗi `DeliveryLotErrors.HarvestRecordMismatch` (Sửa R2).
- WHERE `DeliveryLot.SupplementaryRequestId` không khớp với `MemberOrchardId`, `ContractItemId`, hoặc không ở trạng thái `Open`, THE hệ thống SHALL từ chối với lỗi `DeliveryLotErrors.SupplementaryRequestMismatch` (Sửa S5).
- WHERE Tạo `DeliveryLot` khi hợp đồng đã ở trạng thái `Completed`, THE hệ thống SHALL từ chối với lỗi `OutputContractErrors.ContractAlreadyCompleted`.
- WHERE Thực hiện kiểm định QC (`Inspect`) khi `DeliveryLot.Status != Delivered` (kiểm định lại lần thứ hai trên lô đã `Inspected` hoặc trạng thái không hợp lệ cho kiểm định), THE hệ thống SHALL từ chối với lỗi `DeliveryLotErrors.InvalidStatusForInspection` (HTTP 400, ErrorCode payload), giữ nguyên trạng thái và toàn bộ dữ liệu lô hàng cùng kết quả QC đã có (Bất biến tuyệt đối).
- WHERE Thực hiện kiểm định QC (`Inspect`) có kết luận chất lượng `QualityResult` bị null, rỗng hoặc chỉ chứa khoảng trắng, THE hệ thống SHALL từ chối trước khi mutation với lỗi `DeliveryLotErrors.QualityResultRequired` (HTTP 400, ErrorCode payload), giữ nguyên trạng thái và toàn bộ dữ liệu lô hàng.
- WHERE Kiểm định QC có số lượng không hợp lệ (scale $> 4$, âm, hoặc `AcceptedQuantity + RejectedQuantity != DeliveredQuantity`), THE hệ thống SHALL từ chối với lỗi `DeliveryLotErrors.MassConservationViolation`, giữ nguyên trạng thái `Delivered` của lô hàng (Sửa S5).
- WHERE Kiểm định QC có `RejectedQuantity > 0` nhưng `RejectionReason` bị để trống hoặc null, THE hệ thống SHALL từ chối với lỗi `DeliveryLotErrors.RejectionReasonRequired`, giữ nguyên trạng thái `Delivered` của lô hàng.
- WHERE Thực hiện `Complete` hợp đồng khi chưa đủ sản lượng (`SUM(AcceptedQuantity) < RequiredQuantity`), còn lô hàng chờ kiểm định (`Delivered`), hoặc chưa có `HandoverDate` (null), THE hệ thống SHALL từ chối với lỗi `OutputContractErrors.ContractCompletionConditionsNotMet` (Sửa S3 & R1).
- WHERE Chủ vườn thao tác hoặc truy vấn trên lô hàng, cam kết, hoặc phân bổ của vườn khác, THE hệ thống SHALL từ chối với lỗi **404 Not Found** (bảo mật quyền riêng tư per `AGENTS.md`).

---

## 4. Yêu cầu phi chức năng

- **Bảo toàn Số học & Scale:** Mọi phép tính kiểm tra tổng sản lượng nghiệm thu, tính toán tỷ lệ loại bỏ, và kiểm định chất lượng phải thực thi chính xác trên kiểu `decimal(18,4)` với scale $\le 4$, triệt tiêu sai số làm tròn.
- **Audit & Hợp Đồng Truy Vết Dữ Liệu (CONSTITUTION.md Điều 2 & ADR-021 — Sửa A1):**
  - **Yêu cầu Điều 2 CONSTITUTION:** Mọi thao tác CREATE, UPDATE, DELETE trên các thực thể nghiệp vụ bắt buộc phải ghi nhận thông tin audit: ai (actor đáng tin cậy), làm gì (action), lúc nào (thời gian UTC), và từ IP nào (client IP). Về thao tác xóa, business entity bắt buộc dùng soft delete (`DeletedAt`); các cấu hình `DeleteBehavior` trong cơ sở dữ liệu (cascade, restrict, set null) dùng để bảo toàn tính toàn vẹn tham chiếu và ngắt chu trình xóa (SQL 1785), tuyệt đối không đồng nghĩa với quyền thực hiện hard delete dữ liệu nghiệp vụ trái Điều 2.
  - **Kế thừa Thực thể Hiện Hành:** Toàn bộ 8 thực thể kế thừa chuẩn `BaseAuditableEntity.cs` của solution: lưu trữ `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy` (lấy danh tính đáng tin từ `ICurrentUser.Id`) và mốc thời gian UTC. Tuyệt đối không dùng tên trường generic lệch chuẩn (`UpdatedAt`/`UpdatedBy`).
  - **Ghi Nhận Lịch Sử Biến Động Chủ Động (Explicit ChangeHistory per ADR-021):**
    * Khi Vườn thành viên điều chỉnh số lượng hoặc rút cam kết (`OutputCommitment`), hoặc khi HTX điều chỉnh phân bổ chỉ tiêu, hệ thống bắt buộc phải ghi nhận bản ghi `ChangeHistory` (ghi rõ `OldValue`, `NewValue`, `Action`, `Reason`, `ActorType`, `ActorId`) trong **CÙNG một Database Transaction** với thao tác cập nhật dữ liệu.
  - **Khoảng cách Kỹ thuật & Ranh giới Kiến trúc (Technical Gap & Architectural Boundary):**
    * Hạ tầng kỹ thuật live hiện hành (`BaseAuditableEntity.cs` chỉ có 4 trường; `AuditableEntityInterceptor.cs:37-51` chỉ tự gán Created/Modified khi Added/Modified, không ghi nhận action, không có IP và không xử lý Deleted; `ChangeHistory.cs:42-74` không có trường lưu Client IP; log bảo mật Serilog có IP nhưng không thay thế audit mọi thao tác CRUD nghiệp vụ) hiện còn **khoảng cách kỹ thuật (gap) về Client IP và độ bao phủ toàn diện mọi thao tác CRUD**.
    * Việc hoàn tất 4 trường của `BaseAuditableEntity` và hỗ trợ `ChangeHistory` ở tầng Domain & Persistence Đợt 7 là điều kiện cần nhưng CHƯA ĐỦ để chứng nhận tuân thủ toàn diện Điều 2.
    * Giải quyết triệt để gap về Client IP, audit action và soft delete toàn hệ thống là yêu cầu phối hợp hạ tầng dùng chung và Application orchestration tương lai, chưa có thiết kế mở rộng được duyệt trong phạm vi Đợt 7. Tầng Domain & Persistence Đợt 7 cung cấp cấu trúc thực thể và invariants; tầng Application tương lai không được coi việc chưa có hạ tầng là lý do miễn trừ yêu cầu của Điều 2.
- **Ranh giới Layer & Concurrency:**
  - Việc tính toán động sản lượng đạt chuẩn bằng `SUM(DeliveryLot.AcceptedQuantity)` giúp loại bỏ rủi ro lệch đồng bộ dữ liệu (data drift).
  - Kiểm soát tranh chấp concurrency giữa thao tác kiểm định lô hàng cuối cùng (`Inspect`) và thao tác đóng hợp đồng (`Complete`) thuộc phạm vi điều phối của tầng Application orchestration tương lai.

---

## 5. Dữ liệu & Cấu trúc Lưu trữ

### 5.1. Định nghĩa Bảng & Khóa Chính

1. **`OutputContracts`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `ContractCode` (`varchar(50)`, NOT NULL).
   - `BuyerName` (`nvarchar(200)`, NOT NULL).
   - `SigningDate` (`date`, NOT NULL — Ngày ký hợp đồng, kiểu ngày thuần túy).
   - `ExpiryDate` (`date`, NOT NULL — Ngày hết hạn, bảo đảm `ExpiryDate >= SigningDate`).
   - `Status` (`int`, NOT NULL — `1: Open`, `2: Completed`).
   - `HandoverDate` (`date`, NULL — Ngày bàn giao cuối cho người mua, bắt buộc khi `Completed`).
   - `FinalHandoverDocumentRef` (`nvarchar(500)`, NULL — Tham chiếu chứng từ/biên bản bàn giao cuối).
   - `Notes` (`nvarchar(1000)`, NULL).
   - Audit fields: `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy` (per `BaseAuditableEntity.cs`).
2. **`ContractItems`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `OutputContractId` (`uniqueidentifier`, NOT NULL, FK trỏ `OutputContracts`).
   - `FruitTypeId` (`uniqueidentifier`, NOT NULL, FK trỏ `FruitTypes`).
   - `VarietyId` (`uniqueidentifier`, NULL, FK trỏ `Varieties`).
   - `QualityCriteria` (`nvarchar(1000)`, NOT NULL — Tiêu chuẩn chất lượng bắt buộc dạng text).
   - `Grade` (`nvarchar(100)`, NULL — Hạng quả thương mại theo hợp đồng per proposal P:20904).
   - `RequiredQuantity` (`decimal(18,4)`, NOT NULL, `> 0`).
   - `QuantityDeliveredToBuyer` (`decimal(18,4)`, NOT NULL, default `0.0000`, `nonnegative >= 0` — Cập nhật khi bàn giao cuối).
   - `AgreedUnitPrice` (`decimal(18,2)`, NOT NULL, `nonnegative >= 0` per proposal P:20906; cho phép = 0 cho hợp đồng thu mua thử nghiệm hoặc tài trợ).
   - `UnitId` (`uniqueidentifier`, NOT NULL, FK trỏ `Units`).
   - `DeliveryDeadline` (`date`, NOT NULL — Hạn giao hàng, kiểu ngày thuần túy).
3. **`OrchardSupplyRequests`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `OutputContractId` (`uniqueidentifier`, NOT NULL, FK trỏ `OutputContracts`).
   - `RequestCode` (`varchar(50)`, NOT NULL).
   - `Status` (`int`, NOT NULL — `1: Draft`, `2: Published`).
   - `PublishedDate` (`date`, NULL — Ngày công bố thông báo, kiểu ngày thuần túy).
   - `Notes` (`nvarchar(500)`, NULL).
   - Audit fields: `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`.
4. **`SupplyRequestItems`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `OrchardSupplyRequestId` (`uniqueidentifier`, NOT NULL, FK trỏ `OrchardSupplyRequests`).
   - `ContractItemId` (`uniqueidentifier`, NOT NULL, FK trỏ `ContractItems`).
   - `QuantityNeeded` (`decimal(18,4)`, NOT NULL, `> 0`).
   - `QualityCriteria` (`nvarchar(1000)`, NOT NULL — Tiêu chuẩn chất lượng bắt buộc dạng text).
   - `ResponseDeadline` (`date`, NOT NULL — Hạn phản hồi cam kết, kiểu ngày thuần túy).
   - `DeliveryDeadline` (`date`, NOT NULL — Hạn giao hàng, kiểu ngày thuần túy).
5. **`OutputCommitments`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `MemberOrchardId` (`uniqueidentifier`, NOT NULL, FK trỏ `MemberOrchards`).
   - `SupplyRequestItemId` (`uniqueidentifier`, NOT NULL, FK trỏ `SupplyRequestItems`).
   - `CommittedQuantity` (`decimal(18,4)`, NOT NULL, `> 0`).
   - `CommitmentDate` (`date`, NOT NULL — Ngày nộp/sửa cam kết, kiểu ngày thuần túy).
   - `CommittedAt` (`datetimeoffset`, NOT NULL — Thời điểm nộp cam kết UTC).
   - `Notes` (`nvarchar(500)`, NULL).
   - Audit fields: `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`.
6. **`ContractAllocations`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `MemberOrchardId` (`uniqueidentifier`, NOT NULL, FK trỏ `MemberOrchards`).
   - `SupplyRequestItemId` (`uniqueidentifier`, NOT NULL, FK trỏ `SupplyRequestItems`).
   - `AllocatedQuantity` (`decimal(18,4)`, NOT NULL, `nonnegative >= 0`).
   - `AllocationDate` (`date`, NOT NULL — Ngày giao chỉ tiêu, kiểu ngày thuần túy).
   - `Notes` (`nvarchar(500)`, NULL).
   - Audit fields: `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`.
   *(Tuyệt đối KHÔNG có cột `OutputContractId`)*.
7. **`SupplementaryRequests`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `ContractItemId` (`uniqueidentifier`, NOT NULL, FK trỏ `ContractItems`).
   - `MemberOrchardId` (`uniqueidentifier`, NOT NULL, FK trỏ `MemberOrchards`).
   - `AdditionalQuantity` (`decimal(18,4)`, NOT NULL, `> 0`).
   - `RequestDate` (`date`, NOT NULL — Ngày phát yêu cầu bù thiếu, kiểu ngày thuần túy).
   - `DeliveryDeadline` (`date`, NOT NULL — Hạn giao hàng bổ sung, kiểu ngày thuần túy).
   - `Status` (`int`, NOT NULL — `1: Open`).
   - `Notes` (`nvarchar(500)`, NULL).
   - Audit fields: `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`.
   *(Tuyệt đối KHÔNG có cột `OutputContractId`)*.
8. **`DeliveryLots`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `LotCode` (`varchar(50)`, NOT NULL).
   - `MemberOrchardId` (`uniqueidentifier`, NOT NULL, FK trỏ `MemberOrchards`).
   - `SupplyRequestItemId` (`uniqueidentifier`, NOT NULL, FK trỏ `SupplyRequestItems`).
   - `CropSeasonId` (`uniqueidentifier`, NOT NULL, FK trỏ `CropSeasons`).
   - `ZoneId` (`uniqueidentifier`, NOT NULL, FK trỏ `Zones`).
   - `HarvestRecordId` (`uniqueidentifier`, NULL, FK trỏ `HarvestRecords`).
   - `SupplementaryRequestId` (`uniqueidentifier`, NULL, FK trỏ `SupplementaryRequests`).
   - `DeliveryDate` (`date`, NOT NULL — Ngày giao nhận nghiệp vụ, kiểu ngày thuần túy per proposal P:21022 và conceptual:310).
   - `DeliveredQuantity` (`decimal(18,4)`, NOT NULL, `> 0`).
   - `DeliveredAt` (`datetimeoffset`, NOT NULL — Thời điểm giao hàng UTC phục vụ audit).
   - `Status` (`int`, NOT NULL — `1: Delivered`, `2: Inspected`).
   - `AcceptedQuantity` (`decimal(18,4)`, NULL — Bắt buộc $\ge 0$ khi `Inspected`).
   - `RejectedQuantity` (`decimal(18,4)`, NULL — Bắt buộc $\ge 0$ khi `Inspected`).
   - `QualityResult` (`nvarchar(500)`, NULL — Kết luận chất lượng kiểm định; cột DB là nullable (`NULL`) chỉ cho trạng thái `Delivered` trước khi kiểm định; khi thực hiện kiểm định `Inspect` thành công chuyển sang `Inspected`, bắt buộc phải có kết luận chất lượng không null/rỗng/toàn khoảng trắng per proposal P:21027).
   - `Grade` (`nvarchar(100)`, NULL — Phân hạng quả thực tế sau QC per proposal P:21028).
   - `RejectionReason` (`nvarchar(500)`, NULL — Bắt buộc nếu `RejectedQuantity > 0`).
   - `InspectedAt` (`datetimeoffset`, NULL — Thời điểm kiểm định UTC).
   - `InspectedBy` (`uniqueidentifier`, NULL — ID nhân viên QC kiểm định).
   - Audit fields: `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`.

### 5.2. Delete Graph & Chống Chu trình Xóa (SQL Server Error 1785 Prevention — Sửa G1 & S7)

- **Cascade xóa trong nội bộ Aggregate:**
  - `OutputContract -> ContractItems`: `DeleteBehavior.Cascade`.
  - `ContractItem -> SupplementaryRequests`: `DeleteBehavior.Cascade`.
  - `OrchardSupplyRequest -> SupplyRequestItems`: `DeleteBehavior.Cascade`.
- **Ràng buộc liên kết giữa các Aggregate và bảng ngoài (Restrict Edges đầy đủ theo S7):**
  - `OutputContract -> OrchardSupplyRequests`: `DeleteBehavior.Restrict` (ngăn xóa hợp đồng khi đã phát hành thông báo thu mua).
  - `ContractItem -> SupplyRequestItems`: `DeleteBehavior.Restrict`.
  - `SupplyRequestItem -> OutputCommitments`: `DeleteBehavior.Restrict`.
  - `SupplyRequestItem -> ContractAllocations`: `DeleteBehavior.Restrict`.
  - `SupplyRequestItem -> DeliveryLots`: `DeleteBehavior.Restrict`.
  - `SupplementaryRequest -> DeliveryLots`: `DeleteBehavior.Restrict`.
  - `DeliveryLots.HarvestRecordId`: `DeleteBehavior.SetNull` (khi bản ghi thu hoạch nguồn bị xóa, không làm mất lô hàng quả).
  - Toàn bộ quan hệ trỏ tới bảng ngoài (`MemberOrchard`, `FruitType`, `Variety`, `Unit`, `CropSeason`, `Zone`): `DeleteBehavior.Restrict`.
  - Tuyệt đối không có cột hoặc khóa ngoại `OutputContractId` trên `ContractAllocations` hay `SupplementaryRequests`.
- **Giới hạn Thẩm định Metadata so với Physical SQL Server Catalog:**
  - Phân định rõ: Kiểm tra metadata mô hình EF Core (`IModel.GetEntityTypes().SelectMany(...)`) bảo đảm cấu hình delete graph sạch, không có cascade cycle hay multiple cascade paths trên mô hình lý thuyết, nhưng **không thay thế kiểm chứng physical SQL Server catalog hay runtime execution** khi chạy migration DDL thật trên SQL Server.
  - Cấu hình delete behavior không cấp quyền hard-delete tùy tiện ở tầng nghiệp vụ; mọi nghiệp vụ hủy hợp đồng hay thu hồi lô hàng phải tuân thủ quy trình kiểm soát chặt chẽ.

### 5.3. Các Chỉ Mục Nghiệp Vụ (Indexes)

- `IX_ContractItems_OutputContractId` — Chỉ mục tìm kiếm thông thường; tuyệt đối không đặt Unique Index trên `(OutputContractId, VarietyId)`.
- `UX_OrchardSupplyRequests_RequestCode` (`RequestCode`) — Mã thông báo nhu cầu là duy nhất toàn hệ thống.
- `UX_OutputCommitments_MemberOrchardId_SupplyRequestItemId` (`MemberOrchardId`, `SupplyRequestItemId`) — Mỗi vườn chỉ có 1 cam kết cho 1 mặt hàng yêu cầu.
- `UX_ContractAllocations_MemberOrchardId_SupplyRequestItemId` (`MemberOrchardId`, `SupplyRequestItemId`) — Mỗi vườn chỉ có 1 chỉ tiêu phân bổ cho 1 mặt hàng yêu cầu.
- `UX_DeliveryLots_LotCode` (`LotCode`) — Mã lô hàng giao là duy nhất toàn hệ thống.

---

## 6. Sơ đồ trạng thái

### 6.1. Vòng đời Hợp Đồng Tiêu Thụ (`OutputContractStatus`)

```text
[Open] ──Single Final Buyer Handover & Complete (UC-031)──► [Completed]
```

- **Chuyển trạng thái HỢP LỆ:**
  - `Open` $\rightarrow$ `Completed`: Khi toàn bộ các dòng mặt hàng đã đạt đủ sản lượng kiểm định đạt chuẩn (`AcceptedQuantity >= RequiredQuantity`), không còn lô hàng nào chờ QC (`Status == Delivered`), đã ghi nhận ngày bàn giao cuối (`HandoverDate` date NOT NULL per `UC-031:399`; không so sánh ngày), sản lượng giao cho người mua (`QuantityDeliveredToBuyer >= 0`), và liên kết chứng từ bàn giao cuối.
- **Chuyển trạng thái CẤM:**
  - `Completed` $\rightarrow$ `Open` (hợp đồng đã đóng là bất biến).
  - Không tự ý bổ sung trạng thái `Terminated` vào baseline khi chưa có quy trình thanh lý hợp đồng từ BMAD.

### 6.2. Vòng đời Thông Báo Nhu Cầu (`SupplyRequestStatus`)

```text
[Draft] ──Publish Supply Request (UC-024)──► [Published]
```

- **Chuyển trạng thái HỢP LỆ:**
  - `Draft` $\rightarrow$ `Published`: Khi HTX hoàn tất nội dung thông báo và công bố tới các vườn thành viên (kèm `PublishedDate`).
- **Chuyển trạng thái CẤM:**
  - `Published` $\rightarrow$ `Draft` (thông báo đã phát hành không quay lại tạo thảo).

### 6.3. Vòng đời Lô Hàng Giao Nhận (`DeliveryLotStatus`)

```text
[Delivered] ──Inspect QC (UC-029)──► [Inspected]
```

- **Chuyển trạng thái HỢP LỆ:**
  - `Delivered` $\rightarrow$ `Inspected`: Khi nhân viên QC hoàn tất kiểm định trên lô hàng đang ở trạng thái `Delivered`, thỏa mãn bắt buộc có kết luận chất lượng `QualityResult` không null/rỗng/toàn khoảng trắng, bảo toàn số học chính xác `AcceptedQuantity + RejectedQuantity == DeliveredQuantity` (scale $\le 4$), ghi nhận `Grade`, và lý do loại `RejectionReason` nếu có `RejectedQuantity > 0`.
- **Chuyển trạng thái CẤM:**
  - `Inspected` $\rightarrow$ `Delivered` (kết quả kiểm định là bất biến, một chiều).
  - Cấm thực hiện kiểm định lại lần hai khi `Status == Inspected` hoặc khi `Status != Delivered` (từ chối với lỗi `DeliveryLotErrors.InvalidStatusForInspection`, HTTP 400, ErrorCode payload, giữ nguyên toàn bộ dữ liệu lô hàng và kết quả QC).
  - Cấm chuyển trạng thái nếu kết luận QC `QualityResult` bị null, rỗng hoặc chỉ chứa khoảng trắng (từ chối với lỗi `DeliveryLotErrors.QualityResultRequired`, HTTP 400, ErrorCode payload trước khi mutation, giữ nguyên dữ liệu lô hàng).
  - Cấm chuyển trạng thái nếu phương trình bảo toàn khối lượng hoặc scale bị vi phạm (từ chối với lỗi `DeliveryLotErrors.MassConservationViolation`, HTTP 400, giữ nguyên ở `Delivered`).

---

## 7. Tiêu chí nghiệm thu (Acceptance Criteria)

> **Phân định phạm vi nghiệm thu (Applicability Boundary — Sửa A1):**
> - **Phạm vi Domain & Persistence Đợt 7:** Nghiệm thu các schema bảng, kiểu dữ liệu, độ chính xác số học (`decimal(18,2)`, `decimal(18,4)`), kiểu ngày nghiệp vụ (`DateOnly`/`date`), 4 trường audit chuẩn `BaseAuditableEntity` (`CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`), hỗ trợ thực thể `ChangeHistory` per ADR-021, cấu hình DeleteBehavior (cascade, restrict, set null), unique indexes, và các invariants/state guards/mass conservation trên Entity/Aggregate Root.
> - **Phạm vi Application Orchestration Tương lai & Hạ tầng Audit:** Các tiêu chí liên quan đến nạp context từ DB (Trusted Context Resolution), điều phối transaction liên aggregate (ghi nhận `ChangeHistory` trong cùng transaction per ADR-021), tải lên hồ sơ chứng từ ngoài (Blob upload), kiểm soát concurrency locking, kiểm soát phân quyền bảo mật 404 per `ICurrentUser`, và việc thực thi đầy đủ hợp đồng audit CONSTITUTION Điều 2 (ghi nhận actor, action, timestamp, client IP cho mọi thao tác CREATE/UPDATE/DELETE và cơ chế soft delete) là yêu cầu hợp đồng kiến trúc dành cho hạ tầng kỹ thuật dùng chung và tầng Application CQRS handler trong tương lai. Sự phân định này xác định đúng ranh giới của tầng Domain & Persistence hiện tại (chưa có hạ tầng ghi IP hay xử lý Delete trong interceptor/ChangeHistory), không đồng nghĩa với việc tầng Application orchestration tương lai được miễn trừ hoặc làm biến mất yêu cầu bắt buộc của Điều 2.

- [ ] **AC-FE02-01:** Khởi tạo `OutputContract` ở trạng thái `Open` thành công với `SigningDate` và `ExpiryDate` kiểu `date` thỏa mãn `ExpiryDate >= SigningDate`, các dòng `ContractItem` có `FruitTypeId` bắt buộc, `VarietyId` nullable, `QualityCriteria` dạng text NOT NULL.
- [ ] **AC-FE02-02 (No Unique Variety):** Tạo thành công 2 dòng `ContractItem` có cùng `VarietyId` trong cùng 1 hợp đồng (khác hạn giao hoặc khác hạng quả).
- [ ] **AC-FE02-03 (Publish Supply Request):** Chuyển trạng thái `OrchardSupplyRequest` từ `Draft` sang `Published`, cập nhật `PublishedDate` kiểu `date`; bảo đảm `ResponseDeadline <= DeliveryDeadline`; từ chối nếu hạn phản hồi lớn hơn hạn giao hàng.
- [ ] **AC-FE02-04 (Commitment & Revise/Withdraw):** Vườn thành viên gửi `OutputCommitment` trong hạn phản hồi (`CommitmentDate <= ResponseDeadline`); cho phép điều chỉnh hoặc rút cam kết trước hạn phản hồi; kiểm tra ghi nhận `ChangeHistory` trong cùng transaction per ADR-021; từ chối nếu quá hạn `ResponseDeadline`.
- [ ] **AC-FE02-05 (Allocation):** HTX phân bổ chỉ tiêu `ContractAllocation` kèm `AllocationDate` kiểu `date`; cho phép `AllocatedQuantity == 0` cho vườn không được chọn; bảo đảm bảo mật thương mại không hiển thị `AgreedUnitPrice` cho vườn.
- [ ] **AC-FE02-06 (Shortage Guard):** Tạo `SupplementaryRequest` thành công kèm `RequestDate` kiểu `date` khi `SUM(AcceptedQuantity) < RequiredQuantity`; từ chối nếu đã đủ sản lượng đạt chuẩn.
- [ ] **AC-FE02-07 (Delivery Eligibility Precondition & DeliveryDate — Sửa G3 & R2):** Tạo `DeliveryLot` ở trạng thái `Delivered` với `DeliveryDate` kiểu `date` và `DeliveredAt` kiểu `datetimeoffset`; từ chối tạo `DeliveryLot` nếu vườn không có `ContractAllocation` VÀ không có `SupplementaryRequest` hợp lệ cho requested item đó.
- [ ] **AC-FE02-08 (Trusted Context Resolution — Sửa G3):** Từ chối tạo `DeliveryLot` nếu context nạp vào bị null hoặc có mismatch ID giữa các thực thể context (fail-closed).
- [ ] **AC-FE02-09 (Cross-context Guard per S5 & R2):** Từ chối tạo `DeliveryLot` nếu mùa vụ canh tác không khớp khu vực (`CropSeason.ZoneId != DeliveryLot.ZoneId`), mùa vụ/khu vực không thuộc vườn giao hàng (`CropSeason.Zone.MemberOrchardId != DeliveryLot.MemberOrchardId`), bản ghi thu hoạch không khớp mùa vụ hoặc vùng trồng (`HarvestRecord.CropSeasonId != DeliveryLot.CropSeasonId || HarvestRecord.ZoneId != DeliveryLot.ZoneId`) hoặc vùng trồng liên kết không thuộc vườn giao hàng, hoặc supplementary request không khớp vườn/mặt hàng/trạng thái Open (không tham chiếu thuộc tính không tồn tại `HarvestRecord.MemberOrchardId`).
- [ ] **AC-FE02-10 (QC Mass Conservation, Status & QualityResult Guard per S5, R6 & Quyết định F6):** Kiểm định QC (`Inspect`):
  - Bắt buộc `DeliveryLot.Status == Delivered`: nếu gọi kiểm định khi `Status != Delivered` (kiểm định lại lần thứ hai hoặc trạng thái không hợp lệ), từ chối ngay bằng `Result.Failure` với mã `DeliveryLotErrors.InvalidStatusForInspection` (HTTP 400, ErrorCode payload), giữ nguyên toàn bộ dữ liệu lô hàng và kết quả QC trước đó (bảo đảm tính bất biến).
  - Bắt buộc kết luận QC `QualityResult` không được null, rỗng hoặc chỉ chứa khoảng trắng: nếu vi phạm, từ chối ngay trước mutation bằng `Result.Failure` với mã `DeliveryLotErrors.QualityResultRequired` (HTTP 400, ErrorCode payload), giữ nguyên toàn bộ dữ liệu lô hàng.
  - Bắt buộc scale $\le 4$, số lượng không âm và bảo toàn khối lượng `AcceptedQuantity + RejectedQuantity == DeliveredQuantity`: nếu vi phạm, từ chối ngay bằng `Result.Failure` với mã `DeliveryLotErrors.MassConservationViolation` (HTTP 400), giữ nguyên trạng thái `Delivered`.
  - Bắt buộc có `RejectionReason` khi `RejectedQuantity > 0`: nếu vi phạm, từ chối bằng `Result.Failure` với mã `DeliveryLotErrors.RejectionReasonRequired` (HTTP 400), giữ nguyên trạng thái `Delivered`.
  - Khi thỏa mãn toàn bộ điều kiện: chuyển trạng thái sang `Inspected`, ghi nhận `AcceptedQuantity >= 0`, `RejectedQuantity >= 0`, `QualityResult` (`nvarchar(500)`), `Grade` (`nvarchar(100)`), `InspectedAt`, `InspectedBy`.
- [ ] **AC-FE02-11 (Single Final Buyer Handover & Completion per S3 & R1):** Chuyển trạng thái `OutputContract` sang `Completed` thành công khi thỏa mãn đồng thời: Đủ sản lượng đạt chuẩn trên mọi dòng (`SUM(AcceptedQuantity) >= RequiredQuantity`), không còn lô hàng nào chờ QC (`Delivered`), đã ghi nhận `HandoverDate` kiểu `date` NOT NULL, đã ghi nhận `QuantityDeliveredToBuyer >= 0` trên từng `ContractItem`, và đã liên kết chứng từ bàn giao cuối `FinalHandoverDocumentRef`; từ chối hoàn tất nếu thiếu bất kỳ điều kiện nào (bỏ điều kiện so ngày `HandoverDate >= SigningDate` tự thêm).
- [ ] **AC-FE02-12 (No New Deliveries After Complete):** Từ chối tạo `DeliveryLot` mới nếu hợp đồng liên quan đã ở trạng thái `Completed`.
- [ ] **AC-FE02-13 (Delete Behavior & Graph Integrity — Sửa G1, S7 & A1):** Cấu hình cascade xóa từ `OutputContract` đến `ContractItems` và `SupplementaryRequests`; cascade xóa từ `OrchardSupplyRequest` đến `SupplyRequestItems`; cấu hình đầy đủ `DeleteBehavior.Restrict` trên các cạnh (`OutputContract -> OrchardSupplyRequests`, `ContractItem -> SupplyRequestItems`, `SupplyRequestItem -> OutputCommitments`, `SupplyRequestItem -> ContractAllocations`, `SupplyRequestItem -> DeliveryLots`, `SupplementaryRequest -> DeliveryLots`) và `DeleteBehavior.SetNull` trên `DeliveryLots.HarvestRecordId`; ghi nhận phân định rõ metadata test không thay thế physical SQL catalog test; cấu hình graph cơ sở dữ liệu nhằm bảo toàn toàn vẹn tham chiếu không cấp quyền thực hiện hard delete đối với dữ liệu nghiệp vụ (tuân thủ CONSTITUTION Điều 2 yêu cầu soft delete).
- [ ] **AC-FE02-14 (Data Isolation):** Chủ vườn truy vấn hoặc thao tác trên cam kết, phân bổ, hoặc lô hàng của vườn khác bị từ chối với mã **404 Not Found**.

---

## 8. Ngoài phạm vi (Out of Scope) ★

- **KHÔNG xây dựng cổng thông tin cho Người mua (No Buyer Portal):** Doanh nghiệp thu mua là đối tác ngoài, không login hệ thống; thông tin người mua lưu dưới dạng tên văn bản (`BuyerName`).
- **KHÔNG đưa trạng thái `Terminated` vào baseline:** Hợp đồng chỉ quản lý `Open` và `Completed` theo đúng nguồn BMAD.
- **KHÔNG đưa I/O hoặc Entity Framework Core vào Domain:** Việc nạp context entities từ cơ sở dữ liệu (`ContractAllocation`, `SupplementaryRequest`, `CropSeason`, `Zone`, `HarvestRecord`) thuộc trách nhiệm của Application orchestration; Domain chỉ thực thi kiểm định fail-closed trên các thực thể context đã được nạp.
- **KHÔNG tự động mở rộng các trạng thái phụ:** Không tự tiện đưa `Closed` cho `OrchardSupplyRequest` hay `Fulfilled`, `Cancelled` cho `SupplementaryRequest` vào baseline khi chưa có quy định nghiệp vụ từ BMAD.

---

## 9. Điểm phụ thuộc & Hợp đồng Kỹ thuật Tương lai (Dependencies & Technical Gaps)

- [ ] **DEP-FE02-01 (Điều Phối Concurrency giữa Inspect và Complete):** Tại thời điểm hợp đồng sắp đủ sản lượng, có thể xảy ra race condition giữa thao tác kiểm định lô hàng cuối cùng (`Inspect`) và thao tác đóng hợp đồng (`Complete`). Việc kiểm soát tranh chấp đồng thời này thuộc trách nhiệm của tầng Application orchestration tương lai; tầng Domain/Persistence duy trì các invariants số học và guard trạng thái chặt chẽ.
- [ ] **DEP-FE02-02 (Tích Hợp Upload Hồ Sơ Chứng Từ Bàn Giao Final Handover):** Khi hợp đồng hoàn tất, việc tải lên và lưu trữ các tệp văn bản nghiệm thu bàn giao lô hàng tổng thể (Blob upload, hóa đơn VAT, biên bản giao nhận) thuộc phạm vi của Application handler và dịch vụ lưu trữ file ngoài; Domain & Persistence bảo đảm lưu trữ tham chiếu chứng từ `FinalHandoverDocumentRef` và bắt buộc nhập thông tin bàn giao trước khi `Complete`.
- [ ] **DEP-FE02-03 (Explicit ChangeHistory per ADR-021 & Hợp Đồng Audit Điều 2 — Sửa A1):**
  - **Hợp đồng Audit CONSTITUTION Điều 2:** Mọi thao tác CREATE/UPDATE/DELETE trên các thực thể hợp đồng tiêu thụ và quản lý chất lượng QC bắt buộc phải ghi nhận đầy đủ actor, action, thời gian UTC và client IP nguồn; thực thể nghiệp vụ áp dụng soft delete thay vì hard delete vật lý.
  - **Explicit ChangeHistory per ADR-021:** Các thao tác điều chỉnh, rút cam kết (`OutputCommitment`) hoặc sửa đổi phân bổ chỉ tiêu (`ContractAllocation`) phải được ghi nhận lịch sử biến động dữ liệu `ChangeHistory` trong cùng database transaction.
  - **Khoảng cách Kỹ thuật Hiện Hành (Technical Gap):** Ghi nhận rõ hạ tầng hiện tại (`BaseAuditableEntity`, `AuditableEntityInterceptor`, `ChangeHistory`) chưa hỗ trợ Client IP và chưa bao phủ toàn diện mọi thao tác CRUD/DELETE. Tầng Domain & Persistence Đợt 7 chỉ cung cấp cấu trúc thực thể và khả năng lưu trữ; việc giải quyết toàn diện gap audit Điều 2 (Client IP, universal CRUD tracking, soft delete) là dependency kiến trúc thuộc tầng hạ tầng và Application orchestration tương lai, chưa có thiết kế hay bằng chứng kiểm chứng trong Đợt 7.
