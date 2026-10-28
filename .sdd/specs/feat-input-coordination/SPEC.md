# SPEC — Điều Phối & Cung Ứng Vật Tư Đầu Vào (Input Coordination - feat-input-coordination)

> Version: 1.0.0 | Owner: Backend Team | Ngày: 2026-10-28  
> Status: APPROVED — Kế thừa công bố theo Duyệt Navigator 2026-10-27; đồng bộ quyết định hợp đồng F3 đã được Người dùng duyệt ngày 2026-10-28 (theo §15.45/8.5 và review `BE-domain-batch7-f3-contract-ready-review-2026-10-28.md`), hoàn thiện chỉnh sửa F1/F2 theo review `BE-domain-batch7-f3-spec-result-review-2026-10-28.md`; delta SPEC đang chờ Navigator kiểm tra nội dung; mã nguồn domain, catalog lỗi, F3 triển khai và điểm mở F7 chưa đóng; không chứng nhận audit compliance, triển khai hoặc kiểm chứng runtime đã đạt.  
> Review: Quyết định hợp đồng F3 đã được Người dùng duyệt; delta đặc tả SPEC FE01 hoàn tất chỉnh sửa F1/F2 chờ Navigator kiểm tra nội dung; task tổng giữ REVIEW, chưa cấp quyền triển khai code/catalog/test. Commit: chưa thực hiện vì Git bị cấm trong lượt này.  

---

> ℹ️ **Phạm vi tài liệu:** Đây là bản đặc tả kỹ thuật cấp phân hệ (SPEC) cho phạm vi **Domain & Persistence** của 7 thực thể thuộc Phân hệ Điều Phối & Mua Chung Vật Tư Đầu Vào (FE-01), bao gồm:
> - **Aggregate Root 1:** `InputCampaign` (Quản lý child entity: `CampaignItem`).
> - **Child Entity 1:** `CampaignItem` (Mặt hàng vật tư trong đợt mua chung, trỏ danh mục chuẩn `InputProducts`).
> - **Associative / Child Entity 2:** `InputDemand` (Đăng ký nhu cầu và phân bổ vật tư của Vườn thành viên).
> - **Aggregate Root 2:** `SupplierDelivery` (Quản lý child entity: `SupplierDeliveryLine`).
> - **Child Entity 3:** `SupplierDeliveryLine` (Dòng giao hàng thực tế từ Nhà cung cấp).
> - **Aggregate Root 3:** `InputHandover` (Quản lý child entity: `InputHandoverLine`).
> - **Child Entity 4:** `InputHandoverLine` (Dòng bàn giao vật tư cho Vườn thành viên và ghi nhận thực nhận).
>
> Toàn bộ các phần về MediatR CQRS Handlers, DTOs, AutoMapper Mapping Profiles, API Controllers, Background Jobs, và tích hợp API kho cá nhân (FE-03) thuộc tầng Application orchestration được phân định rõ và hoãn lại cho các phase tiếp theo.

---

## 1. Bối cảnh & Mục tiêu

- **Bối cảnh:** Phân hệ Điều phối Vật tư Đầu vào (`feat-input-coordination`) giải quyết bài toán tối ưu hóa chi phí sản xuất nông nghiệp của Hợp tác xã (HTX) thông qua cơ chế tập hợp nhu cầu mua chung vật tư (phân bón, thuốc bảo vệ thực vật) từ các vườn thành viên để đàm phán giá sỉ với nhà cung cấp, tiếp nhận các đợt giao hàng từ nhà cung cấp, và bàn giao vật tư về từng vườn thành viên kèm theo quy trình đối soát số lượng thực nhận minh bạch (tuân thủ `GBR-14`, `GBR-17`, `GBR-20`, `GBR-21`, `GBR-23`, `GBR-81`, và các use case `UC-014`, `UC-015`, `UC-016`, `UC-017`, `UC-018`, `UC-019`, `UC-020`, `UC-021`, `UC-022`).
- **Kế thừa nền tảng đã nghiệm thu:** Kế thừa danh mục chuẩn `InputProducts` đã nghiệm thu tại Đợt 1 (`src/Domain/Entities/InputProduct.cs`), quan hệ sở hữu vườn thành viên `MemberOrchards`, đơn vị tính `Units`, và kho vật tư cá nhân của vườn `InventoryItems` (Đợt 3).
- **Mục tiêu phân hệ FE-01:**
  1. **Quản lý Đợt Mua Chung Vật tư (`InputCampaign` & `CampaignItem`):**
     - Hỗ trợ 2 chế độ mua hàng nghiệp vụ: `DemandCollection = 1` (Tập hợp nhu cầu từ các vườn để HTX đàm phán mua sỉ) và `QuantityLimitedOffer = 2` (Chào hàng số lượng có hạn, mua theo giá ưu đãi) (`GBR-14`, `UC-014`).
     - Quản lý chuỗi vòng đời chuẩn của đợt mua chung: Tạo thảo (`Draft`), mở nhận đăng ký (`Open`), đóng sổ đăng ký (`RegistrationClosed`), và chốt mua hàng thành công (`Purchased`) (`UC-014`, `UC-015`, `UC-017`, `UC-018`).
     - *Lưu ý về UC-017 & Chuyển trạng thái RegistrationClosed:* Use case `UC-017` là bước xem xét tổng hợp nhu cầu của Đại diện HTX với postcondition "No data is changed", không phải thao tác đóng chủ động làm thay đổi dữ liệu. Việc chuyển trạng thái sang `RegistrationClosed` diễn ra khi đã quá hạn đăng ký (`currentDate > RegistrationDeadline` per proposal P:20735). Loại bỏ hoàn toàn nhánh HTX chủ động đóng đăng ký thủ công sớm trước hạn khỏi baseline, bảo đảm quyền đăng ký của các vườn thành viên khi chiến dịch còn trong hạn; `UC-018` chỉ có tiền điều kiện `RegistrationClosed`, không cấp quyền đóng sớm. Tuyệt đối không tự tiện thêm trạng thái `Completed` cho `InputCampaign` vào baseline khi chưa có quy định từ BMAD.
     - Lưu trữ cách thức sắp xếp nhà cung cấp (`SupplierArrangement`, bắt buộc), ngày hết hạn đăng ký (`RegistrationDeadline`), và danh mục mặt hàng (`CampaignItem`) trỏ trực tiếp tới danh mục vật tư chuẩn `InputProducts`.
     - Mỗi dòng mặt hàng lưu đơn giá dự kiến (`EstimatedUnitPrice >= 0` per proposal P:20760 và `UC-014:191–192`; cho phép giá 0 cho vật tư tài trợ hoặc khảo nghiệm, không ép `> 0`), số lượng chào bán (`OfferedQuantity > 0` cho mode 2), cùng các trường kết quả thương lượng mua thực tế được cập nhật khi chốt mua: `PurchasedQuantity`, `UnitPrice`, `SupplierReference`, `ExpectedDeliveryDate`.
  2. **Đăng ký Nhu cầu & Phân bổ Vật tư (`InputDemand`):**
     - Cho phép Vườn thành viên đăng ký nhu cầu vật tư (`RequestedQuantity > 0`) khi đợt mua chung đang `Open` và trước thời hạn đăng ký (`current date <= RegistrationDeadline`) (`UC-016`).
     - Cho phép Vườn thành viên điều chỉnh số lượng hoặc rút yêu cầu đăng ký khi đợt mua chung còn đang `Open` và chưa quá hạn đăng ký. Thao tác điều chỉnh hoặc rút yêu cầu phải ghi nhận lịch sử thay đổi `ChangeHistory` trong cùng transaction per ADR-021.
     - Sau khi đợt mua chung chuyển sang `Purchased`, HTX thực hiện phân bổ chỉ tiêu vật tư (`AllocatedQuantity`) cho từng vườn (`UC-018`, `UC-019`).
     - **Quy tắc Auto-allocation:** Khi tổng số lượng mua được bằng đúng tổng số lượng các vườn đã đăng ký (`PurchasedQuantity == sum(RequestedQuantity)`), hệ thống tự động gán `AllocatedQuantity = RequestedQuantity` cho mọi vườn (`UC-018:240 Step 6.2`). Tự động phân bổ kiểm tra trần qua collection ngữ cảnh `otherDemands` (tự động loại trừ chính demand đang xét để chống cộng trùng); snapshot trạng thái trước phân bổ và hoàn nguyên toàn bộ nếu có lỗi ngữ cảnh hoặc vi phạm trần.
     - **Quy tắc Phân bổ Thủ công (Manual Allocation):** Khi số lượng mua được khác số lượng đăng ký (`PurchasedQuantity != sum(RequestedQuantity)`, bao gồm cả trường hợp mua được ít hơn hoặc nhiều hơn nhu cầu), HTX thực hiện phân bổ thủ công theo quyết định quản trị (`UC-019`), bảo đảm `AllocatedQuantity >= 0` (cho phép = 0 cho vườn không được nhận) và tổng phân bổ không vượt quá trần mua được: `sum(AllocatedQuantity) <= PurchasedQuantity` (`conceptual:607`, `GBR-20`, `GBR-21`). Caller (Application layer qua abstraction Clean Architecture) bắt buộc resolve đầy đủ collection các nhu cầu `otherDemands` của cùng mặt hàng; Domain thuần C# kiểm tra in-memory, tự động loại trừ chính bản ghi đang phân bổ (`d.Id != Id`), tính `priorAllocated = otherDemands.Where(d => d.Id != Id && d.CampaignItemId == CampaignItemId).Sum(d => d.AllocatedQuantity ?? 0m)`, bảo đảm `priorAllocated + allocatedQuantity <= PurchasedQuantity`. Từ chối trước mutation nếu `AllocatedQuantity < 0` (`InputDemandErrors.NegativeAllocatedQuantity`), hoặc nếu `otherDemands` bị null/unresolved/chứa demand sai mặt hàng (`CampaignItemErrors.ContextResolutionFailed`), hoặc tổng phân bổ vượt trần (`CampaignItemErrors.AllocationExceedsPurchasedQuantity`).
  3. **Tiếp nhận Giao hàng Từ Nhà Cung Cấp (`SupplierDelivery` & `SupplierDeliveryLine`):**
     - Ghi nhận việc giao hàng từ Nhà cung cấp ngoài (đối tác thương mại ngoài hệ thống) có thể diễn ra thành nhiều đợt giao hàng (`UC-020`, `GBR-22`).
     - Lưu trữ số tham chiếu chứng từ/hóa đơn NCC (`DeliveryReference`), ngày giao hàng (`DeliveryDate`), và chi tiết số lượng thực giao (`ReceivedQuantity > 0`) theo từng mặt hàng (`CampaignItemId`). Số lượng thực giao bắt buộc phải dương (`ReceivedQuantity > 0`) trên cả phương thức thêm dòng `AddLine` và factory tĩnh `SupplierDeliveryLine.Create` (từ chối `ReceivedQuantity <= 0` bằng `Result.Failure(SupplierDeliveryErrors.ReceivedQuantityMustBePositive)` thay vì ném exception).
     - Caller bắt buộc cung cấp tổng số lượng đã nhận từ các phiếu giao hàng khác `priorReceivedOtherDeliveries` (chỉ cùng `CampaignItemId`, từ các `SupplierDeliveryId != this.Id`, loại trừ hoàn toàn phiếu giao hàng hiện tại dù phiếu này đã lưu DB). Nếu `priorReceivedOtherDeliveries < 0`, từ chối trước mutation với `SupplierDeliveryErrors.InvalidPriorReceivedQuantity`.
     - Quy tắc chống cộng trùng tuần tự: `TotalReceived = priorReceivedOtherDeliveries + this.Lines.Where(l => l.CampaignItemId == campaignItemId).Sum(l => l.ReceivedQuantity) + receivedQuantity` (dòng trong phiếu hiện tại chỉ được tính một lần trong bộ nhớ rồi cộng dòng mới).
     - **Quy tắc Nhận Thừa Hàng (Excess Receipt Guard per UC-020:264 & Lựa chọn 3A đã duyệt):** Nếu tổng số lượng nhận lũy kế vượt quá số lượng đã chốt mua (`TotalReceived > PurchasedQuantity`), hệ thống cảnh báo và bắt buộc thỏa mãn đồng thời hai điều kiện:
       1. Bắt buộc có ghi chú giải trình tại gốc phiếu giao hàng `SupplierDelivery.Note` không được để trống hoặc chỉ chứa khoảng trắng. Thiếu ghi chú -> từ chối trước mutation với lỗi `SupplierDeliveryErrors.ExcessDeliveryNoteRequired`.
       2. Bắt buộc có xác nhận vượt mua riêng từ Đại diện HTX (`confirmedExcess == true`). Không lấy việc có ghi chú `Note` thay thế cho xác nhận tường minh. Có ghi chú nhưng chưa xác nhận -> từ chối trước mutation với lỗi `SupplierDeliveryErrors.ExcessReceiptConfirmationRequired`.
       Không âm thầm nhận thừa và không cấm đoán cứng nhắc việc nhận thừa khi đối tác giao dôi dư; mọi từ chối diễn ra trước mutation, giữ nguyên trạng thái và toàn bộ các dòng hiện có của phiếu giao hàng.
  4. **Bàn giao Vật tư Cho Vườn Thành Viên (`InputHandover` & `InputHandoverLine`):**
     - HTX lập phiếu bàn giao vật tư cho từng vườn thành viên ở trạng thái khởi tạo `WaitingForConfirmation` (`UC-021`).
     - Giới hạn số lượng xuất bàn giao (`HandoverQuantity > 0`): Không vượt quá hạn mức phân bổ còn lại của vườn (`AllocatedQuantity - AlreadyHandedOver`) và không vượt quá số lượng hàng HTX đã thực nhận từ nhà cung cấp nhưng chưa bàn giao (`TotalReceivedFromSupplier - TotalAlreadyHandedOver`) (`GBR-21`, `conceptual:608`).
     - **Đối soát Thực nhận & Xác nhận Bàn giao (Confirm Receipt & Discrepancy):** Khi Chủ vườn kiểm đếm và xác nhận thực nhận (`Confirmed`), bắt buộc cập nhật số lượng thực nhận (`ReceivedQuantity >= 0`), thời điểm xác nhận (`ConfirmedAt`), và người xác nhận (`ConfirmedBy`).
     - Nếu có chênh lệch (`ReceivedQuantity != HandoverQuantity`), bắt buộc phải nhập lý do chênh lệch (`DiscrepancyReason`) (`UC-022:287-289`, `GBR-23`). Cho phép `ReceivedQuantity == 0` (thiếu hàng hoàn toàn hoặc hàng hỏng từ chối nhận).

---

## 2. Actor & Quyền

| Actor | Quyền hạn được phép trong nghiệp vụ |
| :--- | :--- |
| **Đại diện Hợp tác xã (`CooperativeRepresentative`)** | - Tạo đợt mua chung vật tư (`InputCampaign`), thiết lập chế độ mua (`Mode`), thông tin NCC (`SupplierArrangement`), hạn đăng ký (`RegistrationDeadline`), và danh mục mặt hàng (`CampaignItem`) (`UC-014`).<br>- Công bố mở đợt mua chung cho xã viên đăng ký (`Draft -> Open`) khi có ít nhất 1 item và deadline còn trong tương lai (`UC-015`).<br>- Rà soát tổng hợp nhu cầu đăng ký (`UC-017`, xem xét không làm đổi dữ liệu). Chuyển trạng thái sang `RegistrationClosed` khi đã quá hạn đăng ký (`currentDate > RegistrationDeadline`). Không cấp quyền chốt đóng thủ công sớm trước hạn.<br>- Xác nhận kết quả đàm phán mua hàng với nhà cung cấp (`RegistrationClosed -> Purchased`), cập nhật bắt buộc `PurchasedQuantity >= 0`, `UnitPrice >= 0`, `SupplierReference`, và `ExpectedDeliveryDate` (`UC-018`).<br>- Thực hiện phân bổ chỉ tiêu vật tư (`AllocatedQuantity >= 0`) cho từng vườn thành viên khi có chênh lệch (`PurchasedQuantity != sum(RequestedQuantity)`) (`UC-019`).<br>- Ghi nhận các đợt giao hàng từ nhà cung cấp (`SupplierDelivery`), xác nhận và nhập ghi chú giải trình khi nhận thừa (`UC-020`).<br>- Lập phiếu bàn giao vật tư (`InputHandover`) ở trạng thái `WaitingForConfirmation` gửi cho vườn thành viên (`UC-021`). |
| **Chủ vườn (`OrchardOwner`)** | - Xem danh sách các đợt mua chung đang mở (`Open`) cấp HTX.<br>- Đăng ký nhu cầu mua vật tư (`InputDemand`) cho vườn của mình (`RequestedQuantity > 0`, `RegistrationDate`) khi campaign đang `Open` và `current date <= RegistrationDeadline` (`UC-016`).<br>- Điều chỉnh số lượng hoặc rút yêu cầu đăng ký khi đợt mua chung đang `Open` và chưa quá hạn đăng ký; ghi nhận `ChangeHistory` trong cùng transaction (ADR-021).<br>- Xác nhận thực nhận vật tư trên phiếu bàn giao (`WaitingForConfirmation -> Confirmed`), cập nhật bắt buộc `ReceivedQuantity >= 0`, `ConfirmedAt`, `ConfirmedBy`, và ghi rõ `DiscrepancyReason` nếu có chênh lệch (`UC-022`). |

**Actor KHÔNG thuộc phạm vi:**
- Nhà cung cấp vật tư (`Supplier`): Là đối tác thương mại bên ngoài (External Commercial Party), không có tài khoản truy cập hệ thống; thông tin nhà cung cấp được lưu dưới dạng văn bản và số tham chiếu chứng từ (`DeliveryReference`) trên phiếu giao hàng.
- Người dùng chưa đăng nhập (Anonymous): Bị từ chối hoàn toàn (401 Unauthorized).

---

## 3. Yêu cầu chức năng (EARS)

### Luôn đúng (Ubiquitous)

- THE hệ thống SHALL tổ chức phân hệ FE-01 thành đúng **3 Aggregate Roots** và **4 Child Entities**:
  1. `InputCampaign` (Aggregate Root, quản lý child entity `CampaignItem`).
  2. `CampaignItem` (Child entity gắn với `InputCampaign`, trỏ `InputProductId`).
  3. `InputDemand` (Associative / Child entity gắn với `InputCampaign` và `CampaignItem`, thuộc `MemberOrchardId`).
  4. `SupplierDelivery` (Aggregate Root, quản lý child entity `SupplierDeliveryLine`).
  5. `SupplierDeliveryLine` (Child entity gắn với `SupplierDelivery`, trỏ `CampaignItemId`).
  6. `InputHandover` (Aggregate Root, quản lý child entity `InputHandoverLine`, thuộc `MemberOrchardId`).
  7. `InputHandoverLine` (Child entity gắn với `InputHandover`, trỏ `CampaignItemId`).
- THE hệ thống SHALL sử dụng `uniqueidentifier` (`Guid`, `ValueGeneratedNever`) cho toàn bộ Primary Key của 7 thực thể.
- THE hệ thống SHALL áp dụng độ chính xác số học chuẩn theo ADR-019:
  - `decimal(18,2)` cho các trường tiền tệ: `EstimatedUnitPrice`, `UnitPrice`.
  - `decimal(18,4)` cho các trường khối lượng và số lượng vật tư: `OfferedQuantity`, `PurchasedQuantity`, `RequestedQuantity`, `AllocatedQuantity`, `ReceivedQuantity` (NCC), `HandoverQuantity`, `ReceivedQuantity` (Vườn).
- THE hệ thống SHALL duy trì 4 đại lượng số lượng vật tư hoàn toàn độc lập trên từng dòng nhu cầu và bàn giao: `RequestedQuantity`, `AllocatedQuantity`, `HandoverQuantity`, `ReceivedQuantity`.
- THE hệ thống SHALL phân định rõ ràng kiểu ngày và thời gian theo `.rules/datetime.md`:
  - Kiểu ngày nghiệp vụ thuần túy (`DateOnly` trong C# / `date` trong SQL Server) cho các mốc lịch: `RegistrationDeadline`, `ExpectedDeliveryDate`, `RegistrationDate`, `DeliveryDate`, `HandoverDate`. Domain nhận ngày hiện tại từ ngoài (qua tham số hoặc `TimeProvider`), không tự mở background job.
  - Kiểu thời điểm UTC (`DateTimeOffset` trong C# / `datetimeoffset` trong SQL Server) cho audit tracking (`CreatedAt`, `ModifiedAt`) và thời điểm xác nhận (`ConfirmedAt`).

### Theo sự kiện (Event-driven)

- WHEN Đại diện HTX tạo mới đợt mua chung vật tư, THE hệ thống SHALL khởi tạo `InputCampaign` ở trạng thái `Draft`, với `SupplierArrangement` bắt buộc, `RegistrationDeadline` kiểu `date`, và `Notes` tùy chọn (`UC-014`).
- WHEN Đại diện HTX công bố đợt mua chung (`Publish`), THE hệ thống SHALL chuyển trạng thái `InputCampaign` từ `Draft` sang `Open` khi thỏa mãn đồng thời:
  - Có ít nhất 1 `CampaignItem` được cấu hình.
  - `RegistrationDeadline` phải lớn hơn ngày hiện tại (`RegistrationDeadline > currentDate`) (`UC-015`).
- WHEN Chủ vườn gửi đăng ký nhu cầu, THE hệ thống SHALL tạo bản ghi `InputDemand` với `RequestedQuantity > 0`, `AllocatedQuantity = null`, `RegistrationDate = currentDate`, với điều kiện `InputCampaign.Status == Open`, `currentDate <= RegistrationDeadline`, và vườn thuộc quyền sở hữu của Chủ vườn (`UC-016`).
- WHEN Chủ vườn điều chỉnh hoặc rút đăng ký nhu cầu (`Revise / Withdraw`), THE hệ thống SHALL cho phép cập nhật hoặc hủy bản ghi với điều kiện `InputCampaign.Status == Open` và `currentDate <= RegistrationDeadline`, đồng thời ghi nhận bản ghi `ChangeHistory` trong cùng transaction per ADR-021.
- WHEN Đại diện HTX rà soát nhu cầu (`UC-017`), THE hệ thống SHALL cung cấp dữ liệu tổng hợp và bảo đảm không làm thay đổi bất kỳ trạng thái dữ liệu nào (Postcondition: No data is changed).
- WHEN ngày hiện tại vượt quá hạn đăng ký (`currentDate > RegistrationDeadline`), THE hệ thống SHALL chuyển trạng thái `InputCampaign` từ `Open` sang `RegistrationClosed`, từ chối mọi thao tác đăng ký mới, sửa đổi hoặc rút nhu cầu (áp guard chặn mọi đăng ký mới khi `currentDate > RegistrationDeadline` ngay cả khi background job cập nhật trạng thái chưa chạy). Cấm HTX chủ động đóng đăng ký thủ công sớm trước hạn.
- WHEN Đại diện HTX xác nhận kết quả mua hàng (`Confirm Purchase`), THE hệ thống SHALL chuyển trạng thái `InputCampaign` từ `RegistrationClosed` sang `Purchased`, cập nhật trên từng `CampaignItem`:
  - `PurchasedQuantity` bắt buộc phải có (không được null) và `nonnegative >= 0` (cho phép `= 0` nếu không đàm phán mua được mặt hàng đó) (`F1`, `UC-018`).
  - `UnitPrice` bắt buộc phải có (không được null) và `nonnegative >= 0` (cho phép `= 0` nếu là hàng tài trợ miễn phí) (`F1`, `UC-018`).
  - Cập nhật số tham chiếu hợp đồng/đơn hàng NCC `SupplierReference` và ngày dự kiến giao `ExpectedDeliveryDate` kiểu `date`.
  - Thao tác `ConfirmPurchase(allDemands)` yêu cầu caller (Application layer qua abstraction Clean Architecture) resolve đầy đủ ngữ cảnh `allDemands`. Domain thuần C# kiểm tra in-memory: `allDemands` không được `null` (unresolved context) và toàn bộ demand (nếu có) phải thuộc về chiến dịch (`d.InputCampaignId == Id`). Chấp nhận `allDemands` là tập rỗng hợp lệ (resolved-empty) khi chiến dịch không có nhu cầu nào đăng ký (`totalRequested = 0`) mà không đòi hỏi minimum-demand; `PurchasedQuantity` vẫn tuân thủ guard `>= 0` hiện có (nếu `PurchasedQuantity != totalRequested` thì chuyển sang nhánh phân bổ thủ công theo quy định hiện có).
  - Hệ thống snapshot trạng thái trước phân bổ: nếu bất kỳ demand nào thất bại trong quá trình auto-allocation, hệ thống hoàn nguyên snapshot toàn bộ và trả `Result.Failure`, giữ nguyên trạng thái `RegistrationClosed`. Từ chối trước mutation với `InputCampaignErrors.ContextResolutionFailed` nếu `allDemands` là null hoặc chứa demand ngoại lai.
- WHEN `PurchasedQuantity == sum(RequestedQuantity)` của một `CampaignItem`, THE hệ thống SHALL kích hoạt nhánh tự động phân bổ (Auto-allocation), tự động gán `AllocatedQuantity = RequestedQuantity` cho toàn bộ các bản ghi `InputDemand` của mặt hàng đó (`UC-018:240 Step 6.2`), kiểm tra trần qua collection ngữ cảnh `otherDemands` (tự động loại trừ chính demand đang xét để chống cộng trùng); hoàn nguyên snapshot phân bổ nếu có lỗi ngữ cảnh hoặc vi phạm trần.
- WHEN `PurchasedQuantity != sum(RequestedQuantity)` của một `CampaignItem` (kể cả trường hợp mua được ít hơn hoặc nhiều hơn số lượng đăng ký), THE hệ thống SHALL yêu cầu Đại diện HTX phân bổ thủ công (`UC-019`), cho phép gán `AllocatedQuantity >= 0` (cho phép `= 0` cho vườn không được nhận) và bảo đảm `priorAllocated + allocatedQuantity <= PurchasedQuantity`. Caller bắt buộc cung cấp collection `otherDemands` của mặt hàng; Domain tự động loại trừ chính bản ghi đang phân bổ (`d.Id != Id`), tính `priorAllocated = otherDemands.Where(d => d.Id != Id && d.CampaignItemId == CampaignItemId).Sum(d => d.AllocatedQuantity ?? 0m)`. Từ chối trước mutation với `CampaignItemErrors.ContextResolutionFailed` nếu `otherDemands` bị null hoặc chứa demand sai mặt hàng.
- WHEN Đại diện HTX ghi nhận hàng về từ nhà cung cấp, THE hệ thống SHALL tạo `SupplierDelivery` (với `DeliveryReference` và `DeliveryDate` kiểu `date`) và các dòng `SupplierDeliveryLine` với `ReceivedQuantity > 0` (`UC-020`):
  - Bắt buộc `ReceivedQuantity > 0` trên cả phương thức thêm dòng `AddLine` và factory tĩnh `SupplierDeliveryLine.Create`; từ chối `ReceivedQuantity <= 0` bằng `Result.Failure(SupplierDeliveryErrors.ReceivedQuantityMustBePositive)` thay vì ném exception.
  - Caller bắt buộc cung cấp `priorReceivedOtherDeliveries` biểu thị tổng số lượng đã nhận cùng `CampaignItemId` từ các phiếu giao hàng khác (`SupplierDeliveryId != this.Id`, loại trừ hoàn toàn phiếu giao hàng hiện tại dù phiếu này đã lưu DB). Từ chối trước mutation với `SupplierDeliveryErrors.InvalidPriorReceivedQuantity` nếu `priorReceivedOtherDeliveries < 0`.
  - Chống cộng trùng tuần tự: `TotalReceived = priorReceivedOtherDeliveries + this.Lines.Where(l => l.CampaignItemId == campaignItemId).Sum(l => l.ReceivedQuantity) + receivedQuantity` (dòng của phiếu hiện tại chỉ cộng một lần trong bộ nhớ rồi cộng dòng mới).
  - Nếu tổng số lượng hàng nhận lũy kế vượt quá số lượng đã chốt mua (`TotalReceived > PurchasedQuantity`), THE hệ thống SHALL kích hoạt Excess Receipt Guard per `UC-020:264` (Lựa chọn 3A đã duyệt), bắt buộc đồng thời:
    - Bắt buộc có ghi chú giải trình tại gốc phiếu giao hàng `SupplierDelivery.Note` không được để trống hoặc chỉ chứa khoảng trắng. Thiếu ghi chú -> từ chối trước mutation với lỗi `SupplierDeliveryErrors.ExcessDeliveryNoteRequired`.
    - Bắt buộc có xác nhận vượt mua riêng từ Đại diện HTX (`confirmedExcess == true`). Không lấy việc có ghi chú `Note` thay thế cho xác nhận tường minh. Có ghi chú nhưng chưa xác nhận -> từ chối trước mutation với lỗi `SupplierDeliveryErrors.ExcessReceiptConfirmationRequired`.
    - Mọi từ chối diễn ra trước mutation, giữ nguyên các dòng hiện có của phiếu giao hàng.
- WHEN Đại diện HTX lập phiếu bàn giao vật tư cho vườn, THE hệ thống SHALL tạo `InputHandover` ở trạng thái `WaitingForConfirmation` với `HandoverDate` kiểu `date` và các dòng `InputHandoverLine` thỏa mãn đồng thời:
  - `HandoverQuantity > 0`.
  - `HandoverQuantity <= (InputDemand.AllocatedQuantity - AlreadyHandedOver)` (không vượt hạn mức phân bổ còn lại của vườn).
  - `HandoverQuantity <= (TotalReceivedFromSupplier - TotalAlreadyHandedOver)` (không vượt lượng hàng HTX thực có trong kho chưa bàn giao).
- WHEN Chủ vườn xác nhận nhận hàng (`Confirm Receipt`), THE hệ thống SHALL chuyển trạng thái `InputHandover` từ `WaitingForConfirmation` sang `Confirmed`, ghi nhận `ConfirmedAt` (UTC) và `ConfirmedBy` (`Guid`), cập nhật `ReceivedQuantity` trên từng dòng:
  - `ReceivedQuantity` bắt buộc phải có (không được null) và `nonnegative >= 0` (`F1`, `UC-022`).
  - Nếu `ReceivedQuantity != HandoverQuantity`, THE hệ thống SHALL bắt buộc `DiscrepancyReason` không được để trống hoặc null (`UC-022:287-289`, `GBR-23`).
  - Nếu `ReceivedQuantity == 0`, THE hệ thống SHALL chấp nhận trạng thái thiếu hàng hoàn toàn và không tạo giao dịch tăng kho cá nhân giả (`F1`).

### Theo trạng thái (State-driven)

- WHILE `InputCampaign.Status == Draft`, THE hệ thống SHALL cho phép thêm, sửa, xóa các `CampaignItem`, cập nhật thông tin đợt mua chung.
- WHILE `InputCampaign.Status == Open`, THE hệ thống SHALL cấm thay đổi cấu trúc danh mục `CampaignItem`, chỉ cho phép tiếp nhận, sửa đổi, rút `InputDemand` khi `currentDate <= RegistrationDeadline`.
- WHILE `InputCampaign.Status == RegistrationClosed`, THE hệ thống SHALL cấm mọi thao tác đăng ký, sửa đổi hoặc rút nhu cầu, cho phép thực hiện chốt mua hàng (`Confirm Purchase`).
- WHILE `InputCampaign.Status == Purchased`, THE hệ thống SHALL cho phép phân bổ thủ công (nếu có chênh lệch), ghi nhận đợt giao hàng từ NCC (`SupplierDelivery`), và lập phiếu bàn giao (`InputHandover`).
- WHILE `InputHandover.Status == WaitingForConfirmation`, THE hệ thống SHALL cho phép Chủ vườn kiểm đếm ngoài thực địa và xác nhận thực nhận.
- WHILE `InputHandover.Status == Confirmed`, THE hệ thống SHALL khóa bất biến toàn bộ phiếu bàn giao, cấm sửa đổi số lượng hoặc xác nhận lần thứ hai (Idempotent).

### Xử lý lỗi & edge case (Unwanted) ★

- WHERE `InputCampaign.Mode == QuantityLimitedOffer` và `OfferedQuantity <= 0`, THE hệ thống SHALL từ chối với lỗi `InputCampaignErrors.InvalidOfferedQuantity`.
- WHERE Công bố đợt mua chung (`Publish`) khi chưa có `CampaignItem` nào hoặc `RegistrationDeadline <= currentDate`, THE hệ thống SHALL từ chối với lỗi `InputCampaignErrors.CannotPublishWithoutItemsOrValidDeadline`.
- WHERE Vườn thành viên đăng ký nhu cầu khi đợt mua chung không ở trạng thái `Open`, THE hệ thống SHALL từ chối với lỗi `InputCampaignErrors.CampaignNotOpen`.
- WHERE Vườn thành viên đăng ký, sửa, hoặc rút nhu cầu khi đã quá hạn đăng ký (`currentDate > RegistrationDeadline`), THE hệ thống SHALL từ chối với lỗi `InputCampaignErrors.RegistrationDeadlineExpired`.
- WHERE `InputDemand.RequestedQuantity <= 0`, THE hệ thống SHALL từ chối với lỗi `InputDemandErrors.QuantityMustBePositive`.
- WHERE Thực hiện Confirm Purchase khi đợt mua chung không ở trạng thái `RegistrationClosed`, THE hệ thống SHALL từ chối với lỗi `InputCampaignErrors.CampaignNotReadyForPurchase`.
- WHERE Confirm Purchase mà `PurchasedQuantity` hoặc `UnitPrice` bị thiếu (null) hoặc âm (`< 0`), THE hệ thống SHALL từ chối với lỗi `CampaignItemErrors.PurchasedQuantityAndPriceRequired`.
- WHERE Thực hiện Confirm Purchase mà tập ngữ cảnh `allDemands` bị null (unresolved) hoặc chứa các demand không thuộc về chiến dịch hiện tại (`d.InputCampaignId != Id`), THE hệ thống SHALL từ chối trước mutation với lỗi `InputCampaignErrors.ContextResolutionFailed` (literal: `"InputCampaign.ContextResolutionFailed"`, HTTP 400, `ErrorPayloadLocation.ErrorCode`) và giữ nguyên trạng thái `RegistrationClosed` (cho phép tập rỗng resolved-empty hợp lệ khi chiến dịch không có nhu cầu nào đăng ký).
- WHERE `InputDemand.AllocatedQuantity < 0`, THE hệ thống SHALL từ chối với lỗi `InputDemandErrors.NegativeAllocatedQuantity`.
- WHERE Thực hiện phân bổ chỉ tiêu vật tư (`Allocate`) mà tập ngữ cảnh `otherDemands` bị null (unresolved) hoặc chứa các demand không cùng `CampaignItemId`, THE hệ thống SHALL từ chối trước mutation với lỗi `CampaignItemErrors.ContextResolutionFailed` (literal: `"CampaignItem.ContextResolutionFailed"`, HTTP 400, `ErrorPayloadLocation.ErrorCode`) và giữ nguyên trạng thái phân bổ.
- WHERE Tổng số lượng phân bổ của các vườn (tính bằng `priorAllocated` từ `otherDemands` đã loại trừ chính demand đang xét cộng với số lượng mới) vượt quá số lượng đã mua (`priorAllocated + allocatedQuantity > PurchasedQuantity`), THE hệ thống SHALL từ chối trước mutation với lỗi `CampaignItemErrors.AllocationExceedsPurchasedQuantity`.
- WHERE Thêm dòng phiếu tiếp nhận giao hàng (`AddLine`) hoặc khởi tạo dòng tiếp nhận (`SupplierDeliveryLine.Create`) mà số lượng nhận không dương (`ReceivedQuantity <= 0`), THE hệ thống SHALL từ chối với lỗi `SupplierDeliveryErrors.ReceivedQuantityMustBePositive` (literal: `"SupplierDelivery.ReceivedQuantityMustBePositive"`, HTTP 400, `ErrorPayloadLocation.ErrorCode`; thay vì ném ngoại lệ) và giữ nguyên các dòng hiện có của phiếu.
- WHERE Tiếp nhận giao hàng từ NCC mà tổng số lượng nhận từ các phiếu khác bị âm (`priorReceivedOtherDeliveries < 0`), THE hệ thống SHALL từ chối trước mutation với lỗi `SupplierDeliveryErrors.InvalidPriorReceivedQuantity` (literal: `"SupplierDelivery.InvalidPriorReceivedQuantity"`, HTTP 400, `ErrorPayloadLocation.ErrorCode`) và giữ nguyên dữ liệu phiếu.
- WHERE Tiếp nhận hàng từ NCC có tổng nhận lũy kế vượt số lượng đã mua (`TotalReceived > PurchasedQuantity`) mà thiếu ghi chú giải trình (`Note` để trống, null, hoặc chỉ chứa khoảng trắng), THE hệ thống SHALL từ chối trước mutation với lỗi `SupplierDeliveryErrors.ExcessDeliveryNoteRequired` và giữ nguyên các dòng hiện có của phiếu.
- WHERE Tiếp nhận hàng từ NCC có tổng nhận lũy kế vượt số lượng đã mua (`TotalReceived > PurchasedQuantity`), đã có ghi chú giải trình `Note` nhưng chưa có xác nhận vượt mua từ Đại diện HTX (`confirmedExcess == false`), THE hệ thống SHALL từ chối trước mutation với lỗi `SupplierDeliveryErrors.ExcessReceiptConfirmationRequired` (literal: `"SupplierDelivery.ExcessReceiptConfirmationRequired"`, HTTP 400, `ErrorPayloadLocation.ErrorCode`) và giữ nguyên các dòng hiện có của phiếu.

> ℹ️ **Hợp đồng Metadata Lỗi Mới (F3 Error Metadata Contract):** Đúng năm literal mã lỗi mới được chuẩn hóa theo hợp đồng F3 đã duyệt gồm:
> - `CampaignItem.ContextResolutionFailed`
> - `InputCampaign.ContextResolutionFailed`
> - `SupplierDelivery.ReceivedQuantityMustBePositive`
> - `SupplierDelivery.InvalidPriorReceivedQuantity`
> - `SupplierDelivery.ExcessReceiptConfirmationRequired`
> Cả năm mã đều có metadata HTTP status **400 Bad Request**, vị trí payload **`ErrorPayloadLocation.ErrorCode`** (RFC 9457 ProblemDetails), trả về `Result.Failure`, bảo đảm giữ nguyên dữ liệu bất biến trước mutation theo đúng điều kiện hiện có.
- WHERE `InputHandoverLine.HandoverQuantity` vượt quá hạn mức phân bổ còn lại của vườn, THE hệ thống SHALL từ chối với lỗi `InputHandoverErrors.HandoverExceedsAllocation`.
- WHERE `InputHandoverLine.HandoverQuantity` vượt quá số lượng hàng HTX hiện có trong kho chưa bàn giao, THE hệ thống SHALL từ chối với lỗi `InputHandoverErrors.HandoverExceedsAvailableStock`.
- WHERE Xác nhận bàn giao khi phiếu không ở trạng thái `WaitingForConfirmation`, THE hệ thống SHALL từ chối với lỗi `InputHandoverErrors.InvalidHandoverStatus`.
- WHERE Xác nhận bàn giao mà `ReceivedQuantity` bị thiếu (null) hoặc âm (`< 0`), THE hệ thống SHALL từ chối với lỗi `InputHandoverErrors.ReceivedQuantityRequired`.
- WHERE `InputHandoverLine.ReceivedQuantity != HandoverQuantity` nhưng `DiscrepancyReason` bị để trống hoặc null, THE hệ thống SHALL từ chối với lỗi `InputHandoverErrors.DiscrepancyReasonRequired`.
- WHERE Chủ vườn thao tác trên `InputDemand` hoặc `InputHandover` không thuộc sở hữu của vườn mình, THE hệ thống SHALL từ chối với lỗi **404 Not Found** (bảo mật quyền riêng tư per `AGENTS.md`).

---

## 4. Yêu cầu phi chức năng

- **Bảo toàn Số học & Scale:** Mọi phép tính phân bổ, tổng hợp, và kiểm tra chênh lệch số lượng phải thực hiện chính xác trên kiểu `decimal(18,4)` với scale $\le 4$, không làm tròn thô bạo bằng `Math.Round` làm mất mát đơn vị nhỏ (phù hợp liều lượng gram/ml của vật tư tiêu hao).
- **Audit & Hợp Đồng Truy Vết Dữ Liệu (CONSTITUTION.md Điều 2 & ADR-021 — Sửa A1):**
  - **Yêu cầu Điều 2 CONSTITUTION:** Mọi thao tác CREATE, UPDATE, DELETE trên các thực thể nghiệp vụ bắt buộc phải ghi nhận thông tin audit: ai (actor đáng tin cậy), làm gì (action), lúc nào (thời gian UTC), và từ IP nào (client IP). Về thao tác xóa, business entity bắt buộc dùng soft delete (`DeletedAt`); các cấu hình `DeleteBehavior` trong cơ sở dữ liệu (cascade, restrict, no action) dùng để bảo toàn tính toàn vẹn tham chiếu và chống chu trình xóa (SQL 1785), tuyệt đối không đồng nghĩa với quyền thực hiện hard delete dữ liệu nghiệp vụ.
  - **Kế thừa Thực thể Hiện Hành:** Toàn bộ 7 thực thể kế thừa chuẩn `BaseAuditableEntity.cs` của solution: lưu trữ `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy` (lấy danh tính đáng tin từ `ICurrentUser.Id`) và mốc thời gian UTC. Tuyệt đối không dùng tên trường generic lệch chuẩn (`UpdatedAt`/`UpdatedBy`).
  - **Ghi Nhận Lịch Sử Biến Động Chủ Động (Explicit ChangeHistory per ADR-021):**
    * Khi Vườn thành viên điều chỉnh số lượng hoặc rút yêu cầu đăng ký (`InputDemand`), hoặc khi HTX điều chỉnh phân bổ, hệ thống bắt buộc phải ghi nhận bản ghi `ChangeHistory` (ghi rõ `OldValue`, `NewValue`, `Action`, `Reason`, `ActorType`, `ActorId`) trong **CÙNG một Database Transaction** với thao tác cập nhật dữ liệu.
  - **Khoảng cách Kỹ thuật & Ranh giới Kiến trúc (Technical Gap & Architectural Boundary):**
    * Hạ tầng kỹ thuật live hiện hành (`BaseAuditableEntity.cs` chỉ có 4 trường; `AuditableEntityInterceptor.cs:37-51` chỉ tự gán Created/Modified khi Added/Modified, không ghi nhận action, không có IP và không xử lý Deleted; `ChangeHistory.cs:42-74` không có trường lưu Client IP; log bảo mật Serilog có IP nhưng không thay thế audit mọi thao tác CRUD nghiệp vụ) hiện còn **khoảng cách kỹ thuật (gap) về Client IP và độ bao phủ toàn diện mọi thao tác CRUD**.
    * Việc hoàn tất 4 trường của `BaseAuditableEntity` và hỗ trợ `ChangeHistory` ở tầng Domain & Persistence Đợt 7 là điều kiện cần nhưng CHƯA ĐỦ để chứng nhận tuân thủ toàn diện Điều 2.
    * Giải quyết triệt để gap về Client IP, audit action và soft delete toàn hệ thống là yêu cầu phối hợp hạ tầng dùng chung và Application orchestration tương lai, chưa có thiết kế mở rộng được duyệt trong phạm vi Đợt 7. Tầng Domain & Persistence Đợt 7 cung cấp cấu trúc thực thể và invariants; tầng Application tương lai không được coi việc chưa có hạ tầng là lý do miễn trừ yêu cầu của Điều 2.
- **Ranh giới Tính Nguyên tử & Độc lập Tồn kho (Atomic Transaction Boundary & Idempotency):**
  - Thao tác xác nhận bàn giao (`InputHandover.Confirm`) và việc ghi tăng tồn kho cá nhân của vườn (`InventoryItem.RecordStockReceipt`) phải được thực thi trong **CÙNG một Database Transaction** ở tầng Application orchestration tương lai.
  - Phải bảo đảm tính Idempotent: Tuyệt đối không ghi tăng kho lần hai nếu phiếu bàn giao đã ở trạng thái `Confirmed`.

---

## 5. Dữ liệu & Cấu trúc Lưu trữ

### 5.1. Định nghĩa Bảng & Khóa Chính

1. **`InputCampaigns`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `CampaignName` (`nvarchar(200)`, NOT NULL).
   - `Mode` (`int`, NOT NULL — `1: DemandCollection`, `2: QuantityLimitedOffer`).
   - `SupplierArrangement` (`nvarchar(250)`, NOT NULL — Cách thức thỏa thuận/sắp xếp nhà cung cấp).
   - `Status` (`int`, NOT NULL — `1: Draft`, `2: Open`, `3: RegistrationClosed`, `4: Purchased`).
   - `RegistrationDeadline` (`date`, NOT NULL — Kiểu ngày nghiệp vụ thuần túy).
   - `DeliveryWindowNote` (`nvarchar(500)`, NULL).
   - `Notes` (`nvarchar(1000)`, NULL).
   - Audit fields: `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy` (per `BaseAuditableEntity.cs`).
2. **`CampaignItems`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `InputCampaignId` (`uniqueidentifier`, NOT NULL, FK trỏ `InputCampaigns`).
   - `InputProductId` (`uniqueidentifier`, NOT NULL, FK trỏ danh mục chuẩn `InputProducts`).
   - `UnitId` (`uniqueidentifier`, NOT NULL, FK trỏ `Units`).
   - `EstimatedUnitPrice` (`decimal(18,2)`, NOT NULL, `>= 0` per proposal P:20760; cho phép đơn giá ước tính = 0 cho vật tư tài trợ hoặc khảo nghiệm).
   - `OfferedQuantity` (`decimal(18,4)`, NULL — bắt buộc `> 0` nếu `Mode == QuantityLimitedOffer`).
   - `PurchasedQuantity` (`decimal(18,4)`, NULL — bắt buộc `nonnegative >= 0` khi `Purchased`).
   - `UnitPrice` (`decimal(18,2)`, NULL — bắt buộc `nonnegative >= 0` khi `Purchased`).
   - `SupplierReference` (`nvarchar(100)`, NULL — Số hợp đồng/tham chiếu đơn mua NCC).
   - `ExpectedDeliveryDate` (`date`, NULL — Ngày dự kiến NCC giao hàng, kiểu ngày thuần túy).
3. **`InputDemands`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `InputCampaignId` (`uniqueidentifier`, NOT NULL, FK trỏ `InputCampaigns`).
   - `CampaignItemId` (`uniqueidentifier`, NOT NULL, FK trỏ `CampaignItems`).
   - `MemberOrchardId` (`uniqueidentifier`, NOT NULL, FK trỏ `MemberOrchards`).
   - `RequestedQuantity` (`decimal(18,4)`, NOT NULL, `> 0`).
   - `AllocatedQuantity` (`decimal(18,4)`, NULL — bắt buộc `nonnegative >= 0` khi đã phân bổ).
   - `RegistrationDate` (`date`, NOT NULL — Ngày đăng ký nhu cầu, kiểu ngày thuần túy).
   - `Notes` (`nvarchar(500)`, NULL).
4. **`SupplierDeliveries`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `InputCampaignId` (`uniqueidentifier`, NOT NULL, FK trỏ `InputCampaigns`).
   - `DeliveryReference` (`nvarchar(100)`, NOT NULL — Số hóa đơn/phiếu giao hàng của NCC).
   - `DeliveryDate` (`date`, NOT NULL — Ngày giao hàng, kiểu ngày thuần túy).
   - `Note` (`nvarchar(1000)`, NULL — Bắt buộc nhập nếu nhận thừa so với số lượng chốt mua).
   - Audit fields: `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`.
5. **`SupplierDeliveryLines`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `SupplierDeliveryId` (`uniqueidentifier`, NOT NULL, FK trỏ `SupplierDeliveries`).
   - `CampaignItemId` (`uniqueidentifier`, NOT NULL, FK trỏ `CampaignItems`).
   - `ReceivedQuantity` (`decimal(18,4)`, NOT NULL, `> 0`).
   - `Note` (`nvarchar(500)`, NULL).
6. **`InputHandovers`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `InputCampaignId` (`uniqueidentifier`, NOT NULL, FK trỏ `InputCampaigns`).
   - `MemberOrchardId` (`uniqueidentifier`, NOT NULL, FK trỏ `MemberOrchards`).
   - `HandoverCode` (`nvarchar(50)`, NOT NULL).
   - `HandoverDate` (`date`, NOT NULL — Ngày lập phiếu bàn giao, kiểu ngày thuần túy).
   - `Status` (`int`, NOT NULL — `1: WaitingForConfirmation`, `2: Confirmed`).
   - `ConfirmedAt` (`datetimeoffset`, NULL — Thời điểm xác nhận UTC).
   - `ConfirmedBy` (`uniqueidentifier`, NULL — ID người xác nhận).
   - `Notes` (`nvarchar(500)`, NULL).
   - Audit fields: `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`.
7. **`InputHandoverLines`** (PK `Id`, `uniqueidentifier`, `ValueGeneratedNever`):
   - `InputHandoverId` (`uniqueidentifier`, NOT NULL, FK trỏ `InputHandovers`).
   - `CampaignItemId` (`uniqueidentifier`, NOT NULL, FK trỏ `CampaignItems`).
   - `HandoverQuantity` (`decimal(18,4)`, NOT NULL, `> 0`).
   - `ReceivedQuantity` (`decimal(18,4)`, NULL — bắt buộc `nonnegative >= 0` khi xác nhận).
   - `DiscrepancyReason` (`nvarchar(500)`, NULL — bắt buộc nếu `ReceivedQuantity != HandoverQuantity`).

### 5.2. Delete Graph & Chống Chu trình Xóa (SQL Server Error 1785 Prevention — Sửa G1 & S7)

- **Ngắt chu trình Multiple Cascade Paths:**
  - `InputDemands.InputCampaignId`: Cấu hình `DeleteBehavior.NoAction` (để ngắt chu trình cascade từ `InputCampaigns` khi `InputDemands` đã nhận cascade từ `CampaignItems`).
- **Cascade xóa trong nội bộ Aggregate:**
  - `InputCampaign -> CampaignItems`: `DeleteBehavior.Cascade`.
  - `CampaignItem -> InputDemands`: `DeleteBehavior.Cascade`.
  - `SupplierDelivery -> SupplierDeliveryLines`: `DeleteBehavior.Cascade`.
  - `InputHandover -> InputHandoverLines`: `DeleteBehavior.Cascade`.
- **Ràng buộc liên kết giữa các Aggregate và bảng danh mục dùng chung (Restrict Edges đầy đủ theo S7):**
  - `InputCampaign -> SupplierDeliveries`: `DeleteBehavior.Restrict` (ngăn xóa campaign khi đã có phiếu giao hàng NCC).
  - `InputCampaign -> InputHandovers`: `DeleteBehavior.Restrict` (ngăn xóa campaign khi đã lập phiếu bàn giao cho vườn).
  - `CampaignItem -> SupplierDeliveryLines`: `DeleteBehavior.Restrict`.
  - `CampaignItem -> InputHandoverLines`: `DeleteBehavior.Restrict`.
  - Toàn bộ các quan hệ trỏ tới bảng ngoài (`MemberOrchard`, `InputProduct`, `Unit`): Cấu hình `DeleteBehavior.Restrict`.
- **Giới hạn Thẩm định Metadata so với Physical SQL Server Catalog:**
  - Cần phân định rõ: Việc kiểm tra metadata mô hình EF Core (`IModel.GetEntityTypes().SelectMany(...)`) bảo đảm cấu hình delete graph sạch và không có cascade cycle trên lý thuyết mô hình, nhưng **không thay thế kiểm chứng physical SQL Server catalog hay runtime execution** khi chạy migration DDL thật trên SQL Server.
  - Cấu hình delete behavior không cấp quyền xóa cứng (hard-delete) tùy tiện ở tầng nghiệp vụ; mọi nghiệp vụ hủy đợt mua chung hay thu hồi phiếu phải tuân thủ quy trình quản trị.

### 5.3. Các Chỉ Mục Nghiệp Vụ (Indexes)

- `UX_CampaignItems_InputCampaignId_InputProductId` (`InputCampaignId`, `InputProductId`) — Một mặt hàng chỉ xuất hiện 1 lần trong 1 đợt mua chung.
- `UX_InputDemands_MemberOrchardId_CampaignItemId` (`MemberOrchardId`, `CampaignItemId`) — Một vườn chỉ có tối đa 1 bản ghi nhu cầu cho 1 mặt hàng (`conceptual:201`).
- `UX_SupplierDeliveryLines_SupplierDeliveryId_CampaignItemId` (`SupplierDeliveryId`, `CampaignItemId`) — Một mặt hàng chỉ xuất hiện tối đa 1 dòng trong 1 phiếu giao hàng NCC (`conceptual:219`).
- `UX_InputHandovers_HandoverCode` (`HandoverCode`) — Mã phiếu bàn giao là duy nhất toàn hệ thống.
- `UX_InputHandoverLines_InputHandoverId_CampaignItemId` (`InputHandoverId`, `CampaignItemId`) — Một mặt hàng chỉ xuất hiện tối đa 1 dòng trong 1 phiếu bàn giao (`conceptual:237`).

---

## 6. Sơ đồ trạng thái

### 6.1. Vòng đời Đợt Mua Chung (`InputCampaignStatus`)

```text
[Draft] ──Publish (UC-015)──► [Open] ──Registration Deadline Passed (currentDate > RegistrationDeadline)──► [RegistrationClosed] ──Confirm Purchase (UC-018)──► [Purchased]
```

- **Chuyển trạng thái HỢP LỆ:**
  - `Draft` $\rightarrow$ `Open`: Khi HTX hoàn tất chuẩn bị danh mục mặt hàng (ít nhất 1 item) và `RegistrationDeadline > currentDate`.
  - `Open` $\rightarrow$ `RegistrationClosed`: Khi ngày hiện tại đã vượt quá hạn đăng ký (`currentDate > RegistrationDeadline` per proposal P:20735). Cấm HTX chủ động chốt đóng đăng ký sớm trước hạn khi chưa có chính sách được duyệt (`UC-017` là tác vụ rà soát chỉ xem không đổi dữ liệu, `UC-018` có tiền điều kiện chiến dịch đã ở trạng thái `RegistrationClosed`, không cấp quyền đóng sớm). Guard chặn mọi đăng ký mới khi `currentDate > RegistrationDeadline` ngay cả khi background job cập nhật trạng thái chưa chạy.
  - `RegistrationClosed` $\rightarrow$ `Purchased`: Khi HTX hoàn tất đàm phán mua hàng với NCC, xác nhận bắt buộc `PurchasedQuantity >= 0` và `UnitPrice >= 0`, `SupplierReference`, `ExpectedDeliveryDate`.
- **Chuyển trạng thái CẤM:**
  - Cấm nhảy cóc trạng thái: `Draft` $\rightarrow$ `RegistrationClosed`, `Draft` $\rightarrow$ `Purchased`, `Open` $\rightarrow$ `Purchased`.
  - Cấm mở lại đợt đã đóng hoặc đã mua: `RegistrationClosed` $\rightarrow$ `Open`, `Purchased` $\rightarrow$ `Open`, `Purchased` $\rightarrow$ `RegistrationClosed`.
  - Tuyệt đối không tự ý bổ sung trạng thái `Completed` hay `Cancelled` vào baseline khi chưa có quy định nghiệp vụ từ BMAD.

### 6.2. Vòng đời Phiếu Bàn Giao (`HandoverStatus`)

```text
[WaitingForConfirmation] ──Confirm Receipt (UC-022)──► [Confirmed]
```

- **Chuyển trạng thái HỢP LỆ:**
  - `WaitingForConfirmation` $\rightarrow$ `Confirmed`: Khi Chủ vườn kiểm đếm thực tế ngoài thực địa và xác nhận thực nhận vật tư.
- **Chuyển trạng thái CẤM:**
  - `Confirmed` $\rightarrow$ `WaitingForConfirmation` (phiếu bàn giao đã xác nhận là bất biến, một chiều).
  - Không khởi tạo ở trạng thái `Draft` (phiếu lập ra là gửi ngay cho vườn ở trạng thái `WaitingForConfirmation`).

---

## 7. Tiêu chí nghiệm thu (Acceptance Criteria)

> **Phân định phạm vi nghiệm thu (Applicability Boundary — Sửa A1):**
> - **Phạm vi Domain & Persistence Đợt 7:** Nghiệm thu các schema bảng, kiểu dữ liệu, độ chính xác số học (`decimal(18,2)`, `decimal(18,4)`), kiểu ngày nghiệp vụ (`DateOnly`/`date`), 4 trường audit chuẩn `BaseAuditableEntity` (`CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`), hỗ trợ thực thể `ChangeHistory` per ADR-021, cấu hình DeleteBehavior (cascade, restrict, no action), unique indexes, và các invariants/state guards trên Entity/Aggregate Root.
> - **Phạm vi Application Orchestration Tương lai & Hạ tầng Audit:** Các tiêu chí liên quan đến điều phối transaction liên aggregate (ghi nhận `ChangeHistory` trong cùng transaction per ADR-021, đồng bộ ghi tăng kho cá nhân với `InventoryItem`, kiểm soát phân quyền bảo mật 404 per `ICurrentUser`), và việc thực thi đầy đủ hợp đồng audit CONSTITUTION Điều 2 (ghi nhận actor, action, timestamp, client IP cho mọi thao tác CREATE/UPDATE/DELETE và cơ chế soft delete) là yêu cầu hợp đồng kiến trúc dành cho hạ tầng kỹ thuật dùng chung và tầng Application CQRS handler trong tương lai. Sự phân định này xác định đúng ranh giới của tầng Domain & Persistence hiện tại (chưa có hạ tầng ghi IP hay xử lý Delete trong interceptor/ChangeHistory), không đồng nghĩa với việc tầng Application orchestration tương lai được miễn trừ hoặc làm biến mất yêu cầu bắt buộc của Điều 2.

- [ ] **AC-FE01-01:** Khởi tạo `InputCampaign` ở trạng thái `Draft` thành công với đầy đủ chế độ mua (`Mode`), thông tin NCC dự kiến (`SupplierArrangement`), hạn đăng ký (`RegistrationDeadline` kiểu `date`), và danh mục `CampaignItem`.
- [ ] **AC-FE01-02 (Publish Guard):** Chuyển trạng thái `InputCampaign` từ `Draft` sang `Open`; bảo đảm có ít nhất 1 `CampaignItem` và `RegistrationDeadline > currentDate`; từ chối công bố nếu chưa có item hoặc deadline không hợp lệ.
- [ ] **AC-FE01-03 (Registration Deadline Guard):** Chủ vườn đăng ký `InputDemand` với `RequestedQuantity > 0` và `RegistrationDate`; chỉ cho phép khi campaign đang `Open` và `currentDate <= RegistrationDeadline`; từ chối nếu quá hạn đăng ký.
- [ ] **AC-FE01-04 (Revise & Withdraw with ChangeHistory):** Cho phép Chủ vườn điều chỉnh hoặc rút yêu cầu đăng ký khi đợt mua chung đang `Open` và chưa quá hạn đăng ký; kiểm tra ghi nhận bản ghi `ChangeHistory` trong cùng database transaction per ADR-021.
- [ ] **AC-FE01-05 (Registration Deadline Expiry):** Chuyển trạng thái `InputCampaign` từ `Open` sang `RegistrationClosed` khi `currentDate > RegistrationDeadline`; rà soát tổng hợp nhu cầu per `UC-017` bảo đảm là thao tác chỉ xem không làm thay đổi dữ liệu; từ chối mọi thao tác đăng ký mới, sửa đổi hoặc rút nhu cầu khi đã đóng sổ hoặc khi `currentDate > RegistrationDeadline`; cấm đóng thủ công sớm trước hạn.
- [ ] **AC-FE01-06 (Confirm Purchase Guard):** Chuyển trạng thái `InputCampaign` từ `RegistrationClosed` sang `Purchased`; bắt buộc cập nhật `PurchasedQuantity` và `UnitPrice` không được null và `nonnegative >= 0` (cho phép `= 0`); cập nhật `SupplierReference` và `ExpectedDeliveryDate`; caller chịu trách nhiệm resolve đầy đủ ngữ cảnh `allDemands` qua abstraction Clean Architecture; Domain thuần C# kiểm tra in-memory: từ chối trước mutation với `InputCampaignErrors.ContextResolutionFailed` nếu `allDemands` bị null (unresolved context) hoặc chứa demand không thuộc về chiến dịch hiện tại (`d.InputCampaignId != Id`); chấp nhận tập rỗng hợp lệ (resolved-empty) khi chiến dịch không có nhu cầu nào đăng ký (`totalRequested = 0`) mà không đòi hỏi minimum-demand (PurchasedQuantity tuân thủ guard `>= 0` hiện có); snapshot trạng thái trước phân bổ và hoàn nguyên toàn bộ snapshot nếu có bất kỳ demand nào thất bại trong auto-allocation, giữ nguyên trạng thái `RegistrationClosed`; từ chối chốt mua nếu campaign chưa ở trạng thái `RegistrationClosed` (`CampaignNotReadyForPurchase`) hoặc thiếu/âm số lượng/đơn giá (`PurchasedQuantityAndPriceRequired`).
- [ ] **AC-FE01-07 (Auto-allocation):** Tự động phân bổ `AllocatedQuantity = RequestedQuantity` cho toàn bộ các vườn khi `PurchasedQuantity == sum(RequestedQuantity)`; kiểm tra trần phân bổ qua collection ngữ cảnh `otherDemands` (tự động loại trừ chính demand đang xét để chống cộng trùng); từ chối và hoàn nguyên toàn bộ snapshot phân bổ nếu có lỗi ngữ cảnh hoặc vi phạm trần.
- [ ] **AC-FE01-08 (Manual Allocation):** Khi `PurchasedQuantity != sum(RequestedQuantity)` (ít hơn hoặc nhiều hơn), cho phép HTX phân bổ thủ công với `AllocatedQuantity >= 0` (cho phép `= 0` cho vườn không được nhận); caller bắt buộc cung cấp collection ngữ cảnh `otherDemands` của mặt hàng; Domain thuần C# kiểm tra in-memory: từ chối trước mutation với `CampaignItemErrors.ContextResolutionFailed` nếu `otherDemands` bị null (unresolved) hoặc chứa demand sai `CampaignItemId`; tự động loại trừ chính bản ghi đang phân bổ (`d.Id != Id`), tính `priorAllocated = otherDemands.Where(d => d.Id != Id && d.CampaignItemId == CampaignItemId).Sum(d => d.AllocatedQuantity ?? 0m)`; từ chối với `InputDemandErrors.NegativeAllocatedQuantity` nếu `AllocatedQuantity < 0`; từ chối với `CampaignItemErrors.AllocationExceedsPurchasedQuantity` nếu `priorAllocated + allocatedQuantity > PurchasedQuantity`; bảo đảm giữ nguyên trạng thái phân bổ và không biến đổi dữ liệu khi bị từ chối.
- [ ] **AC-FE01-09 (Supplier Delivery & Excess Receipt Guard):** Tiếp nhận giao hàng từ NCC (`SupplierDelivery`): Ghi nhận thành công nhiều đợt giao với `ReceivedQuantity > 0` và `DeliveryReference`; từ chối `ReceivedQuantity <= 0` với `SupplierDeliveryErrors.ReceivedQuantityMustBePositive` trên cả phương thức `AddLine` và factory tĩnh `SupplierDeliveryLine.Create`; caller bắt buộc cung cấp `priorReceivedOtherDeliveries` (tổng đã nhận cùng `CampaignItemId` từ các `SupplierDeliveryId != this.Id`, loại trừ hoàn toàn phiếu hiện tại dù đã lưu DB); từ chối trước mutation với `SupplierDeliveryErrors.InvalidPriorReceivedQuantity` nếu `priorReceivedOtherDeliveries < 0`; chống cộng trùng tuần tự bằng cách tính `TotalReceived = priorReceivedOtherDeliveries + this.Lines.Where(l => l.CampaignItemId == campaignItemId).Sum(l => l.ReceivedQuantity) + receivedQuantity` (dòng của phiếu hiện tại chỉ cộng một lần trong bộ nhớ rồi cộng dòng mới); nếu `TotalReceived > PurchasedQuantity`, kích hoạt Excess Receipt Guard per `UC-020:264` (Lựa chọn 3A đã duyệt), bắt buộc đồng thời có ghi chú giải trình `Note` không được để trống hoặc chỉ chứa khoảng trắng (thiếu -> từ chối với `SupplierDeliveryErrors.ExcessDeliveryNoteRequired`) VÀ có xác nhận vượt mua riêng từ Đại diện HTX `confirmedExcess == true` (thiếu xác nhận dù đã có Note -> từ chối với `SupplierDeliveryErrors.ExcessReceiptConfirmationRequired`); bảo đảm giữ nguyên toàn bộ các dòng hiện có của phiếu giao hàng khi bị từ chối.
- [ ] **AC-FE01-10 (Create Handover):** Tạo phiếu bàn giao `InputHandover` ở trạng thái `WaitingForConfirmation` với `HandoverDate` kiểu `date`; từ chối nếu `HandoverQuantity` vượt quá hạn mức phân bổ còn lại của vườn hoặc vượt quá số lượng hàng thực tế HTX đang có chưa bàn giao.
- [ ] **AC-FE01-11 (Confirm Receipt & Idempotency):** Xác nhận thực nhận (`WaitingForConfirmation -> Confirmed`): Bắt buộc cập nhật `ReceivedQuantity >= 0`, `ConfirmedAt` (UTC), `ConfirmedBy`; bắt buộc có `DiscrepancyReason` khi `ReceivedQuantity != HandoverQuantity`; nếu `ReceivedQuantity == 0`, chấp nhận thiếu hàng hoàn toàn không sinh movement kho giả; cấm xác nhận lần thứ hai.
- [ ] **AC-FE01-12 (Delete Behavior & Graph Integrity — Sửa G1, S7 & A1):** Cấu hình đúng `DeleteBehavior.NoAction` trên `InputDemands.InputCampaignId` (ngắt cascade cycle), cấu hình đầy đủ `DeleteBehavior.Restrict` trên các cạnh giữa Aggregate Roots (`InputCampaign -> SupplierDelivery`, `InputCampaign -> InputHandover`, `CampaignItem -> SupplierDeliveryLine`, `CampaignItem -> InputHandoverLine`) và các bảng danh mục ngoài (`MemberOrchard`, `InputProduct`, `Unit`); ghi nhận phân định rõ metadata test không thay thế physical SQL catalog test; cấu hình graph cơ sở dữ liệu nhằm bảo toàn toàn vẹn tham chiếu không cấp quyền thực hiện hard delete đối với dữ liệu nghiệp vụ (tuân thủ CONSTITUTION Điều 2 yêu cầu soft delete).
- [ ] **AC-FE01-13 (Data Isolation):** Chủ vườn truy vấn hoặc thao tác trên phiếu bàn giao hoặc yêu cầu đăng ký của vườn khác bị từ chối với mã **404 Not Found**.

---

## 8. Ngoài phạm vi (Out of Scope) ★

- **KHÔNG xây dựng cổng thông tin cho Nhà cung cấp (No Supplier Portal):** Nhà cung cấp là đối tác ngoài, không có tài khoản, không login, không tự nhập phiếu giao hàng.
- **KHÔNG tự động sửa đổi mã nguồn Batch 3 (`InventoryItem.cs`):** Mặc dù tồn tại khoảng cách tương thích (Compatibility Gap) khi phương thức `InventoryItem.RecordStockReceipt` hiện từ chối `quantity <= 0` hoặc `price <= 0`, SPEC này chỉ ghi nhận đây là dependency cần giải quyết ở tầng Application hoặc khi có quyền sửa Batch 3, tuyệt đối không tự sửa code Batch 3 trong Đợt 7.
- **KHÔNG đưa I/O hoặc Entity Framework Core vào Domain:** Mọi nghiệp vụ nạp dữ liệu từ kho, tìm kiếm `InventoryItem` tương ứng của vườn, và điều phối giao dịch (`DbContext.SaveChangesAsync`) thuộc trách nhiệm độc quyền của tầng Application CQRS handler trong tương lai.
- **KHÔNG tự tiện bịa thêm các trạng thái mở rộng:** Không đưa `Completed`, `Cancelled` vào `InputCampaign` khi nguồn BMAD chưa định nghĩa luồng kết thúc hoặc hủy đợt mua chung.

---

## 9. Điểm phụ thuộc & Hợp đồng Kỹ thuật Tương lai (Dependencies & Technical Gaps)

- [ ] **DEP-FE01-01 (Quyền Map/Create của Chủ Vườn & Technical Compatibility Gap với `InventoryItem.RecordStockReceipt` — Sửa R3):**
  - **Quyền Map/Create của Chủ vườn (UC-022:287–288 & Proposal P:20854–20864):** Khi xác nhận nhận hàng, Chủ vườn có quyền tự thiết lập liên kết (map) dòng bàn giao với một `InventoryItem` đã có trong kho cá nhân của vườn mình, hoặc chủ động khởi tạo mới một `InventoryItem` trước (`UC-068`) nếu chưa có bản ghi tồn kho tương ứng. Tầng Application orchestration tương lai không tự ý áp đặt chính sách tự động tạo mới theo đơn vị danh mục chuẩn bỏ qua cấu trúc quản lý kho cá nhân của Chủ vườn.
  - **Khoảng cách tương thích số lượng và đơn vị (Quantity & Unit Compatibility Gap):**
    * Phương thức hiện hành `InventoryItem.RecordStockReceipt(packageQuantity, packagePrice)` ([InventoryItem.cs:156-163](src/Domain/Entities/InventoryItem.cs#L156-L163)) luôn nhận `packageQuantity` và `packagePrice`, và luôn tính toán `stockQuantity = packageQuantity * ConversionFactor`.
    * Mã nguồn hiện hành KHÔNG có tham số hoặc nhánh xử lý trực tiếp theo số lượng cơ sở `StockUnit`. Do đó, không thể coi việc chỉ so sánh `StockUnitId` và "không nhân hệ số quy đổi" là giải pháp tái sử dụng trực tiếp đã hoàn chỉnh.
    * Cần giải quyết đồng bộ trong tương lai: xác định rõ đơn vị đợt mua (`CampaignItem`), quy cách đóng gói (`PurchasePackage`), đơn vị tồn kho cơ sở (`StockUnit`), hệ số quy đổi (`ConversionFactor`), và quy đổi giá tương ứng sang quy cách bao gói; không mặc định số lượng thực nhận luôn là số lượng bao gói, và không tự ý đưa giải pháp wrapper hay công thức orchestration chưa được duyệt vào phạm vi Đợt 7.
  - **Bỏ qua khi thiếu hàng hoàn toàn (Zero Receipt Skip):** Nếu `ReceivedQuantity == 0`, hệ thống bỏ qua hoàn toàn thao tác gọi `RecordStockReceipt`, không tạo giao dịch tăng/giảm kho giả cho vườn.
- [ ] **DEP-FE01-02 (Compatibility Gap Giá 0 với `InventoryItem` — Sửa R3):**
  - Hiện tại `InventoryItem.RecordStockReceipt` ([InventoryItem.cs:156-158](src/Domain/Entities/InventoryItem.cs#L156-L158)) có invariant từ chối `packageQuantity <= 0m || packagePrice <= 0m`.
  - Trong khi đó, nghiệp vụ mua chung cho phép vật tư tài trợ miễn phí hoặc khảo nghiệm (`UnitPrice == 0` per proposal P:20760 và `UC-018:241`).
  - Đây là khoảng cách tương thích (Compatibility Gap) kỹ thuật chưa giải quyết với Batch 3; việc xử lý ngoại lệ này sẽ được quyết định đồng bộ ở giai đoạn triển khai Application hoặc khi mở task bảo trì Batch 3, tuyệt đối không can thiệp sửa đổi mã nguồn Batch 3 trong Đợt 7 và không tự nhận là đã giải quyết xong bằng wrapper.
- [ ] **DEP-FE01-03 (Tính Nguyên Tử, Explicit ChangeHistory per ADR-021 & Hợp Đồng Audit Điều 2 — Sửa A1):**
  - **Hợp đồng Audit CONSTITUTION Điều 2:** Mọi thao tác CREATE/UPDATE/DELETE trên các thực thể chuỗi cung ứng đầu vào bắt buộc phải ghi nhận đầy đủ actor, action, thời gian UTC và client IP nguồn; thực thể nghiệp vụ áp dụng soft delete thay vì hard delete vật lý.
  - **Tính Nguyên Tử & ChangeHistory per ADR-021:** Thao tác xác nhận bàn giao (`InputHandover.Confirm`) và ghi tăng kho cá nhân (`InventoryItem.RecordStockReceipt`) phải chạy trong cùng một database transaction của Unit of Work. Các thao tác điều chỉnh, rút yêu cầu đăng ký (`InputDemand`) hoặc sửa đổi phân bổ phải được ghi nhận lịch sử biến động dữ liệu `ChangeHistory` trong cùng database transaction.
  - **Khoảng cách Kỹ thuật Hiện Hành (Technical Gap):** Ghi nhận rõ hạ tầng hiện tại (`BaseAuditableEntity`, `AuditableEntityInterceptor`, `ChangeHistory`) chưa hỗ trợ Client IP và chưa bao phủ toàn diện mọi thao tác CRUD/DELETE. Tầng Domain & Persistence Đợt 7 chỉ cung cấp cấu trúc thực thể và khả năng lưu trữ; việc giải quyết toàn diện gap audit Điều 2 (Client IP, universal CRUD tracking, soft delete) là dependency kiến trúc thuộc tầng hạ tầng và Application orchestration tương lai, chưa có thiết kế hay bằng chứng kiểm chứng trong Đợt 7.
