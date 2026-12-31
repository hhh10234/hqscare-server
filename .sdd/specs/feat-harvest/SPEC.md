# SPEC — Quản Lý Thu Hoạch, Doanh Thu Vườn & Báo Cáo Tổng Kết Công Bố (Harvest, Orchard Revenue & Published Season Results - feat-harvest)

> Version: 1.3.0 | Owner: Backend Team | Ngày: 2026-10-26 (v1.1.0: 2026-11-24; v1.2.0: 2026-11-25; v1.3.0: 2026-11-27)  
> Status: APPROVED — Đặc tả kỹ thuật cấp phân hệ (SPEC) cho Đợt 6 (Thu Hoạch, Doanh Thu & Báo Cáo Tổng Kết Công Bố) đã được Navigator phê duyệt chính thức tại Duyệt Navigator 2026-10-26 19:11:28 +07:00 (kế thừa Duyệt 17:59:42 +07:00, nghiệm thu nội dung BE-domain-batch6-spec-acceptance-2026-10-26.md, các đính chính F1–F4 và F4-b; đồng bộ hợp đồng mã lỗi nghiệp vụ Domain sang chuẩn 2 đoạn theo ADR-017 tại Duyệt Navigator 2026-10-26 20:28:25 +07:00) trong kế hoạch tổng thể `T-20261020-domain-model-persistence`. Thao tác git commit được hoãn lại do chính sách cấm lệnh Git tự động. Bản đặc tả kế thừa toàn bộ đề xuất kỹ thuật tại §15.42 của plan tổng, cùng kết quả thẩm định và nghiệm thu hồ sơ đối với các blocker R1 (nguồn quy đổi thực tế), R1-b (bảo vệ miền số decimal(18,4), scale và overflow), R2 (explicit ChangeHistory cùng transaction theo ADR-021), và R3 (xác thực actor currentUser.Id, ownership fail-closed và khóa quan hệ vườn, giống, zone-season). Bản đặc tả đồng bộ đầy đủ các quyết định thiết kế đã được Người dùng chốt: (1) Snapshot cả `TotalYield` và sản lượng theo hạng tại thời điểm công bố bằng bảng con `SeasonProductionSummaryGrades`; (2) Giữ cột `ZoneId NOT NULL` trên `HarvestRecords` và `RevenueTransactions` với invariant bắt buộc bằng `CropSeason.ZoneId`; (3) Chuẩn hóa đơn vị khối lượng qua Domain mapping `Unit.Code` (KG, TA, TAN $\rightarrow$ kg), giữ nguyên foundation `Unit.cs`; (4) Giữ lưu trữ `EnteredQuantity` + `MeasurementUnitId` + `TotalHarvestedQuantity` (kg); (5) `RevenueTransaction.Amount > 0` bám sát UC-080; (6) `TransactionDate` là ngày thực tế bắt buộc; (7) `HarvestGrade` thuộc sở hữu riêng của Vườn thành viên và Giống; (8) Ranh giới tài chính nội bộ: tuyệt đối không CRM, không khách hàng, không công nợ và không kho xuất nhập tồn trái cây.
> Sửa đổi v1.1.0 (2026-11-24): thêm §10 — Application/API UC-078 (người dùng duyệt 2026-11-24 15:54 +07:00, phản hồi "chốt" cho plan `.sdd/plans/2026-11-24-uc078-harvest-grades.md`); §8 thêm ghi chú ⛔ mở phạm vi API cho riêng UC-078. §1–§9 không đổi nội dung.
> Sửa đổi v1.2.0 (2026-11-25): thêm §11 — Application/API UC-079 (người dùng duyệt 2026-11-25 17:08 +07:00, phản hồi "chốt" cho plan `.sdd/plans/2026-11-25-uc079-record-harvest.md`); §8 thêm ghi chú ⛔ mở phạm vi API cho riêng UC-079. §1–§10 không đổi nội dung.
> Sửa đổi v1.3.0 (2026-11-27): thêm §12 — Application/API UC-082 (chỉ đọc) (người dùng duyệt 2026-11-27 09:06 +07:00, phản hồi "chốt" cho plan `.sdd/plans/2026-11-27-uc082-season-production-results.md`); §8 thêm ghi chú ⛔ mở phạm vi API cho riêng UC-082. §1–§11 không đổi nội dung.

---

> ℹ️ **Phạm vi tài liệu:** Đây là bản đặc tả kỹ thuật cấp phân hệ (SPEC) cho phạm vi **Domain & Persistence** của 6 thực thể thuộc Phân hệ 9 (Mục 4.10) bao gồm:
> - **Aggregate Root 1:** `HarvestGrade` (Aggregate Root độc lập, thuộc `MemberOrchardId` + `VarietyId`).
> - **Aggregate Root 2:** `HarvestRecord` (Aggregate Root quản lý child entity: `HarvestGradeQuantity`).
> - **Child Entity 1:** `HarvestGradeQuantity` (Child entity gắn với `HarvestRecord`, biểu diễn sản lượng phân hạng).
> - **Aggregate Root 3:** `RevenueTransaction` (Aggregate Root độc lập, thuộc `CropSeasonId` + `ZoneId`).
> - **Aggregate Root 4:** `SeasonProductionSummary` (Aggregate Root snapshot công bố cấp HTX, gắn với `CropSeasonId`).
> - **Child Entity 2:** `SeasonProductionSummaryGrades` (Child entity gắn với `SeasonProductionSummary`, đóng băng sản lượng từng hạng lúc công bố).
>
> Toàn bộ các phần về API Controllers, MediatR CQRS Handlers, DTOs, AutoMapper Mapping Profiles, Azure Blob Storage upload cho chứng từ doanh thu, và Phân hệ Chế biến / Giao nhận lô hàng (Đợt 7) được phân định rõ và hoãn (deferred) cho các feature spec độc lập tiếp theo.

---

> **Sửa đổi 2026-12-31:** bỏ hạng thu hoạch. Xem [AMENDMENT-v0.1-no-grades.md](AMENDMENT-v0.1-no-grades.md); chỗ nào trong file này nói về hạng thì theo bản sửa đổi.

## 1. Bối cảnh & Mục tiêu

- **Bối cảnh:** Phân hệ Thu hoạch, Doanh thu Vườn & Báo cáo Tổng kết Công bố (`feat-harvest`) giải quyết bài toán cốt lõi trong chuỗi giá trị nông nghiệp HQSCare: ghi nhận kết quả sản xuất thực tế ngoài vườn sau quá trình chăm sóc canh tác, theo dõi dòng thu nhập bán quả nội bộ của chủ vườn để phục vụ tính toán chỉ số hiệu quả kinh tế vận hành (`Estimated Margin`), và thực hiện cơ chế chia sẻ số liệu minh bạch nhưng bảo mật tuyệt đối với Hợp tác xã (tuân thủ `GBR-03`, `GBR-04`, `GBR-13`, `GBR-80`, `GBR-102`, `GBR-105`, `GBR-106`, `GBR-107`, `GBR-108`, `GBR-109`, `GBR-110`, `GBR-111`, `GBR-112`, `GBR-113`, `GBR-114`, `GBR-115`, `GBR-116`, `GBR-117`, và các use case `UC-078`, `UC-079`, `UC-080`, `UC-081`, `UC-082`, `UC-087`).
- **Kế thừa nền tảng đã nghiệm thu:** Kế thừa đầy đủ Master Data đã nghiệm thu tại Đợt 1 (`MemberOrchards`, `Varieties`, `Units`, `Users`), Cấu trúc không gian vườn tại Đợt 2 (`Zones`), Kho vật tư & Chi phí vận hành tại Đợt 3 (`OperationalExpenses`), Kế hoạch mùa vụ tại Đợt 4 (`CropSeasons`), và Công việc chăm sóc thực tế tại Đợt 5 (`CareTasks`).
- **Mục tiêu phân hệ Đợt 6:**
  1. **Quản lý Danh mục Phân hạng Chất lượng Quả (`HarvestGrade` Aggregate):**
     - Cho phép Chủ vườn (`OrchardOwner`) tự cấu hình danh mục phân hạng chất lượng quả theo từng Giống cây trồng (`Variety`) trong Vườn thành viên (`MemberOrchard`) của mình (`GBR-107`, `UC-078`).
     - Đính chính triệt để nhận định lịch sử: `HarvestGrade` không phải danh mục dùng chung cấp HTX mà là danh mục phân loại riêng của từng chủ vườn, phản ánh thỏa thuận thương mại và tiêu chuẩn phân loại riêng của vườn.
     - Hạng chất lượng chỉ áp dụng cho quả đã thu hoạch và đo lường thực tế, không đánh giá trạng thái cây trên luống (`GBR-107`).
     - Quản lý vòng đời trạng thái: `Active` $\rightarrow$ `Retired`. Cấm xóa vật lý nếu đã có dữ liệu tham chiếu trong thu hoạch hoặc doanh thu (`UC-078 AF4.2`).
  2. **Ghi nhận Sự kiện Thu hoạch Thực tế (`HarvestRecord` & `HarvestGradeQuantity`):**
     - Ghi nhận sản lượng thu hoạch theo Mùa vụ (`CropSeason`) và Khu vực canh tác (`Zone`) (`GBR-105`, `UC-079`). Thu hoạch quản lý đến cấp Zone, không theo dõi per-row hay per-plant.
     - **Chuẩn hóa đơn vị đo lường (R1 & R1-b):** Hỗ trợ nông dân nhập liệu bằng các đơn vị cân đo thực tế ngoài thực địa (`KG`, `TA`, `TAN` theo `GBR-106`, `CD-11:1214`). Hệ thống lưu trữ cả `EnteredQuantity` nguyên bản lẫn `TotalHarvestedQuantity` đã chuẩn hóa về đơn vị cơ sở Kilogram (kg).
     - **Bảo vệ miền số `decimal(18,4)` & Chống tràn số (R1-b):** Kiểm soát nghiêm ngặt miền giá trị $(0, 99999999999999.9999m]$; guard trước phép nhân quy đổi để ngăn chặn triệt để lỗi arithmetic overflow trên SQL Server; bảo đảm scale $\le 4$ để giá trị persist và normalized hoàn toàn nhất quán.
     - Ràng buộc cân bằng: Tổng sản lượng các hạng (`HarvestGradeQuantities.Sum(Quantity)`) cộng với sản lượng loại bỏ ước tính (`EstimatedDiscardedQuantity`) không vượt quá tổng sản lượng thu hoạch (`TotalHarvestedQuantity`) (`conceptual:646`, `UC-079 AF4.3`).
     - Trái bị HTX từ chối tại khâu kiểm định chất lượng (`QC rejected`) vẫn được tính trọn vẹn vào tổng sản lượng thu hoạch của vườn (`GBR-110`).
     - Không duy trì kho tồn trữ trái cây (`Fruit Inventory Ledger`) và không hard-block nếu số liệu bán/giao không khớp tuyệt đối với thu hoạch (`GBR-109`).
  3. **Hiệu chỉnh Thu hoạch & Ghi nhận Lịch sử Biến động Chủ động (R2 & ADR-021):**
     - Khi mùa vụ đã đóng (`CropSeason.Status = 'Closed'`), cấm tạo mới thu hoạch (`UC-079 AF4.4`, `UC-081`).
     - Cho phép sửa đổi số liệu thu hoạch đã có nhưng bắt buộc phải có lý do điều chỉnh (`CorrectionReason` per `GBR-80`, `UC-079 AF1.1`).
     - **Tuân thủ ADR-021:** Ghi nhận chủ động (`Explicit Recording`) snapshot old/new của cả root scalar và danh sách grade vào bảng `ChangeHistory` trong CÙNG database transaction trước khi Unit of Work commit. Bác bỏ mô tả interceptor chụp ngầm cũ (`CD-11:1261`) và không audit qua domain event handler sau commit.
     - `ChangeHistory` là dữ liệu kiểm toán nội bộ private của vườn; Đại diện HTX không được quyền truy cập để đối soát.
  4. **Theo dõi Doanh Thu Bán Quả Nội Bộ (`RevenueTransaction` Aggregate):**
     - Ghi nhận các khoản thu nhập từ bán quả cho từng mùa vụ và khu vực (`GBR-111`, `UC-080`).
     - Phục vụ tính toán kết quả sản xuất nội bộ: $\text{Estimated Margin} = \text{Revenue} - \text{Estimated Operational Cost}$ (`GBR-114`).
     - **Ranh giới tài chính nội bộ:** Thuần túy là sổ theo dõi tài chính của Chủ vườn. Tuyệt đối không mở rộng thành module CRM hay kế toán bán hàng: không có `BuyerName`, `CustomerId`, `PaymentMethod`, `ReceivableId` hay theo dõi công nợ (`GBR-111`, `GBR-112`).
     - Ràng buộc số tiền bắt buộc dương: `Amount > 0` theo đúng `UC-080 AF4.2`.
     - Ngày giao dịch thực tế `TransactionDate` là trường bắt buộc (`date NOT NULL` theo Quyết định 11).
  5. **Báo Cáo Tổng Kết Mùa Vụ Công Bố Cấp HTX (`SeasonProductionSummary` Aggregate):**
     - Chủ vườn chủ động chia sẻ kết quả mùa vụ cho Đại diện HTX đúng 1 lần duy nhất (`UC-087`, `GBR-116`).
     - **Ranh giới bảo mật tối cao:** Bản công bố chỉ chứa thông tin sản lượng tổng và sản lượng theo hạng (`GBR-102`, `GBR-116`, `GBR-117`, Quyết định 6). **Tuyệt đối không lưu trữ, không chia sẻ chi phí, doanh thu, giá vốn, nhân công hay Estimated Margin cho HTX**.
     - **Snapshot đóng băng toàn diện (Quyết định người dùng chốt):** Áp dụng Phương án B — lưu trữ sản lượng tổng `TotalYield` trên bảng root và đóng băng toàn bộ chi tiết từng hạng tại thời điểm công bố vào bảng con `SeasonProductionSummaryGrades`. Đảm bảo số liệu đã công bố cho HTX là bất biến, hoàn toàn không bị thay đổi nếu sau ngày công bố chủ vườn thực hiện hiệu chỉnh thu hoạch (`Correction`).
  6. **Cô lập Dữ liệu, Phân quyền & Khóa Quan hệ (R3):**
     - Danh tính tác tử lấy DUY NHẤT từ `currentUser.Id` (`ICurrentUser`), không phụ thuộc vào claim `MemberOrchardId` không tồn tại trong JWT.
     - Resolve ownership qua chuỗi quan hệ hiện hành: `CropSeason -> Zone -> MemberOrchard.OwnerId == currentUser.Id`.
     - Khóa quan hệ chặt chẽ: `grade.MemberOrchardId == season.Zone.MemberOrchardId` VÀ `grade.VarietyId == season.VarietyId`; `record.ZoneId == season.ZoneId`.
     - Áp dụng nguyên tắc Fail-Closed dứt điểm khi thiếu entity phụ thuộc hoặc lệch vườn, lệch giống, lệch zone.

---

## 2. Actor & Quyền

| Actor | Quyền hạn được phép trong nghiệp vụ |
| :--- | :--- |
| **Chủ vườn (`OrchardOwner`)** | - Cấu hình danh mục phân hạng chất lượng quả (`HarvestGrade`) theo từng giống cây trong vườn của mình (`UC-078`).<br>- Cho về hưu (`Retired`) một hạng chất lượng khi không còn áp dụng (`UC-078 AF3.1`).<br>- Ghi nhận lần thu hoạch quả thực tế (`HarvestRecord` & `HarvestGradeQuantity`) theo mùa vụ và khu vực (`UC-079`).<br>- Điều chỉnh số liệu thu hoạch kèm lý do bắt buộc `CorrectionReason`, tự động lưu vết kiểm toán `ChangeHistory` (`UC-079 AF1.1`, `GBR-80`).<br>- Ghi nhận giao dịch doanh thu bán quả nội bộ (`RevenueTransaction`) gắn với mùa vụ và khu vực (`UC-080`).<br>- Xem kết quả sản xuất mùa vụ nội bộ (sản lượng tổng, sản lượng theo hạng, doanh thu, chi phí ước tính, Estimated Margin) (`UC-082`).<br>- **Chủ động công bố bản tổng kết sản xuất (`SeasonProductionSummary`) cho HTX đúng 1 lần duy nhất** (`UC-087`).<br>- Xem lịch sử biến động dữ liệu kiểm toán nội bộ (`ChangeHistory`) của vườn mình. |
| **Đại diện Hợp tác xã (`CooperativeRepresentative`)** | - **Quyền duy nhất được cấp:** Xem bản tóm tắt kết quả sản xuất đã công bố (`SeasonProductionSummary` và `SeasonProductionSummaryGrades`) của các mùa vụ thuộc HTX (`GBR-116`, `UC-087`).<br>- **Giới hạn bảo mật nghiêm ngặt:** KHÔNG có quyền truy cập vào các bản ghi thu hoạch chi tiết (`HarvestRecords`), sổ doanh thu (`RevenueTransactions`), chi phí kho/nhân công, hay lịch sử kiểm toán riêng tư (`ChangeHistory`) của các vườn thành viên (`GBR-04`, `GBR-102`, `GBR-117`). |

**Actor KHÔNG thuộc phạm vi:**
- Nhân công thời vụ (`TemporaryWorker`): Không tham gia vào việc phân hạng quả, chốt số liệu thu hoạch chính thức, ghi nhận doanh thu hay công bố mùa vụ.
- Người mua / Khách hàng thương mại (`Buyer / Customer`): Hệ thống không cung cấp portal hay tài khoản cho khách hàng mua quả.
- Người dùng chưa đăng nhập (Anonymous): Bị từ chối hoàn toàn (401 Unauthorized).

---

## 3. Yêu cầu chức năng (EARS)

### Luôn đúng (Ubiquitous)

- THE hệ thống SHALL tổ chức phân hệ Đợt 6 thành đúng **4 Aggregate Roots** và **2 Child Entities**:
  1. `HarvestGrade` (Aggregate Root độc lập, thuộc `MemberOrchardId` + `VarietyId`).
  2. `HarvestRecord` (Aggregate Root, quản lý child entity `HarvestGradeQuantity`).
  3. `HarvestGradeQuantity` (Child entity của `HarvestRecord`).
  4. `RevenueTransaction` (Aggregate Root độc lập, thuộc `CropSeasonId` + `ZoneId`).
  5. `SeasonProductionSummary` (Aggregate Root, quản lý child entity `SeasonProductionSummaryGrades`).
  6. `SeasonProductionSummaryGrades` (Child entity của `SeasonProductionSummary`).
- THE hệ thống SHALL xác thực danh tính người thao tác (actor) DUY NHẤT thông qua `currentUser.Id` từ `ICurrentUser` đã xác thực (ADR-008, ADR-014).
- THE hệ thống SHALL kiểm tra quyền sở hữu tài nguyên (ownership) thông qua việc truy vấn chuỗi quan hệ từ cơ sở dữ liệu: `CropSeason -> Zone -> MemberOrchard.OwnerId == currentUser.Id`. Tuyệt đối không nhận `OwnerId` hay `MemberOrchardId` từ client request.
- THE hệ thống SHALL áp dụng độ chính xác số học theo ADR-019:
  - Kiểu dữ liệu `decimal(18,2)` cho các trường tiền tệ (`UnitPrice`, `Amount`).
  - Kiểu dữ liệu `decimal(18,4)` cho các trường sản lượng và khối lượng nông sản (`EnteredQuantity`, `TotalHarvestedQuantity`, `EstimatedDiscardedQuantity`, `Quantity`, `TotalYield`).
- THE hệ thống SHALL cấu hình kiểm soát concurrency thông qua cột `RowVersion` kiểu `rowversion` (NOT NULL, `.IsRowVersion()`) trên toàn bộ 4 Aggregate Roots (`HarvestGrades`, `HarvestRecords`, `RevenueTransactions`, `SeasonProductionSummaries`).
- THE hệ thống SHALL cấu hình hành vi xóa khóa ngoại (DeleteBehavior) để ngăn ngừa triệt để cascade cycle:
  - Cấu hình `DeleteBehavior.Cascade` cho đúng 2 quan hệ cha-con mới thuộc Đợt 6: `HarvestRecord -> HarvestGradeQuantity` và `SeasonProductionSummary -> SeasonProductionSummaryGrades`; bảo toàn các quan hệ child cascade hợp lệ của baseline đã nghiệm thu.
  - Cấu hình `DeleteBehavior.Restrict` cho toàn bộ các quan hệ giữa các Aggregate Root độc lập còn lại.

---

### Theo sự kiện (Event-driven)

#### Quản lý Danh mục Hạng Chất lượng (`HarvestGrade`)
- WHEN Chủ vườn tạo mới một `HarvestGrade`, THE hệ thống SHALL:
  - Ràng buộc `GradeName` không được rỗng và có độ dài tối đa 50 ký tự (`UC-078 NF3`).
  - Ràng buộc `GradeOrder` phải là số nguyên dương (`GradeOrder > 0`) thể hiện thứ tự ưu tiên chất lượng (`conceptual:547`).
  - Đảm bảo tính duy nhất của tên hạng trong cùng vườn và cùng giống cây qua Unique Index `UQ_HarvestGrades_Orchard_Variety_Name` trên `(MemberOrchardId, VarietyId, GradeName)` (`conceptual:548`, `UC-078 NF4`).
  - Khởi tạo trạng thái mặc định là `'Active'`.
- WHEN Chủ vườn yêu cầu chuyển trạng thái một `HarvestGrade` sang `'Retired'`, THE hệ thống SHALL cập nhật `Status = 'Retired'` (`UC-078 AF3.1`). Hạng ở trạng thái `Retired` không còn xuất hiện trong danh sách chọn cho các lần thu hoạch mới hay giao dịch doanh thu mới, nhưng vẫn được bảo toàn nguyên vẹn trên các bản ghi lịch sử (`GBR-13`).
- WHEN Chủ vườn yêu cầu xóa vật lý một `HarvestGrade`, THE hệ thống SHALL kiểm tra xem hạng đó đã được sử dụng trong bất kỳ bản ghi `HarvestGradeQuantity` hoặc `RevenueTransaction` nào chưa (`IsUsedAsync`); nếu đã phát sinh dữ liệu tham chiếu, hệ thống SHALL từ chối xóa vật lý và yêu cầu chuyển sang `Retired` (`UC-078 AF4.2`, `CD-11:1209`).

#### Ghi nhận Thu hoạch (`HarvestRecord` & `HarvestGradeQuantity`)
- WHEN Chủ vườn ghi nhận một lần thu hoạch mới, THE hệ thống SHALL:
  - Kiểm tra điều kiện tiên quyết: `CropSeason` bắt buộc phải đang ở trạng thái `'Active'` (`UC-079 Precondition`).
  - **Khóa Quan hệ Zone (R3):** Bắt buộc `record.ZoneId == season.ZoneId`.
  - **Chuẩn hóa Đơn vị & Bảo vệ Miền số (R1 & R1-b):**
    * Ánh xạ đơn vị đo khối lượng thực tế từ `Unit.Code` của bảng `Units`: `KG` (hệ số 1.0m), `TA` (hệ số 100.0m), `TAN` (hệ số 1000.0m).
    * Kiểm tra `EnteredQuantity` phải lớn hơn 0, có scale $\le 4$, và $\le 99999999999999.9999m$.
    * Kiểm tra ngưỡng an toàn trước phép nhân: $\text{EnteredQuantity} \le \frac{99999999999999.9999m}{\text{ConversionRate}}$.
    * Tính toán sản lượng chuẩn hóa: $\text{TotalHarvestedQuantity} = \text{Round}(\text{EnteredQuantity} \times \text{ConversionRate}, 4, \text{MidpointRounding.ToEven})$.
  - **Khóa Quan hệ Grade (R3):** Toàn bộ các dòng `HarvestGradeQuantity` đính kèm bắt buộc phải thỏa mãn đồng thời:
    1. `grade.MemberOrchardId == season.Zone.MemberOrchardId` (cùng vườn của mùa vụ).
    2. `grade.VarietyId == season.VarietyId` (cùng giống của mùa vụ).
    3. `grade.Status == 'Active'` (hạng đang hoạt động trong lần tạo mới).
  - **Invariant Domain Cho Từng Grade & Discarded (R1-b & F1):**
    * Từng dòng `HarvestGradeQuantity.Quantity`: Bắt buộc `Quantity > 0`, có scale $\le 4$, và thuộc miền lưu trữ $(0, 99999999999999.9999m]$. Từ chối ngay nếu $\le 0$, scale $> 4$, hoặc vượt miền lưu trữ.
    * `EstimatedDiscardedQuantity`: Tùy chọn (nullable). Nhưng nếu có giá trị, bắt buộc $\ge 0$, có scale $\le 4$, và thuộc miền lưu trữ $[0, 99999999999999.9999m]$. Từ chối ngay nếu $< 0$ (ngăn ngừa việc dùng số âm để hạ thấp tổng so sánh) hoặc scale $> 4$.
    * **Phép cộng an toàn (Safe Accumulation):** Việc cộng dồn $\sum \text{HarvestGradeQuantities.Quantity} + (\text{EstimatedDiscardedQuantity} \mathbin{??} 0)$ bắt buộc phải được thực hiện an toàn trong Domain (kiểm tra trước khi cộng hoặc trong `checked` block), từ chối ngay với mã lỗi Domain nếu có nguy cơ tràn số, tuyệt đối không để văng `OverflowException` ra ngoài.
    * **Bất biến cân bằng sản lượng:** $\sum \text{HarvestGradeQuantities.Quantity} + (\text{EstimatedDiscardedQuantity} \mathbin{??} 0) \le \text{TotalHarvestedQuantity}$ (tất cả tính bằng kg).
    * **Nguyên tắc Result & Bảo toàn State/Audit:** Toàn bộ các ràng buộc trên là Invariant nghiệp vụ thuộc tầng Domain (ADR-017), không chỉ là validation HTTP và không phụ thuộc vào SQL CHECK constraint. Khi vi phạm bất kỳ điều kiện nào, Domain trả về `Result.Failure(Error...)` ngay lập tức TRƯỚC KHI thực hiện bất kỳ mutation trạng thái nào trên entity và trước khi phát sinh bản ghi `ChangeHistory`. Entity state và audit history được bảo toàn 100% không đổi.
  - Đảm bảo tính duy nhất của từng hạng trong cùng một lần thu hoạch qua Unique Index `UQ_HarvestGradeQuantities_Record_Grade` trên `(HarvestRecordId, HarvestGradeId)`.
  - Lưu trữ bản ghi `HarvestRecord` cùng danh sách `HarvestGradeQuantities` vào cơ sở dữ liệu.

#### Hiệu chỉnh Thu hoạch Sau Khi Mùa Vụ Đóng (`HarvestRecord.Correct`)
- WHEN Chủ vườn thực hiện điều chỉnh số liệu của một `HarvestRecord` đã có (đặc biệt sau khi mùa vụ đã `Closed`), THE hệ thống SHALL:
  - Bắt buộc yêu cầu cung cấp lý do điều chỉnh `CorrectionReason` (không được để trống hoặc chỉ chứa khoảng trắng) (`GBR-80`, `UC-079 AF1.1`).
  - **Quy tắc Kiểm tra Trạng Thái Hạng Chất Lượng trong Correction (F2):**
    * **Đối với các dòng hạng ĐÃ CÓ trong bản ghi lịch sử:** Cho phép tiếp tục giữ lại hoặc điều chỉnh số lượng (`Quantity`) của hạng đó dù hiện tại hạng đã ở trạng thái `'Retired'`, vì số liệu này phản ánh đúng sự kiện thực tế đã diễn ra tại thời điểm thu hoạch khi hạng còn hoạt động (`UC-078 AF3.1`, `UC-079 AF1.1`).
    * **Đối với việc BỔ SUNG MỚI hoặc ĐỔI SANG một hạng chưa từng có trong bản ghi:** Bắt buộc hạng mới được chọn phải đang ở trạng thái `'Active'`. Từ chối ngay nếu cố tình thêm mới một hạng đang `'Retired'` (`HarvestRecord.RetiredGradeNotAllowedForNewSelection`).
  - Thực thi toàn bộ các kiểm tra tính hợp lệ về đơn vị đo, miền số, scale $\le 4$, phép nhân quy đổi, khóa quan hệ vườn/giống/zone và bất biến cân bằng sản lượng như khi tạo mới.
  - Cập nhật số liệu mới tại chỗ (in-place update) trên `HarvestRecord` và danh sách `HarvestGradeQuantities`.
  - **Explicit ChangeHistory theo ADR-021 (R2):** Trong CÙNG database transaction trước khi UnitOfWork commit, hệ thống SHALL khởi tạo và chèn bản ghi `ChangeHistory`:
    * `EntityType = 'HarvestRecord'`, `EntityId = record.Id`.
    * `ChangedBy = currentUser.Id`, `ActorType = 'User'`, `ChangedAt = TimeProvider.GetUtcNow()`.
    * `Reason = correctionReason`.
    * `OldValues` và `NewValues` (định dạng JSON) lưu trữ đầy đủ snapshot của cả root scalar (`EnteredQuantity`, `TotalHarvestedQuantity`, `EstimatedDiscardedQuantity`) và chi tiết danh sách grade (các hạng đổi số lượng, các hạng thêm mới, các hạng bị xóa).
  - Đảm bảo tính nguyên tử: Nếu việc lưu `ChangeHistory` thất bại, toàn bộ transaction rollback, không cho phép cập nhật số liệu thu hoạch dở dang mà thiếu lịch sử kiểm toán.

#### Ghi nhận Doanh thu Bán Quả (`RevenueTransaction`)
- WHEN Chủ vườn ghi nhận một khoản doanh thu bán quả, THE hệ thống SHALL:
  - Kiểm tra `Amount > 0` (bắt buộc dương theo `UC-080 AF4.2`).
  - Kiểm tra bắt buộc có ngày phát sinh giao dịch thực tế `TransactionDate` kiểu `date` (Quyết định 11).
  - **Khóa Quan hệ (R3):** Bắt buộc `transaction.ZoneId == season.ZoneId`. Nếu có chọn `HarvestGradeId`, bắt buộc `grade.MemberOrchardId == season.Zone.MemberOrchardId` VÀ `grade.VarietyId == season.VarietyId`.
  - Kiểm tra `Source` thuộc danh mục hợp lệ: `'CooperativeContract'`, `'DirectWholesale'`, `'Retail'`, `'Other'`.
  - Ràng buộc: `Quantity` và `UnitPrice` nếu có nhập thì bắt buộc phải lớn hơn 0.
  - Lưu trữ giao dịch doanh thu gắn với `CropSeasonId` và `ZoneId`.

#### Công bố Bản Tóm Tắt Mùa Vụ Cấp HTX (`SeasonProductionSummary`)
- WHEN Chủ vườn xác nhận công bố kết quả mùa vụ cho HTX, THE hệ thống SHALL:
  - Kiểm tra điều kiện: Mùa vụ phải có ít nhất một bản ghi thu hoạch `HarvestRecord` hợp lệ (`UC-087 AF2.1`).
  - Kiểm tra tính duy nhất: Mùa vụ chưa từng được công bố trước đó qua Unique Index `UQ_SeasonProductionSummaries_CropSeason` trên `(CropSeasonId)` (`conceptual:584`, `UC-087 AF2.2`).
  - Tính toán tổng sản lượng thu hoạch của mùa vụ: $\text{TotalYield} = \sum \text{HarvestRecords.TotalHarvestedQuantity}$.
  - Tính toán tổng sản lượng theo từng hạng chất lượng: nhóm theo `HarvestGradeId` và tính $\sum \text{HarvestGradeQuantities.Quantity}$.
  - **Đóng băng Snapshot Toàn Diện (Phương án B đã chốt):**
    * Khởi tạo bản ghi root `SeasonProductionSummary`: lưu trữ `CropSeasonId`, `TotalYield`, `PublicationDate`, `PublishedAt = TimeProvider.GetUtcNow()`, `PublishedByUserId = currentUser.Id`, `IsPublished = 1`.
    * Khởi tạo danh sách các bản ghi con `SeasonProductionSummaryGrades`: với mỗi hạng có sản lượng, chụp cứng `HarvestGradeId`, `GradeName` (tại thời điểm công bố) và `Quantity` (kg).
  - Lưu trữ đồng thời `SeasonProductionSummary` và `SeasonProductionSummaryGrades` vào database trong cùng một transaction.
  - **Bảo mật tuyệt đối:** Tuyệt đối không lưu trữ, không liên kết và không phát tán chi phí, doanh thu hay lợi nhuận ước tính của mùa vụ vào bản công bố này.

---

### Theo trạng thái (State-driven)

- WHILE mùa vụ `CropSeason` đang ở trạng thái `'Active'`:
  - THE hệ thống SHALL cho phép tạo mới `HarvestRecord` và `RevenueTransaction`.
- WHILE mùa vụ `CropSeason` đã chuyển sang trạng thái `'Closed'`:
  - THE hệ thống SHALL TỪ CHỐI tạo mới `HarvestRecord` (`UC-079 AF4.4`, `UC-081`).
  - THE hệ thống SHALL chỉ cho phép sửa đổi `HarvestRecord` đã có khi có lý do `CorrectionReason` hợp lệ (`UC-079 AF1.1`).
- WHILE `HarvestGrade` đang ở trạng thái `'Retired'`:
  - THE hệ thống SHALL ngăn chặn không cho phép chọn hạng này trong các lần tạo mới `HarvestRecord` hoặc `RevenueTransaction`, và không cho phép chọn mới hoặc bổ sung mới hạng này khi hiệu chỉnh thu hoạch (`Correct`).
  - THE hệ thống SHALL tiếp tục hiển thị và bảo toàn thông tin của hạng này trên các bản ghi lịch sử đã tạo trước đó, và cho phép tiếp tục giữ lại hoặc điều chỉnh số lượng của hạng này trong các lần hiệu chỉnh `HarvestRecord` đã tham chiếu hạng từ trước (`UC-078 AF3.1`, `UC-079 AF1.1`).
- WHILE `SeasonProductionSummary` đã được tạo (`IsPublished = 1`):
  - THE hệ thống SHALL ngăn chặn vĩnh viễn không cho phép công bố lại hoặc ghi đè bản tóm tắt của mùa vụ đó.

---

### Xử lý lỗi & Edge Cases (Unwanted) ★

- WHERE `MeasurementUnitId` trỏ tới đơn vị không thuộc nhóm đo khối lượng hợp lệ (`KG`, `TA`, `TAN`), THE hệ thống SHALL trả về lỗi ProblemDetails với mã lỗi Domain:
  `HarvestRecord.InvalidMassUnit` (400 Bad Request).
- WHERE `EnteredQuantity <= 0`, THE hệ thống SHALL trả về lỗi ProblemDetails:
  `HarvestRecord.EnteredQuantityMustBePositive` (400 Bad Request).
- WHERE `EnteredQuantity` có nhiều hơn 4 chữ số thập phân có nghĩa (`Scale > 4`), THE hệ thống SHALL trả về lỗi ProblemDetails:
  `HarvestRecord.EnteredQuantityScaleExceeded` (400 Bad Request).
- WHERE `EnteredQuantity` vượt quá ngưỡng quy đổi tối đa cho phép của đơn vị dẫn tới kết quả sau quy đổi vượt quá miền lưu trữ SQL Server `decimal(18,4)` ($> 99,999,999,999,999.9999m$), THE hệ thống SHALL từ chối ngay lập tức TRƯỚC KHI thực hiện mutation và trả về lỗi ProblemDetails:
  `HarvestRecord.NormalizedQuantityOverflow` (400 Bad Request).
- WHERE `HarvestGradeQuantity.Quantity <= 0`, THE hệ thống SHALL từ chối ngay lập tức TRƯỚC KHI mutation và trả về lỗi ProblemDetails:
  `HarvestRecord.GradeQuantityMustBePositive` (400 Bad Request).
- WHERE `HarvestGradeQuantity.Quantity` có nhiều hơn 4 chữ số thập phân có nghĩa (`Scale > 4`), THE hệ thống SHALL từ chối TRƯỚC KHI mutation và trả về lỗi ProblemDetails:
  `HarvestRecord.GradeQuantityScaleExceeded` (400 Bad Request).
- WHERE `HarvestGradeQuantity.Quantity > 99999999999999.9999m`, THE hệ thống SHALL từ chối TRƯỚC KHI mutation và trả về lỗi ProblemDetails:
  `HarvestRecord.GradeQuantityExceedsAllowedRange` (400 Bad Request).
- WHERE `EstimatedDiscardedQuantity < 0`, THE hệ thống SHALL từ chối ngay lập tức TRƯỚC KHI mutation (ngăn chặn tình huống lách phép so sánh cân bằng) và trả về lỗi ProblemDetails:
  `HarvestRecord.DiscardedQuantityMustBeNonNegative` (400 Bad Request).
- WHERE `EstimatedDiscardedQuantity` có nhiều hơn 4 chữ số thập phân có nghĩa (`Scale > 4`), THE hệ thống SHALL từ chối TRƯỚC KHI mutation và trả về lỗi ProblemDetails:
  `HarvestRecord.DiscardedQuantityScaleExceeded` (400 Bad Request).
- WHERE `EstimatedDiscardedQuantity > 99999999999999.9999m`, THE hệ thống SHALL từ chối TRƯỚC KHI mutation và trả về lỗi ProblemDetails:
  `HarvestRecord.DiscardedQuantityExceedsAllowedRange` (400 Bad Request).
- WHERE phép cộng dồn sản lượng các hạng và discarded quantity phát sinh nguy cơ tràn số tính toán, THE hệ thống SHALL guard an toàn TRƯỚC KHI mutation và trả về lỗi ProblemDetails:
  `HarvestRecord.AccumulationOverflow` (400 Bad Request).
- WHERE tổng sản lượng các hạng cộng với sản lượng loại bỏ vượt quá tổng sản lượng thu hoạch ($\sum \text{Graded} + \text{Discarded} > \text{TotalHarvested}$), THE hệ thống SHALL từ chối TRƯỚC KHI mutation và trả về lỗi ProblemDetails:
  `HarvestRecord.ExceedsTotalHarvested` (400 Bad Request).
- WHERE người dùng cố tình chỉ định `HarvestGrade` thuộc Vườn khác với Vườn của mùa vụ đang canh tác (`grade.MemberOrchardId != season.Zone.MemberOrchardId`), THE hệ thống SHALL từ chối ngay lập tức với lỗi ProblemDetails:
  `HarvestRecord.GradeCrossOrchardNotAllowed` (400 Bad Request).
- WHERE người dùng chỉ định `HarvestGrade` không khớp với Giống cây của mùa vụ (`grade.VarietyId != season.VarietyId`), THE hệ thống SHALL từ chối với lỗi ProblemDetails:
  `HarvestRecord.GradeVarietyMismatch` (400 Bad Request).
- WHERE trong lần hiệu chỉnh thu hoạch (`Correct`), người dùng cố tình bổ sung mới hoặc thay thế bằng một `HarvestGrade` đang ở trạng thái `'Retired'`, THE hệ thống SHALL từ chối với lỗi ProblemDetails:
  `HarvestRecord.RetiredGradeNotAllowedForNewSelection` (400 Bad Request).
- WHERE người dùng chỉ định `ZoneId` trên thu hoạch hoặc doanh thu không khớp với `season.ZoneId`, THE hệ thống SHALL từ chối với lỗi ProblemDetails:
  `HarvestRecord.ZoneMismatchCropSeason` (400 Bad Request).
- WHERE người dùng không phải là chủ sở hữu vườn (`season.Zone.MemberOrchard.OwnerId != currentUser.Id`), THE hệ thống SHALL từ chối quyền truy cập và trả về **404 Not Found** theo quy tắc bảo mật tài nguyên riêng tại `AGENTS.md`.
- WHERE sửa thu hoạch sau khi mùa vụ đã `Closed` mà không cung cấp `CorrectionReason`, THE hệ thống SHALL trả về lỗi ProblemDetails:
  `HarvestRecord.CorrectionReasonRequired` (400 Bad Request).
- WHERE `RevenueTransaction.Amount <= 0`, THE hệ thống SHALL trả về lỗi ProblemDetails:
  `RevenueTransaction.AmountMustBeGreaterThanZero` (400 Bad Request).
- WHERE công bố mùa vụ khi mùa vụ chưa có bất kỳ bản ghi thu hoạch nào, THE hệ thống SHALL trả về lỗi ProblemDetails:
  `SeasonProductionSummary.NoHarvestRecords` (400 Bad Request).
- WHERE cố tình công bố mùa vụ đã được công bố trước đó, THE hệ thống SHALL trả về lỗi ProblemDetails:
  `SeasonProductionSummary.AlreadyPublished` (400 Bad Request).
- WHERE Đại diện HTX cố tình truy cập vào các endpoint đọc chi tiết `HarvestRecords`, `RevenueTransactions` hay `ChangeHistory`, THE hệ thống SHALL từ chối với mã **403 Forbidden** (hoặc 404 Not Found theo chính sách che giấu tài nguyên).

---

## 4. Yêu cầu phi chức năng

- **Bảo toàn Độ Chính Xác Số Học (ADR-019):**
  - Cột tiền tệ `UnitPrice`, `Amount`: `decimal(18,2)`.
  - Cột khối lượng: `decimal(18,4)`. Phép làm tròn chuẩn hóa sử dụng `MidpointRounding.ToEven` (Banker's rounding).
- **Kiểm soát Concurrency:** Sử dụng `rowversion` trên 4 Aggregate Roots. Khi xảy ra tranh chấp cập nhật đồng thời ngoài thực địa, hệ thống bắt `DbUpdateConcurrencyException` và trả về mã lỗi 409 Conflict.
- **Tính Toàn Vẹn Giao Dịch & Kiểm Toán Bất Biến (ADR-021):** Thao tác cập nhật `HarvestRecord` kèm ghi nhận `ChangeHistory` bắt buộc phải nguyên tử trong cùng một database transaction. Nếu ghi audit thất bại, toàn bộ thao tác sửa đổi phải rollback 100%.
- **Bảo Mật & Cô Lập Dữ Liệu Đa Khách Hàng (Multi-tenancy):** Dữ liệu tài chính và chi tiết thu hoạch là private 100% của từng Vườn thành viên. Tuyệt đối không để lộ lọt số liệu chi phí, doanh thu hay lợi nhuận nội bộ của vườn sang Hợp tác xã hay các vườn thành viên khác.

---

## 5. Dữ liệu & Persistence Schema

> ℹ️ **Ghi chú Cú pháp SQL Server T-SQL (F3):**  
> Trong SQL Server T-SQL, hành vi non-cascading được khai báo tường minh bằng cú pháp `ON DELETE NO ACTION` (tương ứng với cấu hình `DeleteBehavior.Restrict` trong EF Core metadata). T-SQL không hỗ trợ từ khóa `RESTRICT`.  
> Duy nhất 2 quan hệ cha-con mới thuộc Đợt 6 (`HarvestRecord -> HarvestGradeQuantity` và `SeasonProductionSummary -> SeasonProductionSummaryGrades`) được cấu hình `ON DELETE CASCADE`; các quan hệ child cascade hợp lệ của baseline được giữ nguyên.  
> Toàn bộ các khóa ngoại đều được đánh chỉ mục (Index) đầy đủ theo quy định của `.rules/sqlserver.md:162` và Kế hoạch §5.3:783–784 để ngăn ngừa triệt để lỗi table scan.

### 5.1. Bảng `HarvestGrades` (Danh mục Phân hạng Chất lượng Quả Vườn)
```sql
CREATE TABLE [HarvestGrades] (
    [Id] uniqueidentifier NOT NULL,
    [MemberOrchardId] uniqueidentifier NOT NULL,
    [VarietyId] uniqueidentifier NOT NULL,
    [GradeName] nvarchar(50) NOT NULL,
    [GradeOrder] int NOT NULL,
    [Description] nvarchar(500) NULL,
    [Status] varchar(20) NOT NULL DEFAULT 'Active',
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_HarvestGrades] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_HarvestGrades_MemberOrchards_MemberOrchardId] FOREIGN KEY ([MemberOrchardId]) REFERENCES [MemberOrchards] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_HarvestGrades_Varieties_VarietyId] FOREIGN KEY ([VarietyId]) REFERENCES [Varieties] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [CHK_HarvestGrades_Status] CHECK ([Status] IN ('Active', 'Retired')),
    CONSTRAINT [CHK_HarvestGrades_GradeOrder] CHECK ([GradeOrder] > 0)
);

CREATE UNIQUE INDEX [UQ_HarvestGrades_Orchard_Variety_Name] ON [HarvestGrades] ([MemberOrchardId], [VarietyId], [GradeName]);
CREATE INDEX [IX_HarvestGrades_MemberOrchardId_VarietyId_GradeOrder] ON [HarvestGrades] ([MemberOrchardId], [VarietyId], [GradeOrder]);
CREATE INDEX [IX_HarvestGrades_VarietyId] ON [HarvestGrades] ([VarietyId]);
```

### 5.2. Bảng `HarvestRecords` (Lần Thu Hoạch Mùa Vụ)
```sql
CREATE TABLE [HarvestRecords] (
    [Id] uniqueidentifier NOT NULL,
    [CropSeasonId] uniqueidentifier NOT NULL,
    [ZoneId] uniqueidentifier NOT NULL,
    [MeasurementUnitId] uniqueidentifier NOT NULL,
    [HarvestDate] date NOT NULL,
    [EnteredQuantity] decimal(18,4) NOT NULL,
    [TotalHarvestedQuantity] decimal(18,4) NOT NULL,
    [EstimatedDiscardedQuantity] decimal(18,4) NULL,
    [CorrectionReason] nvarchar(500) NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_HarvestRecords] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_HarvestRecords_CropSeasons_CropSeasonId] FOREIGN KEY ([CropSeasonId]) REFERENCES [CropSeasons] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_HarvestRecords_Zones_ZoneId] FOREIGN KEY ([ZoneId]) REFERENCES [Zones] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_HarvestRecords_Units_MeasurementUnitId] FOREIGN KEY ([MeasurementUnitId]) REFERENCES [Units] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [CHK_HarvestRecords_EnteredQuantity] CHECK ([EnteredQuantity] > 0 AND [EnteredQuantity] <= 99999999999999.9999),
    CONSTRAINT [CHK_HarvestRecords_TotalHarvestedQuantity] CHECK ([TotalHarvestedQuantity] > 0 AND [TotalHarvestedQuantity] <= 99999999999999.9999),
    CONSTRAINT [CHK_HarvestRecords_EstimatedDiscardedQuantity] CHECK ([EstimatedDiscardedQuantity] IS NULL OR ([EstimatedDiscardedQuantity] >= 0 AND [EstimatedDiscardedQuantity] <= 99999999999999.9999))
);

CREATE INDEX [IX_HarvestRecords_CropSeasonId] ON [HarvestRecords] ([CropSeasonId]);
CREATE INDEX [IX_HarvestRecords_ZoneId] ON [HarvestRecords] ([ZoneId]);
CREATE INDEX [IX_HarvestRecords_MeasurementUnitId] ON [HarvestRecords] ([MeasurementUnitId]);
```

### 5.3. Bảng `HarvestGradeQuantities` (Sản Lượng Chi Tiết Theo Hạng)
```sql
CREATE TABLE [HarvestGradeQuantities] (
    [Id] uniqueidentifier NOT NULL,
    [HarvestRecordId] uniqueidentifier NOT NULL,
    [HarvestGradeId] uniqueidentifier NOT NULL,
    [Quantity] decimal(18,4) NOT NULL,
    CONSTRAINT [PK_HarvestGradeQuantities] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_HarvestGradeQuantities_HarvestRecords_HarvestRecordId] FOREIGN KEY ([HarvestRecordId]) REFERENCES [HarvestRecords] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_HarvestGradeQuantities_HarvestGrades_HarvestGradeId] FOREIGN KEY ([HarvestGradeId]) REFERENCES [HarvestGrades] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [CHK_HarvestGradeQuantities_Quantity] CHECK ([Quantity] > 0 AND [Quantity] <= 99999999999999.9999)
);

CREATE UNIQUE INDEX [UQ_HarvestGradeQuantities_Record_Grade] ON [HarvestGradeQuantities] ([HarvestRecordId], [HarvestGradeId]);
CREATE INDEX [IX_HarvestGradeQuantities_HarvestGradeId] ON [HarvestGradeQuantities] ([HarvestGradeId]);
```

### 5.4. Bảng `RevenueTransactions` (Sổ Doanh Thu Vườn Nội Bộ)
```sql
CREATE TABLE [RevenueTransactions] (
    [Id] uniqueidentifier NOT NULL,
    [CropSeasonId] uniqueidentifier NOT NULL,
    [ZoneId] uniqueidentifier NOT NULL,
    [Source] varchar(30) NOT NULL,
    [Quantity] decimal(18,4) NULL,
    [HarvestGradeId] uniqueidentifier NULL,
    [UnitPrice] decimal(18,2) NULL,
    [Amount] decimal(18,2) NOT NULL,
    [TransactionDate] date NOT NULL,
    [Reference] nvarchar(100) NULL,
    [Note] nvarchar(500) NULL,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_RevenueTransactions] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_RevenueTransactions_CropSeasons_CropSeasonId] FOREIGN KEY ([CropSeasonId]) REFERENCES [CropSeasons] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_RevenueTransactions_Zones_ZoneId] FOREIGN KEY ([ZoneId]) REFERENCES [Zones] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_RevenueTransactions_HarvestGrades_HarvestGradeId] FOREIGN KEY ([HarvestGradeId]) REFERENCES [HarvestGrades] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [CHK_RevenueTransactions_Source] CHECK ([Source] IN ('CooperativeContract', 'DirectWholesale', 'Retail', 'Other')),
    CONSTRAINT [CHK_RevenueTransactions_Amount] CHECK ([Amount] > 0),
    CONSTRAINT [CHK_RevenueTransactions_Quantity] CHECK ([Quantity] IS NULL OR [Quantity] > 0),
    CONSTRAINT [CHK_RevenueTransactions_UnitPrice] CHECK ([UnitPrice] IS NULL OR [UnitPrice] > 0)
);

CREATE INDEX [IX_RevenueTransactions_CropSeasonId] ON [RevenueTransactions] ([CropSeasonId]);
CREATE INDEX [IX_RevenueTransactions_ZoneId] ON [RevenueTransactions] ([ZoneId]);
CREATE INDEX [IX_RevenueTransactions_HarvestGradeId] ON [RevenueTransactions] ([HarvestGradeId]);
```

### 5.5. Bảng `SeasonProductionSummaries` (Snapshot Công Bố Mùa Vụ Cấp HTX)
```sql
CREATE TABLE [SeasonProductionSummaries] (
    [Id] uniqueidentifier NOT NULL,
    [CropSeasonId] uniqueidentifier NOT NULL,
    [TotalYield] decimal(18,4) NOT NULL,
    [PublicationDate] date NOT NULL,
    [PublishedAt] datetimeoffset NOT NULL,
    [PublishedByUserId] uniqueidentifier NOT NULL,
    [IsPublished] bit NOT NULL DEFAULT 1,
    [RowVersion] rowversion NOT NULL,
    CONSTRAINT [PK_SeasonProductionSummaries] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_SeasonProductionSummaries_CropSeasons_CropSeasonId] FOREIGN KEY ([CropSeasonId]) REFERENCES [CropSeasons] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_SeasonProductionSummaries_Users_PublishedByUserId] FOREIGN KEY ([PublishedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [CHK_SeasonProductionSummaries_TotalYield] CHECK ([TotalYield] > 0 AND [TotalYield] <= 99999999999999.9999)
);

CREATE UNIQUE INDEX [UQ_SeasonProductionSummaries_CropSeason] ON [SeasonProductionSummaries] ([CropSeasonId]);
CREATE INDEX [IX_SeasonProductionSummaries_PublishedByUserId] ON [SeasonProductionSummaries] ([PublishedByUserId]);
```

### 5.6. Bảng `SeasonProductionSummaryGrades` (Child Snapshot Sản Lượng Theo Hạng Đã Đóng Băng)
```sql
CREATE TABLE [SeasonProductionSummaryGrades] (
    [Id] uniqueidentifier NOT NULL,
    [SeasonProductionSummaryId] uniqueidentifier NOT NULL,
    [HarvestGradeId] uniqueidentifier NOT NULL,
    [GradeName] nvarchar(50) NOT NULL,
    [Quantity] decimal(18,4) NOT NULL,
    CONSTRAINT [PK_SeasonProductionSummaryGrades] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_SeasonProductionSummaryGrades_Summary_SummaryId] FOREIGN KEY ([SeasonProductionSummaryId]) REFERENCES [SeasonProductionSummaries] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_SeasonProductionSummaryGrades_Grades_GradeId] FOREIGN KEY ([HarvestGradeId]) REFERENCES [HarvestGrades] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [CHK_SeasonProductionSummaryGrades_Quantity] CHECK ([Quantity] > 0 AND [Quantity] <= 99999999999999.9999)
);

CREATE UNIQUE INDEX [UQ_SeasonProductionSummaryGrades_Summary_Grade] ON [SeasonProductionSummaryGrades] ([SeasonProductionSummaryId], [HarvestGradeId]);
CREATE INDEX [IX_SeasonProductionSummaryGrades_HarvestGradeId] ON [SeasonProductionSummaryGrades] ([HarvestGradeId]);
```

---

## 6. Sơ đồ trạng thái

### 6.1. Vòng đời Trạng thái `HarvestGrade`
```text
[Khởi tạo] ──Create──► [Active] ──Retire──► [Retired]
```
- `Active` $\rightarrow$ `Retired`: Khi Chủ vườn không còn muốn áp dụng hạng này cho các mùa vụ tiếp theo.
- **Cấm:** `Retired` $\rightarrow$ `Active` (không kích hoạt lại hạng đã về hưu, chủ vườn tạo hạng mới nếu có tiêu chí mới).
- **Cấm xóa vật lý:** Không cho phép xóa vật lý một `HarvestGrade` nếu đã có khóa ngoại trỏ tới từ `HarvestGradeQuantity`, `RevenueTransaction` hay `SeasonProductionSummaryGrades`.

### 6.2. Vòng đời Hiệu chỉnh `HarvestRecord`
```text
[Tạo mới trong Active Season] ──Correct (kèm lý do)──► [Cập nhật in-place & Ghi ChangeHistory]
```
- Khi mùa vụ đã `Closed`: Cấm tạo mới lần thu hoạch; chỉ cho phép sửa bản ghi cũ khi có `CorrectionReason`.

### 6.3. Vòng đời Công bố `SeasonProductionSummary`
```text
[Chưa công bố] ──Publish (khi có thu hoạch)──► [Đã công bố (IsPublished = 1, Đóng băng Snapshot)]
```
- Bản tóm tắt mùa vụ chỉ được công bố đúng 1 lần duy nhất cho mỗi `CropSeasonId`. Sau khi công bố, bản ghi và danh sách hạng con trở thành bất biến vĩnh viễn.

---

## 7. Tiêu chí nghiệm thu (Acceptance Criteria)

### 7.1. Domain Unit Tests
- [ ] `HarvestGrade_Create_Success`: Khởi tạo thành công `HarvestGrade` với `GradeName`, `GradeOrder > 0` gắn với `MemberOrchardId` và `VarietyId`, trạng thái mặc định là `Active`.
- [ ] `HarvestGrade_Retire_Success`: Chuyển trạng thái thành công từ `Active` sang `Retired`.
- [ ] `HarvestGrade_Validation_Failures`: Từ chối khi `GradeName` rỗng hoặc vượt quá 50 ký tự; từ chối khi `GradeOrder <= 0`.
- [ ] `HarvestRecord_Create_Success`: Khởi tạo thành công lần thu hoạch với các đơn vị hợp lệ (`KG`, `TA`, `TAN`), tính toán `TotalHarvestedQuantity` chính xác chuẩn hóa về kg.
- [ ] `HarvestRecord_Boundary_Valid`:
  - `KG`: `EnteredQuantity = 99,999,999,999,999.9999m` $\rightarrow$ `Total = 99,999,999,999,999.9999m` thành công.
  - `TA`: `EnteredQuantity = 999,999,999,999.9999m` $\rightarrow$ `Total = 99,999,999,999,999.9900m` thành công.
  - `TAN`: `EnteredQuantity = 99,999,999,999.9999m` $\rightarrow$ `Total = 99,999,999,999,999.9000m` thành công.
  - Biên tối thiểu: `EnteredQuantity = 0.0001m` thành công.
- [ ] `HarvestRecord_Overflow_Protection`:
  - Ca Navigator: Nhập `100,000,000,000.0000m` đơn vị `TAN` (hệ số 1000) $\rightarrow$ Kết quả vượt $99,999,999,999,999.9999m$, từ chối ngay với `HarvestRecordErrors.NormalizedQuantityOverflow` (mã `HarvestRecord.NormalizedQuantityOverflow`) trước mutation và audit.
  - `KG`: `100,000,000,000,000.0000m` $\rightarrow$ Từ chối với `HarvestRecordErrors.EnteredQuantityExceedsAllowedRange` (mã `HarvestRecord.EnteredQuantityExceedsAllowedRange`).
  - Input `decimal.MaxValue` $\rightarrow$ Guard an toàn, từ chối với lỗi domain, không văng `OverflowException`.
- [ ] `HarvestRecord_Scale_Validation`: Nhập `EnteredQuantity` có hơn 4 chữ số thập phân (ví dụ: `5.12345m`) $\rightarrow$ Bị từ chối với `HarvestRecordErrors.EnteredQuantityScaleExceeded` (mã `HarvestRecord.EnteredQuantityScaleExceeded`), không âm thầm làm tròn.
- [ ] `HarvestRecord_GradeQuantity_PositiveAndScale (F1)`:
  - Từng dòng `Quantity` trong `HarvestGradeQuantities` phải $> 0$, scale $\le 4$, và trong $(0, 99999999999999.9999m]$.
  - Từ chối với `HarvestRecordErrors.GradeQuantityMustBePositive` (mã `HarvestRecord.GradeQuantityMustBePositive`) nếu $\le 0$.
  - Từ chối với `HarvestRecordErrors.GradeQuantityScaleExceeded` (mã `HarvestRecord.GradeQuantityScaleExceeded`) nếu scale $> 4$.
  - Từ chối với `HarvestRecordErrors.GradeQuantityExceedsAllowedRange` (mã `HarvestRecord.GradeQuantityExceedsAllowedRange`) nếu $> 99999999999999.9999m$.
- [ ] `HarvestRecord_DiscardedQuantity_Validation (F1)`:
  - `EstimatedDiscardedQuantity` tùy chọn: chấp nhận khi `null` hoặc $\ge 0$, scale $\le 4$, trong $[0, 99999999999999.9999m]$.
  - Từ chối với `HarvestRecordErrors.DiscardedQuantityMustBeNonNegative` (mã `HarvestRecord.DiscardedQuantityMustBeNonNegative`) nếu $< 0$ (ngăn ngừa việc đưa số âm vào để làm giảm tổng so sánh cân bằng).
  - Từ chối với `HarvestRecordErrors.DiscardedQuantityScaleExceeded` (mã `HarvestRecord.DiscardedQuantityScaleExceeded`) nếu scale $> 4$.
  - Từ chối với `HarvestRecordErrors.DiscardedQuantityExceedsAllowedRange` (mã `HarvestRecord.DiscardedQuantityExceedsAllowedRange`) nếu $> 99999999999999.9999m$.
- [ ] `HarvestRecord_SafeAccumulation (F1)`:
  - Phép tính tổng $\sum \text{Grade.Quantity} + (\text{Discarded} \mathbin{??} 0)$ được kiểm soát an toàn chống `OverflowException` khi các số hạng tiến sát `decimal.MaxValue`, trả về `Result.Failure(HarvestRecordErrors.AccumulationOverflow)` (mã `HarvestRecord.AccumulationOverflow`) trước khi xảy ra mutation hoặc audit.
- [ ] `HarvestRecord_Yield_Balance`: Từ chối khi tổng sản lượng các hạng cộng với sản lượng loại bỏ vượt quá `TotalHarvestedQuantity` (`HarvestRecordErrors.ExceedsTotalHarvested`, mã `HarvestRecord.ExceedsTotalHarvested`).
- [ ] `HarvestRecord_MutationPrecondition_StatePreservation (F1)`:
  - Toàn bộ các kiểm tra bất biến về quy đổi, scale, miền giá trị, tính hợp lệ của hạng và cân bằng sản lượng được thực thi TRƯỚC KHI có bất kỳ thay đổi trạng thái nào trên entity và trước khi tạo bản ghi audit.
  - Khi có lỗi vi phạm, Domain trả về `Result.Failure(Error...)` ngay lập tức; trạng thái của thực thể `HarvestRecord` và lịch sử kiểm toán `ChangeHistory` được bảo toàn 100% không đổi.
- [ ] `HarvestRecord_FailClosed_CrossOrchard`: Từ chối khi chọn `HarvestGrade` thuộc vườn khác dù có cùng `VarietyId` (`HarvestRecordErrors.GradeCrossOrchardNotAllowed`, mã `HarvestRecord.GradeCrossOrchardNotAllowed`).
- [ ] `HarvestRecord_FailClosed_VarietyMismatch`: Từ chối khi chọn `HarvestGrade` không khớp giống của mùa vụ (`HarvestRecordErrors.GradeVarietyMismatch`, mã `HarvestRecord.GradeVarietyMismatch`).
- [ ] `HarvestRecord_FailClosed_ZoneMismatch`: Từ chối khi `record.ZoneId != season.ZoneId` (`HarvestRecordErrors.ZoneMismatchCropSeason`, mã `HarvestRecord.ZoneMismatchCropSeason`).
- [ ] `HarvestRecord_Create_RetiredGrade_Forbidden (F2)`:
  - Tạo mới `HarvestRecord` với `HarvestGrade` có trạng thái `Retired` $\rightarrow$ Từ chối với lỗi domain `HarvestRecordErrors.RetiredGradeNotAllowedForNewSelection` (mã `HarvestRecord.RetiredGradeNotAllowedForNewSelection`).
- [ ] `HarvestRecord_ClosedSeason_Correction`:
  - Từ chối tạo mới khi mùa vụ đã `Closed`.
  - Cho phép sửa khi mùa vụ đã `Closed` nhưng bắt buộc phải có `CorrectionReason` (`HarvestRecordErrors.CorrectionReasonRequired`, mã `HarvestRecord.CorrectionReasonRequired`).
  - Phương thức `Correct(...)` phát ra đầy đủ snapshot old/new của root scalar và danh sách grade để phục vụ ghi `ChangeHistory`.
- [ ] `HarvestRecord_Correct_ExistingRetiredGrade_Allowed (F2)`:
  - Hiệu chỉnh `HarvestRecord` đã có trong quá khứ tham chiếu đến một `HarvestGrade` hiện đã `Retired` $\rightarrow$ Cho phép giữ nguyên hoặc điều chỉnh số lượng của hạng đã tham chiếu đó kèm `CorrectionReason` theo UC-078 AF3.1 và UC-079 AF1.1.
- [ ] `HarvestRecord_Correct_NewRetiredGrade_Forbidden (F2)`:
  - Hiệu chỉnh `HarvestRecord` nhưng cố tình thêm mới một `HarvestGrade` khác đang ở trạng thái `Retired` mà bản ghi trước đó chưa hề có $\rightarrow$ Từ chối với lỗi domain `HarvestRecordErrors.RetiredGradeNotAllowedForNewSelection` (mã `HarvestRecord.RetiredGradeNotAllowedForNewSelection`).
- [ ] `RevenueTransaction_Validation_Success`: Khởi tạo thành công với `Amount > 0`, `TransactionDate` hợp lệ, đúng Zone và đúng Grade.
- [ ] `RevenueTransaction_Validation_Failures`: Từ chối khi `Amount <= 0` (`RevenueTransactionErrors.AmountMustBeGreaterThanZero`, mã `RevenueTransaction.AmountMustBeGreaterThanZero`); từ chối khi thiếu `TransactionDate`; từ chối khi lệch Zone hoặc lệch Grade.
- [ ] `RevenueTransaction_NoCRM_Fields`: Xác nhận thực thể hoàn toàn không có thuộc tính `BuyerName`, `CustomerId`, `ReceivableId`.
- [ ] `SeasonProductionSummary_Publish_Success`: Khởi tạo thành công snapshot công bố khi mùa vụ có thu hoạch; tạo đầy đủ các bản ghi con `SeasonProductionSummaryGrades` đóng băng số lượng và tên hạng tại thời điểm công bố.
- [ ] `SeasonProductionSummary_NoHarvest_Failure`: Từ chối công bố khi mùa vụ chưa có bất kỳ bản ghi thu hoạch nào (`SeasonProductionSummaryErrors.NoHarvestRecords`, mã `SeasonProductionSummary.NoHarvestRecords`).
- [ ] `SeasonProductionSummary_PublishOnce_Failure`: Từ chối công bố lần 2 cho cùng một mùa vụ (`SeasonProductionSummaryErrors.AlreadyPublished`, mã `SeasonProductionSummary.AlreadyPublished`).
- [ ] `SeasonProductionSummary_NoFinancialData`: Xác nhận thực thể và child entity hoàn toàn không mang dữ liệu chi phí hay doanh thu.

### 7.2. Architecture Tests (NetArchTest)
- [ ] `Harvest_Entities_MustBeInDomain`: Toàn bộ 6 thực thể Đợt 6 nằm trong `HQSCare.Domain`, không tham chiếu `Microsoft.EntityFrameworkCore` (ADR-001).
- [ ] `Harvest_Entities_MustEncapsulateState`: Toàn bộ các thực thể không có public parameterless constructor và không có public property setter.
- [ ] `Harvest_Repositories_MustBeInDomain`: Các repository interfaces (`IHarvestGradeRepository`, `IHarvestRecordRepository`, `IRevenueTransactionRepository`, `ISeasonProductionSummaryRepository`) nằm tại `Domain/Repositories` và chỉ trả về Aggregate Root (ADR-001b).
- [ ] `Harvest_Queries_MustBeInApplication`: Các query interfaces nằm tại `Application/Features` và chỉ trả về DTO (ADR-001b).
- [ ] `Harvest_Configurations_MustUseValueGeneratedNever`: Toàn bộ cấu hình EF Core trong `HQSCare.Infrastructure` cấu hình đầy đủ `ValueGeneratedNever()` cho khóa chính client-generated GUID.

### 7.3. SQL Persistence Integration Tests (Trên SQL Server Thật)

#### 7.3.1. CRUD, Ràng buộc Khóa & Toàn vẹn Thực thể Đợt 6
- [ ] `Phase6_RoundTrip_CRUD`: Tạo lập, lưu trữ, nạp lại và đối chiếu tính toàn vẹn của cả 6 thực thể trong cùng chuỗi liên kết.
- [ ] `Phase6_CompositeUnique_HarvestGrades`: Chèn trùng `(MemberOrchardId, VarietyId, GradeName)` $\rightarrow$ Bắt đúng lỗi vi phạm `UQ_HarvestGrades_Orchard_Variety_Name`.
- [ ] `Phase6_CompositeUnique_HarvestGradeQuantities`: Chèn trùng `(HarvestRecordId, HarvestGradeId)` $\rightarrow$ Bắt đúng lỗi vi phạm `UQ_HarvestGradeQuantities_Record_Grade`.
- [ ] `Phase6_CompositeUnique_SeasonProductionSummaries`: Chèn 2 bản ghi `SeasonProductionSummaries` cho cùng một `CropSeasonId` $\rightarrow$ Bắt đúng lỗi vi phạm `UQ_SeasonProductionSummaries_CropSeason`.
- [ ] `Phase6_CompositeUnique_SummaryGrades`: Chèn trùng `(SeasonProductionSummaryId, HarvestGradeId)` $\rightarrow$ Bắt đúng lỗi vi phạm `UQ_SeasonProductionSummaryGrades_Summary_Grade`.
- [ ] `Phase6_CheckConstraints`:
  - Chèn `EnteredQuantity <= 0` hoặc `TotalHarvestedQuantity <= 0` $\rightarrow$ Bắt lỗi CHECK constraint.
  - Chèn `Amount <= 0` vào `RevenueTransactions` $\rightarrow$ Bắt lỗi CHECK constraint `CHK_RevenueTransactions_Amount`.
  - Chèn `Status` ngoài ('Active', 'Retired') vào `HarvestGrades` $\rightarrow$ Bắt lỗi CHECK constraint.
- [ ] `Phase6_CascadeDeletion_HarvestRecords`: Xóa một `HarvestRecord` $\rightarrow$ Toàn bộ `HarvestGradeQuantities` tự động bị xóa theo (Cascade).
- [ ] `Phase6_CascadeDeletion_SeasonSummaries`: Xóa một `SeasonProductionSummary` $\rightarrow$ Toàn bộ `SeasonProductionSummaryGrades` tự động bị xóa theo (Cascade).
- [ ] `Phase6_RestrictDeletion_HarvestGrades (F3)`: Cố tình xóa `HarvestGrade` đang có `HarvestGradeQuantity` tham chiếu $\rightarrow$ Bắt đúng lỗi khóa ngoại non-cascading `ON DELETE NO ACTION` / `DeleteBehavior.Restrict`.
- [ ] `Phase6_Audit_TransactionalRollback (R2)`:
  - Cập nhật `HarvestRecord` thành công kèm ghi `ChangeHistory`: nạp lại đối chiếu dữ liệu old/new chính xác.
  - Giả lập lỗi khi ghi `ChangeHistory` $\rightarrow$ Toàn bộ transaction rollback, số liệu thu hoạch không bị cập nhật dở dang.
- [ ] `Phase6_OptimisticConcurrency`: Hai luồng cùng nạp một `HarvestRecord`, sửa đổi và commit $\rightarrow$ Luồng thứ hai bắt đúng `DbUpdateConcurrencyException`.

#### 7.3.2. Sáu Nhóm Kiểm Chứng Migration & Schema Integrity Theo Kế Hoạch §5.3 (F4)
*Lưu ý:* Toàn bộ 6 nhóm kiểm chứng dưới đây là yêu cầu tiên quyết cho việc rollout migration Đợt 6 theo Kế hoạch §5.3:769–790. Tất cả hiện đang ở trạng thái **`[UNVERIFIED]`** (chưa thực thi trong lượt hồ sơ này; không được phép nhận log của Đợt 5 làm bằng chứng cho Đợt 6):
- [ ] `[UNVERIFIED] Phase6_Migration_Group1_FreshDatabase`: Áp dụng toàn bộ chuỗi migration từ đầu trên cơ sở dữ liệu test trống hoàn toàn (`HQSCareDb_MigrationFreshTest`). Đảm bảo lệnh DDL chạy thành công 100%, không phát sinh lỗi cú pháp, lỗi phụ thuộc thứ tự bảng hay lỗi default value constraint (Kế hoạch §5.3.1).
- [ ] `[UNVERIFIED] Phase6_Migration_Group2_UpgradePath`: Khởi tạo DB test từ snapshot baseline hiện hành, thực thi nâng cấp lên migration Đợt 6; xác minh dữ liệu sẵn có (`Users`, `RefreshTokens`, và các bảng Đợt 1–5) được bảo toàn nguyên vẹn, không có hiện tượng mất cột hay drop bảng ngoài ý muốn (Kế hoạch §5.3.2).
- [ ] `[UNVERIFIED] Phase6_Migration_Group3_NoCascadeCycles`: Quét toàn bộ quan hệ trong EF Core Model Metadata (`model.GetEntityTypes().SelectMany(e => e.GetForeignKeys())`); xác minh tất cả quan hệ giữa các Aggregate Root khác nhau đều đặt `DeleteBehavior.Restrict` hoặc `DeleteBehavior.SetNull`, không phát sinh lỗi SQL Server 1785 (multiple cascade paths). Riêng Đợt 6 chỉ bổ sung đúng 2 quan hệ cascade nội bộ cha-con mới (`HarvestRecord -> HarvestGradeQuantity` và `SeasonProductionSummary -> SeasonProductionSummaryGrades`), bảo toàn nguyên vẹn các quan hệ child cascade hợp lệ sẵn có của baseline đã nghiệm thu (Kế hoạch §5.3.3).
- [ ] `[UNVERIFIED] Phase6_Migration_Group4_AllFKsIndexed`: Quét tự động toàn bộ foreign key trong EF metadata: bắt buộc mọi khóa ngoại đều có chỉ mục mà FK là leading column (`.rules/sqlserver.md:162`, Kế hoạch §5.3.4), ngăn ngừa triệt để lỗi table scan khi Join hoặc Cascade check trong SQL Server.
- [ ] `[UNVERIFIED] Phase6_Migration_Group5_NoPendingModelChanges`: Kiểm tra `context.Database.GetPendingMigrationsAsync() == 0` sau khi hoàn tất migrate và snapshot DbContext khớp 100% với cấu trúc entity, không bị trôi thay đổi (model drift) (Kế hoạch §5.3.5).
- [ ] `[UNVERIFIED] Phase6_Migration_Group6_AuthSchemaIntegrity`: Xác nhận cấu trúc và dữ liệu bảng `Users`, `RefreshTokens` không bị ảnh hưởng tiêu cực bởi migration Đợt 6; các phiên đăng nhập hợp lệ và token còn hiệu lực không bị rớt session (Kế hoạch §5.3.6).

---

## 8. Ngoài phạm vi (Out of Scope) ★

- **KHÔNG làm Module Khách hàng & Bán hàng (CRM):** Không tạo bảng `Customers`, `Buyers`, `Orders`, `Invoices`. Lý do: `RevenueTransaction` thuần túy là sổ ghi nhận tài chính nội bộ của Chủ vườn theo `GBR-111` và `GBR-112`.
- **KHÔNG theo dõi Công nợ hay Thanh toán:** Không tạo bảng `Receivables`, `Payments`, `PaymentMethods`. Lý do: HQSCare không phải phần mềm kế toán công nợ.
- **KHÔNG quản lý Kho tồn trữ trái cây (`Fruit Inventory Ledger`):** Không tạo bảng tồn kho quả sau thu hoạch và không hard-block nếu sản lượng bán ra lệch với thu hoạch theo `GBR-109`.
- **KHÔNG chia sẻ Dữ liệu Tài chính cho HTX:** Tuyệt đối không đưa các trường chi phí, doanh thu, nhân công hay `Estimated Margin` vào `SeasonProductionSummary` theo `GBR-102`, `GBR-116`, `GBR-117` và Quyết định 6.
- **KHÔNG cho phép HTX truy cập `ChangeHistory`:** Lịch sử kiểm toán sửa sai là private của vườn thành viên; HTX chỉ tiếp nhận số liệu thông qua bản tóm tắt công bố chính thức.
- **KHÔNG sửa đổi Foundation `Unit.cs`:** Không bổ sung cột `ConversionFactor` vào bảng `Units`. Việc quy đổi đơn vị được thực hiện qua Domain Enum / Value Object mapping tại tầng Domain.
- **KHÔNG mở writer cho Application Handlers, API Controllers, hay Frontend trong Đợt 6 này:** Phạm vi đợt này được giới hạn nghiêm ngặt ở tầng Domain Entities, Value Objects, Domain Errors, Repository Interfaces và EF Core Persistence Configurations.
  > ⛔ (v1.1.0) Điều khoản này được §10 mở cho riêng UC-078 (Application + API của `HarvestGrade`). Vẫn áp dụng cho UC-079…082 cho tới khi có mục bổ sung riêng.
  > ⛔ (v1.2.0) §11 mở thêm cho riêng UC-079 (Application + API của `HarvestRecord`). Vẫn áp dụng cho UC-080…082.
  > ⛔ (v1.3.0) §12 mở thêm cho riêng UC-082 (Application + API chỉ đọc kết quả mùa vụ). Vẫn áp dụng cho UC-080, UC-081.

---

## 9. Câu hỏi chưa giải quyết

- *(Hiện tại toàn bộ 4 quyết định kỹ thuật lớn về Snapshot cứng bảng con, Cột ZoneId NOT NULL, Mapping đơn vị không sửa Unit, và Amount > 0 đã được Người dùng phê duyệt chính thức tại Duyệt Navigator 2026-10-26 17:59:42. Bản đặc tả v0.1 DRAFT không còn câu hỏi kỹ thuật mở nào ở tầng Domain & Persistence).*
- *(Đã làm rõ theo F2): Phân biệt rõ ngữ nghĩa của hạng `Retired`: Các bản ghi thu hoạch trong quá khứ được phép tiếp tục tham chiếu và điều chỉnh số lượng của hạng đã tham chiếu đó khi thực hiện `Correct(...)` theo UC-078 AF3.1 và UC-079 AF1.1. Chỉ khi chọn thêm một hạng mới thì hạng đó mới bắt buộc phải ở trạng thái `Active`. Vòng đời của `HarvestGrade` giữ nguyên chiều một chiều `Active -> Retired` và không cho phép đảo ngược trạng thái `Retired -> Active`.*

---

## 10. Bổ sung tầng Application/API — UC-078 Configure Harvest Grades for Variety (v1.1.0)

> **Trạng thái:** APPROVED — người dùng duyệt 2026-11-24 15:54 +07:00 (phản hồi "chốt" cho plan và §10). Claude soạn 2026-11-24 theo quyết định FE-06 D1/D4/D5 người dùng chốt 2026-11-24 và các D-decision của plan
> `.sdd/plans/2026-11-24-uc078-harvest-grades.md`. Nguồn: SRS 1.78, màn hình 8.1.1,
> GBR-13, GBR-107, MSG-63; code `HarvestGrade`/`HarvestGradeErrors`/`IHarvestGradeRepository` hiện hành. §1–§9 giữ nguyên.

### 10.1. Phạm vi

- Mở Application (command, query, validator, handler, DTO) và API cho `HarvestGrade`: xem danh sách, xem một hạng, tạo, sửa, cho
  về hưu (Retire), xoá hạng chưa dùng. Không đổi schema, không migration, không package.
- Ngoài phạm vi: UC-079…082; kích hoạt lại hạng đã Retired (§6.1 cấm); sửa hàng loạt kiểu batch; giao diện FE.

### 10.2. Quyền

- JWT + role `OrchardOwner`. Chưa đăng nhập → 401; role khác (kể cả `CooperativeRepresentative`) → 403 (GBR-102, §2).
- Vườn trong route phải có `OwnerId == currentUser.Id`; không tồn tại hoặc của chủ khác → **404 `MemberOrchard.NotFound`**, cùng
  shape, không lộ tồn tại. Actor chỉ từ `ICurrentUser`; request không mang định danh người dùng.
- Hạng trong route phải có `MemberOrchardId == orchardId` **và** `VarietyId == varietyId`; không thoả hoặc không tồn tại →
  **404 `HarvestGrade.NotFound`** (cùng shape).

### 10.3. Hợp đồng endpoint

Gốc: `/api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades` — controller `HarvestGradesController`.

| Thao tác | Method + route | operationId | Thành công |
| --- | --- | --- | --- |
| Danh sách | `GET` `?status=Active\|Retired` (tuỳ chọn) | `HarvestGrades_GetList` | 200 `HarvestGradeDto[]` |
| Một hạng | `GET /{gradeId}` | `HarvestGrades_GetById` | 200 `HarvestGradeDto` |
| Tạo | `POST` body `{ gradeName, gradeOrder, description? }` | `HarvestGrades_Create` | 201 + `Location` + `{ id }` |
| Sửa | `PUT /{gradeId}` body `{ gradeName, gradeOrder, description?, rowVersion }` | `HarvestGrades_Update` | 200, body rỗng |
| Về hưu | `POST /{gradeId}/retire` body `{ rowVersion }` | `HarvestGrades_Retire` | 200, body rỗng |
| Xoá | `DELETE /{gradeId}?rowVersion=` | `HarvestGrades_Delete` | 200, body rỗng |

- `HarvestGradeDto { id, varietyId, gradeName, gradeOrder, description, status, isUsed, rowVersion }`. `status` là enum công khai
  `HarvestGradeStatus` (`Active`, `Retired`, chuỗi). `isUsed` = hạng đã được tham chiếu bởi `HarvestGradeQuantities`,
  `RevenueTransactions` hoặc `SeasonProductionSummaryGrades` (cùng định nghĩa `IsUsedAsync`), để FE chọn nút Xoá hay Về hưu.
- Danh sách không phân trang; giới hạn bởi trần 50 hạng mỗi vườn + giống (§10.4). Sắp `gradeOrder` tăng, rồi `gradeName`, rồi `id`.

### 10.4. Quy tắc nghiệp vụ

1. **Giống:** phải có trong danh mục dùng chung (SRS 1.78 precondition, UC-013), không yêu cầu vườn đang trồng giống đó; không có →
   404 `Variety.NotFound`. **Tạo** hạng mới cần giống `Active`; giống `Inactive` → 409 `Variety.Inactive` (GBR-13: mục ngừng dùng không
   được chọn cho bản ghi mới). Xem, sửa, về hưu, xoá vẫn được với giống `Inactive`.
2. **Trường:** `gradeName` bắt buộc, trim, ≤ 50 ký tự; `gradeOrder` bắt buộc, số nguyên 1…1000 (trùng thứ tự được phép);
   `description` tuỳ chọn, trim, ≤ 500 ký tự, rỗng → `null`.
3. **Tên duy nhất** trong cùng vườn + giống, **tính cả hạng đã Retired** (`UQ_HarvestGrades_Orchard_Variety_Name`), so sánh theo
   collation của cột (không phân biệt hoa thường) → 409 `HarvestGrade.DuplicateName`. Handler kiểm trước; hai request đồng thời do
   unique index chặn, UoW đổi thành cùng mã.
4. **Trần số hạng:** tối đa 50 hạng (mọi trạng thái) cho một vườn + giống; tạo hạng thứ 51 → 409 `HarvestGrade.LimitExceeded` (mã mới).
5. **Sửa:** đổi tên, thứ tự, mô tả; áp dụng cho hạng `Active` lẫn `Retired`; không đổi trạng thái. Bản ghi thu hoạch cũ hiển thị tên
   mới; giá trị cũ giữ ở `ChangeHistory` (GBR-13); bản công bố HTX đã chụp tên riêng (§5.6) nên không đổi.
6. **Về hưu:** `Active → Retired` (UC-078 AF3.1). Hạng đã `Retired` → 409 `HarvestGrade.AlreadyRetired` (mã mới; `Retire()` của Domain
   trả lỗi thay vì thành công im lặng). Không có thao tác kích hoạt lại (§6.1).
7. **Xoá vật lý:** chỉ khi hạng chưa được dùng (§3, `IsUsedAsync`); đã dùng → 409 `HarvestGrade.CannotDeleteReferenced` (MSG-63, gợi
   ý về hưu). Hạng bị tham chiếu xen giữa lúc kiểm và lúc lưu: lỗi FK 547 của đúng 3 khoá ngoại tới `HarvestGrades` khi xoá
   `HarvestGrade` được UoW đổi thành cùng mã. Áp dụng cho cả `Active` lẫn `Retired`.
8. **Đồng thời:** sửa, về hưu, xoá bắt buộc `rowVersion` (base64) lấy từ `HarvestGradeDto`; lệch → 409 `Common.ConcurrencyConflict`.
9. **Thứ tự kiểm trong handler ghi:** validator (400) → vườn của chủ (404) → giống (404 / 409 khi tạo) → hạng thuộc vườn + giống (404)
   → quy tắc nghiệp vụ (409) → Domain → audit → UoW lưu.
10. **Audit (ADR-021, ADR-022):** mỗi thao tác ghi thêm một `ChangeHistory` cùng transaction: `EntityType = "HarvestGrade"`,
    `Action` = `Create` / `Update` / `StatusChange` / `Delete`, `OldValues`/`NewValues` JSON gồm `GradeName`, `GradeOrder`,
    `Description`, `Status` (Create: old = null; Delete: new = null), `ChangedBy = currentUser.Id`, `ActorType = User`,
    `ChangedAt = TimeProvider.GetUtcNow()`, IP qua `IClientIpProvider` ở cột riêng. Lưu thất bại → không còn hạng lẫn audit.

### 10.5. Mã lỗi

- **Domain mới** (`HarvestGradeErrors`, 2 đoạn, có `[ErrorMetadata]`): `HarvestGrade.AlreadyRetired` (409),
  `HarvestGrade.LimitExceeded` (409).
- **Domain dùng lại:** `MemberOrchard.NotFound`, `Variety.NotFound`, `Variety.Inactive`, `HarvestGrade.NotFound`,
  `HarvestGrade.DuplicateName`, `HarvestGrade.CannotDeleteReferenced`, `Common.ConcurrencyConflict`. Các mã Validation sẵn có của
  `HarvestGrade.Create/Update` (`GradeNameRequired`…) giữ làm hàng rào Domain, validator chặn trước.
- **Validation mới** (`HarvestGradeValidationCodes`, 3 đoạn): `HarvestGrade.OrchardId.Required`, `HarvestGrade.VarietyId.Required`,
  `HarvestGrade.Id.Required`, `HarvestGrade.GradeName.Required`, `HarvestGrade.GradeName.TooLong`, `HarvestGrade.GradeOrder.Required`,
  `HarvestGrade.GradeOrder.OutOfRange`, `HarvestGrade.Description.TooLong`, `HarvestGrade.RowVersion.Required`,
  `HarvestGrade.RowVersion.InvalidFormat`, `HarvestGrade.Status.InvalidValue`.

### 10.6. Tiêu chí nghiệm thu bổ sung

- Unit Domain: `Retire` lần hai trả `AlreadyRetired`, trạng thái không đổi.
- Unit Application: mỗi mã validation ≥ 1 test lỗi + biên hợp lệ; mỗi nhánh `Result.Failure` của 4 handler ghi và 2 handler đọc có test.
- Integration (SQL Server thật, nhiều request riêng): tạo → danh sách/chi tiết đúng; sửa; về hưu rồi về hưu lần hai 409; xoá hạng chưa
  dùng; xoá hạng đã dùng 409 và còn nguyên; trùng tên (kể cả với hạng Retired, khác hoa thường) 409; trần 50; giống không có 404 /
  Inactive 409 khi tạo; vườn chủ khác 404; hạng thuộc giống/vườn khác 404; 401/403; `rowVersion` cũ 409; audit đủ trường, giờ server,
  actor JWT, IP; lỗi trước commit không để lại hạng lẫn audit; FK race khi xoá → 409 `CannotDeleteReferenced`.

### 10.7. Lệch SDS (Report-4 Figure 4.101/4.102) — SDS sẽ cập nhật theo code

- SDS: `GET /api/harvestgrades?varietyId` + batch `PUT /api/harvestgrades` (`SaveHarvestGradesCommand` gồm danh sách hạng và
  `removedGradeIds`) + `POST /api/harvestgrades/{id}/retire`. Code: route theo vườn + giống, mỗi thao tác một endpoint, có thêm GET
  chi tiết và DELETE riêng.
- SDS gọi lỗi đã dùng là `HarvestGradeErrors.InUse`; code dùng mã có sẵn `HarvestGrade.CannotDeleteReferenced`.
- SDS kiểm "trùng tên" ở validator (400); code trả 409 `HarvestGrade.DuplicateName` từ handler + unique index (`.rules/cqrs.md`).
- SDS không có kiểm vườn của chủ, `rowVersion`, audit, trần 50, chặn về hưu lần hai.
- Ghi chú tài liệu: §5.6 ghi tên FK `FK_SeasonProductionSummaryGrades_Grades_GradeId`, migration thực tế là
  `FK_SeasonProductionSummaryGrades_HarvestGrades_HarvestGradeId`; code UoW dùng tên thực tế.

---

## 11. Bổ sung tầng Application/API — UC-079 Record Harvest (v1.2.0)

> **Trạng thái:** APPROVED — người dùng duyệt 2026-11-25 17:08 +07:00 (phản hồi "chốt" cho plan và §11). Claude soạn 2026-11-25 theo quyết định FE-06 D1/D4/D6/D8/D9/D12 người dùng chốt 2026-11-24 và các
> D-decision của plan `.sdd/plans/2026-11-25-uc079-record-harvest.md`.
> Nguồn: SRS 1.79, màn hình 8.1.2 (Record Harvest / Correct Harvest Record), GBR-13, GBR-80, GBR-105, GBR-106, GBR-107, GBR-110,
> GBR-113, MSG-64; thực thể Harvest Record / Harvest Grade Quantity; code `HarvestRecord`/`HarvestRecordErrors`/`HarvestMassUnit`/
> `IHarvestRecordRepository` hiện hành. §1–§10 giữ nguyên.

### 11.1. Phạm vi

- Mở Application (command, query, validator, handler, DTO) và API cho `HarvestRecord`: xem danh sách thu hoạch của một mùa vụ, xem
  một lần thu hoạch, ghi thu hoạch, hiệu chỉnh (correction). Không đổi schema, không migration, không package.
- Ngoài phạm vi: xoá lần thu hoạch (GBR-80: không xoá lịch sử; sai thì hiệu chỉnh); đổi ngày thu hoạch khi hiệu chỉnh (§11.4.6);
  màn hình xem lịch sử hiệu chỉnh (dữ liệu vẫn lưu ở `ChangeHistory`, đọc ở tính năng lịch sử riêng); seed đơn vị KG/TA/TAN (chỉ dữ
  liệu dev, FE-06 D8); UC-080…082; giao diện FE.

### 11.2. Quyền

- JWT + role `OrchardOwner`. Chưa đăng nhập → 401; role khác (kể cả `CooperativeRepresentative`) → 403 (GBR-102, §2, §3 "Unwanted").
- Mùa vụ trong route phải thuộc chủ đang đăng nhập qua `CropSeason → Zone → MemberOrchard.OwnerId == currentUser.Id` (§1.6). Không
  tồn tại hoặc của chủ khác → **404 `CropSeason.NotFound`**, cùng shape, không lộ tồn tại. Actor chỉ từ `ICurrentUser`.
- Lần thu hoạch trong route phải có `CropSeasonId == cropSeasonId`; không thoả hoặc không tồn tại → **404 `HarvestRecord.NotFound`**.
- Hạng trong body: không tồn tại hoặc thuộc vườn khác vườn của mùa vụ → **404 `HarvestGrade.NotFound`** (không lộ hạng của vườn khác;
  `HarvestRecord.GradeCrossOrchardNotAllowed` của Domain vẫn giữ làm hàng rào).

### 11.3. Hợp đồng endpoint

Gốc: `/api/crop-seasons/{cropSeasonId}/harvests` — controller `HarvestRecordsController`.

| Thao tác | Method + route | operationId | Thành công |
| --- | --- | --- | --- |
| Danh sách | `GET` `?pageNumber=&pageSize=` | `HarvestRecords_GetList` | 200 `PaginatedList<HarvestRecordDto>` |
| Một lần thu hoạch | `GET /{harvestRecordId}` | `HarvestRecords_GetById` | 200 `HarvestRecordDto` |
| Ghi thu hoạch | `POST` body `{ harvestDate, measurementUnitId, enteredQuantity, estimatedDiscardedQuantityKg?, gradeQuantities?: [{ harvestGradeId, quantityKg }] }` | `HarvestRecords_Create` | 201 + `Location` + `{ id }` |
| Hiệu chỉnh | `PUT /{harvestRecordId}` body `{ measurementUnitId, enteredQuantity, estimatedDiscardedQuantityKg?, gradeQuantities?, correctionReason, rowVersion }` | `HarvestRecords_Correct` | 200, body rỗng |

- Request không có `zoneId`: zone lấy từ mùa vụ (`CropSeason.ZoneId`), Domain vẫn kiểm `ZoneMismatchCropSeason`.
- **Đơn vị số lượng:** `enteredQuantity` theo đơn vị đã chọn (`KG`/`TA`/`TAN`); `estimatedDiscardedQuantityKg` và từng
  `gradeQuantities[].quantityKg` **tính bằng kg** (§3: cân bằng sản lượng so theo kg). `gradeQuantities` thiếu hoặc rỗng hợp lệ (FE-06 D12).
- `HarvestRecordDto { id, cropSeasonId, zoneId, harvestDate, measurementUnitId, measurementUnitCode, measurementUnitName, enteredQuantity,
  totalHarvestedQuantityKg, estimatedDiscardedQuantityKg, gradedQuantityKg, correctionReason, isCorrected, rowVersion,
  gradeQuantities: [{ harvestGradeId, gradeName, gradeOrder, gradeStatus, quantityKg }] }`. `gradedQuantityKg` = tổng các dòng hạng;
  `isCorrected` = đã từng hiệu chỉnh (`correctionReason != null`); `correctionReason` là lý do của lần hiệu chỉnh gần nhất; `gradeStatus`
  là enum công khai `HarvestGradeStatus` (đã có từ §10). Dòng hạng sắp `gradeOrder`, rồi `gradeName`, rồi `harvestGradeId`.
- Danh sách phân trang theo shape chuẩn (`items` + `metadata`), `pageNumber` ≥ 1 (mặc định 1), `pageSize` 1…100 (mặc định 20); sắp
  `harvestDate` giảm dần, rồi `id`.

### 11.4. Quy tắc nghiệp vụ

1. **Mùa vụ:** ghi thu hoạch cần mùa vụ `Active`; `Closed` → **409 `HarvestRecord.SeasonClosed`** (UC-079 AF4.4, đổi kiểu lỗi Domain từ
   Validation sang Conflict theo `.rules/cqrs.md` — quy tắc phụ thuộc trạng thái). Hiệu chỉnh được với mùa vụ `Active` lẫn `Closed`.
2. **Ngày thu hoạch** (FE-06 D9): bắt buộc; ≤ hôm nay theo giờ Việt Nam (`TimeProvider.GetVietnamToday()`) → không thì 400
   `HarvestRecord.HarvestDate.InFuture`; ≥ `CropSeason.StartDate` → không thì 400 **`HarvestRecord.HarvestDateBeforeSeasonStart`** (mã Domain
   mới, kiểm trong `HarvestRecord.Create`). Một mùa vụ có nhiều lần thu hoạch, kể cả cùng ngày (GBR-105).
3. **Đơn vị** (GBR-106, FE-06 D8): `measurementUnitId` phải tồn tại (không thì 404 `Unit.NotFound`) và có `Code` thuộc `KG`/`TA`/`TAN`
   (không thì 400 `HarvestRecord.InvalidMassUnit`). Đơn vị `Inactive` không được chọn cho lần ghi mới, và không được đổi sang khi hiệu chỉnh
   → **409 `HarvestRecord.MeasurementUnitInactive`** (mã Domain mới, GBR-13); giữ nguyên đơn vị cũ đã Inactive khi hiệu chỉnh thì được.
4. **Số lượng:** miền số, scale ≤ 4, quy đổi, chống tràn, cân bằng `Σ hạng + bỏ đi ≤ tổng (kg)` theo §3 — Domain là nguồn duy nhất, trả các
   mã `HarvestRecord.*` đã có (400). Validator chỉ kiểm bắt buộc. `quantityKg` của mỗi dòng hạng bắt buộc; một hạng không lặp trong cùng
   request (400 `HarvestRecord.GradeQuantitiesHarvestGradeId.Duplicate`); tối đa 50 dòng (bằng trần hạng §10.4) → 400
   `HarvestRecord.GradeQuantities.TooMany`. Trái bị HTX từ chối vẫn tính vào tổng (GBR-110); bỏ đi/hao hụt chỉ là ước tính tuỳ chọn (GBR-113).
5. **Hạng** (GBR-107, §3, F2): mỗi hạng phải thuộc vườn của mùa vụ (§11.2) và đúng giống của mùa vụ (400 `HarvestRecord.GradeVarietyMismatch`).
   Ghi mới: hạng phải `Active` (400 `HarvestRecord.RetiredGradeNotAllowedForNewSelection`). Hiệu chỉnh: hạng đã có trên bản ghi được giữ/đổi số
   lượng dù đã `Retired`; hạng thêm mới phải `Active`. Bỏ một dòng hạng khi hiệu chỉnh = xoá dòng đó.
6. **Hiệu chỉnh** (UC-079 AF1.1, GBR-80, FE-06 D6): luôn bắt buộc `correctionReason` (trim, 1…500 ký tự) kể cả khi mùa vụ còn `Active`
   (400 `HarvestRecord.CorrectionReason.Required` / `.TooLong`; MSG-64). Được sửa đơn vị, `enteredQuantity`, bỏ đi, các dòng hạng; **không**
   sửa ngày thu hoạch (SRS: "corrected quantities and the reason"; `HarvestRecord.Correct` không nhận ngày). Ghi sai ngày → hiệu chỉnh
   không xử lý; ngoài phạm vi UC này.
7. **Đồng thời:** hiệu chỉnh bắt buộc `rowVersion` (base64) lấy từ `HarvestRecordDto`; lệch → 409 `Common.ConcurrencyConflict`. Lần hiệu
   chỉnh chỉ đổi dòng hạng vẫn cập nhật bản ghi gốc để `rowversion` được kiểm.
8. **Thứ tự kiểm trong handler ghi:** validator (400) → mùa vụ của chủ (404) → [hiệu chỉnh: bản ghi thuộc mùa vụ (404) → `rowVersion` (409)]
   → [ghi mới: mùa vụ `Active` (409)] → đơn vị (404 / 409) → hạng thuộc vườn (404) → Domain (400 / 409) → audit → UoW lưu.
9. **Audit (ADR-021, ADR-022):** mỗi lần ghi thêm một `ChangeHistory` cùng transaction: `EntityType = "HarvestRecord"`; ghi mới
   `Action = Create`, `OldValues = null`; hiệu chỉnh `Action = Update`, `Reason = correctionReason`. `OldValues`/`NewValues` JSON gồm
   `HarvestDate`, `MeasurementUnitId`, `EnteredQuantity`, `TotalHarvestedQuantity`, `EstimatedDiscardedQuantity`, `GradeQuantities`
   (`[{ HarvestGradeId, Quantity }]`, sắp theo `HarvestGradeId`); `ChangedBy = currentUser.Id`, `ActorType = User`,
   `ChangedAt = TimeProvider.GetUtcNow()`, IP qua `IClientIpProvider` ở cột riêng. Lưu thất bại → không còn bản ghi/thay đổi lẫn audit (§3, §4).
10. Bản công bố HTX đã chụp (§5.5–5.6) không đổi khi hiệu chỉnh sau công bố (§1.5).

### 11.5. Mã lỗi

- **Domain mới** (`HarvestRecordErrors`, 2 đoạn, có `[ErrorMetadata]`): `HarvestRecord.HarvestDateBeforeSeasonStart` (400),
  `HarvestRecord.MeasurementUnitInactive` (409).
- **Domain đổi kiểu:** `HarvestRecord.SeasonClosed` từ `Validation` (400) sang `Conflict` (409); mã giữ nguyên, chưa từng ra API.
- **Domain dùng lại:** `CropSeason.NotFound`, `HarvestRecord.NotFound`, `Unit.NotFound`, `HarvestGrade.NotFound`, `Common.ConcurrencyConflict`,
  `HarvestRecord.InvalidMassUnit`, `EnteredQuantityMustBePositive`, `EnteredQuantityScaleExceeded`, `EnteredQuantityExceedsAllowedRange`,
  `NormalizedQuantityOverflow`, `GradeQuantityMustBePositive`, `GradeQuantityScaleExceeded`, `GradeQuantityExceedsAllowedRange`,
  `DiscardedQuantityMustBeNonNegative`, `DiscardedQuantityScaleExceeded`, `DiscardedQuantityExceedsAllowedRange`, `AccumulationOverflow`,
  `ExceedsTotalHarvested`, `GradeVarietyMismatch`, `RetiredGradeNotAllowedForNewSelection`, `CorrectionReasonRequired`,
  `CorrectionReasonExceedsLength` (hai mã sau là hàng rào Domain, validator chặn trước).
- **Validation mới** (`HarvestRecordValidationCodes`, 3 đoạn): `HarvestRecord.CropSeasonId.Required`, `HarvestRecord.Id.Required`,
  `HarvestRecord.HarvestDate.Required`, `HarvestRecord.HarvestDate.InFuture`, `HarvestRecord.MeasurementUnitId.Required`,
  `HarvestRecord.EnteredQuantity.Required`, `HarvestRecord.GradeQuantities.TooMany`, `HarvestRecord.GradeQuantitiesHarvestGradeId.Required`,
  `HarvestRecord.GradeQuantitiesHarvestGradeId.Duplicate`, `HarvestRecord.GradeQuantitiesQuantityKg.Required`,
  `HarvestRecord.CorrectionReason.Required`, `HarvestRecord.CorrectionReason.TooLong`, `HarvestRecord.RowVersion.Required`,
  `HarvestRecord.RowVersion.InvalidFormat`. Phân trang dùng `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange` sẵn có.

### 11.6. Tiêu chí nghiệm thu bổ sung

- Unit Domain: ngày trước `StartDate` → `HarvestDateBeforeSeasonStart`, không tạo bản ghi; ngày bằng `StartDate` hợp lệ; `SeasonClosed` có
  kiểu Conflict.
- Unit Application: mỗi mã validation ≥ 1 test lỗi + biên hợp lệ (ngày hôm nay VN hợp lệ, ngày mai lỗi; 50/51 dòng; lý do 500/501 ký tự);
  mỗi nhánh `Result.Failure` của 2 handler ghi và 2 handler đọc có test.
- Integration (SQL Server thật, nhiều request riêng): ghi KG/TA/TAN → `totalHarvestedQuantityKg` đúng, danh sách/chi tiết đúng; nhiều lần
  thu hoạch cùng mùa vụ; không dòng hạng hợp lệ; vượt cân bằng 400 và DB không đổi; mùa vụ Closed: ghi mới 409, hiệu chỉnh có lý do 200;
  hiệu chỉnh thiếu lý do 400; hiệu chỉnh giữ hạng Retired đã có 200, thêm hạng Retired 400; đổi đơn vị; xoá một dòng hạng; ngày tương lai /
  trước `StartDate` 400; đơn vị không phải khối lượng 400, Inactive 409; mùa vụ chủ khác 404; bản ghi thuộc mùa vụ khác 404; hạng vườn khác
  404; 401/403; `rowVersion` cũ 409 (kể cả lần hiệu chỉnh chỉ đổi dòng hạng); audit Create/Update đủ trường, lý do, giờ server, actor JWT, IP;
  lỗi trước commit không để lại bản ghi/thay đổi lẫn audit.

### 11.7. Lệch SDS (Report-4 Figure 4.103/4.104) — SDS sẽ cập nhật theo code

- SDS: `POST /api/harvests` (body có `seasonId`, `zoneId`) và `PUT /api/harvests/{id}`. Code: route theo mùa vụ
  `/api/crop-seasons/{cropSeasonId}/harvests`, không nhận `zoneId`, có thêm GET danh sách và chi tiết (FE-06 D4, D12).
- SDS kiểm "cân bằng sản lượng" ở validator (400 `ValidationError`); code để Domain trả mã `HarvestRecord.ExceedsTotalHarvested` (400).
- SDS lấy mùa vụ bằng `CropSeasonRepository.GetByIdAsync` không kiểm chủ; code kiểm chủ (404), kiểm đơn vị, hạng thuộc vườn, ngày, `rowVersion`
  và ghi audit cả lần ghi mới. Hiệu chỉnh SDS chỉ nhận "total, gradeQuantities, discarded, reason"; code nhận thêm đơn vị.
- SDS trả 409 cho mùa vụ Closed — khớp code sau khi đổi kiểu `SeasonClosed` (§11.5).

---

## 12. Bổ sung tầng Application/API — UC-082 View Season Production Results (v1.3.0)

> **Trạng thái:** APPROVED — người dùng duyệt 2026-11-27 09:06 +07:00 (phản hồi "chốt" cho plan và §12). Claude soạn 2026-11-27 theo quyết định FE-06 D1/D4/D11 người dùng chốt 2026-11-24, yêu cầu task UC-082
> (2026-11-27: làm UC-082 trước UC-080/081) và các D-decision của plan `.sdd/plans/2026-11-27-uc082-season-production-results.md`.
> Nguồn: SRS 1.82, màn hình 8.1.3 (View Season Production Results, Tool Purchase Spending, Provisional Results Notice), GBR-02, GBR-04,
> GBR-99, GBR-102, GBR-103, GBR-110, GBR-114; code UC-085 `CropSeasonComparisonQueries`, UC-076 `OperationalCostSummaryQueries`
> (chi mua công cụ theo kỳ), UC-087 `SeasonProductionSummaryQueries`. §1–§11 giữ nguyên.

### 12.1. Phạm vi

- Mở Application (query, validator, handler, DTO, query service) và API **chỉ đọc** cho kết quả sản xuất của một mùa vụ: sản lượng
  tổng, sản lượng theo hạng, doanh thu đã ghi, chi phí vận hành ước tính, Estimated Margin, chi mua công cụ hiển thị riêng, cờ tạm tính.
  Không ghi dữ liệu, không audit, không đổi schema, không migration, không package, không mã lỗi mới.
- Tách phép tính tài chính mùa vụ của UC-085 thành một bộ tính dùng chung ở Infrastructure; UC-085 và UC-082 cùng gọi. Hành vi và hợp
  đồng UC-085 không đổi. UC-081 (bản tóm tắt khi đóng mùa vụ, FE-06 D11) sẽ gọi lại query service của mục này.
- Ngoài phạm vi: ghi doanh thu (UC-080), đóng mùa vụ (UC-081), doanh thu theo hạng, chi tiết từng giao dịch/chi phí (đã có ở UC-076,
  UC-077 và các danh sách riêng), bản công bố HTX (UC-087, không đổi), gộp các bản tính tài chính của FE07 (việc sau), giao diện FE.

### 12.2. Quyền

- JWT + role `OrchardOwner`. Chưa đăng nhập → 401; role khác (kể cả `CooperativeRepresentative`) → 403 (GBR-02, GBR-102, §2).
- Mùa vụ trong route phải thuộc chủ đang đăng nhập qua `CropSeason → Zone → MemberOrchard.OwnerId == currentUser.Id` (§1.6). Không
  tồn tại hoặc của chủ khác → **404 `CropSeason.NotFound`**, cùng shape, không lộ tồn tại (GBR-04). Actor chỉ từ `ICurrentUser`.
- Số liệu tài chính là riêng của vườn (§1.5, §4): endpoint này không bao giờ mở cho HTX; bản công bố HTX vẫn chỉ có sản lượng (UC-087).

### 12.3. Hợp đồng endpoint

`GET /api/crop-seasons/{cropSeasonId}/results` — controller `CropSeasonResultsController`, operationId `CropSeasonResults_Get`,
200 `CropSeasonProductionResultsDto`. Lỗi: 400 (`cropSeasonId` rỗng), 401, 403, 404.

```
CropSeasonProductionResultsDto {
  cropSeasonId, seasonName, zoneId, zoneName, varietyId, varietyName,
  status (CropSeasonStatus), startDate, endDate (null khi chưa đóng),
  asOfDate,            // ngày (giờ VN) dùng làm mốc cuối kỳ khi mùa vụ chưa đóng
  isProvisional,       // status != Closed (SRS 1.82 AF 2.1)
  hasHarvest,          // harvestRecordCount > 0 (SRS 1.82 AF 2)
  yield: {
    harvestRecordCount, totalYieldKg, gradedQuantityKg, estimatedDiscardedQuantityKg, ungradedQuantityKg,
    grades: [{ harvestGradeId, gradeName, gradeOrder, gradeStatus (HarvestGradeStatus), quantityKg, percentageOfTotalYield }]
  },
  financials: {
    recordedRevenue, revenueTransactionCount,
    verifiedConsumableCost, hasUnknownConsumableCost,
    recordedLaborCost, unrecordedLaborTaskCount, hasUnrecordedLaborCost,
    directExpenses, hasInconsistentCostAttribution,
    estimatedOperationalCost (null khi chưa biết đủ), estimatedMargin (null khi chưa biết đủ)
  },
  toolPurchaseSpending: { periodFrom, periodTo, purchaseCount, amount (null khi có lần mua chưa có tiền), hasUnknownAmount }
}
```

### 12.4. Quy tắc nghiệp vụ

1. **Sản lượng** (GBR-110, §3): `totalYieldKg = Σ HarvestRecords.TotalHarvestedQuantity` của mùa vụ (gồm trái bị HTX từ chối, gồm phần ước
   tính bỏ đi). `gradedQuantityKg = Σ HarvestGradeQuantities.Quantity`; `estimatedDiscardedQuantityKg = Σ EstimatedDiscardedQuantity` (null tính 0);
   `ungradedQuantityKg = totalYieldKg − gradedQuantityKg − estimatedDiscardedQuantityKg` (≥ 0 nhờ bất biến cân bằng §3). Khối lượng giữ 4 chữ số
   thập phân, không làm tròn thêm (ADR-019).
2. **Theo hạng:** mỗi hạng có ít nhất một dòng sản lượng trong mùa vụ là một phần tử, gồm cả hạng đã `Retired` (kèm `gradeStatus` để FE ghi
   chú); hạng không có sản lượng không xuất hiện. Tên/thứ tự hiện tại của hạng (§10.4.5). `percentageOfTotalYield = round(quantityKg /
   totalYieldKg × 100, 2)` (như UC-085), 0 khi tổng bằng 0. Sắp `gradeOrder`, rồi `gradeName`, rồi `harvestGradeId`.
3. **Chưa có thu hoạch** (SRS 1.82 AF 2): vẫn 200, `hasHarvest = false`, sản lượng = 0, `grades` rỗng; tài chính và chi mua công cụ vẫn tính.
4. **Tài chính — đúng cách tính của UC-085** (GBR-103, GBR-114), cùng một bộ tính dùng chung:
   - `recordedRevenue = Σ RevenueTransactions.Amount` của mùa vụ;
   - vật tư: các `TaskResources` có `ActualQuantityUsed > 0` của công việc thuộc mùa vụ ở trạng thái `Verified`; dòng có `CostBasisAtPosting`
     → cộng `ActualQuantityUsed × CostBasisAtPosting`; có dòng thiếu `CostBasisAtPosting` → `hasUnknownConsumableCost = true`;
   - nhân công: công việc thuộc mùa vụ ở trạng thái `Completed` hoặc `Verified`; cộng `TotalLaborCost` đã ghi; đếm việc chưa ghi →
     `unrecordedLaborTaskCount`, `hasUnrecordedLaborCost` (chỉ là cảnh báo, không làm chi phí thành null — như UC-085);
   - chi trực tiếp: chi phí của vườn có `RelatedCropSeasonId` hoặc công việc liên kết thuộc mùa vụ; chi phí có hai liên kết mùa vụ mâu thuẫn bị
     loại khỏi tổng và bật `hasInconsistentCostAttribution` nếu một trong hai là mùa vụ này; chi phí chỉ gắn Zone không tính (như UC-085);
   - `estimatedOperationalCost = null` khi `hasUnknownConsumableCost` hoặc `hasInconsistentCostAttribution`; ngược lại = vật tư + nhân công + chi
     trực tiếp. `estimatedMargin = recordedRevenue − estimatedOperationalCost`, null khi chi phí null. Margin là chỉ số ước tính vận hành, **không**
     phải lợi nhuận kế toán (§1.4, GBR-114).
5. **Làm tròn tiền** (ADR-019, `decimal(18,2)`): `verifiedConsumableCost = round(Σ vật tư, 2, ToEven)` — chỉ khoản này có thể dài hơn 2 chữ số;
   `estimatedOperationalCost` cộng từ các khoản đã hiển thị, `estimatedMargin = recordedRevenue − estimatedOperationalCost`, nên các số trên
   màn hình luôn cộng khớp. Bộ tính dùng chung trả số chưa làm tròn; UC-085 giữ nguyên số chưa làm tròn của mình.
6. **Chi mua công cụ** (GBR-99, GBR-103, FE-06 D11): hiển thị riêng, **không** cộng vào chi phí vận hành hay margin. Phạm vi: phiếu
   `InventoryMovement` loại `ToolPurchase` của vật tư thuộc vườn của mùa vụ (công cụ dùng chung giữa các khu và mùa vụ), `MovementDate` trong
   `[periodFrom 00:00, periodTo + 1 ngày 00:00)` giờ Việt Nam. `periodFrom = startDate`; `periodTo = endDate` khi đã đóng, ngược lại
   `asOfDate` (hôm nay giờ VN). `periodTo < periodFrom` (mùa vụ bắt đầu sau hôm nay) → không có phiếu, `amount = 0`. Có phiếu chưa có tiền →
   `amount = null`, `hasUnknownAmount = true` (như UC-076).
7. **Tạm tính** (SRS 1.82 AF 2.1): `isProvisional = status != Closed`. Số liệu luôn là số hiện tại tại lúc xem; hiệu chỉnh sau khi đóng (§11) làm
   số thay đổi. Bản công bố HTX (UC-087) là snapshot riêng, không ảnh hưởng và không bị ảnh hưởng.
8. **Thứ tự kiểm trong handler:** validator (400) → mùa vụ của chủ (404) → đọc kết quả (null → 404). Không ghi, không qua UoW.

### 12.5. Mã lỗi

- Không có mã mới. **Validation dùng lại:** `CropSeason.Id.Required` (`CropSeasonValidationCodes.IdRequired`). **Domain dùng lại:**
  `CropSeason.NotFound`.

### 12.6. Tiêu chí nghiệm thu bổ sung

- Unit Application: validator (`Guid.Empty` lỗi, id hợp lệ qua); handler: mùa vụ không có / của chủ khác → 404 và không đọc kết quả; kết quả null
  → 404; thành công truyền `asOfDate` = hôm nay giờ VN (mốc 17:00 UTC sang ngày mới).
- Integration (SQL Server thật): mùa vụ Active chưa thu hoạch → 200, `hasHarvest = false`, `isProvisional = true`; mùa vụ có thu hoạch KG/TA,
  hai hạng (một hạng Retired), phần bỏ đi và phần chưa phân hạng → sản lượng, phần trăm, thứ tự đúng; doanh thu, vật tư (giá vốn tạo số lẻ quá 2
  chữ số → làm tròn), nhân công, chi trực tiếp, chi phí, margin đúng; chi mua công cụ trong kỳ được tính, ngoài kỳ không, và không làm đổi chi phí;
  mùa vụ Closed → `isProvisional = false`, kỳ công cụ dừng ở `endDate`; vật tư thiếu giá vốn / chi phí gắn mâu thuẫn → chi phí và margin null kèm cờ;
  phiếu công cụ chưa có tiền → `amount = null`; **so khớp với UC-085** trên cùng mùa vụ (sản lượng, theo hạng, doanh thu, vật tư sau làm tròn, nhân
  công, chi trực tiếp, chi phí, margin theo quy tắc 12.4.5); 401, 403 (HTX), 404 (mùa vụ chủ khác, không tồn tại), 400 (`Guid.Empty`); gọi
  endpoint không thêm bản ghi nào (ví dụ `ChangeHistories` giữ nguyên số dòng).
- Hồi quy UC-085: mọi test `CropSeasonComparison` hiện có vẫn xanh sau khi tách bộ tính.

### 12.7. Lệch SDS (Report-4 Figure 4.107) — SDS sẽ cập nhật theo code

- SDS: `GET /api/cropseasons/{id}/results` trên `CropSeasonsController`, `GetSeasonResultsQuery`. Code: route `/api/crop-seasons/{cropSeasonId}/results`
  (FE-06 D4) trên controller riêng `CropSeasonResultsController`, query `GetCropSeasonResultsQuery`.
- SDS đọc qua `CropSeasonRepository.GetSeasonResultsAsync` và `OperationalExpenseRepository.GetCostSummaryAsync/GetToolPurchaseSpendingAsync` (đường
  ghi); code đọc qua query service `ICropSeasonResultQueries` (ADR-001b), chi phí dùng bộ tính UC-085, chi mua công cụ theo cách của UC-076.
- SDS tính margin trong handler (`computeEstimatedMargin`); code tính ở bộ tính dùng chung để UC-082, UC-085 và UC-081 không lệch số.
- SDS không vẽ kiểm chủ mùa vụ; code kiểm (404).

---

## Trước khi chuyển sang APPROVED

- [x] Đã chạy AI review đối chiếu SPEC với các quy chuẩn kiến trúc và business rules (qua review BE-domain-batch6-spec-draft-review-2026-10-26, BE-domain-batch6-spec-fixes-review-2026-10-26, BE-domain-batch6-spec-acceptance-2026-10-26).
- [x] Mọi issue AI tìm ra đã được xử lý hoặc ghi vào Out of Scope (các điểm F1, F2, F3, F4, F4-b đã xử lý triệt để).
- [x] Không còn từ mơ hồ: "nhanh", "hợp lý", "thân thiện", "phù hợp".
- [x] Không còn Câu hỏi chưa giải quyết (toàn bộ câu hỏi kỹ thuật và phân biệt Retired đã làm rõ).
- [x] Có người review ngoài tác giả (Navigator review & phê duyệt chính thức tại Nghiệm thu nội dung SPEC Đợt6 ngày 2026-10-26 19:11:28 +07:00).
- [ ] Đổi Status $\rightarrow$ APPROVED, tăng version lên 1.0.0, commit. *(Lưu ý: Đã đổi Status sang APPROVED và nâng version 1.0.0 theo Duyệt Navigator 2026-10-26 19:11:28 +07:00; mục này để trống không đánh dấu [x] do thao tác git commit chưa được thực hiện vì Git bị cấm theo chính sách).*
