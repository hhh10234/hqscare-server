# SPEC — Kho Vật Tư & Quản Lý Chi Phí Vận Hành (Inventory & Operational Expenses - feat-inventory-costing)

> Version: 1.13.0 (APPROVED) | Owner: Backend Team | Ngày: 2026-12-03 (§22 — quy cách đóng gói có cấu trúc, cỡ bao khi nhập kho, khoá hệ số, chặn trùng tên, FE-05)
> Status: APPROVED — Đặc tả kỹ thuật chính thức cho phân hệ Kho vật tư và Chi phí vận hành trực tiếp (Đợt 3 / Batch 3) đã được Navigator và Người dùng phê duyệt nghiệm thu (`BE-domain-batch3-decision-sync-acceptance-2026-10-23.md`).

## Lịch sử sửa đổi

| Phiên bản | Ngày | Người sửa / Vai trò | Căn cứ duyệt & Nội dung thay đổi |
| --- | --- | --- | --- |
| 1.0.0 | 2026-10-23 | Backend Team | Navigator và Người dùng phê duyệt nghiệm thu (`BE-domain-batch3-decision-sync-acceptance-2026-10-23.md`): Domain & Persistence Đợt 3 cho `InventoryItem`, `InventoryMovement`, `OperationalExpense`; quyết định Q4, Q5. |
| 1.1.0 | 2026-11-06 | Người phụ trách UC-068 (duong0701) | Người phụ trách duyệt plan `2026-11-06-uc068-orchard-inventory-items` và quyết định thiết kế ngày 2026-11-06: triển khai UC-068 Manage Orchard Inventory Items ở tầng Application/API. Bổ sung **Mục 10**; cập nhật ghi chú đầu Mục 8. Không sửa Domain/Persistence đã duyệt ngoài 2 method `InventoryItem` (§10.2), không migration, không thêm NuGet. |
| 1.2.0 | 2026-11-09 | Codex (plan/đặc tả/review), Gemini (code/test) | Người dùng duyệt D1–D6 của plan `2026-11-08-uc069-material-stock-receipt` ngày 2026-11-08 và yêu cầu cập nhật SPEC sau khi hoàn thiện. Bổ sung **Mục 11**, mở API/CQRS UC-069 theo quyết định đã duyệt; không đổi thuật toán Domain, persistence, package hoặc chức năng khác. Backend đã kiểm chứng, chờ review triển khai; trạng thái APPROVED ghi nhận thiết kế đã được người dùng duyệt, không thay việc nghiệm thu code. |
| 1.3.0 | 2026-11-09 | Codex (soạn SPEC/review), Gemini (triển khai/test) | Người dùng duyệt D1–D6 và dự thảo §12 của plan UC-070 bằng phản hồi "duyệt" ngày 2026-11-09. Bổ sung API mua công cụ và giải thích rounding tổng tiền riêng ToolPurchase, giữ Domain/persistence/contract cũ. Cập nhật trước code; chưa nghiệm thu implementation. |
| 1.4.0 | 2026-11-10 | Claude (soạn SPEC/review), Gemini (triển khai/test) | Người dùng chốt D1–D11 của plan `2026-11-10-uc071-stock-adjustment` bằng phản hồi "bắt đầu" ngày 2026-11-10. Bổ sung **Mục 13**: API kiểm kê điều chỉnh tồn kho vật tư, danh mục lý do theo GBR-95, chặn item `Retired` (phê duyệt tường minh theo ghi chú ranh giới §6.1). Cùng ngày, sau khi test SQL ở G04 phát hiện delta = 0 không đổi `rowVersion`, người dùng chọn từ chối delta = 0 (`InventoryItem.AdjustmentNoChange`) thay cho D3 ban đầu. Không đổi Domain `AdjustStock`, persistence hay contract cũ. Cập nhật trước code; chưa nghiệm thu implementation. |
| 1.5.0 | 2026-11-10 | Claude (soạn SPEC/review), Gemini (triển khai/test) | Người dùng chốt D1–D12 của plan `2026-11-10-uc072-tool-status-update` bằng phản hồi "chốt" ngày 2026-11-10. Bổ sung **Mục 14**: API chuyển trạng thái số lượng công cụ, chỉ giữa 4 pool `Available`/`Damaged`/`Lost`/`Retired` (pool `Reserved` chỉ do CareTask thay đổi), enum công khai riêng `ToolStatusTransitionPool`, chặn item `Retired` (phê duyệt tường minh theo ghi chú ranh giới §6.1). **Đổi hành vi Domain:** thêm chuyển `Lost → Available` (tìm lại được) vào ma trận `UpdateToolStatus` (§6.2). Không đổi persistence, CareTask hay contract cũ. Cập nhật trước code; chưa nghiệm thu implementation. |
| 1.6.0 | 2026-11-10 | Claude (soạn SPEC/review), Gemini (triển khai/test) | Người dùng chốt D1–D10 của plan `2026-11-10-uc073-inventory-status-movement-history` bằng phản hồi "làm đi" ngày 2026-11-10. Bổ sung **Mục 15**: API chỉ đọc xem lịch sử biến động kho của một mặt hàng theo khoảng ngày (giờ Việt Nam), phân trang; tình trạng kho dùng lại hai GET của UC-068 (không đổi contract). Hai enum `MovementType`, `ToolStatus` trở thành enum công khai trên DTO đọc. Không đổi Domain, persistence, lệnh ghi hay contract cũ. Cập nhật trước code; chưa nghiệm thu implementation. |
| 1.7.0 | 2026-11-11 | Claude (soạn SPEC/review), Gemini (triển khai/test) | Người dùng chốt D1–D11 của plan `2026-11-10-uc074-task-labor-cost` bằng phản hồi "chot" ngày 2026-11-11. Bổ sung **Mục 16**: API xem và ghi/sửa tổng chi phí nhân công của một CareTask đã thực hiện (endpoint CareTask đầu tiên). **Đổi Domain/Persistence:** thêm method `CareTask.RecordLaborCost`, cột `CareTasks.LaborCostNote nvarchar(500) NULL` (migration mới, chỉ thêm cột) và `ICareTaskRepository.GetForUpdateAsync`; ngoại lệ tường minh cho quy tắc "Verified là bất biến" của `feat-care-task` §3. Không đổi `Verify`, các truy vấn tổng hợp hay contract cũ. Cập nhật trước code; chưa nghiệm thu implementation. |
| 1.8.0 | 2026-11-11 | Claude (soạn SPEC/review), Gemini (triển khai/test) | Người dùng chốt D0–D10 của plan `2026-11-11-ycfe01-executed-care-tasks` ngày 2026-11-11 ("tôi chốt các đề xuất bên trên của bạn"), cùng 3 lựa chọn khi merge `develop` (PR #45 CareTask Management API): giữ nguyên path UC-074, giữ endpoint riêng, giữ cả hai cặp mã validation trùng nghĩa. Bổ sung **Mục 17**: endpoint chỉ đọc liệt kê CareTask đã thực hiện (`Completed`/`Verified`) của một vườn kèm trạng thái chi phí nhân công — lối vào màn ghi chi phí của UC-074 (yêu cầu FE YC-FE-01). §16.1 bỏ "danh sách task" khỏi ngoài phạm vi. Không đổi Domain, persistence, lệnh ghi hay contract cũ. Cập nhật trước code; chưa nghiệm thu implementation. |
| 1.9.0 | 2026-11-11 | Claude (soạn SPEC/review), Gemini (triển khai/test) | Người dùng chốt D0–D14 của plan `2026-11-11-uc075-operational-expense` bằng phản hồi "chốt" ngày 2026-11-11. Bổ sung **Mục 18**: API ghi chi phí vận hành trực tiếp (UC-075) và hai GET chỉ đọc (danh sách, chi tiết); tối đa một liên kết Task/Zone/Crop Season; liên kết sai vườn hoặc không tồn tại → 404 theo từng đích; task `Cancelled` → 409. **Đổi Domain:** 6 lỗi tạo tại chỗ trong `OperationalExpense.Create()` chuyển vào catalog `OperationalExpenseErrors` (giữ nguyên chuỗi mã), thêm `OperationalExpense.RelatedCareTaskCancelled`. Ghi chú ⛔ tại các điều khoản "Đợt 3 chỉ cho liên kết mùa vụ/công việc = null" đã lỗi thời (§2, §3, §5, §7). `ExpenseCategory` thành enum công khai. Không migration, không package, không đổi contract cũ. Cập nhật trước code; chưa nghiệm thu implementation. |
| 1.10.0 | 2026-11-12 | Claude (soạn SPEC/review), Gemini (triển khai/test) | Người dùng chốt D0–D15 của plan `2026-11-12-uc076-operational-cost-summary` bằng phản hồi "chốt" ngày 2026-11-12. Bổ sung **Mục 19**: một GET chỉ đọc tổng hợp chi phí vận hành ước tính theo phạm vi Task / Zone / Crop Season và khoảng ngày (UC-076, GBR-103), quy chi phí theo bảng §19.4, khối `unallocated` cho khoản không thuộc đích nào, tiền mua công cụ hiện riêng (GBR-99), Alt 4 = 200 + `hasCostData = false`. Công thức tiêu hao/nhân công/chi phí trực tiếp dẫn chiếu `feat-monitoring-reporting` §3.5 (không sửa SPEC đó). Enum công khai mới `CostSummaryScope`. §8 thêm ghi chú ⛔ cho UC-076. Không đổi Domain, persistence, dashboard hay contract cũ; không migration, không package. Cập nhật trước code; chưa nghiệm thu implementation. |
| 1.11.0 | 2026-11-13 | Claude (soạn SPEC/review), Gemini (triển khai/test) | Người dùng chốt D0–D14 của plan `2026-11-13-uc077-material-consumption-report` bằng phản hồi "chot de xuat" ngày 2026-11-13. Bổ sung **Mục 20**: một GET chỉ đọc báo cáo lượng vật tư thực dùng (task `Verified`) và chi phí vật tư ước tính của vườn, lọc tuỳ chọn theo Crop Season / Zone / vật tư / khoảng ngày, một dòng một vật tư theo đơn vị tồn kho (UC-077, GBR-104); định nghĩa tiêu hao/đơn giá/kỳ dẫn chiếu §19.3/§19.5, tổng tiền khớp `consumableCost` của §19 cùng phạm vi; Alt 3 = 200 + `hasConsumption = false`. Không đổi Domain, persistence, migration, package hay contract cũ; không sửa truy vấn UC-076. Cập nhật trước code; chưa nghiệm thu implementation. |
| 1.12.0 | 2026-12-02 | Claude (soạn SPEC/review), Gemini (triển khai/test) | Người dùng chọn 5 cột sắp xếp (AskUserQuestion 2026-12-02: "5 cột") và duyệt plan `2026-12-02-fe05-inventory-list-sort` bằng phản hồi "tạo nhánh mới, thực hiện các đề xuất của bạn" ngày 2026-12-02. Bổ sung **Mục 21**: query tuỳ chọn `sortBy`/`sortDirection` cho danh sách mặt hàng; §10.3 "sắp xếp tên → id" trở thành thứ tự mặc định. Không đổi Domain, persistence, migration, DTO hay mã lỗi cũ. Cập nhật trước code; chưa nghiệm thu implementation. |
| 1.13.0 | 2026-12-03 | Claude (soạn SPEC/review), Gemini (triển khai/test) | Người dùng chốt quyết định 2026-12-02 (AskUserQuestion: một vật tư mỗi sản phẩm, cỡ bao chọn khi nhập kho; quy cách có cấu trúc + khoá hệ số sau lần nhập đầu; hoãn phân loại đơn vị) và duyệt D01–D13 của plan `2026-12-03-fe05-structured-purchase-package` bằng phản hồi "chốt" ngày 2026-12-03. Bổ sung **Mục 22**: đơn vị bao từ danh mục `Units` + hệ số; nhập kho UC-069 nhận cỡ bao tuỳ chọn và movement lưu cỡ bao của chính lần nhập; khoá hệ số mặc định sau movement `Receipt` đầu tiên; chặn trùng tên vật tư `Active` cùng vườn; `purchasePackage` chữ tự do chỉ còn đọc. **Đổi Domain/Persistence:** cột `InventoryItems.PurchasePackageUnitId`, `InventoryMovements.PackageUnitId`, `InventoryMovements.QuantityPerPackage` (migration mới, chỉ thêm cột + backfill). WAC giữ nguyên §3/Q4 theo đơn vị tồn. Ghi ⛔ tại §5.1 (`PurchasePackage`) và §11.2. Cập nhật trước code; chưa nghiệm thu implementation. |

---

> ℹ️ **Phạm vi tài liệu:** Đây là bản đặc tả kỹ thuật cấp phân hệ (SPEC) chính thức cho phạm vi **Domain & Persistence** của 3 thực thể: `InventoryItem` (Aggregate Root), `InventoryMovement` (Child Entity) và `OperationalExpense` (Aggregate Root). Các phần về API Endpoints, MediatR CQRS, DTOs, Mapping và điều phối quy trình công việc ngoài vườn (Task Orchestration / CareTasks) được hoãn (deferred) cho các feature spec độc lập tiếp theo, ngoại trừ phạm vi API/CQRS đã được duyệt tại §10–18. Các quyết định kỹ thuật Q4 (thuật toán WAC prospective) và Q5 (phân tầng Amount, loại bỏ ExpenseDate <= today) đã được Người dùng và Navigator phê duyệt chính thức ngày 2026-10-23.

---

## 1. Bối cảnh & Mục tiêu

- **Bối cảnh:** Phân hệ quản lý kho vật tư và chi phí vận hành tại Vườn thành viên HQSCare (`MemberOrchard`) giải quyết bài toán theo dõi vật tư nông nghiệp thực tế và chi phí phát sinh trực tiếp tại vườn, phục vụ kiểm soát chất lượng canh tác và minh bạch chi phí (tuân thủ `GBR-04`, `GBR-81`, `GBR-82`, `GBR-83`, `GBR-84`, `GBR-86`, `GBR-87`, `GBR-88`, `GBR-91`, `GBR-93`, `GBR-94`, `GBR-95`, `GBR-96`, `GBR-98`, `GBR-99`, `GBR-101`, `GBR-102`, `GBR-118`, và các use case `UC-068`, `UC-069`, `UC-070`, `UC-071`, `UC-072`, `UC-073`, `UC-074`, `UC-075`).
- **Kế thừa nền tảng đã nghiệm thu:** Kế thừa đầy đủ Master Data đã nghiệm thu tại Đợt 1 (`Units`, `InputProducts`, `MemberOrchards`, `Attachments`, `ChangeHistories`) và Phân cấp không gian vườn tại Đợt 2 (`Zones`).
- **Mục tiêu phân hệ Đợt 3:**
  1. Thiết lập mô hình dữ liệu và các ràng buộc toàn vẹn cho Kho vật tư tại vườn (`InventoryItems`):
     - Phân định rõ hai nhóm: Vật tư tiêu hao (`ConsumableMaterial` - phân bón, thuốc BVTV, giá thể) và Công cụ dụng cụ tái sử dụng (`ReusableTool` - kéo cắt cành, bình phun, bao lưới, máy móc nhỏ) theo GBR-82.
     - Tích hợp với danh mục dùng chung cấp HTX (`InputProducts`) hoặc tạo vật tư nội bộ riêng của vườn (`GBR-83`).
     - Quy đổi đơn vị mua vào (`PurchasePackage`) sang đơn vị lưu kho (`StockUnitId`) với hệ số quy đổi `ConversionFactor` (GBR-84).
     - **Cho phép tồn kho thực tế tạm thời âm (`OnHandQuantity < 0`)** theo GBR-91 để đảm bảo việc tiêu hao phân bón, thuốc BVTV ngoài vườn không bị đình trệ khi chưa kịp ghi nhận phiếu nhập kho; tuyệt đối không đặt CHECK constraint `OnHandQuantity >= 0`.
     - Quản lý công cụ dụng cụ theo đầy đủ 5 pool trạng thái số lượng (`Available`, `Reserved` [In Use], `Damaged`, `Lost`, `Retired`) theo GBR-98, không theo dõi số serial từng chiếc.
     - Lưu vết tuần tự mọi biến động kho bằng thực thể con `InventoryMovements` với lý do (`Reason`) bắt buộc khi điều chỉnh tồn kho (`GBR-95`).
  2. Thiết lập mô hình ghi nhận chi phí vận hành trực tiếp đơn giản tại vườn (`OperationalExpenses` per GBR-101, GBR-102):
     - Ghi nhận chi phí tiền mặt phát sinh bảo mật nội bộ theo vườn (`MemberOrchardId`).
     - Cho phép liên kết tới vùng canh tác `Zones` (Đợt 2) và thiết lập sẵn cấu trúc cột cho các liên kết mùa vụ `CropSeasons` (Đợt 4) và công việc chăm sóc `CareTasks` (Đợt 5).
  3. Chuẩn bị nền tảng sẵn sàng cho các đợt tiếp theo: Cung cấp `InventoryItem` để `CareAction.DefaultInventoryItemId` (Đợt 4 per Quyết định 10) và `TaskResource.InventoryItemId` (Đợt 5) trực tiếp trỏ khóa ngoại mà không phát sinh vòng phụ thuộc.

---

## 2. Actor & Quyền

| Actor | Quyền hạn được phép trong nghiệp vụ |
| --- | --- |
| **Chủ vườn (`OrchardOwner`)** | - Quản lý danh mục vật tư và công cụ của chính vườn mình sở hữu (`MemberOrchard.OwnerId == currentUser.Id`).<br>- Ghi nhận nhập kho vật tư (`UC-069`), mua công cụ mới (`UC-070`), kiểm kê điều chỉnh tồn kho (`UC-071`), chuyển đổi trạng thái công cụ (`UC-072`).<br>- Ghi nhận và theo dõi các khoản chi phí vận hành trực tiếp của vườn (`UC-074`, `UC-075`). Dữ liệu chi phí mang tính riêng tư nội bộ của vườn (`GBR-102`). |
| **Đại diện Hợp tác xã (`CooperativeRepresentative`)** | - Quản lý Danh mục vật tư dùng chung cấp HTX (`InputProducts` thuộc Đợt 1).<br>- Xem số liệu tồn kho tổng hợp khi được cấp quyền (Read-only per GBR-81).<br>- **Giới hạn nghiêm ngặt:** KHÔNG có quyền truy cập trực tiếp hay can thiệp vào các khoản chi phí vận hành nội bộ của vườn thành viên (`GBR-102`). |

**Actor KHÔNG thuộc phạm vi:**
- Người dùng chưa đăng nhập (Anonymous): Không được xem hay chỉnh sửa bất kỳ dữ liệu kho hay chi phí nào.
- Lao động thời vụ (`TemporaryWorker`): Thao tác theo nhiệm vụ chăm sóc/thu hoạch (Đợt 5), không quản lý cấu hình kho hay chi phí.
- **Ranh giới thực thi:** Tại phạm vi Đợt 3 (Domain & Persistence), quyền hạn actor được phân định ở ranh giới nghiệp vụ; việc phân quyền qua API Controllers/JWT claims được hoãn (deferred) cho feature SPEC độc lập tiếp theo.

---

## 3. Yêu cầu chức năng (EARS)

### Luôn đúng (Ubiquitous)

- THE hệ thống SHALL ràng buộc mỗi bản ghi `InventoryItem` và `OperationalExpense` thuộc sở hữu trực tiếp của một Vườn thành viên (`MemberOrchardId`) với khóa ngoại `DeleteBehavior.Restrict` (`GBR-04`, `GBR-81`, `GBR-101`).
- THE hệ thống SHALL phân loại vật tư kho thành đúng 2 nhóm thông qua thuộc tính `ItemType`: `'ConsumableMaterial'` hoặc `'ReusableTool'` (`GBR-82`).
- THE hệ thống SHALL ràng buộc `StockUnitId` trỏ tới danh mục Đơn vị tính (`Units`) hợp lệ với `DeleteBehavior.Restrict`; `StockUnitId` là bất biến sau khi vật tư đã phát sinh bất kỳ bản ghi biến động kho nào (`GBR-84`, `UC-068:866`).
- THE hệ thống SHALL hỗ trợ tích hợp với Danh mục vật tư dùng chung cấp HTX thông qua khóa ngoại nullable `InputProductId` trỏ tới `InputProducts` (`DeleteBehavior.Restrict`); khi `InputProductId` mang giá trị non-null, cặp `(MemberOrchardId, InputProductId)` phải là duy nhất trong toàn hệ thống thông qua Filtered Unique Index `UQ_InventoryItem_Orchard_Product` (`GBR-83`, `UC-068`).
- THE hệ thống SHALL cho phép `InputProductId` mang giá trị `null` đối với các vật tư do vườn tự mua tại địa phương (`UC-068`).
- THE hệ thống SHALL ràng buộc hệ số quy đổi đơn vị `ConversionFactor > 0` (`decimal(18,4)`, DEFAULT 1.0) theo GBR-84 và ADR-019.
- THE hệ thống SHALL cho phép số lượng tồn kho thực tế `OnHandQuantity` nhận giá trị âm tạm thời (`OnHandQuantity < 0`) để đảm bảo không cản trở công việc thực địa khi phiếu nhập kho chưa kịp lập (`GBR-91`); **tuyệt đối KHÔNG ĐẶT CHECK constraint `OnHandQuantity >= 0`** trên cơ sở dữ liệu.
- THE hệ thống SHALL quản lý công cụ dụng cụ tái sử dụng (`ReusableTool`) theo đúng 5 pool trạng thái số lượng: `AvailableQuantity`, `ReservedQuantity` (pool Reserved / In Use), `DamagedQuantity`, `LostQuantity`, `RetiredQuantity` (`decimal(18,4)`, đều có CHECK constraint `>= 0` trên cơ sở dữ liệu) theo GBR-98 (dòng 102) và `UC-072:913`.
- THE hệ thống SHALL phân định rõ cơ chế lưu trữ cột DB `AvailableQuantity` (CHECK `>= 0`): Cột này chỉ lưu trữ số lượng cho `ReusableTool`; đối với `ConsumableMaterial`, cột này luôn lưu giá trị 0. Độ khả dụng của vật tư tiêu hao là thuộc tính tính toán in-memory `MaterialAvailableQuantity = OnHandQuantity - ReservedQuantity` (`[NotMapped]`, được `Ignore` khỏi EF mapping), cho phép nhận giá trị âm theo GBR-87, GBR-91 mà không vi phạm CHECK constraint của DB.
- THE hệ thống SHALL sử dụng thuộc tính `ReservedQuantity` làm đại lượng dùng chung: Đối với `ConsumableMaterial` là số lượng giữ chỗ phục vụ nhiệm vụ chăm sóc (`GBR-87`); đối với `ReusableTool` là pool trạng thái công cụ đang được mượn sử dụng (`Reserved` [In Use] per GBR-98 dòng 102 và UC-072:913).
- THE hệ thống SHALL ràng buộc `InventoryMovement` là Thực thể con (Child Entity) thuộc Aggregate Root `InventoryItem` (`ON DELETE RESTRICT`); mọi biến động kho bắt buộc phải được khởi tạo và kiểm soát thông qua các phương thức của `InventoryItem` (Q2 đã chốt per Plan 4.9:609).
- THE hệ thống SHALL sử dụng `RowVersion` (`rowversion` / `byte[]`) làm concurrency token trên cả hai Aggregate Root: `InventoryItems` và `OperationalExpenses`.
- THE hệ thống SHALL phân tầng kỹ thuật đối với số tiền chi phí `OperationalExpense.Amount` (`decimal(18,2)` tính bằng VND per ADR-019): Tầng Domain validation bắt buộc `Amount > 0` theo `UC-075:950 alt 4.2`; tầng cơ sở dữ liệu duy trì CHECK constraint `[Amount] >= 0` theo Data Dictionary Mục 4.9:628 (Q5 đã chốt theo quyết định người dùng ngày 2026-10-23, không áp dụng ràng buộc `ExpenseDate <= today` do nguồn chưa yêu cầu).
- THE hệ thống SHALL áp dụng phương án hoãn khóa ngoại (Phương án A - Deferred FKs per Q1) cho `OperationalExpenses`:
  - Khóa ngoại `RelatedZoneId` trỏ `Zones(Id)` với `DeleteBehavior.SetNull` (Zones đã nghiệm thu ở Đợt 2).
  - Các cột `RelatedCropSeasonId` và `RelatedCareTaskId` được tạo dưới dạng Guid nullable, có index, nhưng chưa tạo foreign key constraint vật lý trên SQL Server trong Đợt 3 (do bảng đích thuộc Đợt 4 và 5).
  - Áp dụng chính sách chặn ID mồ côi (Orphan Prevention Policy) tại Domain: Chỉ cho phép khởi tạo chi phí trong Đợt 3 với `RelatedCropSeasonId = null` và `RelatedCareTaskId = null`; từ chối fail-closed nếu nhận Guid non-null (`OperationalExpenseErrors.DeferredTargetNotSupported`).
    > ⛔ **Đã được thay thế bởi §18 (v1.9.0, UC-075)** — FK `RelatedCropSeasonId`/`RelatedCareTaskId` đã kích hoạt (`ON DELETE SET NULL`; feat-care-task R4 và Đợt 4); `Create()` nhận cả hai liên kết kèm kiểm cùng vườn. Mã `DeferredTargetNotSupported` giữ trong catalog nhưng không còn được trả về.
- THE hệ thống SHALL giao trách nhiệm xác thực tính cùng vườn (`zone.MemberOrchardId == expense.MemberOrchardId`) cho tầng Application / Domain Service trước khi lưu (`GBR-04`, `UC-075 step 4.3`).

### Theo sự kiện (Event-driven)

- WHEN tạo mới một bản ghi vật tư hoặc công cụ (`UC-068`), THE hệ thống SHALL yêu cầu tên vật tư không rỗng, `ItemType` hợp lệ, `StockUnitId` hợp lệ, `ConversionFactor > 0`, khởi tạo trạng thái `Active`, và các giá trị tồn kho ban đầu bằng 0 (hoặc WAC = null nếu chưa có giá mua per GBR-94).
- WHEN ghi nhận nhập kho vật tư tiêu hao (`RecordStockReceipt` per `UC-069:877–878`), THE hệ thống SHALL:
  - Tiếp nhận thông tin nhập kho gồm số lượng theo quy cách đóng gói (`PackageQuantity > 0`) và giá mỗi gói/bao (`PackagePrice > 0`).
  - Quy đổi số lượng đóng gói sang số lượng theo đơn vị lưu kho: `stockQuantity = PackageQuantity * ConversionFactor` (`ConversionFactor > 0` per GBR-84), và quy đổi đơn giá sang đơn vị lưu kho: `unitPriceInStockUnit = PackagePrice / ConversionFactor`.
  - Cập nhật đơn giá vốn bình quân gia quyền `WeightedAverageCost` theo nguyên tắc prospective (GBR-118, Q4 đã chốt theo quyết định người dùng 2026-10-23) dựa trên trạng thái tồn kho và giá vốn cơ sở TRƯỚC KHI NHẬP (`previousOnHand = OnHandQuantity`, `previousWAC = WeightedAverageCost`):
    - Khi `previousOnHand <= 0` (tồn kho trước khi nhập âm hoặc bằng 0): Gán trực tiếp `newWAC = unitPriceInStockUnit` (không hồi tố task cũ).
    - Khi `previousOnHand > 0` và `previousWAC == null` (tồn kho trước khi nhập dương nhưng chưa có giá vốn per GBR-94, GBR-96): Lô hàng có giá đầu tiên gán `newWAC = unitPriceInStockUnit`, tuyệt đối không ngầm coi null = 0 và không hồi tố task cũ.
    - Khi `previousOnHand > 0` và `previousWAC != null`: Áp dụng công thức bình quân gia quyền tiêu chuẩn:
      $$\text{newWAC} = \frac{(\text{previousOnHand} \times \text{previousWAC}) + (\text{stockQuantity} \times \text{unitPriceInStockUnit})}{\text{previousOnHand} + \text{stockQuantity}}$$
    - Điểm làm tròn: Giữ nguyên độ chính xác `decimal` trong các phép tính trung gian, chỉ làm tròn ở bước cuối cùng về 4 chữ số thập phân (`decimal(18,4)`) bằng phương pháp Banker's rounding (`MidpointRounding.ToEven`) theo ADR-019.
  - Tăng số lượng tồn kho thực tế theo đơn vị lưu kho: `OnHandQuantity += stockQuantity`.
  - Sinh một bản ghi con `InventoryMovement` với `MovementType = 'Receipt'`, ghi nhận thời điểm UTC, `Quantity = stockQuantity` (số lượng theo đơn vị lưu kho per `conceptual:527`), `PackageQuantity`, `UnitPrice = unitPriceInStockUnit` (đơn vị giá theo stock-unit), tổng tiền `Amount = PackageQuantity * PackagePrice` (bằng `stockQuantity * unitPriceInStockUnit`, làm tròn về 2 chữ số `decimal(18,2)` VND), và nguồn phát sinh `SourceType`.
- WHEN ghi nhận mua mới công cụ dụng cụ (`RecordToolPurchase` per `UC-070`), THE hệ thống SHALL:
  - Yêu cầu số lượng mua là số nguyên dương (`int > 0`, `UC-070:890`).
  - Tăng số lượng công cụ khả dụng `AvailableQuantity += Quantity`.
  - Theo dõi chi phí mua công cụ riêng biệt theo GBR-99, không trộn lẫn vào đơn giá vốn WAC của vật tư tiêu hao.
  - Sinh một bản ghi con `InventoryMovement` với `MovementType = 'ToolPurchase'`.
- WHEN ghi nhận kiểm kê điều chỉnh tồn kho (`AdjustStock` per `UC-071`), THE hệ thống SHALL:
  - Yêu cầu bắt buộc nhập lý do điều chỉnh `Reason` không rỗng (`GBR-95`).
  - Yêu cầu số lượng kiểm kê thực tế ngoài thực địa không âm (`physicalQuantity >= 0` per `UC-071:902`).
  - Tính toán độ lệch delta (`delta = physicalQuantity - OnHandQuantity`), cập nhật `OnHandQuantity = physicalQuantity`.
  - Sinh một bản ghi con `InventoryMovement` với `MovementType = 'Adjustment'` lưu trữ delta, lý do và thời điểm UTC.
- WHEN ghi nhận chuyển đổi trạng thái công cụ dụng cụ (`UpdateToolStatus` per `UC-072`), THE hệ thống SHALL:
  - Yêu cầu số lượng công cụ chuyển đổi là số nguyên dương (`int > 0`, `UC-072:914`).
  - Xác thực số lượng trong pool nguồn đủ đáp ứng (`sourcePool >= quantity`).
  - Thực hiện khấu trừ pool nguồn và cộng vào pool đích tương ứng theo ma trận chuyển trạng thái hợp lệ.
  - Sinh một bản ghi con `InventoryMovement` với `MovementType = 'ToolStatusChange'` lưu vết `FromToolStatus` và `ToToolStatus`.
- WHEN ghi nhận xuất tiêu hao vật tư (`ConsumeMaterial` theo `GBR-91`, `GBR-90` và tích hợp công việc chăm sóc được hoãn), THE hệ thống SHALL giảm `OnHandQuantity -= Quantity`, cho phép `OnHandQuantity` nhận giá trị âm nếu phát sinh thiếu hụt thực địa (`GBR-91`), và sinh bản ghi con `InventoryMovement` với `MovementType = 'Consumption'`.
- WHEN chuyển trạng thái vật tư hoặc công cụ sang ngừng sử dụng (`RetireItem` per `UC-068 step 3.2`), THE hệ thống SHALL cập nhật `Status = 'Retired'`, bảo toàn nguyên vẹn toàn bộ lịch sử các bản ghi `InventoryMovements` đã phát sinh (`conceptual:520`).
- WHEN ghi nhận một khoản chi phí vận hành trực tiếp (`OperationalExpense` per `UC-075`), THE hệ thống SHALL:
  - Bắt buộc số tiền chi phí `Amount > 0` ở tầng Domain validation (`UC-075:950 alt 4.2`; Q5 đã chốt, không áp dụng ràng buộc `ExpenseDate <= today`).
  - Yêu cầu phân loại chi phí `Category` không rỗng và thuộc danh mục hợp lệ (`'Transport'`, `'ExternalService'`, `'EquipmentRental'`, `'Other'`).
  - Yêu cầu `RelatedCropSeasonId = null` và `RelatedCareTaskId = null` trong phạm vi Đợt 3 theo chính sách chặn ID mồ côi (Q1).
    > ⛔ **Đã được thay thế bởi §18 (v1.9.0, UC-075)** — liên kết hợp lệ và kiểm cùng vườn theo §18.4.

### Theo trạng thái (State-driven)

- WHILE vật tư hoặc công cụ đang ở trạng thái `Retired`, thông tin trạng thái ngừng hoạt động được ghi nhận (`Status = 'Retired'`) và toàn bộ lịch sử biến động kho `InventoryMovements` cùng dữ liệu audit được bảo toàn nguyên vẹn (`conceptual:520`, `UC-068 step 3.2`). Các chính sách chi tiết về giới hạn giao dịch sau khi ngừng sử dụng sẽ tuân thủ theo workflow cụ thể khi được phê duyệt.
- WHILE một vật tư đã có ít nhất một bản ghi `InventoryMovement` phát sinh, THE hệ thống SHALL ngăn chặn hành vi thay đổi `StockUnitId` nhằm bảo đảm tính nhất quán đo lường (`UC-068:866`).

### Xử lý lỗi & edge case (Unwanted)

- WHERE `ConversionFactor <= 0`, THE hệ thống SHALL từ chối thao tác (chặn bởi Domain invariant và CHECK `CK_InventoryItems_ConversionFactor`).
- WHERE nhập kho vật tư có số lượng đóng gói hoặc đơn giá không lớn hơn 0 (`PackageQuantity <= 0` hoặc `PackagePrice <= 0`), THE hệ thống SHALL từ chối thao tác (`UC-069:878`).
- WHERE mua công cụ hoặc chuyển đổi trạng thái công cụ có số lượng không phải số nguyên dương (`quantity <= 0` hoặc có phần thập phân), THE hệ thống SHALL từ chối thao tác (`UC-070:890`, `UC-072:914`).
- WHERE chuyển đổi trạng thái công cụ mà số lượng yêu cầu chuyển lớn hơn số lượng hiện có trong pool nguồn, THE hệ thống SHALL từ chối thao tác và giữ nguyên các pool số lượng.
- WHERE điều chỉnh kho (`Adjustment`) mà lý do `Reason` bị bỏ trống hoặc chỉ chứa khoảng trắng, THE hệ thống SHALL từ chối thao tác (`GBR-95`).
- WHERE số lượng kiểm kê thực tế `physicalQuantity < 0`, THE hệ thống SHALL từ chối thao tác (`UC-071:902`).
- WHERE chèn vật tư trùng lặp cặp `(MemberOrchardId, InputProductId)` với `InputProductId` non-null, THE hệ thống SHALL bị chặn bởi Filtered Unique Index `UQ_InventoryItem_Orchard_Product` (`GBR-83`).
- WHERE ghi nhận chi phí có số tiền không dương (`Amount <= 0`), THE hệ thống SHALL từ chối ở tầng Domain validation với mã lỗi nghiệp vụ tương ứng (`UC-075:950 alt 4.2`; Q5 đã chốt theo quyết định người dùng 2026-10-23).
- WHERE ghi nhận chi phí có phân loại `Category` rỗng, THE hệ thống SHALL từ chối thao tác.
- WHERE ghi nhận chi phí truyền `RelatedCropSeasonId` hoặc `RelatedCareTaskId` mang giá trị Guid non-null trong Đợt 3, THE hệ thống SHALL từ chối fail-closed với mã lỗi nghiệp vụ `OperationalExpenseErrors.DeferredTargetNotSupported`.
  > ⛔ **Đã được thay thế bởi §18 (v1.9.0, UC-075)** — xem §18.4.
- WHERE ghi nhận chi phí có `RelatedZoneId` không thuộc cùng `MemberOrchardId` của chi phí, THE hệ thống SHALL bị từ chối ở tầng Application / Domain Service (`GBR-04`, `UC-075 step 4.3`).
- WHERE có thao tác xóa Vườn thành viên (`MemberOrchard`) hoặc Đơn vị tính (`Unit`) mà đang có vật tư hoặc chi phí tham chiếu, THE hệ thống SHALL từ chối thao tác xóa do ràng buộc `DeleteBehavior.Restrict` trên SQL Server.

---

## 4. Yêu cầu phi chức năng

- **Độ chính xác số học (ADR-019):**
  - Số lượng vật tư, số lượng đóng gói, đơn giá nhập, hệ số quy đổi: `decimal(18,4)`.
  - Tổng số tiền chi phí (`Amount`): `decimal(18,2)` tính bằng VND.
- **Toàn vẹn đồng thời (Concurrency):**
  - Sử dụng `RowVersion` (`rowversion` / `byte[]`) trên cả 2 bảng `InventoryItems` và `OperationalExpenses` để kiểm soát tranh chấp đồng thời lạc quan (Optimistic Concurrency).
- **Chuẩn hóa ngày giờ & Không phụ thuộc đồng hồ hệ thống (ADR-010):**
  - `MovementDate` lưu kiểu `datetimeoffset` UTC.
  - `ExpenseDate` lưu kiểu `date` (SQL Server) / `DateOnly` (C#).
  - Không gọi trực tiếp `DateTime.Now` / `DateTime.UtcNow` trong mã nguồn (tuân thủ cảnh báo cấm `RS0030` theo `BannedSymbols.txt`).
- **Audit & Lưu vết lịch sử biến động (ADR-021):**
  - Mọi giao dịch kho bắt buộc lưu vết tuần tự vào bảng con `InventoryMovements`.
  - Ghi nhận chủ động biến động dữ liệu `ChangeHistories` trong cùng database transaction của Unit of Work khi cập nhật kho hoặc chi phí. Không dùng cờ xoá mềm `IsDeleted` (GBR-11, Quyết định 5).
- **Quy trình sinh Migration Ngoại tuyến (Offline Scaffolding):**
  - Kế thừa hạ tầng `ApplicationDbContextFactory` tại `src/Api/Design/ApplicationDbContextFactory.cs` (thiết kế mã nguồn không truyền connection string) để sinh migration hoàn toàn ngoại tuyến khi được cấp quyền triển khai; không yêu cầu đo đạc socket thực nghiệm.

---

## 5. Dữ liệu

```
[MemberOrchard] (1) ──────────< RESTRICT >────────── (0..*) [InventoryItem]
[Unit] (1) ───────────────────< RESTRICT >────────── (0..*) [InventoryItem]
[InputProduct] (0..1) ────────< RESTRICT >────────── (0..*) [InventoryItem]
                                                                │ (1)
                                                                │
                                                                < RESTRICT >
                                                                │
                                                                ▼ (0..*)
                                                        [InventoryMovement]

[MemberOrchard] (1) ──────────< RESTRICT >────────── (0..*) [OperationalExpense]
[Zone] (0..1) ────────────────< SET NULL >────────── (0..*) [OperationalExpense]
[CropSeason] (0..1) ──────────< SET NULL (Hoãn Batch 4) >── [OperationalExpense]
[CareTask] (0..1) ────────────< SET NULL (Hoãn Batch 5) >── [OperationalExpense]
```

> ⛔ **Đã được thay thế bởi §18 (v1.9.0, UC-075)** — hai quan hệ CropSeason/CareTask → OperationalExpense đã có FK vật lý `ON DELETE SET NULL`, không còn "hoãn".

### 5.1. Bảng `InventoryItems` (Vật tư và Dụng cụ tồn kho)
- `Id`: `uniqueidentifier`, PK, NOT NULL
- `MemberOrchardId`: `uniqueidentifier`, FK trỏ `MemberOrchards(Id)`, NOT NULL, `ON DELETE RESTRICT` (`GBR-04`, `GBR-81`)
- `ItemType`: `varchar(30)`, NOT NULL, CHK `[ItemType] IN ('ConsumableMaterial', 'ReusableTool')` (`GBR-82`)
- `ItemName`: `nvarchar(150)`, NOT NULL
- `StockUnitId`: `uniqueidentifier`, FK trỏ `Units(Id)`, NOT NULL, `ON DELETE RESTRICT` (`GBR-84`, bất biến sau khi có movements)
- `InputProductId`: `uniqueidentifier`, FK trỏ `InputProducts(Id)`, NULLABLE, `ON DELETE RESTRICT` (`GBR-83`)
- `PurchasePackage`: `nvarchar(100)`, NULLABLE
  > ⛔ **Từ v1.13.0 (§22):** chỉ còn đọc dữ liệu cũ; request ghi không nhận chữ tự do, quy cách mặc định là `PurchasePackageUnitId` + `ConversionFactor` (§22.2).
- `ConversionFactor`: `decimal(18,4)`, NOT NULL, DEFAULT 1.0, CHK `[ConversionFactor] > 0` (ADR-019)
- `OnHandQuantity`: `decimal(18,4)`, NOT NULL, DEFAULT 0 (**Cho phép âm per GBR-91; KHÔNG CÓ CHECK OnHand >= 0**)
- `ReservedQuantity`: `decimal(18,4)`, NOT NULL, DEFAULT 0, CHK `[ReservedQuantity] >= 0` (Dùng chung: Giữ chỗ Material per GBR-87; Pool Reserved Tool per GBR-98)
- `AvailableQuantity`: `decimal(18,4)`, NOT NULL, DEFAULT 0, CHK `[AvailableQuantity] >= 0` (Cột vật lý lưu pool Tool; Material luôn giữ 0)
- `DamagedQuantity`: `decimal(18,4)`, NOT NULL, DEFAULT 0, CHK `[DamagedQuantity] >= 0` (GBR-98)
- `LostQuantity`: `decimal(18,4)`, NOT NULL, DEFAULT 0, CHK `[LostQuantity] >= 0` (GBR-98)
- `RetiredQuantity`: `decimal(18,4)`, NOT NULL, DEFAULT 0, CHK `[RetiredQuantity] >= 0` (GBR-98)
- `WeightedAverageCost`: `decimal(18,4)`, NULLABLE, CHK `[WeightedAverageCost] IS NULL OR [WeightedAverageCost] >= 0` (ADR-019, GBR-93, GBR-94; tính prospective theo thuật toán Q4 đã được phê duyệt ngày 2026-10-23)
- `Status`: `varchar(20)`, NOT NULL, DEFAULT 'Active', CHK `[Status] IN ('Active', 'Retired')` (`conceptual:520`)
- `RowVersion`: `rowversion`, NOT NULL
- **Thuộc tính tính toán In-Memory (Domain Getter, `[NotMapped]`):**
  - `MaterialAvailableQuantity = OnHandQuantity - ReservedQuantity` (dành riêng cho Material per GBR-87). Được `builder.Ignore(...)` hoàn toàn khỏi EF model mapping; cho phép trả về giá trị âm khi `OnHandQuantity` âm mà không vi phạm CHECK constraint của DB.
- **Ràng buộc & Chỉ mục:**
  - `PK_InventoryItems` trên `(Id)`.
  - Filtered Unique Index: `UQ_InventoryItem_Orchard_Product` trên `(MemberOrchardId, InputProductId)` WHERE `[InputProductId] IS NOT NULL` (`GBR-83`).
  - Index `IX_InventoryItems_MemberOrchardId` trên `(MemberOrchardId)`.
  - Index `IX_InventoryItems_StockUnitId` trên `(StockUnitId)`.
  - Index `IX_InventoryItems_InputProductId` trên `(InputProductId)`.

### 5.2. Bảng `InventoryMovements` (Lịch sử biến động kho)
- `Id`: `uniqueidentifier`, PK, NOT NULL
- `InventoryItemId`: `uniqueidentifier`, FK trỏ `InventoryItems(Id)`, NOT NULL, `ON DELETE RESTRICT` (Child Entity)
- `MovementType`: `varchar(30)`, NOT NULL, CHK `[MovementType] IN ('Receipt', 'ToolPurchase', 'Reservation', 'Release', 'Consumption', 'Return', 'Adjustment', 'ToolStatusChange')`
- `MovementDate`: `datetimeoffset`, NOT NULL (UTC)
- `Quantity`: `decimal(18,4)`, NOT NULL (Lưu trữ theo đơn vị lưu kho `StockUnitId` per `conceptual:527`; đối với Receipt: `Quantity = PackageQuantity * ConversionFactor > 0` per UC-069:877–878; đối với Tool: số nguyên dương `int > 0` per UC-070, UC-072; ADR-019)
- `PackageQuantity`: `decimal(18,4)`, NULLABLE (Số lượng đóng gói ban đầu khi nhập kho per `conceptual:527`, UC-069)
- `UnitPrice`: `decimal(18,4)`, NULLABLE, CHK `[UnitPrice] IS NULL OR [UnitPrice] >= 0` (Đơn giá theo đơn vị lưu kho sau quy đổi: `UnitPrice = PackagePrice / ConversionFactor`; ADR-019; `UnitPrice > 0` đối với receipt per UC-069)
- `Amount`: `decimal(18,2)`, NULLABLE, CHK `[Amount] IS NULL OR [Amount] >= 0` (Tổng thành tiền giao dịch = `PackageQuantity * PackagePrice` = `Quantity * UnitPrice`; ADR-019)
- `SourceType`: `varchar(50)`, NOT NULL (`'PrivatePurchase'`, `'CooperativeHandover'`, `'TaskUsage'`, `'StockCorrection'`)
- `SourceReferenceId`: `uniqueidentifier`, NULLABLE
- `FromToolStatus`: `varchar(30)`, NULLABLE
- `ToToolStatus`: `varchar(30)`, NULLABLE
- `Reason`: `nvarchar(500)`, NULLABLE (Bắt buộc nhập khi `MovementType = 'Adjustment'` per GBR-95)
- `Note`: `nvarchar(500)`, NULLABLE
- **Ràng buộc & Chỉ mục:**
  - `PK_InventoryMovements` trên `(Id)`.
  - FK `FK_InventoryMovements_InventoryItems_InventoryItemId` với `DeleteBehavior.Restrict`.
  - Index `IX_InventoryMovements_InventoryItemId` trên `(InventoryItemId)`.
  - Index `IX_InventoryMovements_MovementDate` trên `(MovementDate)`.

### 5.3. Bảng `OperationalExpenses` (Chi phí vận hành trực tiếp)
- `Id`: `uniqueidentifier`, PK, NOT NULL
- `MemberOrchardId`: `uniqueidentifier`, FK trỏ `MemberOrchards(Id)`, NOT NULL, `ON DELETE RESTRICT` (`GBR-04`, `GBR-102`)
- `ExpenseDate`: `date`, NOT NULL (`conceptual:536`; không áp dụng ràng buộc `ExpenseDate <= today` theo quyết định người dùng 2026-10-23 do nguồn chưa yêu cầu)
- `Amount`: `decimal(18,2)`, NOT NULL, CHK `[Amount] >= 0` (theo Data Dictionary 4.9:628; tầng Domain validation bắt buộc `Amount > 0` theo UC-075:950 alt 4.2; Q5 đã chốt theo quyết định người dùng 2026-10-23)
- `Category`: `nvarchar(100)`, NOT NULL (`'Transport'`, `'ExternalService'`, `'EquipmentRental'`, `'Other'`)
- `Note`: `nvarchar(500)`, NULLABLE
- `RelatedZoneId`: `uniqueidentifier`, FK trỏ `Zones(Id)`, NULLABLE, `ON DELETE SET NULL` (`GBR-101`)
- `RelatedCropSeasonId`: `uniqueidentifier`, NULLABLE (Tạo cột nullable và index ở Đợt 3; hoãn FK sang Đợt 4 per Q1)
- `RelatedCareTaskId`: `uniqueidentifier`, NULLABLE (Tạo cột nullable và index ở Đợt 3; hoãn FK sang Đợt 5 per Q1)
- `RowVersion`: `rowversion`, NOT NULL
- **Ràng buộc & Chỉ mục:**
  - `PK_OperationalExpenses` trên `(Id)`.
  - FK `FK_OperationalExpenses_MemberOrchards_MemberOrchardId` (`ON DELETE RESTRICT`).
  - FK `FK_OperationalExpenses_Zones_RelatedZoneId` (`ON DELETE SET NULL`).
  - Index `IX_OperationalExpenses_MemberOrchardId` trên `(MemberOrchardId)`.
  - Index `IX_OperationalExpenses_RelatedZoneId` trên `(RelatedZoneId)`.
  - Index `IX_OperationalExpenses_ExpenseDate` trên `(ExpenseDate)`.
  - Index `IX_OperationalExpenses_RelatedCropSeasonId` trên `(RelatedCropSeasonId)`.
  - Index `IX_OperationalExpenses_RelatedCareTaskId` trên `(RelatedCareTaskId)`.

---

## 6. Sơ đồ trạng thái

### 6.1. Vòng đời Vật tư / Công cụ (`InventoryItem.Status`)

```text
[Active] ────────── RetireItem (UC-068 step 3.2) ──────────► [Retired]
```

**Chuyển trạng thái HỢP LỆ:**
- `Active → Retired`: Khi vật tư hoặc công cụ chuyển sang trạng thái ngừng hoạt động (`conceptual:520`, `UC-068 step 3.2`). Toàn bộ lịch sử các bản ghi `InventoryMovements` và dữ liệu audit phát sinh trước đó được bảo toàn nguyên vẹn (`conceptual:520`, `GBR-04`).

**Ghi chú ranh giới:**
- Không tự tiện đặt ra quy tắc cấm tuyệt đối (blanket ban) đối với mọi giao dịch phát sinh sau khi ngừng hoạt động (ví dụ: thu hồi công cụ đang mượn `Reserved / In Use` hoặc kiểm kê xử lý chênh lệch) hoặc quy định bắt buộc tạo bản ghi mới thay thế khi chưa có quy trình nghiệp vụ (retirement workflow) được người dùng phê duyệt.

### 6.2. Pool Số lượng Công cụ Dụng cụ (`ReusableTool` Status Pools per GBR-98, UC-072)

```text
                 ┌────────────────────────────────────────────────────────┐
                 │                                                        ▼
[Available] ◄────┴────► [Reserved (In Use)] ─────────────► [Damaged] ──► [Repaired] ──► [Available]
     │                                                         │
     ├─────────────────────────────────────────────────────────┼───────► [Retired]
     ▼                                                         ▼
  [Lost] ───────────────────────────────────────────────► [Retired]
```

**Luồng chuyển đổi hợp lệ giữa các pool (UC-072:913–914):**
- Mua mới: `+ AvailableQuantity` (`UC-070`).
- Xuất mượn: `AvailableQuantity → ReservedQuantity` (In Use).
- Trả công cụ: `ReservedQuantity → AvailableQuantity`.
- Báo hỏng: `AvailableQuantity` hoặc `ReservedQuantity → DamagedQuantity`.
- Sửa chữa xong: `DamagedQuantity → AvailableQuantity`.
- Báo mất: `AvailableQuantity` hoặc `ReservedQuantity → LostQuantity`.
- Tìm lại được: `LostQuantity → AvailableQuantity` (bổ sung v1.5.0, §14.3).
- Thanh lý / Loại bỏ: `DamagedQuantity` hoặc `LostQuantity` hoặc `AvailableQuantity → RetiredQuantity`.

**Ràng buộc bất biến:**
- Mỗi lần chuyển trạng thái, số lượng chuyển đổi bắt buộc là số nguyên dương (`int > 0`, `UC-072:914`).
- Số lượng chuyển đổi không được vượt quá số lượng hiện có trong pool nguồn.

---

## 7. Tiêu chí nghiệm thu

### 7.1. Kiểm thử Đơn vị Nghiệp vụ Domain (`HQSCare.Domain.UnitTests`)

- [ ] `InventoryItem_CreateConsumableMaterial_ShouldInitializeCorrectly`: Khởi tạo vật tư tiêu hao thành công với `StockUnitId`, `ConversionFactor > 0`, `Status = Active`, `OnHandQuantity = 0`, `WAC = null`.
- [ ] `InventoryItem_CreateReusableTool_ShouldInitializeWithZeroPools`: Khởi tạo công cụ thành công với 5 pool số lượng bằng 0.
- [ ] `InventoryItem_StockUnitId_CannotChangeAfterMovements`: Báo lỗi nghiệp vụ khi cố gắng sửa `StockUnitId` sau khi đã phát sinh `InventoryMovement`.
- [ ] `InventoryItem_RecordStockReceipt_ConvertPackageToStockQuantity`: Ghi nhận nhập kho thành công từ số lượng đóng gói và giá gói (`PackageQuantity > 0`, `PackagePrice > 0`), quy đổi chính xác sang số lượng đơn vị lưu kho (`OnHandQuantity += PackageQuantity * ConversionFactor`), gán `UnitPrice` theo stock-unit và `Amount` thành tiền nhất quán, sinh bản ghi `Receipt` movement tương ứng (`UC-069:877–878`, `conceptual:527`).
- [ ] `InventoryItem_RecordStockReceipt_RejectNonPositive`: Báo lỗi nghiệp vụ khi nhập kho với `PackageQuantity <= 0` hoặc `PackagePrice <= 0` (`UC-069:878`).
- [ ] `InventoryItem_RecordStockReceipt_WAC_WhenOnHandZeroOrNegative_AssignsDirectly`: Khi tồn kho âm hoặc bằng 0 (`OnHandQuantity <= 0`), nhập kho có giá gán thẳng `newWAC = unitPriceInStockUnit` (prospective per GBR-118; Q4 đã duyệt).
- [ ] `InventoryItem_RecordStockReceipt_WAC_WhenOnHandPositiveAndWACNull_SetsBaseline`: Khi tồn kho dương nhưng chưa có giá (`OnHandQuantity > 0` và `WAC == null`), lô nhập kho có giá đầu tiên thiết lập `newWAC = unitPriceInStockUnit` cho toàn bộ số lượng tồn kho (GBR-94; Q4 đã duyệt, không ngầm coi null = 0).
- [ ] `InventoryItem_RecordStockReceipt_WAC_WhenOnHandPositiveAndWACExists_CalculatesWeightedAverage`: Khi tồn kho dương và đã có giá (`OnHandQuantity > 0` và `WAC != null`), tính đúng công thức bình quân gia quyền prospective, giữ độ chính xác decimal trung gian và làm tròn Banker's rounding 4 chữ số thập phân (`MidpointRounding.ToEven`) per ADR-019.
- [ ] `InventoryItem_RecordToolPurchase_PositiveInteger`: Mua công cụ thành công với số lượng nguyên dương (`int > 0`), tăng `AvailableQuantity`, không ảnh hưởng tới WAC hay OnHand của Material.
- [ ] `InventoryItem_RecordToolPurchase_RejectNonPositiveOrDecimal`: Báo lỗi khi mua công cụ với số lượng `<= 0` hoặc có phần thập phân.
- [ ] `InventoryItem_AdjustStock_RequiresNonEmptyReason`: Báo lỗi nghiệp vụ khi điều chỉnh kho mà lý do `Reason` rỗng hoặc toàn khoảng trắng (GBR-95).
- [ ] `InventoryItem_AdjustStock_RejectNegativePhysicalCount`: Báo lỗi khi số lượng kiểm kê thực tế `physicalQuantity < 0` (UC-071:902).
- [ ] `InventoryItem_AdjustStock_UpdateOnHandAndCreateMovement`: Cập nhật `OnHandQuantity = physicalQuantity`, sinh `Adjustment` movement với delta chính xác.
- [ ] `InventoryItem_ConsumeMaterial_AllowNegativeOnHand`: Cho phép tiêu hao vật tư dẫn tới `OnHandQuantity < 0` (GBR-91).
- [ ] `InventoryItem_MaterialAvailableQuantity_CalculatesCorrectlyEvenWhenNegative`: Thuộc tính getter `MaterialAvailableQuantity` trả về đúng giá trị âm `(OnHand - Reserved)` mà không lỗi.
- [ ] `InventoryItem_UpdateToolStatus_ValidTransition`: Chuyển đổi số lượng thành công giữa các pool hợp lệ khi pool nguồn đủ số lượng.
- [ ] `InventoryItem_UpdateToolStatus_InsufficientSourcePool`: Báo lỗi khi pool nguồn không đủ số lượng chuyển đổi.
- [ ] `InventoryItem_RetireItem_PreservesMovementHistory`: Chuyển trạng thái sang `Retired` thành công và bảo toàn nguyên vẹn danh sách `Movements`.
- [ ] `OperationalExpense_Create_ValidParameters`: Khởi tạo chi phí thành công với số tiền `Amount > 0` và phân loại `Category` hợp lệ (UC-075:950 alt 4.2; Q5 đã duyệt).
- [ ] `OperationalExpense_Create_RejectNonPositiveAmount`: Báo lỗi nghiệp vụ khi khởi tạo chi phí với `Amount <= 0` (tầng Domain validation bắt buộc `Amount > 0` per UC-075:950 alt 4.2; Q5 đã duyệt).
- [ ] `OperationalExpense_Create_RejectEmptyCategory`: Báo lỗi khi `Category` rỗng hoặc khoảng trắng.
- [ ] `OperationalExpense_Create_RejectNonNullableDeferredFksInPhase3`: Báo lỗi `OperationalExpenseErrors.DeferredTargetNotSupported` khi truyền `RelatedCropSeasonId` hoặc `RelatedCareTaskId` khác null trong Đợt 3.
  > ⛔ **Đã được thay thế bởi §18 (v1.9.0, UC-075)** — tiêu chí này không còn áp dụng; kiểm chứng liên kết theo §18.8.

### 7.2. Kiểm thử Kiểm trúc & Metadata Ngoại tuyến (`HQSCare.ArchitectureTests`)

- [ ] `InventoryModelMetadata_CheckConstraints_ConfiguredCorrectly`: Dựng `IDesignTimeModel` kiểm chứng đủ 13 ràng buộc CHECK constraints trên 3 bảng (`InventoryItems`, `InventoryMovements`, `OperationalExpenses`).
- [ ] `InventoryModelMetadata_NoCheckConstraintOnNegativeOnHand`: Kiểm chứng xác nhận **KHÔNG CÓ** CHECK constraint `OnHandQuantity >= 0` trên bảng `InventoryItems`.
- [ ] `InventoryModelMetadata_FilteredUniqueIndex_UQ_InventoryItem_Orchard_Product`: Kiểm chứng Filtered Unique Index có điều kiện filter `[InputProductId] IS NOT NULL`.
- [ ] `InventoryModelMetadata_MaterialAvailableQuantity_IsIgnored`: Kiểm chứng thuộc tính `MaterialAvailableQuantity` được `Ignore` khỏi EF model mapping.
- [ ] `InventoryModelMetadata_DecimalPrecisions_MatchADR019`: Kiểm chứng precision (18,4) cho số lượng/đơn giá và (18,2) cho Amount tiền tệ.
- [ ] `OpenApiErrorCatalogIntegrity_ReflectsNewDomainErrorsAdditively`: Kiểm chứng bộ phát hiện reflection phát hiện đầy đủ mã lỗi mới của `InventoryItemErrors` và `OperationalExpenseErrors`, đồng bộ với việc bổ sung vào extension `x-error-catalog` của OpenAPI document và ghi nhận `API-CHANGELOG.md` khi triển khai chính thức.

### 7.3. Kiểm thử Tích hợp Cơ sở Dữ liệu (`HQSCare.Api.IntegrationTests`)

- [ ] `RoundTrip_InventoryItem_And_Movements_ShouldPersistAndReloadCorrectly`: Lưu và nạp lại thành công chuỗi dữ liệu `InventoryItem` cùng các `InventoryMovements`.
- [ ] `FilteredUniqueIndex_UQ_InventoryItem_Orchard_Product_EnforcesUniqueness`: Chặn chèn bản ghi thứ 2 có cùng `(MemberOrchardId, InputProductId)` khi `InputProductId` non-null; cho phép nhiều bản ghi có `InputProductId = null` trong cùng vườn.
- [ ] `NegativeOnHandQuantity_ShouldPersistSuccessfullyInDatabase`: Chèn và cập nhật `OnHandQuantity = -15.5m` vào SQL Server thành công mà không bị CHECK constraint hay trigger chặn (GBR-91).
- [ ] `ToolStatusPools_EnforcesNonNegativeCheckConstraints`: Chèn số âm vào bất kỳ pool nào của tool (ví dụ `DamagedQuantity = -1`) bị SQL Server chặn với vi phạm CHECK constraint (SQL 547).
- [ ] `OperationalExpense_PersistsWithZoneFK_And_NullDeferredFKs`: Chèn chi phí liên kết `RelatedZoneId` thành công; xác nhận cascade action `SET NULL` khi xóa Zone; chèn chi phí với `RelatedCropSeasonId = null` và `RelatedCareTaskId = null` thành công.
- [ ] `RestrictDelete_MemberOrchard_And_Unit_WithInventory_ShouldFail`: SQL Server từ chối xóa `MemberOrchard` hoặc `Unit` khi đang có `InventoryItem` liên kết.

---

## 8. Ngoài phạm vi (Out of Scope)

> **Cập nhật 2026-11-09 (v1.2.0):** API/CQRS của **UC-068 Manage Orchard Inventory Items** và **UC-069 Record Material Stock Receipt** đã triển khai — xem **Mục 10–11**. Hai gạch đầu dòng
> "KHÔNG xây dựng API Endpoints" và "KHÔNG tạo MediatR Commands/Queries, DTOs" dưới đây **vẫn áp dụng cho UC-076…UC-077** (UC-070 mở ở Mục 12 v1.3.0, UC-071 mở ở Mục 13 v1.4.0, UC-072 mở ở Mục 14 v1.5.0, UC-073 mở ở Mục 15 v1.6.0, UC-074 mở ở Mục 16 v1.7.0, UC-075 mở ở Mục 18 v1.9.0 — sửa/xoá chi phí vẫn ngoài phạm vi). Các mục API là phần mở rộng được duyệt sau phạm vi Domain/Persistence ban đầu.
>
> **Cập nhật 2026-11-12 (v1.10.0):** UC-076 mở ở **Mục 19** (một GET chỉ đọc). Hai gạch đầu dòng nói trên giờ chỉ còn áp dụng cho UC-077.
>
> **Cập nhật 2026-11-13 (v1.11.0):** UC-077 mở ở **Mục 20** (một GET chỉ đọc). Hai gạch đầu dòng nói trên không còn áp dụng cho use case nào trong `UC-068` đến `UC-077`.

- **KHÔNG xây dựng API Endpoints / REST Routes** (`/api/inventory`, `/api/expenses`) trong Đợt 3 — Lý do: Phạm vi Đợt 3 chỉ tập trung vào Domain & Persistence schema; API/CQRS sẽ được mở qua feature SPEC độc lập tiếp theo.
- **KHÔNG tạo MediatR Commands/Queries, DTOs hay AutoMapper profiles** cho các use case `UC-068` đến `UC-077` — Lý do: Tách biệt ranh giới theo kế hoạch phân kỳ của dự án.
- **KHÔNG triển khai tích hợp tự động đồng bộ kho từ bàn giao vật tư HTX** (`FE-01 InputHandover` / `GBR-85`) — Lý do: Nghiệp vụ bàn giao vật tư cấp HTX thuộc phân hệ quản lý HTX ở các đợt sau.
- **KHÔNG triển khai logic tự động giữ chỗ (Reservation) và xuất kho tự động khi nghiệm thu công việc** (`FE-04 CareTask` / `GBR-90`) — Lý do: Công việc chăm sóc `CareTasks` thuộc Đợt 5.
- **KHÔNG xây dựng các báo cáo tổng hợp chi phí** (`GBR-103`) và tiêu hao vật tư (`GBR-104`) — Lý do: Thuộc về phân hệ báo cáo / phân tích sau khi đã có dữ liệu vận hành.
  > ⛔ **2026-11-12 (v1.10.0):** phần "báo cáo tổng hợp chi phí (GBR-103)" đã được thay bởi **§19** (UC-076). Phần "tiêu hao vật tư (GBR-104)" và UC-077 vẫn ngoài phạm vi.
  > ⛔ **2026-11-13 (v1.11.0):** phần "tiêu hao vật tư (GBR-104)" đã được thay bởi **§20** (UC-077).
- **KHÔNG tạo bảng rỗng (stub tables) hay mở trước schema cho `CropSeasons` và `CareTasks`** — Lý do: Vi phạm nguyên tắc phân kỳ độc lập; khóa ngoại hoãn đã được giải quyết qua Phương án A (Deferred FKs).
- **KHÔNG đặt CHECK constraint `OnHandQuantity >= 0`** trên cơ sở dữ liệu — Lý do: Vi phạm trực tiếp quy tắc nghiệp vụ cốt lõi GBR-91.
- **KHÔNG map thuộc tính `MaterialAvailableQuantity` vào cột cơ sở dữ liệu** — Lý do: Tránh xung đột với CHECK constraint `>= 0` của cột vật lý `AvailableQuantity` khi tồn kho âm.

---

## 9. Câu hỏi kỹ thuật & Quyết định đã phê duyệt

> ⚠️ **Lưu ý:** SPEC này đang ở trạng thái **DRAFT** chờ Navigator thẩm định bản đồng bộ quyết định. Các câu hỏi kỹ thuật Q4 và Q5 đã được Người dùng phê duyệt chính thức ngày 2026-10-23 theo Duyệt mới nhất và đã được đồng bộ vào thân đặc tả.

### [x] Q4: Thuật toán tính toán đơn giá vốn bình quân gia quyền prospective (`WeightedAverageCost`) — [ĐÃ PHÊ DUYỆT 2026-10-23]

- **Bối cảnh & Căn cứ:** GBR-118 (nguyên tắc prospective, không hồi tố task cũ), GBR-94 (vật tư chưa có giá mua thì WAC = null, không ngầm coi null = 0), GBR-96 (điều chỉnh kiểm kê tăng dùng WAC hiện tại, không biến thành purchase receipt).
- **Quyết định đã phê duyệt:**
  1. *Trường hợp 1 (`OnHandQuantity <= 0`):* Khi nhập kho có giá, gán trực tiếp `newWAC = unitPriceInStockUnit`.
  2. *Trường hợp 2 (`OnHandQuantity > 0` và `WAC == null`):* Lô hàng nhập kho có giá đầu tiên thiết lập đơn giá vốn cơ sở cho toàn bộ tồn kho: `newWAC = unitPriceInStockUnit`. Tuyệt đối không ngầm coi null = 0 và không hồi tố task cũ.
  3. *Trường hợp 3 (`OnHandQuantity > 0` và `WAC != null`):* Áp dụng công thức bình quân gia quyền tiêu chuẩn:
     $$\text{newWAC} = \frac{(\text{OnHandQuantity} \times \text{WAC}) + (\text{stockQuantity} \times \text{unitPriceInStockUnit})}{\text{OnHandQuantity} + \text{stockQuantity}}$$
  4. *Quy đổi đơn vị đóng gói:* `unitPriceInStockUnit = PackagePrice / ConversionFactor` (với `ConversionFactor > 0` per GBR-84).
  5. *Độ chính xác & Điểm làm tròn:* Phép tính trung gian giữ nguyên độ chính xác `decimal`, chỉ làm tròn ở bước cuối cùng về 4 chữ số thập phân (`decimal(18,4)`) bằng phương pháp Banker's rounding (`MidpointRounding.ToEven`) theo ADR-019; tổng giá trị giao dịch `Amount` làm tròn về 2 chữ số (`decimal(18,2)`).
- **Tình trạng:** Đã đồng bộ đầy đủ vào Mục 3, Mục 5.1 và Mục 7.1.

### [x] Q5: Phân tầng số tiền `Amount` và loại bỏ ràng buộc `ExpenseDate <= today` của `OperationalExpense` — [ĐÃ PHÊ DUYỆT 2026-10-23]

- **Bối cảnh & Căn cứ:** `UC-075:950 alt 4.2` yêu cầu Domain validation `Amount > 0`, trong khi Data Dictionary Mục 4.9:628 quy định `CHK [Amount] >= 0`. `ExpenseDate <= today` không có trong quy định của UC-075.
- **Quyết định đã phê duyệt:**
  1. *Phân tầng Amount:* Tầng Domain validation áp dụng quy tắc chặt chẽ `Amount > 0` theo UC-075:950; tầng cơ sở dữ liệu giữ nguyên CHECK constraint `[Amount] >= 0` theo Data Dictionary Mục 4.9:628 (không tự ý nâng CHECK DB).
  2. *Bác bỏ ràng buộc ExpenseDate <= today:* Loại bỏ hoàn toàn đề xuất ràng buộc này do yêu cầu nghiệp vụ hiện hành trong UC-075 chưa quy định.
- **Tình trạng:** Đã đồng bộ đầy đủ vào Mục 3, Mục 5.3 và Mục 7.1.

---

## 10. Bổ sung tầng Application/API — UC-068 Manage Orchard Inventory Items (v1.1.0, 2026-11-06)

> Trạng thái mục này: **đã triển khai và kiểm chứng** trên branch `feat/uc067-shared-input-product-catalog` (plan
> `.sdd/plans/2026-11-06-uc068-orchard-inventory-items.md`). Chờ reviewer của nhóm xác nhận khi review PR.

### 10.1 Actor & quyền

- **Chủ vườn (`OrchardOwner`)**: xem, tạo, sửa, ngưng dùng / dùng lại mặt hàng **chỉ của vườn mình** (`MemberOrchard.OwnerId == currentUser.Id`,
  GBR-81, GBR-04). Vườn của người khác hoặc không tồn tại → 404 `MemberOrchard.NotFound` (không phân biệt); mặt hàng không thuộc vườn → 404
  `InventoryItem.NotFound`.
- Role khác → 403 `Auth.Forbidden`; không có token → 401. `CooperativeRepresentative` **chưa** có quyền đọc (GBR-81 "khi được cấp quyền" — chưa có
  cơ chế cấp quyền).

### 10.2 Yêu cầu chức năng (EARS)

Nguồn: Report-3 §1.68 (normal flow 1–5, alt 3.1 Local item, alt 3.2 Retire, step 4 lỗi 1–4) và quyết định người dùng 2026-11-06.

- WHEN Chủ vườn tạo mặt hàng, THE hệ thống SHALL yêu cầu `itemType` (`ConsumableMaterial` | `ReusableTool`), `itemName` (≤ 150, trim),
  `stockUnitId`; khởi tạo số lượng 0, WAC `null`, `Active`.
- WHERE mặt hàng là vật tư, THE hệ thống SHALL cho phép vật tư tự mua (không gắn — UC-068 alt 3.1) hoặc gắn một sản phẩm dùng chung
  (`inputProductId`), `purchasePackage` (≤ 100) và `conversionFactor` (> 0, ≤ 99 999 999 999 999,9999, tối đa 4 chữ số thập phân; không gửi → 1).
- WHERE mặt hàng là công cụ, THE hệ thống SHALL từ chối sản phẩm dùng chung, quy cách mua hoặc hệ số khác 1 với 400 `InventoryItem.InvalidItemType`
  (GBR-82; dụng cụ không thuộc `InputProducts`).
- WHEN gắn **mới** một sản phẩm, THE hệ thống SHALL yêu cầu sản phẩm tồn tại (404 `InputProduct.NotFound`) và `Active` (409
  `InventoryItem.InputProductInactive`); WHEN chọn **mới** một đơn vị, THE hệ thống SHALL yêu cầu đơn vị tồn tại (404 `Unit.NotFound`) và `Active`
  (409 `InventoryItem.StockUnitInactive`). Mặt hàng giữ nguyên sản phẩm / đơn vị đã chọn trước khi chúng ngưng dùng (GBR-13).
- WHERE sản phẩm đã gắn cho mặt hàng khác của cùng vườn (kể cả mặt hàng `Retired`), THE hệ thống SHALL từ chối với 409
  `InventoryItem.ProductAlreadyMapped` (GBR-83), kể cả khi tranh chấp ghi đồng thời (adapter UoW nhận diện `UQ_InventoryItem_Orchard_Product`).
- THE hệ thống SHALL giữ `itemType` bất biến; WHEN đổi đơn vị của mặt hàng đã có biến động kho, THE hệ thống SHALL từ chối với 409
  `InventoryItem.UnitCannotBeChanged` (GBR-84, UC-068 step 4.4) — kiểm bằng truy vấn EXISTS trên `InventoryMovements`, không dựa vào collection
  `Movements` đã nạp.
- WHILE mặt hàng ở trạng thái `Retired`, THE hệ thống SHALL từ chối sửa với 409 `InventoryItem.ItemRetired`.
- WHEN ngưng dùng / dùng lại (`isActive`), THE hệ thống SHALL giữ nguyên biến động và lịch sử (UC-068 alt 3.2, GBR-13); lặp lại → 409
  `InventoryItem.AlreadyRetired` / `InventoryItem.AlreadyActive`. Không có thao tác xoá.
- WHEN sửa hoặc đổi trạng thái, THE hệ thống SHALL yêu cầu `rowVersion` đã đọc; `rowVersion` cũ → 409 `Common.ConcurrencyConflict`.
- THE hệ thống SHALL ghi `ChangeHistory` (`Create`/`Update`/`StatusChange`, actor từ JWT) trong cùng transaction (ADR-021).
- Domain bổ sung `InventoryItem.UpdateDefinition(...)`, `InventoryItem.Reactivate()` và 5 mã lỗi `InventoryItem.AlreadyActive`, `ItemRetired`,
  `ProductAlreadyMapped`, `InputProductInactive`, `StockUnitInactive`.

### 10.3 Hợp đồng API

| Method + route | operationId | Thành công |
| --- | --- | --- |
| `GET /api/orchards/{orchardId}/inventory-items` | `InventoryItems_GetItems` | 200 `PaginatedList<InventoryItemDto>` |
| `GET /api/orchards/{orchardId}/inventory-items/{itemId}` | `InventoryItems_GetItem` | 200 `InventoryItemDto` |
| `POST /api/orchards/{orchardId}/inventory-items` | `InventoryItems_CreateItem` | 201 `{ id }` + `Location` |
| `PUT /api/orchards/{orchardId}/inventory-items/{itemId}` | `InventoryItems_UpdateItem` | 200 |
| `PUT /api/orchards/{orchardId}/inventory-items/{itemId}/status` | `InventoryItems_UpdateItemStatus` | 200 |

Danh sách: `pageNumber`, `pageSize` (1–100, mặc định 20), `searchTerm` (tên), `itemType`, `status`; sắp xếp tên → id. PUT thay toàn bộ (không gửi
`conversionFactor` = 1, không gửi `inputProductId` = bỏ gắn). DTO, body và mã lỗi đầy đủ: `API-CHANGELOG.md` entry 2026-11-06 UC-068 và
`x-error-catalog` trong `openapi.json`. Mã mới: 5 mã Domain ở §10.2 và 14 mã validation `InventoryItem.*` (Application).

### 10.4 Tiêu chí nghiệm thu và test

| # | Tiêu chí | Test |
| --- | --- | --- |
| TC-68-01 | Tạo vật tư local / gắn sản phẩm / công cụ: 201, mặc định, lịch sử | `Create_LocalMaterial_Returns201AndDefaultsAndHistory`, `Create_MaterialMappedToActiveProduct_ReturnsMappingAndProductName`, `Create_Tool_Returns201` |
| TC-68-02 | Công cụ kèm thông tin mua → 400 | `Create_ToolWithProduct_Returns400InvalidItemType`; `Create_ToolWithPurchaseDetails_ReturnsInvalidItemTypeWithoutWriting`; `UpdateDefinition_ToolWithProductMapping_ShouldFailWithInvalidItemType` |
| TC-68-03 | Sản phẩm / đơn vị không tồn tại hoặc `Inactive` khi chọn mới | `Create_WithInactiveProduct_Returns409InputProductInactive`, `Create_WithMissingProduct_Returns404`, `Create_WithInactiveUnit_Returns409StockUnitInactive`, `Create_WithMissingUnit_Returns404`, `Update_ChangeMappingToInactiveProduct_Returns409InputProductInactive` |
| TC-68-04 | Giữ tham chiếu đã `Inactive` vẫn sửa được | `Update_KeepMappingToProductThatBecameInactive_Returns200`; `Update_KeepingAUnitThatBecameInactive_Succeeds` |
| TC-68-05 | Một sản phẩm một mặt hàng/vườn, kể cả Retired và tranh chấp ghi | `Create_WhenProductAlreadyMappedEvenIfRetired_Returns409ProductAlreadyMapped`, `Create_SameProductInAnotherOrchard_Returns201`, `SaveChanges_WhenUniqueMappingIsViolated_ReturnsProductAlreadyMapped` |
| TC-68-06 | Sửa + `rowVersion` cũ; khoá đơn vị khi có biến động | `Update_WhenValid_ChangesFieldsAndRejectsStaleVersion`, `Update_ChangeUnitAfterMovement_Returns409UnitCannotBeChanged` |
| TC-68-07 | Retire → sửa bị chặn → dùng lại; lặp lại → 409 | `Status_RetireThenUpdateThenReactivate` |
| TC-68-08 | Lọc / tìm / phân trang | `List_FiltersByTypeStatusAndSearchWithPagination` |
| TC-68-09 | Quyền: chủ vườn khác 404, role khác 403, anonymous 401 | `OtherOwner_Gets404OnEveryEndpoint`, `CooperativeRepresentative_Gets403`, `Anonymous_Gets401` |
| TC-68-10 | Validation và rollback khi ghi lịch sử lỗi | `InvalidInput_ReturnsStableFieldCodes`, `Writes_WhenHistoryFails_RollBackEntity`, `InventoryItemValidatorTests` |

Unit test: `InventoryItemEntityTests` (`UpdateDefinition`, `Reactivate`), `InventoryItemCommandTests` (mọi nhánh lỗi handler); hợp đồng: oracle
`OpenApiErrorMappingIntegrityTests` (5 operation).

### 10.5 Giả định đã chốt

1. Vật tư không gửi `conversionFactor` → 1; vật tư local được có `purchasePackage`.
2. Tìm `searchTerm` chỉ trên tên; danh sách mặc định trả cả `Retired`.
3. DTO trả tên đơn vị, tên sản phẩm, các số lượng tồn và `weightedAverageCost` — chỉ đọc (dữ liệu riêng của chủ vườn, GBR-102).
4. Dùng lại mặt hàng không kiểm lại sản phẩm / đơn vị (chỉ chặn khi **chọn mới**).
5. Vườn `Inactive` vẫn quản lý kho được.
6. `CooperativeRepresentative` chưa đọc được kho vườn.

---

## 11. Bổ sung tầng Application/API — UC-069 Record Material Stock Receipt (v1.2.0, 2026-11-09)

> Thiết kế được người dùng duyệt qua D1–D6 của plan `.sdd/plans/2026-11-08-uc069-material-stock-receipt.md` ngày 2026-11-08. Theo chỉ dẫn của người dùng, Codex cập nhật mục này sau triển khai và kiểm chứng; Gemini không sửa SPEC. Backend đã kiểm chứng trên nhánh `feat/uc067-shared-input-product-catalog`, trạng thái bàn giao **REVIEW**, chưa commit/push và chưa bao gồm frontend.

### 11.1 Actor, quyền và phạm vi

- Actor chỉ lấy từ JWT đã xác thực qua `ICurrentUser`. Chỉ `OrchardOwner` và đúng `MemberOrchard.OwnerId` được nhập kho; anonymous → 401, role khác → 403.
- Vườn không tồn tại hoặc không thuộc actor → 404 `MemberOrchard.NotFound`; item không tồn tại hoặc không thuộc vườn đã kiểm quyền → 404 `InventoryItem.NotFound`.
- Chỉ nhận vật tư `ConsumableMaterial`; công cụ → 400 `InventoryItem.InvalidItemType`. Item `Retired` → 409 `InventoryItem.ItemRetired`; kích hoạt lại qua UC-068 trước khi nhập.
- Vườn `Inactive`, đơn vị hoặc sản phẩm đã gắn trước đó chuyển sang ngưng dùng vẫn được nhập vật tư. Không chọn mới hoặc sửa các tham chiếu này trong UC-069.
- Chỉ nhập thực tế tự mua với `PrivatePurchase`. Không mở luồng bàn giao HTX/UC-022, mua công cụ, điều chỉnh kiểm kê, xem/sửa/xóa phiếu hoặc báo cáo trong use case này.

### 11.2 Hợp đồng API

| Method + route | operationId | Thành công |
| --- | --- | --- |
| `POST /api/orchards/{orchardId}/inventory-items/{itemId}/receipts` | `InventoryItems_RecordMaterialReceipt` | 200, body rỗng |

Đây là action cập nhật aggregate kho hiện có; không dựng `Location` cho resource chưa có endpoint đọc. Client tải lại item qua GET UC-068 để nhận `onHandQuantity`, `weightedAverageCost` và `rowVersion` mới.

| Field body | Quy tắc |
| --- | --- |
| `receivedAt` | Bắt buộc, `DateTimeOffset`, lớn hơn mốc UTC nhỏ nhất và không lớn hơn `TimeProvider.GetUtcNow()`; chấp nhận ghi nhận lùi ngày, chuẩn hóa UTC khi lưu. |
| `packageQuantity` | Số lượng gói, bắt buộc > 0, ≤ `99999999999999.9999`, tối đa 4 chữ số thập phân có nghĩa. |
| `packagePrice` | Đơn giá mỗi gói, bắt buộc > 0, cùng giới hạn decimal(18,4) như số lượng. |
| `sourceType` | Bắt buộc và chỉ `PrivatePurchase`; giá trị enum khác hoặc ngoài enum bị từ chối. |
| `note` | Tùy chọn, trim; tối đa 500 ký tự sau trim; rỗng thành null. |
| `rowVersion` | Bắt buộc, chuỗi base64 biểu diễn đúng 8 byte. |

Route IDs là đối tượng đích. Body không định nghĩa actor, `sourceReferenceId`, hệ số quy đổi, tồn kho, WAC hoặc tổng tiền; trường actor gửi thêm không được dùng để xác định người thao tác hay audit.

> ⛔ **Đã mở rộng bởi §22.4 (v1.13.0):** body nhận thêm cỡ bao tuỳ chọn `packageUnitId` + `quantityPerPackage`; không gửi thì dùng hệ số mặc định của mặt hàng như trên.

### 11.3 Quy tắc ghi kho, tiền và thời gian

- WHEN request hợp lệ, THE hệ thống SHALL lấy `ConversionFactor` từ item đã kiểm quyền, tính `stockQuantity = packageQuantity × ConversionFactor`, tăng `OnHandQuantity` và tạo đúng một movement `Receipt`, nguồn `PrivatePurchase`, `SourceReferenceId = null`.
- THE hệ thống SHALL tiền kiểm trước khi mutate: hệ số và đầu vào hợp lệ; lượng quy đổi dương, nằm trong decimal(18,4) và không mất chính xác ở scale 4; tồn sau nhập nằm trong miền decimal(18,4) có dấu; đơn giá theo đơn vị kho sau làm tròn 4 chữ số phải dương; WAC cuối nằm trong miền decimal(18,4); tổng tiền làm tròn 2 chữ số nằm trong decimal(18,2). Vi phạm miền giá trị → 400 `InventoryItem.ReceiptValueOutOfRange`.
- Tổng tiền là `packageQuantity × packagePrice`, làm tròn `ToEven` về 2 chữ số. Giá trị làm tròn bằng 0 vẫn được phép nếu các điều kiện còn lại đạt; không thêm điều kiện Amount > 0 ngoài thiết kế đã duyệt.
- THE hệ thống SHALL gọi lại `InventoryItem.RecordStockReceipt` và giữ nguyên thuật toán §9 Q4: tồn cũ ≤ 0 hoặc WAC cũ null → lấy đơn giá mới; tồn cũ dương và WAC đã biết → bình quân gia quyền. Giữ độ chính xác trung gian decimal, WAC cuối làm tròn 4 chữ số `ToEven`.
- WHEN nhập kho lùi ngày, THE hệ thống SHALL áp dụng WAC tại lúc ghi nhận, không tính lại movement cũ hoặc giá vốn task đã nghiệm thu; `CostBasisAtPosting` cũ giữ nguyên cả khi đã biết giá và khi null.
- `MovementDate` là `receivedAt` đã chuẩn hóa UTC; thời điểm audit lấy từ clock của server. Không đồng nhất ngày nhận hàng do người dùng nhập với thời điểm thực hiện thao tác.

### 11.4 Concurrency và audit nguyên tử

- Sau kiểm quyền vườn/item, so `rowVersion`, rồi kiểm loại/trạng thái và số học. Không nạp toàn bộ lịch sử movements để nhập kho.
- Version cũ, replay cùng version sau lần nhập thành công hoặc race khi lưu → 409 `Common.ConcurrencyConflict`. Không tự retry thao tác ghi. Không mở cơ chế idempotency key trong phạm vi này.
- Handler không tự `SaveChanges`; UoW hiện hữu lưu item, movement và `ChangeHistory` trong cùng transaction. Lỗi concurrency hoặc ghi audit phải không để lại thay đổi tồn/WAC hay receipt mới.
- Audit `EntityType = InventoryItem`, `Action = Update`, actor từ JWT, `ActorType = User`, thời điểm server. Snapshot trước/sau chứa tồn và WAC; snapshot sau thêm `ReceiptMovementId`. `ChangedFields` luôn có `OnHandQuantity`, chỉ thêm `WeightedAverageCost` nếu WAC thực sự đổi.
- Không migration, package, repository mới hoặc sửa thuật toán Domain. Chỉ bổ sung catalog lỗi, command/validator/handler, request/action và metadata OpenAPI cần cho UC-069.

### 11.5 Lỗi công khai

Mọi lỗi theo ProblemDetails. Chi tiết đầy đủ ở `API-CHANGELOG.md` entry 2026-11-08 và OpenAPI `InventoryItems_RecordMaterialReceipt`.

- 400 validation: `Common.ValidationFailed`; tái sử dụng mã ID/rowVersion; thêm 9 mã `InventoryItem.ReceivedAt.Required|OutOfRange`, `PackageQuantity.Required|OutOfRange`, `PackagePrice.Required|OutOfRange`, `SourceType.Required|InvalidValue`, `Note.TooLong`.
- 400 nghiệp vụ: `InventoryItem.InvalidItemType`, `InventoryItem.InvalidConversionFactor`, `InventoryItem.InvalidReceiptPrice`, `InventoryItem.ReceiptValueOutOfRange` (mã mới).
- 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 `MemberOrchard.NotFound`, `InventoryItem.NotFound`; 409 `Common.ConcurrencyConflict`, `InventoryItem.ItemRetired`; 415 `Common.UnsupportedMediaType`.
- JSON/binding sai kiểu theo hợp đồng framework hiện hữu (`Common.InvalidJsonFormat`, `Common.InvalidInputType`), không dựng format riêng.

### 11.6 Tiêu chí kiểm chứng và giới hạn bàn giao

| Tiêu chí | Test tiêu biểu |
| --- | --- |
| Nhập local/mapped, quy đổi, tồn/WAC/movement/audit sau SQL reload | `RecordReceipt_LocalMaterial_Factor1_UpdatesStockWacAndCreatesMovementAndHistory`, `RecordReceipt_MappedMaterial_Factor25_AppliesConversionFactorAndCalculatesWac` |
| Các chuyển tiếp WAC, làm tròn ToEven, giữ reservation/lịch sử | `RecordReceipt_WacTransitions_CalculatesProspectiveWacCorrectly`, `RecordReceipt_WacTieBreaker_RoundsToEvenCorrectly`, `RecordReceipt_WithPreexistingReservationAndMovements_PreservesReservationAndHistory` |
| Phân quyền, chéo vườn và actor không thể giả mạo | `RecordReceipt_OtherOwnerOrchard_Returns404`, `RecordReceipt_ItemFromOtherOrchardViaOwnOrchard_Returns404`, `RecordReceipt_ExtraActorFieldInPayload_NeverSpoofsActor`, các ca anonymous/role khác |
| Công cụ/Retired bị chặn; tham chiếu đã inactive vẫn được dùng | `RecordReceipt_ReusableTool_Returns400InvalidItemType`, `RecordReceipt_RetiredItem_Returns409ItemRetired`, `RecordReceipt_InactiveOrchardAndRetiredUnitAndInactiveProduct_AllowsReceipt` |
| Validation, binding, số học biên không ghi dữ liệu sai | `MaterialStockReceiptValidatorTests`, `MaterialStockReceiptCommandTests`, `RecordReceipt_DerivedStockPrecisionLoss_Returns400ReceiptValueOutOfRange`, `RecordReceipt_UnitPriceRoundsToZero_Returns400ReceiptValueOutOfRange`, các ca amount/tồn vượt miền |
| Race thực, stale và replay | `Safety_DeterministicConcurrentWrites_OnlyOneSucceedsAndOneReturns409`, `RecordReceipt_StaleRowVersion_Returns409ConcurrencyConflict`, `RecordReceipt_ReplaySameOriginalVersionAfterSuccess_Returns409` |
| Audit lỗi rollback cả item/movement | `Safety_AuditHistoryFailure_RollsBackItemAndMovementsAndReturns500` |
| Nhập lùi ngày không hồi tố task đã chốt, cả giá đã biết/null | `Safety_BackdatedReceipt_DoesNotRevalueClosedTask` (2 cases) |
| DI vẫn dùng injected clock; tương thích metadata validator | `Safety_ValidatorDependencyInjection_PrefersInjectedClockOverParameterlessConstructor`, full `ValidationRulesTests` |

Evidence thật và các lần thất bại được lưu trong plan UC-069 và `.sdd/evidence/2026-11-08-uc069-material-stock-receipt/`. Hai lượt full suite liên tiếp `08-test-all-first.txt`, `08-test-all-second.txt` cùng đạt 2.718 pass, 0 fail, 0 skip (Domain 508, Application 1.044, Architecture 237, API Integration 929). Build `07-build.txt` đạt 0 warning/error. Audit `07-review-audit.txt` đo coverage Application UC-069 188/195 dòng (96,41%) và xác nhận 76 operation, 151 schema cũ không đổi; kiểm tra định dạng/file lượt 08 đạt.

**Việc riêng chưa sửa:** projection `availableQuantity` vật tư của UC-068 đang lấy pool dụng cụ. Người dùng chọn tách việc này ngày 2026-11-08; theo dõi tại `.sdd/plans/2026-11-08-uc068-material-availability-followup.md`. UC-069 không sửa projection đó; chưa coi giá trị khả dụng của DTO UC-068 là đã được khắc phục. Frontend UC-069 và UC-070…077 tiếp tục ngoài phạm vi task backend này.

---

## 12. Bổ sung tầng Application/API — UC-070 Record Tool Purchase (v1.3.0, 2026-11-09)

> Người dùng duyệt D1–D6 và dự thảo §12 trong plan `.sdd/plans/2026-11-09-uc070-tool-purchase.md` bằng phản hồi "duyệt" ngày 2026-11-09. Codex soạn SPEC trước Gemini code; APPROVED là thiết kế đã duyệt, không là nghiệm thu implementation.

**12.1 Actor và dữ liệu riêng.** THE API SHALL yêu cầu JWT và role OrchardOwner. THE actor SHALL lấy duy nhất từ ICurrentUser. THE handler SHALL kiểm OwnerId trước item. Vườn không tồn tại hoặc không thuộc actor trả 404 MemberOrchard.NotFound; item không tồn tại hoặc khác vườn trả 404 InventoryItem.NotFound. Anonymous trả 401, role khác trả 403. Dữ liệu chi phí mua SHALL không được mở cho cooperative hoặc worker.

**12.2 Contract.** THE API SHALL mở duy nhất POST `/api/orchards/{orchardId}/inventory-items/{itemId}/tool-purchases`, operationId InventoryItems_RecordToolPurchase, trả 200 rỗng. Body purchasedAt/quantity/amount/rowVersion bắt buộc và note tùy chọn theo D2. Request application/json, lỗi application/problem+json; success không có message/Location. Client SHALL reload GET UC-068 để lấy token/pool mới. Các endpoint/DTO trước đó SHALL không đổi.

**12.3 Validation và tiền.** Quantity SHALL là integer trong 1..2147483647; amount SHALL không âm, nằm trong decimal(18,2), tối đa 2 chữ số thập phân có nghĩa. Giá 0 hợp lệ; thiếu/null không bằng 0. PurchasedAt SHALL lớn hơn UTC minimum và không lớn hơn injected clock, nhận offset rồi lưu UTC. Note sau trim tối đa 500 ký tự, whitespace thành null; rowVersion decode đúng 8 byte; IDs khác rỗng. Numeric guard SHALL kiểm miền và bảo toàn amount trước mutate theo D3. RawUnitPrice=amount/quantity SHALL không bị round trước khi gọi RecordToolPurchase. Round(quantity×rawUnitPrice,2,ToEven) SHALL bằng amount. Persisted UnitPrice có scale 4 theo persistence hiện hữu; Amount là tổng tiền chính xác, không tính lại bằng giá đã round. §12 cụ thể hóa đẳng thức §5.2 ở ranh giới rounding riêng ToolPurchase, không đổi receipt/WAC.

**12.4 State và movement.** THE handler SHALL chỉ nhận ReusableTool Active; vật tư trả 400 InvalidItemType, item Retired trả 409 ItemRetired. Vườn hoặc đơn vị tham chiếu inactive SHALL không chặn mua. WHEN thành công, THE aggregate SHALL tăng Available bằng quantity, tạo đúng một ToolPurchase với source PrivatePurchase/reference null, MovementDate UTC, amount theo §12.3. OnHand/WAC/Reserved/Damaged/Lost/Retired, lịch sử và chi phí task/expense SHALL giữ nguyên. Không khấu hao, OperationalExpense hoặc tool usage cost. Backdate SHALL không hồi tố.

**12.5 Concurrency/audit.** THE API SHALL yêu cầu rowVersion 8 byte; stale/replay cùng version/race khi lưu trả 409 Common.ConcurrencyConflict. SHALL không tự retry hoặc bổ sung idempotency store. THE handler SHALL ghi audit theo D5, IP chỉ trong ClientIp với retention hiện hữu, actor JWT và server time. THE UoW SHALL commit item/movement/history nguyên tử; thất bại SHALL không để lại stock/movement/audit một phần.

**12.6 Error matrix.** Lỗi 400 Common.ValidationFailed dùng lại OrchardId.Required, Id.Required, RowVersion.Required|InvalidFormat và Note.TooLong của InventoryItem. Thêm sáu mã InventoryItem.PurchasedAt.Required|OutOfRange, InventoryItem.Quantity.Required|OutOfRange, InventoryItem.Amount.Required|OutOfRange. Binding dùng Common.InvalidJsonFormat/Common.InvalidInputType theo pipeline. Business 400 gồm InventoryItem.InvalidItemType, InvalidToolQuantity, InvalidToolPrice và ToolPurchaseValueOutOfRange. Các mã còn lại: 401 Auth.Unauthorized; 403 Auth.Forbidden; 404 MemberOrchard.NotFound/InventoryItem.NotFound; 409 Common.ConcurrencyConflict/InventoryItem.ItemRetired; 415 Common.UnsupportedMediaType; unexpected 500 Common.UnexpectedError qua global handler. Mã 3 đoạn từ Application, mã nghiệp vụ từ Domain; không khai mã trực tiếp trong handler.

**12.7 Acceptance.** Tất cả TC70 ở test matrix dưới SHALL có test thích hợp; money/storage/race/rollback dùng SQL thật và fresh context. Business coverage ít nhất 80%, build 0 warning, full solution hai lượt cùng số pass/fail/skip, không thêm skip. Architecture/contract oracle chỉ thêm UC-070, giữ assertions cũ. SPEC approval xác nhận thiết kế, không là nghiệm thu triển khai hoặc deployment.

### 12.8 Chi tiết triển khai đã duyệt

- Trình tự xử lý: validation -> orchard ownership -> item cùng orchard -> rowVersion -> loại/trạng thái -> tiền kiểm số học -> RecordToolPurchase -> ChangeHistory -> UoW. Không nạp toàn bộ movement cũ; repository hiện hữu gán OriginalValue từ token client.
- Amount nằm trong 0..9999999999999999.99 và tối đa hai chữ số thập phân có nghĩa. RawUnitPrice và giá sẽ lưu ở scale4 nằm trong 0..99999999999999.9999. Available cũ và sau mua nằm trong decimal(18,4), không âm và không mất precision. Tiền kiểm trước mutate; vi phạm dẫn xuất trả400 InventoryItem.ToolPurchaseValueOutOfRange. Không dùng exception để điều khiển lỗi số học dự kiến.
- Giữ đủ precision khi tính amount/quantity, không làm tròn đơn giá trước khi gọi Domain. Domain Round(quantity×rawUnitPrice,2,ToEven) phải bằng amount. Amount=0 tạo movement giá0/tổng0 và vẫn tăng Available. UnitPrice lưu scale4 có thể không tái tạo được tổng tiền; Amount là nguồn tổng chi chính xác. Không thay thuật toán Domain hoặc mapping SQL.
- Movement: MovementType ToolPurchase, Quantity từ request, UnitPrice suy ra, Amount chính xác, MovementDate=purchasedAt UTC, SourceType=PrivatePurchase, SourceReferenceId=null, PackageQuantity/FromToolStatus/ToToolStatus/Reason=null; note trim, rỗng thànhnull.
- Audit: EntityType InventoryItem, Action Update, ChangedFields=AvailableQuantity; OldValues/NewValues chứa Available trước/sau. Snapshot sau thêm ToolPurchaseMovementId, Quantity, Amount, PurchasedAt và SourceType. ChangedBy từ ICurrentUser.Id, ActorType User, ChangedAt từ server TimeProvider. IP chỉ truyền qua named argument clientIp lấy IClientIpProvider.ClientIp, lưu riêng ClientIp; không sao chép IP vào JSON/Reason/Note/log. Giữ normalization/nullable/retention ADR022 hiện hữu, không retrofit UC khác.
- Replay cùng rowVersion sau thành công trả409; cùng nội dung với version mới vẫn là một lần mua mới. Không bổ sung idempotency key, Redis store, chống trùng hóa đơn hoặc tựretry.
- Test bắt buộc gồm số học/SQL fresh reload (zero, tổng không chia hết, giá rất nhỏ, biên lưu trữ), DI clock/metadata, ownership/actor, bảo toàn pool/WAC/expense, stale/replay, barrier buộc hai request cùng đọc trước lưu, fault SQL sauwrite trướccommit và freshcontext chứng minh rollback cả item/movement/audit. Ma trận TC70-01..15 của plan là tiêu chí kiểm chứng kèm mục này; chấp nhận skip baseline có sẵn đã xác minh từ develop, không thêm hoặc sửa skip.
- Không mở endpoint đọc/sửa/xóa phiếu, reports, FE, handover, OperationalExpense, depreciation hoặc cơ chế kế toán. Không package/migration, không đổi contract cũ. Nếu thực nghiệm không bảo toàn tổng tiền hoặc cần đổi Domain/persistence, dừng và trình quyết định mới; không bypass aggregate.

---

## 13. Bổ sung tầng Application/API — UC-071 Record Stock Adjustment (v1.4.0, 2026-11-10)

> Người dùng chốt D1–D11 của plan `.sdd/plans/2026-11-10-uc071-stock-adjustment.md` ngày 2026-11-10. Claude soạn mục này trước khi Gemini code; APPROVED là thiết kế đã duyệt, không là nghiệm thu implementation. Nguồn: SRS UC 1.71, GBR-86/91/94/95/96/97/118; SDS §10.8 Figure 4.93.

### 13.1 Actor, quyền và phạm vi

- THE API SHALL yêu cầu JWT và role `OrchardOwner`; actor SHALL lấy duy nhất từ `ICurrentUser`. Anonymous → 401, role khác → 403.
- THE handler SHALL kiểm vườn trước item: vườn không tồn tại hoặc `OwnerId != currentUser.Id` → 404 `MemberOrchard.NotFound`; item không tồn tại hoặc khác vườn → 404 `InventoryItem.NotFound`. Không lộ tồn kho/giá trước khi kiểm quyền.
- THE hệ thống SHALL chỉ nhận vật tư `ConsumableMaterial` (công cụ → 400 `InventoryItem.InvalidItemType`; kiểm kê công cụ thuộc UC-072).
- WHILE item ở trạng thái `Retired`, THE hệ thống SHALL từ chối với 409 `InventoryItem.ItemRetired` (kích hoạt lại qua UC-068). Đây là phê duyệt tường minh cho trường hợp "kiểm kê xử lý chênh lệch" nêu ở ghi chú ranh giới §6.1. Vườn `Inactive`, đơn vị hoặc sản phẩm đã gắn nay ngưng dùng SHALL không chặn.
- Ngoài phạm vi: nhập kho (UC-069, GBR-86), tiêu hao theo task (UC-058, GBR-97), xem/sửa/xoá phiếu điều chỉnh, lịch sử biến động (UC-073), điều chỉnh nhiều item một lần, FE.

### 13.2 Hợp đồng API

| Method + route | operationId | Thành công |
| --- | --- | --- |
| `POST /api/orchards/{orchardId}/inventory-items/{itemId}/adjustments` | `InventoryItems_RecordStockAdjustment` | 200, body rỗng, không `Location` |

| Field body | Quy tắc |
| --- | --- |
| `physicalQuantity` | Bắt buộc, JSON number; `0 ≤ x ≤ 99999999999999.9999`, tối đa 4 chữ số thập phân có nghĩa (ADR-019). 0 hợp lệ. |
| `reason` | Bắt buộc, enum string `StockAdjustmentReason`: `CountDifference`, `Spoilage`, `Damaged`, `Lost`, `UnrecordedPriorUsage`, `DataEntryCorrection`, `Other` (GBR-95). Không ràng buộc theo chiều tăng/giảm. |
| `note` | Tùy chọn; trim, tối đa 500 ký tự sau trim, khoảng trắng → null. **Bắt buộc không rỗng khi `reason = Other`** (GBR-95). |
| `rowVersion` | Bắt buộc, base64 đúng 8 byte. |

Route IDs là đối tượng đích. Body không có thời điểm kiểm kê, actor, tồn, WAC, giá hoặc nguồn; trường gửi thêm không được dùng làm actor/state. Client tải lại GET UC-068 để lấy `onHandQuantity`, `availableQuantity` và `rowVersion` mới. Lệch SDS: SDS dùng `/api/inventoryitems/{id}/adjustments` và không có `rowVersion`; repo theo route orchard và concurrency như UC-068…070.

### 13.3 Quy tắc ghi kho, giá trị và thời gian

- WHEN request hợp lệ, THE hệ thống SHALL gọi `InventoryItem.AdjustStock(physicalQuantity, reason, movementDate, note)` hiện hữu: `delta = physicalQuantity − OnHandQuantity`, `OnHandQuantity = physicalQuantity`, tạo đúng một movement `Adjustment`, `SourceType = StockCorrection`, `SourceReferenceId = null`, `Quantity = delta` (âm, 0 hoặc dương), `Reason` = tên enum, `Note` đã trim/null.
- WHERE `physicalQuantity` bằng `OnHandQuantity` hiện tại (`delta = 0`), THE hệ thống SHALL từ chối với 400 `InventoryItem.AdjustmentNoChange` và không ghi movement/audit. *(Sửa 2026-11-10 theo quyết định người dùng sau G04: bản đầu cho ghi movement Quantity 0, nhưng khi tồn không đổi EF không sinh UPDATE cho `InventoryItems`, nên `rowVersion` không đổi — replay cùng version ghi trùng và race không bị 409.)*
- Giá trị (GBR-94/96): delta > 0 và WAC có giá trị → `UnitPrice = WAC`, `Amount = Round(delta × WAC, 2, ToEven)`; delta > 0 và WAC null → `UnitPrice`/`Amount` null; delta ≤ 0 → null. WAC SHALL không đổi trong mọi trường hợp. Không tạo `OperationalExpense`, chi phí task hay bút toán (GBR-86/96/97).
- THE hệ thống SHALL cho phép số khả dụng âm khi `physicalQuantity < ReservedQuantity` (GBR-91); `ReservedQuantity` không đổi; không cảnh báo trong response. Pool công cụ và movement cũ không đổi.
- `MovementDate` = `ChangedAt` = `TimeProvider.GetUtcNow()` của server. Không nhận ngày kiểm kê do người dùng nhập, vì kiểm kê đặt tồn tuyệt đối tại thời điểm ghi nhận.
- Tiền kiểm trước mutate (`StockAdjustmentRules`): physical trong miền và scale ≤ 4; `OnHandQuantity` hiện tại trong miền decimal(18,4) có dấu và scale ≤ 4; `|delta| ≤ 99999999999999.9999`; khi định giá: WAC trong `0..99999999999999.9999` và Amount làm tròn ≤ `9999999999999999.99`. Vi phạm → 400 `InventoryItem.AdjustmentValueOutOfRange`. Không dùng exception điều khiển lỗi số học dự kiến.

### 13.4 Concurrency và audit nguyên tử

- Trình tự: validation → vườn/OwnerId → item cùng vườn (`GetForUpdateAsync` với token client) → so `rowVersion` → loại → `Retired` → tiền kiểm → từ chối delta = 0 → `AdjustStock` → `ChangeHistory` → UoW. Mọi lần ghi thành công đều đổi `OnHandQuantity`, nên SQL luôn có UPDATE kèm kiểm `rowVersion`. Không nạp toàn bộ movement cũ.
- Version cũ, replay cùng version sau thành công, hoặc race khi lưu → 409 `Common.ConcurrencyConflict`. Không tự retry, không idempotency key.
- Audit: `EntityType = InventoryItem`, `Action = Update`, `ChangedFields = OnHandQuantity`; OldValues `{OnHandQuantity}`; NewValues `{OnHandQuantity, AdjustmentMovementId, Delta, Reason, UnitPrice, Amount}`; cột `Reason` = tên enum lý do; `ChangedBy = ICurrentUser.Id`, `ActorType = User`, `ChangedAt` server; IP chỉ qua `clientIp` từ `IClientIpProvider` (ADR-022), không chép vào JSON/Note/log. Note không chép vào audit.
- Handler không gọi `SaveChanges`; UoW lưu item, movement, history trong một transaction; lỗi concurrency hoặc ghi audit không để lại thay đổi một phần.
- Không migration, package, repository mới hoặc sửa Domain `AdjustStock`/`InventoryMovement`. Bổ sung: enum `StockAdjustmentReason` (Domain/Enums), mã `InventoryItem.AdjustmentValueOutOfRange` và `InventoryItem.AdjustmentNoChange` (Domain), command/validator/rules/handler, request/action và metadata OpenAPI.

### 13.5 Lỗi công khai

- 400 validation `Common.ValidationFailed`: dùng lại `InventoryItem.OrchardId.Required`, `Id.Required`, `RowVersion.Required|InvalidFormat`, `Note.TooLong`; thêm 5 mã `InventoryItem.PhysicalQuantity.Required|OutOfRange`, `InventoryItem.Reason.Required|InvalidValue`, `InventoryItem.Note.RequiredForOtherReason`. Binding sai kiểu/JSON theo pipeline hiện hữu (`Common.InvalidJsonFormat`, `Common.InvalidInputType`).
- 400 nghiệp vụ: `InventoryItem.InvalidItemType`, `InventoryItem.AdjustmentValueOutOfRange` (mới), `InventoryItem.AdjustmentNoChange` (mới). `AdjustmentReasonRequired`, `NegativePhysicalCount` của Domain là lớp phòng thủ sau validator.
- 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 `MemberOrchard.NotFound`, `InventoryItem.NotFound`; 409 `Common.ConcurrencyConflict`, `InventoryItem.ItemRetired`; 415 `Common.UnsupportedMediaType`; 500 `Common.UnexpectedError` qua handler toàn cục.

### 13.6 Tiêu chí kiểm chứng

Ma trận TC71-01…14 của plan là tiêu chí đi kèm mục này: tăng/giảm với SQL fresh reload; khớp sổ (delta = 0) bị từ chối không ghi; định giá WAC/null và WAC không đổi; validation, binding, enum, `Other` thiếu note; phân quyền và actor không giả mạo được; công cụ/`Retired`/tham chiếu inactive; tồn âm và khả dụng âm; guard miền giá trị; stale/replay; race thật bằng barrier hai request; fault SQL trước commit rollback cả item/movement/audit; audit dùng giờ server, lý do, ClientIp; metadata validator; oracle OpenAPI chỉ thêm operation UC-071. Build 0 warning; Architecture/contract chỉ bổ sung, giữ assertion cũ.

---

## 14. Bổ sung tầng Application/API — UC-072 Record Tool Status Change (v1.5.0, 2026-11-10)

> Người dùng chốt D1–D12 của plan `.sdd/plans/2026-11-10-uc072-tool-status-update.md` ngày 2026-11-10. Claude soạn mục này trước khi Gemini code; APPROVED là thiết kế đã duyệt, không là nghiệm thu implementation. Nguồn: SRS UC 1.72, GBR-82/98/99; SDS §10.9 Figure 4.94.

### 14.1 Actor, quyền và phạm vi

- THE API SHALL yêu cầu JWT và role `OrchardOwner`; actor SHALL lấy duy nhất từ `ICurrentUser`. Anonymous → 401, role khác → 403.
- THE handler SHALL kiểm vườn trước item: vườn không tồn tại hoặc `OwnerId != currentUser.Id` → 404 `MemberOrchard.NotFound`; item không tồn tại hoặc khác vườn → 404 `InventoryItem.NotFound`. Không lộ pool trước khi kiểm quyền.
- THE hệ thống SHALL chỉ nhận công cụ `ReusableTool` (vật tư → 400 `InventoryItem.InvalidItemType`).
- WHILE item ở trạng thái `Retired` (`InventoryItem.Status`), THE hệ thống SHALL từ chối với 409 `InventoryItem.ItemRetired` (kích hoạt lại qua UC-068). Đây là phê duyệt tường minh theo ghi chú ranh giới §6.1; trường hợp "thu hồi công cụ đang mượn" nêu ở đó không thuộc UC-072 vì pool `Reserved` không mở cho thao tác tay (§14.3). Vườn `Inactive` hoặc đơn vị đã gắn nay ngưng dùng SHALL không chặn.
- Pool `RetiredQuantity` là trạng thái số lượng, độc lập với `InventoryItem.Status`: chuyển số lượng vào pool Retired SHALL không đổi `Status`, kể cả khi mọi chiếc đã ở pool Retired.
- Ngoài phạm vi: chuyển tay vào/ra pool `Reserved` (chỉ CareTask giữ chỗ/trả/đối soát thay đổi pool này), lịch sử biến động (UC-073), nhiều item hoặc nhiều cặp trạng thái trong một request, FE.

### 14.2 Hợp đồng API

| Method + route | operationId | Thành công |
| --- | --- | --- |
| `POST /api/orchards/{orchardId}/inventory-items/{itemId}/tool-status-changes` | `InventoryItems_RecordToolStatusChange` | 200, body rỗng, không `Location` |

| Field body | Quy tắc |
| --- | --- |
| `quantity` | Bắt buộc, JSON integer (`int`), `> 0` (UC-072 alt 2). Số thập phân, chuỗi hoặc vượt `int` → lỗi binding hiện hữu (`Common.InvalidInputType`, ADR-016 §4). |
| `fromStatus` | Bắt buộc, enum string `ToolStatusTransitionPool`: `Available`, `Damaged`, `Lost`, `Retired`. `Reserved`, `InUse` hoặc giá trị lạ không thuộc contract. |
| `toStatus` | Bắt buộc, cùng enum. |
| `note` | Tùy chọn; trim, tối đa 500 ký tự sau trim, khoảng trắng → null. |
| `rowVersion` | Bắt buộc, base64 đúng 8 byte. |

Enum `ToolStatusTransitionPool` (Domain/Enums) là enum công khai riêng của UC-072; handler ánh xạ tường minh từng giá trị sang `ToolStatus` cùng tên (không ép kiểu số). `ToolStatus` (có `Reserved` và `InUse` trùng nghĩa) không xuất hiện trên contract. Route IDs là đối tượng đích. Body không có thời điểm, actor, pool hay giá; trường gửi thêm không được dùng làm actor/state. Client tải lại GET UC-068 để lấy 5 pool và `rowVersion` mới. Lệch SDS: SDS dùng `/api/inventoryitems/{id}/tool-status`, không có `rowVersion`, và trả 409 `InsufficientQuantity` khi pool nguồn không đủ; repo theo route orchard, concurrency như UC-068…071 và mã Domain hiện hữu (§14.5).

### 14.3 Ma trận chuyển, ghi pool, thời gian và chi phí

- Cặp hợp lệ qua API (7): `Available → Damaged`, `Available → Lost`, `Available → Retired`, `Damaged → Available`, `Damaged → Retired`, `Lost → Available`, `Lost → Retired`. Mọi cặp khác trong 4 giá trị (`Damaged ↔ Lost`, `Retired → *`, `from = to`) → 400 `InventoryItem.InvalidTransition`. Pool Retired là điểm cuối, không đảo ngược.
- **Thay đổi Domain (v1.5.0):** `InventoryItem.UpdateToolStatus` SHALL chấp nhận `Lost → Available` (tìm lại được; SRS UC 1.72 "usable again"). Các cặp khác của ma trận Domain giữ nguyên, kể cả các cặp có `Reserved` mà CareTask dùng. Ma trận kiểm ở Domain là nguồn duy nhất; validator không lặp lại ma trận.
- WHEN request hợp lệ, THE hệ thống SHALL gọi `UpdateToolStatus(from, to, quantity, movementDate, note)`: pool nguồn giảm `quantity`, pool đích tăng `quantity`; pool còn lại, `ReservedQuantity`, `OnHandQuantity`, `WeightedAverageCost` không đổi; đúng một movement `ToolStatusChange`, `SourceType = StockCorrection`, `SourceReferenceId = null`, `Quantity = quantity`, `FromToolStatus`/`ToToolStatus` theo giá trị đã ánh xạ, `Reason`/`UnitPrice`/`Amount` null, `Note` đã trim/null.
- WHERE `quantity` lớn hơn pool nguồn, THE hệ thống SHALL từ chối với 400 `InventoryItem.InsufficientSourcePool` và giữ nguyên mọi pool. Chuyển hết pool nguồn về 0 là hợp lệ.
- Tiền kiểm trước mutate (`ToolStatusChangeRules`): pool nguồn và pool đích hiện tại trong `0..99999999999999.9999` với scale ≤ 4; `poolĐích + quantity ≤ 99999999999999.9999`. Vi phạm → 400 `InventoryItem.ToolStatusValueOutOfRange`. Rules không kiểm thiếu nguồn (để Domain trả `InsufficientSourcePool`) và không chặn pool có phần thập phân sẵn có.
- `MovementDate` = `ChangedAt` = `TimeProvider.GetUtcNow()` của server. Không nhận thời điểm do người dùng nhập, vì pool là trạng thái hiện tại và movement ghi lùi sẽ đứng trước các biến động đã xảy ra trên cùng pool.
- THE hệ thống SHALL không tạo `OperationalExpense`, không khấu hao, không chi phí sử dụng công cụ, không đụng `ToolPurchase` (GBR-99).

### 14.4 Concurrency và audit nguyên tử

- Trình tự: validation → vườn/OwnerId → item cùng vườn (`GetForUpdateAsync` với token client) → so `rowVersion` → loại → `Retired` → ánh xạ enum → tiền kiểm → `UpdateToolStatus` → `ChangeHistory` → UoW. Không nạp toàn bộ movement cũ.
- Vì `from ≠ to` và `quantity > 0`, mọi lần ghi thành công đổi đúng hai cột pool, nên SQL luôn có UPDATE kèm kiểm `rowVersion` và `rowVersion` luôn đổi. Version cũ, replay cùng version sau thành công, hoặc race khi lưu → 409 `Common.ConcurrencyConflict`. Không tự retry, không idempotency key.
- Audit: `EntityType = InventoryItem`, `Action = Update`, `ChangedFields` = tên cột pool nguồn và đích theo thứ tự đó, phân cách dấu phẩy (vd. `AvailableQuantity,DamagedQuantity`); OldValues `{<cột nguồn>, <cột đích>}`; NewValues `{<cột nguồn>, <cột đích>, ToolStatusMovementId, FromStatus, ToStatus, Quantity}`; cột `Reason` null; `ChangedBy = ICurrentUser.Id`, `ActorType = User`, `ChangedAt` server; IP chỉ qua `clientIp` từ `IClientIpProvider` (ADR-022), không chép vào JSON/Note/log. Note không chép vào audit.
- Handler không gọi `SaveChanges`; UoW lưu item, movement, history trong một transaction; lỗi concurrency hoặc ghi audit không để lại thay đổi một phần.
- Không migration, package, repository mới; không sửa `InventoryMovement`, CareTask hay `TaskResourceInventoryPlan`. Bổ sung: enum `ToolStatusTransitionPool`, mã `InventoryItem.ToolStatusValueOutOfRange` (Domain), nhánh `Lost → Available` trong ma trận Domain, command/validator/rules/handler, request/action và metadata OpenAPI.

### 14.5 Lỗi công khai

- 400 validation `Common.ValidationFailed`: dùng lại `InventoryItem.OrchardId.Required`, `Id.Required`, `RowVersion.Required|InvalidFormat`, `Quantity.Required|OutOfRange`, `Note.TooLong`; thêm 4 mã `InventoryItem.FromStatus.Required|InvalidValue`, `InventoryItem.ToStatus.Required|InvalidValue`. Binding sai kiểu/JSON theo pipeline hiện hữu (`Common.InvalidJsonFormat`, `Common.InvalidInputType`).
- 400 nghiệp vụ: `InventoryItem.InvalidItemType`, `InventoryItem.InvalidTransition`, `InventoryItem.InsufficientSourcePool`, `InventoryItem.ToolStatusValueOutOfRange` (mới). `InvalidToolQuantity` của Domain là lớp phòng thủ sau validator. `InsufficientSourcePool` giữ loại Validation (400) vì đã là contract của các endpoint CareTask; lệch SDS (409) được chấp nhận.
- 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 `MemberOrchard.NotFound`, `InventoryItem.NotFound`; 409 `Common.ConcurrencyConflict`, `InventoryItem.ItemRetired`; 415 `Common.UnsupportedMediaType`; 500 `Common.UnexpectedError` qua handler toàn cục.

### 14.6 Tiêu chí kiểm chứng

Ma trận TC72-01…15 của plan là tiêu chí đi kèm mục này: mỗi cặp hợp lệ với SQL fresh reload và `rowVersion` đổi; chuyển hết pool nguồn; thiếu pool nguồn; cặp không hợp lệ; validation, binding, enum ngoài contract (`Reserved`, `InUse`); note; phân quyền và actor không giả mạo được; vật tư/`Retired`/tham chiếu inactive; stale/replay; race thật bằng barrier hai request; fault SQL trước commit rollback cả item/movement/audit; guard miền giá trị; audit dùng giờ server, cột pool, ClientIp; chi phí và pool Reserved của CareTask không đổi; oracle OpenAPI chỉ thêm operation UC-072. Build 0 warning; Architecture/contract chỉ bổ sung, giữ assertion cũ; Domain test chỉ đổi kỳ vọng `Lost → Available`.

---

## 15. Bổ sung tầng Application/API — UC-073 View Inventory Status and Movement History (v1.6.0, 2026-11-10)

> Người dùng chốt D1–D10 của plan `.sdd/plans/2026-11-10-uc073-inventory-status-movement-history.md` ngày 2026-11-10. Claude soạn mục này trước khi Gemini code; APPROVED là thiết kế đã duyệt, không là nghiệm thu implementation. Nguồn: SRS UC 1.73, màn hình 3.36, GBR-81/87/91/98/102; SDS §10.10 Figure 4.95.

### 15.1 Actor, quyền và phạm vi

- THE API SHALL yêu cầu JWT và role `OrchardOwner`; actor SHALL lấy duy nhất từ `ICurrentUser`. Anonymous → 401, role khác (kể cả `CooperativeRepresentative`, GBR-102) → 403.
- THE handler SHALL kiểm vườn trước item: vườn không tồn tại hoặc `OwnerId != currentUser.Id` → 404 `MemberOrchard.NotFound` (không phân biệt hai trường hợp); item không tồn tại hoặc khác vườn → 404 `InventoryItem.NotFound`. Không trả biến động nào trước khi kiểm quyền.
- **Tình trạng kho (SRS bước 1–3)** SHALL dùng lại `GET /api/orchards/{orchardId}/inventory-items` và `GET …/{itemId}` của §10.3, không đổi contract: vật tư có `onHandQuantity`, `reservedQuantity`, `availableQuantity` (= tồn − giữ chỗ, được phép âm); công cụ có 5 pool. Client tự chỉ ra thiếu hụt (`availableQuantity < 0`) và tồn âm (`onHandQuantity < 0`, GBR-91); "chưa có mặt hàng" là `metadata.totalCount = 0`. Backend không thêm field cảnh báo hay bộ lọc cảnh báo.
- **Lịch sử biến động (SRS bước 4–5)** SHALL trả mọi loại biến động đang lưu của đúng một item (`Receipt`, `ToolPurchase`, `Reservation`, `Release`, `Consumption`, `Return`, `Adjustment`, `ToolStatusChange`), không lọc theo loại.
- WHILE item ở trạng thái `Retired`, THE hệ thống SHALL vẫn cho xem lịch sử (lịch sử được bảo toàn, §3). Vườn `Inactive` SHALL không chặn.
- THE use case SHALL chỉ đọc: không ghi `InventoryItem`, `InventoryMovement`, `ChangeHistory`; không qua UoW.
- Ngoài phạm vi: lọc theo loại biến động, số dư luỹ kế từng dòng, xuất file, lịch sử nhiều item một lần, quyền đọc cho HTX, FE.

### 15.2 Hợp đồng API

| Method + route | operationId | Thành công |
| --- | --- | --- |
| `GET /api/orchards/{orchardId}/inventory-items/{itemId}/movements` | `InventoryItems_GetMovements` | 200 `PaginatedList<InventoryMovementDto>` (`items` + `metadata`) |

| Query string | Quy tắc |
| --- | --- |
| `fromDate` | Tùy chọn, `yyyy-MM-dd` (`DateOnly`), ngày theo giờ Việt Nam, tính cả ngày này. Trong `2000-01-01 … 2100-12-31`. |
| `toDate` | Tùy chọn, cùng định dạng và khoảng; tính cả ngày này; `toDate ≥ fromDate` khi có cả hai. |
| `pageNumber` | Mặc định 1; `≥ 1`; offset không vượt `int.MaxValue`. |
| `pageSize` | Mặc định 20; `1 … 100`. |

`InventoryMovementDto`: `id`, `movementType` (`MovementType`), `movementDate` (ISO 8601 có offset, UTC), `quantity`, `packageQuantity`, `unitPrice`, `amount`, `sourceType` (`MovementSourceType`), `sourceReferenceId`, `fromToolStatus`, `toToolStatus` (`ToolStatus`, nullable), `reason`, `note`. Giá trị trả nguyên như đã lưu: `quantity` của `Adjustment` là delta **có dấu**, các loại khác là số dương — client suy chiều tăng/giảm từ `movementType`. `unitPrice`/`amount` là dữ liệu riêng của chủ vườn và chỉ chủ vườn gọi được endpoint. `MovementType` (8 giá trị) và `ToolStatus` (6 giá trị, gồm `Reserved` và `InUse`) trở thành enum công khai trên DTO **đọc**; enum ghi của UC-072 vẫn là `ToolStatusTransitionPool` (§14.2). Backend không đổi `movementDate` sang giờ Việt Nam. Lệch SDS: SDS dùng `/api/inventoryitems` và trả biến động trong DTO chi tiết item (`?from&to`), không phân trang; repo theo route orchard, giữ nguyên GET item của UC-068 và mở endpoint riêng có phân trang vì lịch sử tăng không giới hạn.

### 15.3 Khoảng ngày, thứ tự và phân trang

- WHEN có `fromDate`, THE hệ thống SHALL lọc `MovementDate >= 00:00 ngày fromDate theo giờ Việt Nam`; WHEN có `toDate`, THE hệ thống SHALL lọc `MovementDate < 00:00 ngày (toDate + 1) theo giờ Việt Nam` (ADR-010). Thiếu một đầu là khoảng mở; thiếu cả hai là toàn bộ lịch sử. Mốc đổi qua hằng số múi giờ dùng chung (`VietnamTime`); so sánh `>=`/`<`, không gọi hàm trên cột.
- THE hệ thống SHALL sắp xếp tăng dần theo `MovementDate`, rồi `Id` làm khoá phụ để phân trang ổn định. Biến động trùng đúng một mốc thời gian xếp theo `Id` (bảng không có cột thứ tự ghi; thứ tự này ổn định nhưng không phản ánh thứ tự ghi).
- Truy vấn SHALL lọc đồng thời `InventoryItemId == itemId` và item thuộc `orchardId`; lọc, sắp xếp, phân trang và projection sang DTO thực hiện tại database (ADR-001b).
- Không migration, không index mới (dùng index `InventoryItemId` hiện có), không package.

### 15.4 Lỗi công khai

- 400 validation `Common.ValidationFailed`: dùng lại `InventoryItem.OrchardId.Required`, `InventoryItem.Id.Required`, `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`; thêm 3 mã `InventoryItem.FromDate.OutOfRange`, `InventoryItem.ToDate.OutOfRange`, `InventoryItem.ToDate.BeforeFromDate` (field `toDate`; chỉ báo khi cả hai ngày đều trong khoảng hỗ trợ). Giá trị query sai kiểu (ngày sai định dạng, số trang không phải số) theo pipeline binding hiện hữu (`Common.InvalidInputType`).
- 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 `MemberOrchard.NotFound`, `InventoryItem.NotFound`; 500 `Common.UnexpectedError` qua handler toàn cục. Không có 409, không có 415 (GET không có body). Không mã Domain mới.

### 15.5 Tiêu chí kiểm chứng

Ma trận IT-UC073-01…23 của plan (mục "Báo cáo integration test") là tiêu chí đi kèm mục này: số lượng theo trạng thái của vật tư và công cụ; tồn âm và khả dụng âm trả nguyên; vườn chưa có mặt hàng; lịch sử vật tư và công cụ đúng field, đúng thứ tự; biên ngày theo giờ Việt Nam tính cả hai đầu; khoảng mở và khoảng một ngày; phân trang ổn định khi trùng mốc thời gian; item chưa có biến động, khoảng không có biến động, item `Retired`; không lẫn biến động của item khác; không đổi dữ liệu; validation khoảng ngày, binding và phân trang; 401/403/404 không lộ tồn tại; oracle OpenAPI chỉ thêm operation UC-073. Unit test: handler (mỗi nhánh lỗi, đổi ngày VN sang mốc UTC, truyền cancellation), validator (mọi rule có mã), `VietnamTime`. Build 0 warning; Architecture/contract chỉ bổ sung, giữ assertion cũ.

---

## 16. Bổ sung tầng Application/API — UC-074 Record Task Labor Cost (v1.7.0, 2026-11-11)

> Người dùng chốt D1–D11 của plan `.sdd/plans/2026-11-10-uc074-task-labor-cost.md` ngày 2026-11-11. Claude soạn mục này trước khi Gemini code; APPROVED là thiết kế đã duyệt, không là nghiệm thu implementation. Nguồn: SRS UC 1.74, màn hình Care Task Detail, GBR-13/63/100/102; SDS §10.11 Figure 4.96. Đây là API đầu tiên của aggregate `CareTask`; mọi API CareTask khác vẫn hoãn theo `feat-care-task` §8.

### 16.1 Actor, quyền và phạm vi

- THE API SHALL yêu cầu JWT và role `OrchardOwner`; actor SHALL lấy duy nhất từ `ICurrentUser`. Anonymous → 401, role khác (kể cả `CooperativeRepresentative`, GBR-102) → 403. Nhân công thời vụ không có tài khoản hay role nào gọi được hai endpoint này; không endpoint nào dành cho nhân công trả chi phí (GBR-63).
- THE handler SHALL kiểm vườn trước task: vườn không tồn tại hoặc `OwnerId != currentUser.Id` → 404 `MemberOrchard.NotFound` (không phân biệt hai trường hợp); task không tồn tại hoặc khác vườn → 404 `CareTask.NotFound`. Không trả hay ghi dữ liệu nào trước khi kiểm quyền.
- THE hệ thống SHALL cho ghi/sửa chi phí khi task ở `Completed` hoặc `Verified`, cho cả `RoutineCare` và `Corrective`. WHILE task ở `Scheduled`, `InProgress` hoặc `Cancelled`, THE hệ thống SHALL từ chối với 409 `CareTask.LaborCostNotAllowed` (SRS Alt 4.2). Vườn `Inactive` SHALL không chặn.
- **Ngoại lệ được duyệt đối với `feat-care-task` §3:** quy tắc "WHILE `Completed` chỉ cho Verify/Rework" và "WHILE `Verified` khoá bất biến toàn bộ thông tin công việc" SHALL không áp dụng cho `TotalLaborCost` và `LaborCostNote`: đây là dữ liệu chi phí của chủ vườn, không phải thông tin thi công, và SRS UC 1.74 lấy `Completed`/`Verified` làm tiền điều kiện. Mọi field khác của task giữ nguyên quy tắc khoá.
- Task bị yêu cầu làm lại (`Completed → InProgress`) sau khi đã ghi chi phí: giá trị đã ghi giữ nguyên trong DB; lệnh ghi bị chặn cho tới khi task `Completed` lại. `CareTask.Verify(…, totalLaborCost)` không đổi hành vi.
- GET SHALL trả 200 cho task ở mọi trạng thái (client dựa vào `status`); GET không ghi dữ liệu và không qua UoW.
- Ngoài phạm vi: lịch sử các lần sửa qua API, xoá chi phí về "chưa ghi", ghi nhiều task một lần, tính lương/đơn giá theo nhân công (GBR-100), API tổng hợp chi phí (UC-076), FE. Danh sách task đã thực hiện (lối vào UC-074): mở ở §17 (v1.8.0).

### 16.2 Hợp đồng API

| Method + route | operationId | Thành công |
| --- | --- | --- |
| `GET /api/orchards/{orchardId}/care-tasks/{taskId}/labor-cost` | `CareTasks_GetLaborCost` | 200 `TaskLaborCostDto` |
| `PUT /api/orchards/{orchardId}/care-tasks/{taskId}/labor-cost` | `CareTasks_RecordLaborCost` | 200, body rỗng, không `Location` |

`TaskLaborCostDto`: `taskId`, `taskType` (`CareTaskType`), `status` (`CareTaskStatus`), `executionMethod` (`CareTaskExecutionMethod`: `Personal`, `Worker` — enum công khai mới), `executionDate` (`yyyy-MM-dd`), `startedAt`, `completedAt`, `verifiedAt` (ISO 8601 có offset, nullable; "work period" là `startedAt` → `completedAt`; backend không đổi sang giờ Việt Nam), `workers` (`TaskLaborCostWorkerDto[]`: `workerId`, `name`, `joinedAt`, `completedAt`; xếp theo `joinedAt` rồi `workerId`; task `Personal` trả mảng rỗng; không trả số điện thoại), `totalLaborCost` (number, `null` = chưa ghi), `laborCostNote` (nullable), `rowVersion` (base64).

| Field body PUT | Quy tắc |
| --- | --- |
| `totalLaborCost` | Bắt buộc, JSON number, `0 … 9999999999999999.99`, tối đa 2 chữ số thập phân. Số dạng chuỗi → lỗi binding hiện hữu (`Common.InvalidInputType`). |
| `laborCostNote` | Tùy chọn; trim, tối đa 500 ký tự sau trim, khoảng trắng → null. |
| `correctionReason` | Bắt buộc (không rỗng sau trim) **khi task đã có chi phí**; trim, tối đa 500 ký tự. Khi ghi lần đầu: không cần, gửi kèm thì bỏ qua và không lưu. |
| `rowVersion` | Bắt buộc, base64 đúng 8 byte (`CareTasks.RowVersion`). |

Route IDs là đối tượng đích. Body không có thời điểm hay actor; trường gửi thêm không được dùng làm actor/state. Sau PUT client gọi lại GET để lấy `rowVersion` mới. Lệch SDS: SDS dùng `/api/costs/labor/{careTaskId}` trên `CostsController`, không có `rowVersion`; repo theo route orchard và concurrency như UC-068…072.

### 16.3 Quy tắc tiền, ghi lần đầu, sửa và ghi chú

- Tiền là VND `decimal(18,2)` (ADR-019). THE hệ thống SHALL không làm tròn: giá trị quá 2 chữ số thập phân, âm hoặc vượt trần bị từ chối. `0` hợp lệ và là "đã ghi 0 đồng", khác `null` = "chưa ghi" (các truy vấn tổng hợp hiện hữu đã phân biệt hai trạng thái này).
- THE hệ thống SHALL ghi **một tổng cho mỗi task**; không tính lương, không chia theo nhân công, không đơn giá × ngày công (GBR-100).
- WHEN `TotalLaborCost` của task là `null`, THE lệnh SHALL là ghi lần đầu: gán `TotalLaborCost`, `LaborCostNote`.
- WHEN `TotalLaborCost` đã có giá trị (kể cả giá trị gán lúc `Verify`), THE lệnh SHALL là **sửa** (SRS Alt 1.1): thiếu `correctionReason` → 400 `CareTask.LaborCostCorrectionReasonRequired`; số tiền **và** ghi chú (sau chuẩn hoá) đều bằng giá trị hiện tại → 400 `CareTask.LaborCostUnchanged` và không ghi gì; ngược lại ghi đè giá trị mới và giữ giá trị cũ trong lịch sử (§16.4). Sửa chỉ ghi chú cũng là sửa và cần lý do.
- Toàn bộ quy tắc trên nằm trong `CareTask.RecordLaborCost(totalLaborCost, laborCostNote, correctionReason)` theo thứ tự: chuẩn hoá chuỗi → miền giá trị (`CareTask.InvalidLaborCost`, lớp phòng thủ sau validator) → trạng thái (`LaborCostNotAllowed`) → lý do sửa → không đổi → gán. Method không đổi `Status` hay field nào khác; validator không lặp lại quy tắc phụ thuộc trạng thái.
- Postcondition (UC-076): không mở API tổng hợp mới. Các truy vấn hiện hữu đọc `TotalLaborCost` của task `Completed`/`Verified` nên giá trị vừa ghi tự vào tổng; kiểm bằng `GET /api/dashboards/orchard-operational`.

### 16.4 Persistence, concurrency và audit nguyên tử

- **Thay đổi persistence (v1.7.0):** thêm cột `CareTasks.LaborCostNote nvarchar(500) NULL` bằng migration mới chỉ `AddColumn` (không sửa migration cũ, không đổi dữ liệu hiện có). `TotalLaborCost decimal(18,2) NULL` và CHECK `>= 0` giữ nguyên. Thêm `ICareTaskRepository.GetForUpdateAsync(id, originalRowVersion)` (gán `OriginalValue` của `RowVersion` tại Infrastructure) và đường đọc `ICareTaskQueries.GetLaborCostAsync(orchardId, taskId)` (lọc đồng thời `Id` và `MemberOrchardId`, projection sang DTO tại database).
- Trình tự PUT: validation → vườn/`OwnerId` → task cùng vườn (`GetForUpdateAsync` với token client) → so `rowVersion` → chụp giá trị cũ → `RecordLaborCost` → `ChangeHistory` → UoW. Trình tự GET: validation → vườn thuộc chủ → đọc DTO.
- Mọi lần ghi thành công đổi ít nhất một cột của `CareTasks` (§16.3 từ chối "không đổi"), nên SQL luôn có UPDATE kèm kiểm `rowVersion` và `rowVersion` luôn đổi. Version cũ, replay cùng body sau thành công, hoặc race khi lưu → 409 `Common.ConcurrencyConflict`. Không tự retry, không idempotency key.
- "Giữ số cũ" (GBR-13) bằng `ChangeHistory` ghi chủ động (ADR-021), mỗi lần ghi/sửa một dòng: `EntityType = CareTask`, `Action = Update`, `ChangedFields = "TotalLaborCost,LaborCostNote"`; OldValues `{TotalLaborCost, LaborCostNote}` trước khi đổi (lần đầu `null`); NewValues cùng hai khoá với giá trị đã lưu; cột `Reason` = lý do sửa đã trim (lần đầu `null`); `ChangedBy = ICurrentUser.Id`, `ActorType = User`, `ChangedAt = TimeProvider.GetUtcNow()` của server (ADR-010); IP chỉ qua `clientIp` từ `IClientIpProvider` (ADR-022), không chép vào JSON/ghi chú/log. Không thêm giá trị `Action` mới.
- Handler không gọi `SaveChanges`; UoW lưu task và history trong một transaction; lỗi concurrency hoặc lỗi ghi audit không để lại thay đổi một phần.
- Không package; không sửa `Verify`, `ChangeHistory`, truy vấn dashboard hay endpoint cũ.

### 16.5 Lỗi công khai

- 400 validation `Common.ValidationFailed`, 8 mã mới: `CareTask.OrchardId.Required`, `CareTask.Id.Required` (field `taskId`), `CareTask.TotalLaborCost.Required`, `CareTask.TotalLaborCost.OutOfRange`, `CareTask.LaborCostNote.TooLong`, `CareTask.CorrectionReason.TooLong`, `CareTask.RowVersion.Required`, `CareTask.RowVersion.InvalidFormat` (GET chỉ dùng hai mã đầu). Binding sai kiểu/JSON theo pipeline hiện hữu (`Common.InvalidJsonFormat`, `Common.InvalidInputType`).
- 400 nghiệp vụ (mới): `CareTask.LaborCostCorrectionReasonRequired`, `CareTask.LaborCostUnchanged`, `CareTask.InvalidLaborCost`.
- 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 `MemberOrchard.NotFound`, `CareTask.NotFound`; 409 `CareTask.LaborCostNotAllowed` (mới), `Common.ConcurrencyConflict` (chỉ PUT); 415 `Common.UnsupportedMediaType` (chỉ PUT); 500 `Common.UnexpectedError` qua handler toàn cục.
- Lệch SDS: SDS trả 409 `LaborCostNotAllowed` cho cả "sửa thiếu lý do"; repo dùng 400 riêng vì đó là dữ liệu người dùng nhập thiếu và client cần mã riêng để chỉ đúng ô nhập.

### 16.6 Tiêu chí kiểm chứng

Ma trận IT-UC074-01…32 của plan (mục "Báo cáo integration test") là tiêu chí đi kèm mục này: xem task với nhân công và khoảng thời gian làm (task có nhân công, task tự làm, sau khi ghi); ghi cho task chăm sóc `Completed` và task khắc phục `Verified`; số 0; ghi chú tuỳ chọn/trim; postcondition qua dashboard; sửa có lý do giữ số cũ, sửa nhiều lần, thiếu lý do, không đổi, chỉ đổi ghi chú, số gán lúc nghiệm thu; validation số tiền/độ dài/`rowVersion`/binding; task chưa thực hiện và `Cancelled`; 401/403/404 không lộ tồn tại; oracle OpenAPI chỉ thêm 2 operation UC-074; stale/replay; race thật bằng barrier hai request; fault SQL trước commit rollback cả task lẫn audit; audit dùng giờ server, actor từ JWT, ClientIp ở cột riêng. Unit test: Domain (mỗi nhánh của `RecordLaborCost`), handler ghi và đọc (mỗi nhánh lỗi, nội dung history, truyền `rowVersion`/cancellation), validator (mọi rule có mã). Build 0 warning; Architecture/contract/metadata chỉ bổ sung, giữ assertion cũ.

---

## 17. Bổ sung tầng Application/API — Danh sách công việc đã thực hiện cho UC-074 (YC-FE-01, v1.8.0, 2026-11-11)

> Người dùng chốt D0–D10 của plan `.sdd/plans/2026-11-11-ycfe01-executed-care-tasks.md` ngày 2026-11-11 và 3 lựa chọn khi merge `develop` (PR #45). Claude soạn mục này trước khi Gemini code; APPROVED là thiết kế đã duyệt, không là nghiệm thu implementation. Nguồn: SRS UC 1.74 (bước 1–2, tiền điều kiện "task đã thực hiện", Alt 1.1 sửa sau nghiệm thu), GBR-63/102; yêu cầu FE YC-FE-01. Đây không phải UC mới: endpoint là lối vào để chủ vườn chọn task trước khi gọi hai endpoint §16. **Lệch SDS:** SDS §10.11 (Figure 4.96) chỉ có GET/PUT theo `careTaskId`, không có danh sách — bổ sung ngoài SDS.

### 17.1 Actor, quyền và phạm vi

- THE API SHALL yêu cầu JWT và role `OrchardOwner`; actor SHALL lấy duy nhất từ `ICurrentUser`. Anonymous → 401, role khác (kể cả `CooperativeRepresentative`, GBR-102) → 403.
- THE handler SHALL kiểm vườn trước mọi truy vấn task: vườn không tồn tại hoặc `OwnerId != currentUser.Id` → 404 `MemberOrchard.NotFound` (không phân biệt hai trường hợp). Vườn `Inactive` SHALL không chặn.
- THE danh sách SHALL chỉ gồm task của đúng vườn đó ở trạng thái `Completed` hoặc `Verified` ("đã thực hiện", tiền điều kiện SRS UC 1.74), cả `RoutineCare` và `Corrective`.
- THE use case SHALL chỉ đọc: không ghi dữ liệu, không qua UoW. Lọc, đếm, sắp xếp, phân trang và projection sang DTO thực hiện tại database (ADR-001b).
- Quan hệ với `feat-care-task-management-api` (PR #45, `GET /api/care-tasks`): danh sách tổng quát đó giữ nguyên, không có chi phí. Endpoint §17 tách riêng để dữ liệu chi phí riêng của chủ vườn không nằm trong DTO danh sách chung.
- Ngoài phạm vi: trạng thái khác `Completed`/`Verified`, lọc theo vùng/mùa vụ/loại task, tên hay số điện thoại nhân công trong danh sách (xem GET §16), `rowVersion`/`laborCostNote` trong danh sách, xuất file, FE.

### 17.2 Hợp đồng API

| Method + route | operationId | Thành công |
| --- | --- | --- |
| `GET /api/orchards/{orchardId}/care-tasks/executed` | `CareTasks_GetExecutedTasks` | 200 `PaginatedList<ExecutedCareTaskDto>` (`items` + `metadata`) |

| Query string | Quy tắc |
| --- | --- |
| `status` | Tùy chọn, `CareTaskStatus`; bỏ trống = cả `Completed` và `Verified`. Giá trị khác hai giá trị này → `CareTask.Status.InvalidValue`; chuỗi không phải tên enum → `Common.InvalidInputType` (binding). |
| `laborCostRecorded` | Tùy chọn, boolean; bỏ trống = tất cả; `true` = đã ghi chi phí (kể cả `0`); `false` = chưa ghi (`null`). |
| `fromDate`, `toDate` | Tùy chọn, `yyyy-MM-dd` (`DateOnly`), so trên `executionDate`, tính cả hai đầu; trong `2000-01-01 … 2100-12-31`; `fromDate ≤ toDate` khi có cả hai. |
| `pageNumber` | Mặc định 1; `≥ 1`; offset không vượt `int.MaxValue`. |
| `pageSize` | Mặc định 20; `1 … 100`. |

`ExecutedCareTaskDto` (19 field): `taskId`, `taskType` (`CareTaskType`), `status` (`CareTaskStatus`), `executionMethod` (`CareTaskExecutionMethod`), `targetScope` (`CareTaskTargetScope`), `executionDate` (`yyyy-MM-dd`), `completedAt`, `verifiedAt` (ISO 8601 UTC, nullable), `cropSeasonId`, `cropSeasonName` (nullable), `zoneId`, `zoneName` (luôn có), `rowId`, `rowName` (nullable; có khi target là `Row` hoặc `Plant`), `plantId`, `plantPositionCode` (nullable; có khi `Plant`), `targetPlantCount` (nullable; số cây khi `SpecificPlants`), `workerCount` (số nhân công tham gia; `Personal` = 0), `totalLaborCost` (number nullable: `null` = chưa ghi, `0` = đã ghi 0 đồng). Backend không ghép nhãn hiển thị (ADR-015); FE tự dựng nhãn đối tượng từ các field có cấu trúc. Vùng suy theo `targetScope`: `Zone`/`SpecificPlants` qua `TargetZone`; `Row` qua `TargetRow.Zone`; `Plant` qua `TargetPlant.PlantPosition.PlantingRow.Zone`. Không trả tên, số điện thoại nhân công, `rowVersion` hay `laborCostNote`: client gọi GET §16.2 trước khi PUT để có `rowVersion` mới nhất.

Route `executed` cùng tiền tố với hai endpoint §16 (`/api/orchards/{orchardId}/care-tasks/…`) và không trùng `{taskId:guid}`. Trong code, cả ba action nằm trong `CareTasksController` của PR #45 (route gốc `api/care-tasks`) với route tuyệt đối; operationId theo tên route.

### 17.3 Lọc, thứ tự và phân trang

- `executionDate` đã là ngày lịch Việt Nam (`DateOnly`) nên THE hệ thống SHALL so trực tiếp `executionDate >= fromDate` và `executionDate <= toDate`, không đổi mốc UTC (khác §15.3 vì §15 lọc `DateTimeOffset`).
- THE hệ thống SHALL sắp xếp `completedAt` giảm dần, rồi `taskId` giảm dần làm khoá phụ để phân trang ổn định; nghiệm thu không đổi `completedAt` nên thứ tự không nhảy khi task được nghiệm thu.
- Không migration, không index mới (dùng index `MemberOrchardId`, `ExecutionDate` hiện có), không package.

### 17.4 Lỗi công khai

- 400 validation `Common.ValidationFailed`: dùng lại `CareTask.OrchardId.Required` (§16.5), `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`, `CareTask.Status.InvalidValue` và `CareTask.FromDate.GreaterThanToDate` (có sẵn từ PR #45); thêm 2 mã `CareTask.FromDate.OutOfRange`, `CareTask.ToDate.OutOfRange`. Lỗi khoảng ngày đảo ngược chỉ báo khi cả hai ngày trong khoảng hỗ trợ. Giá trị query sai kiểu theo pipeline binding (`Common.InvalidInputType`).
- 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 404 `MemberOrchard.NotFound`; 500 `Common.UnexpectedError` qua handler toàn cục. Không 409, không 415. Không mã Domain mới.
- Nợ kỹ thuật ghi nhận khi merge (người dùng chọn giữ): hai cặp mã cùng nghĩa giữa §16 và PR #45 — `CareTask.OrchardId.Required`/`CareTask.MemberOrchardId.Required`, `CareTask.RowVersion.InvalidFormat`/`CareTask.RowVersion.Invalid`; không đổi mã nào.

### 17.5 Tiêu chí kiểm chứng

Ma trận IT-YCFE01-01…18 của plan là tiêu chí đi kèm: mặc định chỉ `Completed`+`Verified`; lọc từng trạng thái; lọc chi phí phân biệt `null` và `0`; khoảng ngày tính cả hai đầu và khoảng mở; thứ tự và khoá phụ; phân trang 21 task ổn định, `metadata` đúng; field đối tượng đúng cho 4 kiểu target; số nhân công, mùa vụ, không có dữ liệu cá nhân nhân công; vườn chưa có task; không lẫn task vườn khác; không đổi dữ liệu; validation trạng thái/khoảng ngày/phân trang/binding; 401/403/404 không lộ tồn tại; oracle OpenAPI chỉ thêm 1 operation. Unit test: handler (404 trước khi truy vấn, actor từ `ICurrentUser`, truyền nguyên tham số và cancellation), validator (mọi rule có mã). Build 0 warning; Architecture/contract chỉ bổ sung, giữ assertion cũ.

- [ ] **B6 — chưa nghiệm thu:** UC-074: raw JSON/schema dùng zoneId/zoneName, rowId/rowName khi áp dụng, giữ số vị trí và actor scope.

---

## 18. Bổ sung tầng Application/API — UC-075 Record Direct Operational Expense (v1.9.0, 2026-11-11)

> Người dùng chốt D0–D14 của plan `.sdd/plans/2026-11-11-uc075-operational-expense.md` bằng phản hồi "chốt" ngày 2026-11-11. Claude soạn mục này trước khi Gemini code; APPROVED là thiết kế đã duyệt, không là nghiệm thu implementation. Nguồn: SRS UC 1.75 (luồng chính, Alt bước 4.1–4.3, postcondition), màn hình 3.37, GBR-04/101/102; SDS §10.12 Figure 4.97. Mục này **thay thế** các điều khoản §2 (dòng "chính sách chặn ID mồ côi"), §3 (Event + Unwanted về `DeferredTargetNotSupported`), sơ đồ §5 ("Hoãn Batch 4/5") và tiêu chí §7 `…RejectNonNullableDeferredFksInPhase3` — các dòng cũ giữ nguyên kèm ghi chú ⛔.

### 18.1 Actor, quyền và phạm vi

- THE API SHALL yêu cầu JWT và role `OrchardOwner`; actor SHALL lấy duy nhất từ `ICurrentUser`; request SHALL không chứa định danh người dùng. Anonymous → 401, role khác (kể cả `CooperativeRepresentative`, GBR-102) → 403.
- THE handler SHALL kiểm vườn trước mọi thao tác khác: vườn không tồn tại hoặc `OwnerId != currentUser.Id` → 404 `MemberOrchard.NotFound` (không phân biệt hai trường hợp, không ghi gì).
- Trong phạm vi: ghi một khoản chi phí (POST), xem danh sách và chi tiết chi phí của vườn (2 GET chỉ đọc). Ngoài phạm vi: sửa/xoá chi phí, đính kèm hoá đơn, lọc theo đích liên kết, tổng hợp chi phí (UC-076), sổ kế toán (GBR-101), FE.

### 18.2 Hợp đồng API

| Method + route | operationId | Thành công |
| --- | --- | --- |
| `POST /api/orchards/{orchardId}/operational-expenses` | `OperationalExpenses_Create` | 201 + `Location: /api/orchards/{orchardId}/operational-expenses/{id}` + `CreateOperationalExpenseResponseDto { id }` |
| `GET /api/orchards/{orchardId}/operational-expenses` | `OperationalExpenses_GetList` | 200 `PaginatedList<OperationalExpenseDto>` (`items` + `metadata`) |
| `GET /api/orchards/{orchardId}/operational-expenses/{expenseId}` | `OperationalExpenses_GetById` | 200 `OperationalExpenseDto` |

Body POST `CreateOperationalExpenseRequest`: `expenseDate` (`yyyy-MM-dd`), `amount` (number), `category` (`ExpenseCategory`), `note` (string, tuỳ chọn), `relatedCareTaskId`, `relatedZoneId`, `relatedCropSeasonId` (uuid, tuỳ chọn). Không có `rowVersion` (tạo mới).

Query GET danh sách: `fromDate`, `toDate` (tuỳ chọn, `yyyy-MM-dd`, so trực tiếp trên `expenseDate`, tính cả hai đầu, trong `2000-01-01 … 2100-12-31`, `toDate ≥ fromDate` khi có cả hai); `category` (tuỳ chọn, `ExpenseCategory`); `pageNumber` (mặc định 1, `≥ 1`, offset không vượt `int.MaxValue`); `pageSize` (mặc định 20, `1 … 100`). Thứ tự: `expenseDate` giảm dần, rồi `id` giảm dần làm khoá phụ. Lọc, sắp xếp, phân trang và projection tại database (ADR-001b).

`OperationalExpenseDto` (13 field): `id`, `expenseDate`, `amount`, `category`, `note` (nullable), `relatedCareTaskId`, `relatedCareTaskType` (`CareTaskType`, nullable), `relatedCareTaskExecutionDate` (nullable), `relatedZoneId`, `relatedZoneName` (nullable), `relatedCropSeasonId`, `relatedCropSeasonName` (nullable), `rowVersion` (base64). Chi phí của vườn khác hoặc không tồn tại → 404 `OperationalExpense.NotFound`.

`ExpenseCategory` (enum công khai mới, chuỗi): `Transport`, `ExternalService`, `EquipmentRental`, `Other`. **Lệch SRS:** màn hình 3.37 ghi Expense Category là "Text box"; giữ enum 4 giá trị đã duyệt ở §5.3 (UC-076 cần tập phân loại cố định), chi tiết tự do để ở `note`.

### 18.3 Quy tắc trường (POST)

- `expenseDate` bắt buộc; **không** chặn ngày tương lai (Q5), không đặt cận dưới.
- `amount` bắt buộc; `> 0`, `≤ 9999999999999999.99` (trần `decimal(18,2)`), tối đa 2 chữ số thập phân; THE hệ thống SHALL không làm tròn (ADR-019, như §12/§16). Domain giữ `OperationalExpense.InvalidAmount` làm hàng rào.
- `category` bắt buộc; số không thuộc enum → `OperationalExpense.Category.InvalidValue`; chuỗi không phải tên enum → model binding `Common.InvalidInputType`.
- `note` tuỳ chọn, tối đa 500 ký tự sau khi trim; rỗng hoặc toàn khoảng trắng lưu `null`.
- Id liên kết gửi `00000000-0000-0000-0000-000000000000` → `…RelatedCareTaskId.InvalidValue` / `…RelatedZoneId.InvalidValue` / `…RelatedCropSeasonId.InvalidValue`.

### 18.4 Liên kết Task / Zone / Crop Season

- THE request SHALL có **tối đa một** liên kết (Task **hoặc** Zone **hoặc** Crop Season, hoặc không liên kết) — SRS "Task, Zone or Crop Season". Hai liên kết trở lên → 400 `OperationalExpense.RelatedTarget.MultipleNotAllowed`. Lý do: một chi phí gắn cả Task và Crop Season khác mùa vụ của task bị các truy vấn tổng hợp đánh dấu `InconsistentAttribution` và làm tổng chi phí mùa vụ thành `null`.
- WHERE liên kết không tồn tại hoặc thuộc vườn khác, THE hệ thống SHALL trả 404 với mã NotFound của đích — `CareTask.NotFound`, `Zone.NotFound`, `CropSeason.NotFound` — giống nhau cho hai trường hợp, không ghi gì. Thuộc vườn: Task theo `MemberOrchardId`; Zone theo `MemberOrchardId`; Crop Season theo `MemberOrchardId` của Zone chứa mùa vụ (handler nạp Zone của mùa vụ).
- WHERE task liên kết ở trạng thái `Cancelled`, THE hệ thống SHALL trả 409 `OperationalExpense.RelatedCareTaskCancelled` (kiểm trong `OperationalExpense.Create()`). Các trạng thái khác (`Scheduled`, `InProgress`, `Completed`, `Verified`) đều được — chi phí có thể phát sinh trước khi làm.
- Crop Season `Active` và `Closed` đều được liên kết (chứng từ về sau khi đóng mùa). Zone không có trạng thái chặn.
- Các lỗi kiểm cùng vườn còn lại trong `Create()` (`CrossOrchardCareTask`, `CrossOrchardZone`, `CropSeason.CrossOrchardExpense`, `…Required`, `…Mismatch`, `CropSeasonOrchardUnverifiable`) là hàng rào phòng thủ của Domain; qua API không tới được vì handler đã trả 404 trước.

### 18.5 Ghi và audit

- WHEN hợp lệ, THE handler SHALL gọi `OperationalExpense.Create(...)` (truyền entity liên kết đã nạp), thêm vào repository và một `ChangeHistory` (`EntityType = "OperationalExpense"`, `Action = "Create"`, `ChangedFields` = 7 trường, `OldValues = null`, `NewValues` = JSON 7 trường, `ChangedBy = currentUser.Id`, `ActorType = User`, `ChangedAt` từ `TimeProvider`, `ClientIp` qua `IClientIpProvider` ở cột riêng — ADR-021/022). Handler không gọi `SaveChanges`; UoW lưu cả hai trong một transaction. Lỗi trước commit SHALL không để lại chi phí lẫn audit.
- Không migration, không index mới, không package.

### 18.6 Lỗi công khai

- 400 `Common.ValidationFailed` — mã validation mới (`src/Application/Common/Validation/OperationalExpenseValidationCodes.cs`): `OperationalExpense.OrchardId.Required`, `.Id.Required`, `.ExpenseDate.Required`, `.Amount.Required`, `.Amount.OutOfRange`, `.Category.Required`, `.Category.InvalidValue`, `.Note.TooLong`, `.RelatedCareTaskId.InvalidValue`, `.RelatedZoneId.InvalidValue`, `.RelatedCropSeasonId.InvalidValue`, `.RelatedTarget.MultipleNotAllowed`, `.FromDate.OutOfRange`, `.ToDate.OutOfRange`, `.ToDate.BeforeFromDate`; dùng lại `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`; binding `Common.InvalidInputType`, `Common.InvalidJsonFormat`.
- 404: `MemberOrchard.NotFound`, `CareTask.NotFound`, `Zone.NotFound`, `CropSeason.NotFound`, `OperationalExpense.NotFound`. 409: `OperationalExpense.RelatedCareTaskCancelled` (mới). 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 415 cho POST sai media type; 500 qua handler toàn cục.
- Domain (ADR-017): 6 mã đang tạo tại chỗ trong `Create()` chuyển vào `OperationalExpenseErrors` giữ nguyên chuỗi mã và loại `Validation` — `OperationalExpense.RelatedZoneRequired`, `.ZoneMismatch`, `.CrossOrchardZone`, `.RelatedCropSeasonRequired`, `.CropSeasonMismatch`, `.CropSeasonOrchardUnverifiable`. Thứ tự kiểm trong `Create()` không đổi. `OperationalExpense.DeferredTargetNotSupported` giữ trong catalog, không còn được trả về.

### 18.7 Postcondition "được tính vào tổng hợp chi phí (UC-076)"

- Chưa có API tổng hợp UC-076; không mở API mới. Các truy vấn hiện có chỉ cộng chi phí quy được về một mùa vụ (`RelatedCropSeasonId`, hoặc `RelatedCareTask.CropSeasonId`): chi phí gắn Crop Season `Active` phản ánh ở `GET /api/dashboards/orchard-operational`; chi phí gắn Crop Season hoặc gắn Task có mùa vụ phản ánh ở `GET /api/dashboards/records/CropSeason/{seasonId}`.
- Chi phí chỉ gắn Zone hoặc không gắn liên kết **chưa** phản ánh ở tổng hợp nào; chỉ xem được qua GET §18.2. Phản ánh theo Zone/Task/khoảng thời gian là việc của UC-076. Không sửa các truy vấn tổng hợp hiện có.

### 18.8 Lệch SDS §10.12 (Figure 4.97) và tiêu chí kiểm chứng

- Lệch SDS: route theo vườn thay `POST /api/costs/expenses` (`CostsController`); mã 404 tách theo từng đích thay một `OperationalExpenseErrors.LinkNotFound`; kiểm liên kết từng đích qua repository có sẵn thay `AreLinksInOrchardAsync`; **không** đính kèm hoá đơn (`AzureBlobFileStorage`/`Attachment "Bill"`) vì repo chưa có dịch vụ lưu file và SRS UC 1.75 không yêu cầu; thêm 2 GET không có trong SDS.
- Ma trận IT-UC075-01…32 của plan là tiêu chí đi kèm: ghi không liên kết / từng loại liên kết (mùa vụ `Active` và `Closed`, task `Scheduled` và `Completed`) kiểm bằng DbContext mới; ghi chú trim/null; ngày tương lai và số 2 chữ số thập phân lưu đúng; postcondition qua hai truy vấn §18.7; GET chi tiết/danh sách (lọc, thứ tự, phân trang); validation từng mã và binding; liên kết thiếu/khác vườn → 404 cùng shape; task `Cancelled` → 409; 401/403/404 không lộ tồn tại; oracle OpenAPI chỉ thêm 3 operation; rollback khi lỗi trước commit; audit giờ server, actor JWT, IP cột riêng. Unit test: Domain (mã catalog, task Cancelled), validator (mọi rule có mã), handler (mỗi nhánh `Result.Failure`). Mutation RED cho kiểm chủ vườn, kiểm liên kết cùng vườn, kiểm số tiền.

---

## 19. Bổ sung tầng Application/API — UC-076 View Operational Cost Summary (v1.10.0, 2026-11-12)

> Người dùng chốt D0–D15 của plan `.sdd/plans/2026-11-12-uc076-operational-cost-summary.md` bằng phản hồi "chốt" ngày 2026-11-12. Claude soạn mục này trước khi Gemini code; APPROVED là thiết kế đã duyệt, không là nghiệm thu implementation. Nguồn: SRS UC 1.76 (luồng chính, Alt bước 4, postcondition), màn hình 3.37, GBR-90/96/97/99/102/103; SDS §10.13 Figure 4.98. Công thức từng nguồn chi phí **dẫn chiếu** `feat-monitoring-reporting` §3.5 và các ghi chú nguồn `TaskResource` / `CareTask` / `OperationalExpense` / `ToolPurchase` của SPEC đó; mục này không sửa SPEC đó và không sửa các truy vấn dashboard.

### 19.1 Actor, quyền và phạm vi

- THE API SHALL yêu cầu JWT và role `OrchardOwner`; actor SHALL lấy duy nhất từ `ICurrentUser`; request SHALL không chứa định danh người dùng. Anonymous → 401; role khác (kể cả `CooperativeRepresentative`, GBR-102) → 403.
- THE handler SHALL kiểm theo thứ tự: (1) vườn không tồn tại hoặc `OwnerId != currentUser.Id` → 404 `MemberOrchard.NotFound`; (2) khi có `targetId`: đích không tồn tại hoặc thuộc vườn khác → 404 mã của đích (`CareTask.NotFound` theo `CareTask.MemberOrchardId`; `Zone.NotFound` theo `Zone.MemberOrchardId`; `CropSeason.NotFound` theo `MemberOrchardId` của Zone chứa mùa vụ), giống nhau cho hai trường hợp; (3) truy vấn.
- Chỉ đọc (`IQuery`): không qua UoW, không audit, không ghi bất kỳ dữ liệu nào (postcondition SRS).
- Ngoài phạm vi: UC-077 / GBR-104, xuất Excel/PDF, biểu đồ, sửa dashboard, dev seed, phân bổ chi phí chỉ gắn Zone vào mùa vụ, khấu hao công cụ.

### 19.2 Hợp đồng API

| Method + route | operationId | Thành công |
| --- | --- | --- |
| `GET /api/orchards/{orchardId}/operational-cost-summary` | `OperationalCostSummary_Get` | 200 `OperationalCostSummaryDto` |

Query: `scope` (bắt buộc; enum công khai mới `CostSummaryScope`, chuỗi: `Task`, `Zone`, `CropSeason`); `fromDate`, `toDate` (bắt buộc, `yyyy-MM-dd`, tính cả hai đầu, trong `2000-01-01 … 2100-12-31`, `toDate ≥ fromDate`; không giới hạn độ dài kỳ); `targetId` (tuỳ chọn, uuid của task / zone / mùa vụ theo `scope`); `pageNumber` (mặc định 1, `≥ 1`, offset không vượt `int.MaxValue`); `pageSize` (mặc định 20, `1 … 100`).

`OperationalCostSummaryDto`: `scope`, `targetId` (nullable), `fromDate`, `toDate`, `hasCostData`, `allocated` (`CostBreakdownDto`), `unallocated` (`CostBreakdownDto`, nullable — `null` khi có `targetId`), `directExpensesByCategory` (`CategoryAmountDto[]`, luôn đủ 4 phần tử theo thứ tự `Transport`, `ExternalService`, `EquipmentRental`, `Other`, tổng mọi chi phí trực tiếp tính được trong kỳ của vườn — khi có `targetId` chỉ tính chi phí trực tiếp của đích), `toolPurchaseSpending` (nullable), `toolPurchaseCount`, `hasUnknownToolPurchaseAmount`, `rows` (`PaginatedList<CostSummaryRowDto>`: `items` + `metadata`).

`CostBreakdownDto`: `consumableCost`, `laborCost`, `directExpenses`, `estimatedOperationalCost` (nullable), `taskCount`, `unrecordedLaborTaskCount`, `hasUnknownConsumableCost`, `hasUnrecordedLaborCost`, `hasInconsistentAttribution`. `CategoryAmountDto`: `category` (`ExpenseCategory`), `amount`.

`CostSummaryRowDto`: `targetId`; nhãn theo phạm vi (field không thuộc phạm vi = `null`) — Task: `taskType` (`CareTaskType`), `taskStatus` (`CareTaskStatus`), `executionDate`, `zoneId`, `zoneName`, `cropSeasonId`, `cropSeasonName`; Zone: `zoneId`, `zoneName`; CropSeason: `cropSeasonId`, `cropSeasonName`, `cropSeasonStatus` (`CropSeasonStatus`), `startDate`, `endDate`, `zoneId`, `zoneName`; cộng các field của `CostBreakdownDto` (phẳng). Thứ tự dòng: Task `executionDate` giảm dần rồi `targetId` giảm dần; Zone `zoneName` tăng dần rồi `targetId` tăng dần; CropSeason `startDate` giảm dần rồi `targetId` giảm dần.

**Lệch SRS/SDS:** màn hình 3.37 không có ô chọn đích và SDS bước 19 hiển thị "cost by Task, Zone and Crop Season" → không có `targetId` là danh sách mọi đích có chi phí; `targetId` tuỳ chọn và phân trang là bổ sung.

### 19.3 Nguồn chi phí và kỳ (ADR-010)

Mọi nguồn chỉ lấy của vườn `orchardId`.

| Nguồn | Điều kiện tính | Ngày lọc kỳ | Tiền |
| --- | --- | --- | --- |
| Tiêu hao vật tư thực tế | `TaskResources` của task `Verified`, `ActualQuantityUsed > 0` | `CareTask.ExecutionDate ∈ [fromDate, toDate]` | `ActualQuantityUsed × CostBasisAtPosting` |
| Nhân công task | task `Completed` hoặc `Verified` | `CareTask.ExecutionDate ∈ [fromDate, toDate]` | `TotalLaborCost` (null = chưa ghi) |
| Chi phí vận hành trực tiếp | mọi `OperationalExpenses` | `ExpenseDate ∈ [fromDate, toDate]` | `Amount` |
| Tiền mua công cụ (riêng) | `InventoryMovements` loại `ToolPurchase` | `MovementDate ≥ start(fromDate)` và `< start(toDate + 1 ngày)`, `start` = 00:00 giờ Việt Nam quy UTC (`VietnamTime.GetStartOfVietnamDay`) | `Amount` (null = không biết) |

- THE hệ thống SHALL không tính `PlannedQuantity`/`ReservedQuantity`, tiêu hao của task chưa `Verified`, công cụ trả/hỏng/mất, điều chỉnh kho (GBR-96/97), và SHALL không dùng `InventoryMovements` loại `Consumption` (cùng sự kiện với `TaskResources`; dùng cả hai là cộng trùng).
- Một task một ngày (`ExecutionDate`) cho cả tiêu hao và nhân công: không tách một task ra hai kỳ.
- **Ràng buộc FE-04:** tiêu hao chỉ phát sinh trong `CareTask.Verify(...)` (Domain, GBR-90). Khi chưa có API Start / ReportCompletion / Verify (UC-053…058; người phụ trách chưa xác định tại ngày 2026-11-12), trên môi trường thật `consumableCost` luôn = 0. Test dựng task `Verified` bằng method Domain.

### 19.4 Quy chi phí theo phạm vi (GBR-103) và không cộng trùng

Mỗi "dòng chi phí" có đích Task / Zone / Crop Season như sau (Zone của task = `TargetZone ?? TargetRow.Zone ?? TargetPlant.PlantPosition.PlantingRow.Zone`; `SpecificPlants` có `TargetZoneId`):

| Nguồn | Task | Zone | Crop Season |
| --- | --- | --- | --- |
| Task `Completed`/`Verified` T (tiêu hao + nhân công) | T | Zone của T | `T.CropSeasonId` (có thể null) |
| Chi phí gắn Task T | T | Zone của T | `T.CropSeasonId` |
| Chi phí gắn Zone Z | — | Z | — |
| Chi phí gắn Crop Season S | — | `S.ZoneId` | S |
| Chi phí không liên kết | — | — | — |

- WHEN không có `targetId`, THE hệ thống SHALL trả một dòng cho mỗi đích (của `scope`) có ít nhất một dòng chi phí trong kỳ, kể cả dòng 0 đồng chỉ có nhân công chưa ghi. Task scope gồm cả task `Scheduled`/`InProgress`/`Cancelled` khi có chi phí trực tiếp gắn task trong kỳ (chỉ có phần `directExpenses`). Mùa vụ `Active` và `Closed` đều có dòng.
- WHEN có `targetId`, THE hệ thống SHALL trả tối đa một dòng (0 dòng nếu đích không có chi phí trong kỳ, vẫn 200).
- `allocated` = tổng của **mọi** dòng (không phụ thuộc trang). `unallocated` = các dòng chi phí không có đích ở `scope` đang xem: Task scope — chi phí gắn Zone / Crop Season / không liên kết; Zone scope — chi phí không liên kết; CropSeason scope — task không có mùa vụ, chi phí gắn Zone, chi phí không liên kết, chi phí gắn task không có mùa vụ.
- **Bất biến:** với cùng vườn và kỳ, không `targetId`, `allocated + unallocated` (từng thành phần tiền, `taskCount`, `unrecordedLaborTaskCount`) bằng nhau ở cả ba phạm vi — mỗi khoản vào đúng một chỗ.
- THE hệ thống SHALL không phân bổ chi phí chỉ gắn Zone hoặc không liên kết vào mùa vụ (monitoring-reporting §3.5).
- **Chi phí cũ có ≥ 2 liên kết** (API từ §18 chặn, nhưng dữ liệu cũ/seed có thể có): ứng viên mùa vụ = {S, `T.CropSeasonId`}, ứng viên zone = {Z, Zone của T, `S.ZoneId`}. Nếu mỗi tập có tối đa một giá trị khác null → tính **một lần**, đích Task = T, Zone = ứng viên zone, Crop Season = ứng viên mùa vụ. Ngược lại → khoản đó **không cộng** ở bất kỳ đâu (kể cả `unallocated`); `allocated` và mọi dòng có đích nằm trong tập ứng viên của `scope` có `hasInconsistentAttribution = true`.

### 19.5 Dữ liệu thiếu, ước tính và Alt 4

- `consumableCost` = tổng phần biết đơn giá; có tiêu hao `> 0` mà `CostBasisAtPosting = null` → `hasUnknownConsumableCost = true`. Không tiêu hao → 0 (biết là rỗng), không phải unknown.
- `laborCost` = tổng `TotalLaborCost` đã ghi (`0` là đã ghi 0 đồng); `unrecordedLaborTaskCount` = số task `Completed`/`Verified` có `TotalLaborCost = null`; `hasUnrecordedLaborCost = unrecordedLaborTaskCount > 0`. `taskCount` = số task `Completed`/`Verified` trong kỳ của khối đó.
- `estimatedOperationalCost = consumableCost + laborCost + directExpenses`, trừ khi `hasUnknownConsumableCost || hasInconsistentAttribution` thì `null`. Nhân công chưa ghi không làm ước tính thành `null` (ước tính là tổng đã ghi kèm cờ — "pending costs" của SDS bước 19).
- THE hệ thống SHALL không làm tròn tiền ở backend (giống dashboard; FE định dạng VND). Tổng tính tại database trên số chưa làm tròn.
- **Tiền mua công cụ (GBR-99):** theo vườn trong kỳ, giống nhau ở mọi `scope` và `targetId` (movement không có đích task/zone/mùa vụ); SHALL không cộng vào bất kỳ ước tính nào. `toolPurchaseCount` = số movement; có movement `Amount = null` → `toolPurchaseSpending = null`, `hasUnknownToolPurchaseAmount = true`.
- **Alt 4 "No cost data":** 200, `hasCostData = false` khi không có dòng nào **và** (`unallocated` là `null` hoặc có `taskCount = 0` và không có chi phí trực tiếp). Tiền mua công cụ không tính vào `hasCostData`. Không dùng 404.

### 19.6 Khớp dashboard và hiệu năng

- WHEN `scope = CropSeason`, `targetId` = một mùa vụ `Active`, kỳ phủ toàn bộ dữ liệu của mùa vụ và không có chi phí ≥ 2 liên kết lệch zone, THE `consumableCost`, `laborCost`, `directExpenses`, `estimatedOperationalCost`, `unrecordedLaborTaskCount`, `hasUnknownConsumableCost`, `hasUnrecordedLaborCost` của dòng SHALL bằng mục tương ứng trong `currentSeasonZoneSummaries` của `GET /api/dashboards/orchard-operational`. (Khác biệt duy nhất được chấp nhận: dashboard chỉ xét lệch mùa vụ, §19.4 xét cả lệch zone.)
- Tổng hợp SHALL thực hiện tại database với số truy vấn cố định (không N+1): dòng phân trang trên bảng đích (`CareTasks` / `Zones` / `CropSeasons` của vườn) lọc "có dòng chi phí trong kỳ", `OrderBy` ổn định + `Skip/Take`; tiền của trang tính bằng truy vấn nhóm theo id của trang; `allocated` / `unallocated` / theo loại / tiền mua công cụ bằng truy vấn `SUM`/`COUNT` riêng. SHALL không kéo toàn bộ chi phí của vườn về bộ nhớ. Không migration, không index mới.

### 19.7 Lỗi công khai

- 400 `Common.ValidationFailed` — mã validation mới (`src/Application/Common/Validation/OperationalCostSummaryValidationCodes.cs`): `OperationalCostSummary.OrchardId.Required`, `.Scope.Required`, `.Scope.InvalidValue`, `.TargetId.InvalidValue` (uuid rỗng), `.FromDate.Required`, `.ToDate.Required`, `.FromDate.OutOfRange`, `.ToDate.OutOfRange`, `.ToDate.BeforeFromDate`; dùng lại `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`; binding `Common.InvalidInputType` (`scope` không phải tên enum, ngày sai định dạng, uuid sai). *Làm rõ khi kiểm chứng (2026-11-13):* qua HTTP, model binder enum của ASP.NET từ chối cả số không thuộc enum (`scope=99`) ở bước binding → `Common.InvalidInputType`; `OperationalCostSummary.Scope.InvalidValue` chỉ là hàng rào của validator (không tới được qua HTTP).
- 404: `MemberOrchard.NotFound`, `CareTask.NotFound`, `Zone.NotFound`, `CropSeason.NotFound`. 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 500 qua handler toàn cục. Không mã nghiệp vụ mới.

### 19.8 Lệch SDS §10.13 (Figure 4.98) và tiêu chí kiểm chứng

- Lệch SDS: route theo vườn thay `GET /api/costs/summary?scope&from&to` (`CostsController`, không có vườn); đường đọc `IOperationalCostSummaryQueries` (Application, trả DTO) thay `OperationalExpenseRepository.GetCostSummaryAsync` / `GetToolPurchaseSpendingAsync` (repository đường ghi trả DTO trái ADR-001b); thêm `targetId` tuỳ chọn, phân trang dòng, 404 vườn/đích; nhánh alt "no cost recorded" giữ đúng SDS: 200, FE hiển thị theo `hasCostData`.
- Ma trận IT-UC076-01…31 của plan là tiêu chí đi kèm: từng phạm vi; suy Zone đủ 4 kiểu đích; chi phí gắn Zone/Season vào Zone scope; mùa vụ `Closed`; `unallocated` từng phạm vi; bất biến §19.4; biên kỳ hai đầu và biên ngày Việt Nam của tiền mua công cụ; tiền mua công cụ riêng và không biết số tiền; đơn giá null; nhân công null vs 0; chi phí cũ 2 liên kết lệch/khớp; Alt 4; `targetId`; phân trang và thứ tự; theo loại; khớp dashboard; validation từng mã và binding; 404 đích từng phạm vi; 401/403/404 vườn; oracle OpenAPI chỉ thêm 1 operation; không đổi dữ liệu. Unit test: validator (mọi rule có mã), handler (mỗi nhánh `Result.Failure`). Mutation RED cho kiểm chủ vườn, quy chi phí theo phạm vi, tách tiền mua công cụ.

- [ ] **B6 — chưa nghiệm thu:** UC-076: hàng Zone chỉ mang ID/tên vườn khu theo đúng phạm vi (zoneId/zoneName), không chứa zoneCode; totals và null theo scope không thay đổi.


---

## 20. Bổ sung tầng Application/API — UC-077 View Material Consumption Report (v1.11.0, 2026-11-13)

> Người dùng chốt D0–D14 của plan `.sdd/plans/2026-11-13-uc077-material-consumption-report.md` bằng phản hồi "chot de xuat" ngày 2026-11-13. Claude soạn mục này trước khi Gemini code; APPROVED là thiết kế đã duyệt, không là nghiệm thu implementation. Nguồn: SRS UC 1.77 (luồng chính, Alt bước 3, postcondition), màn hình 3.37 (Report Selection, Material Consumption Report, No Data Message), GBR-90/96/97/102/104; SDS §10.14 Figure 4.99. Định nghĩa tiêu hao thực tế, đơn giá và kỳ **dẫn chiếu §19.3 và §19.5**; mục này không sửa §19 và không sửa truy vấn UC-076.

### 20.1 Actor, quyền và phạm vi

- THE API SHALL yêu cầu JWT và role `OrchardOwner`; actor SHALL lấy duy nhất từ `ICurrentUser`; request SHALL không chứa định danh người dùng. Anonymous → 401; role khác (kể cả `CooperativeRepresentative`, GBR-102) → 403.
- THE handler SHALL kiểm theo thứ tự và trả lỗi đầu tiên: (1) vườn không tồn tại hoặc `OwnerId != currentUser.Id` → 404 `MemberOrchard.NotFound`; (2) có `cropSeasonId`: mùa vụ không tồn tại hoặc Zone chứa mùa vụ thuộc vườn khác → 404 `CropSeason.NotFound`; (3) có `zoneId`: zone không tồn tại hoặc thuộc vườn khác → 404 `Zone.NotFound`; (4) có `inventoryItemId`: vật tư không tồn tại hoặc thuộc vườn khác → 404 `InventoryItem.NotFound`; vật tư là `ReusableTool` → 400 `InventoryItem.InvalidItemType`; (5) truy vấn. Hai trường hợp "không tồn tại" và "thuộc vườn khác" SHALL cùng shape.
- Chỉ đọc (`IQuery`): không qua UoW, không audit, không ghi bất kỳ dữ liệu nào (postcondition SRS).

### 20.2 Hợp đồng API

| Method + route | operationId | Thành công |
| --- | --- | --- |
| `GET /api/orchards/{orchardId}/material-consumption` | `MaterialConsumption_Get` | 200 `MaterialConsumptionReportDto` |

Query — **mọi bộ lọc tuỳ chọn**, kết hợp theo **AND**: `cropSeasonId`, `zoneId`, `inventoryItemId` (uuid khác rỗng); `fromDate`, `toDate` (`yyyy-MM-dd`, tính cả hai đầu, mỗi đầu độc lập — có thể chỉ một đầu; trong `2000-01-01 … 2100-12-31`; khi có cả hai thì `toDate ≥ fromDate`; không giới hạn độ dài kỳ); `pageNumber` (mặc định 1, `≥ 1`, offset không vượt `int.MaxValue`); `pageSize` (mặc định 20, `1 … 100`). Không bộ lọc nào = toàn bộ tiêu hao của vườn.

`MaterialConsumptionReportDto`: `cropSeasonId`, `zoneId`, `inventoryItemId`, `fromDate`, `toDate` (nullable, vọng lại bộ lọc), `hasConsumption`, `itemCount` (số vật tư có tiêu hao), `taskCount` (số task `Verified` khác nhau có tiêu hao), `totalEstimatedCost` (tổng phần biết đơn giá), `hasUnknownCostBasis`, `rows` (`PaginatedList<MaterialConsumptionRowDto>`: `items` + `metadata`).

`MaterialConsumptionRowDto` (một dòng một vật tư): `inventoryItemId`, `itemName`, `itemStatus` (`InventoryItemStatus`), `inputProductId` (nullable), `stockUnitId`, `stockUnitCode`, `stockUnitName`, `quantityUsed` (tổng `ActualQuantityUsed`, đơn vị tồn kho), `taskCount`, `estimatedCost` (phần biết đơn giá), `hasUnknownCostBasis`, `unknownCostQuantity` (phần số lượng không có đơn giá; `0` khi biết hết). Thứ tự dòng: `itemName` tăng dần rồi `inventoryItemId` tăng dần.

- THE hệ thống SHALL không cộng số lượng giữa các vật tư (không có tổng số lượng ở cấp báo cáo — vật tư có thể khác đơn vị).
- THE hệ thống SHALL không làm tròn số lượng và tiền ở backend (như §19.5; FE định dạng).
- Không có: đơn giá bình quân, so sánh `PlannedQuantity` (kế hoạch vs thực tế), danh sách task chi tiết, tham số `groupBy` — GBR-104 "gộp theo Crop Season, Zone, vật tư" đạt bằng bộ lọc.

### 20.3 Nguồn tiêu hao và kỳ (dẫn chiếu §19.3)

- Nguồn duy nhất: `TaskResources` có `ActualQuantityUsed > 0` của `CareTasks` thuộc vườn có `Status = Verified` (GBR-90). Tiền mỗi dòng nguồn = `ActualQuantityUsed × CostBasisAtPosting` khi `CostBasisAtPosting` khác null.
- Kỳ: `CareTask.ExecutionDate ∈ [fromDate, toDate]` (đầu nào không có thì không chặn đầu đó) — cùng cột với §19.3.
- THE hệ thống SHALL không tính `PlannedQuantity` / `ReservedQuantity`, tiêu hao của task chưa `Verified`, công cụ (trả/hỏng/mất), điều chỉnh kho (GBR-96/97); SHALL không dùng `InventoryMovements` (loại `Consumption` là bản ghi kho cùng sự kiện với `TaskResources`; `Adjustment` không phải tiêu hao).
- Quy về bộ lọc: mùa vụ = `CareTask.CropSeasonId` (task không có mùa vụ không khớp bộ lọc mùa vụ); zone = zone suy từ đích task như §19.4 (`TargetZone ?? TargetRow.Zone ?? TargetPlant.PlantPosition.PlantingRow.Zone`). Chọn mùa vụ cùng một zone không chứa mùa vụ đó (cùng vườn) là hợp lệ: kết quả rỗng, 200.
- **Ràng buộc FE-04:** như §19.3 — khi chưa có API nghiệm thu task (UC-053…058; người phụ trách chưa xác định tại ngày 2026-11-13), trên môi trường thật báo cáo luôn rỗng. Test dựng task `Verified` bằng method Domain.

### 20.4 Phạm vi vật tư và đơn vị

- "Material item" = `InventoryItem` của vườn có `ItemType = ConsumableMaterial`; THE truy vấn SHALL lọc tường minh loại này. Vật tư `Retired` vẫn có dòng khi có tiêu hao (lịch sử).
- Không gộp theo `InputProduct`: trong một vườn mỗi `InputProductId` gắn tối đa một vật tư (unique index có filter), nên gộp theo vật tư là đủ; dòng trả `inputProductId` để FE đối chiếu danh mục dùng chung.
- `quantityUsed` theo đơn vị tồn kho của vật tư (`StockUnitId → Units.Code/Name`), decimal(18,4) ở nguồn (ADR-019).

### 20.5 Đơn giá chưa biết, tổng và Alt 3

- `estimatedCost` của dòng và `totalEstimatedCost` = tổng phần biết đơn giá; có tiêu hao `> 0` với `CostBasisAtPosting = null` → `hasUnknownCostBasis = true` (dòng và báo cáo), `unknownCostQuantity` = tổng lượng đó. Tổng **không** thành `null` khi có phần chưa biết (giống `consumableCost` của §19.5).
- **Alt 3 "No consumption":** 200, `hasConsumption = false`, `rows.items` rỗng, `itemCount = 0`, `taskCount = 0`, `totalEstimatedCost = 0`. Không dùng 404.

### 20.6 Khớp §19 và hiệu năng

- WITH cùng vườn và cùng kỳ (`fromDate`, `toDate` đều có), `totalEstimatedCost` và `hasUnknownCostBasis` SHALL bằng: không lọc → `allocated.consumableCost + unallocated.consumableCost` và `hasUnknownConsumableCost` (OR) của §19 ở bất kỳ `scope`; lọc `cropSeasonId` → dòng `scope = CropSeason`, `targetId` = mùa vụ đó; lọc `zoneId` → dòng `scope = Zone`, `targetId` = zone đó.
- Tổng hợp SHALL thực hiện tại database với số truy vấn cố định (không N+1): đếm số vật tư; trang dòng nhóm theo vật tư kèm nhãn vật tư/đơn vị, `OrderBy` ổn định + `Skip/Take`; tổng báo cáo bằng `SUM`/`COUNT DISTINCT` riêng. SHALL không kéo tiêu hao về bộ nhớ. Không migration, không index mới. Truy vấn nằm ở lớp đọc riêng `IMaterialConsumptionQueries` (Application) / `MaterialConsumptionQueries` (Infrastructure); không sửa `OperationalCostSummaryQueries` — khớp số được khoá bằng integration test.

### 20.7 Lỗi công khai

- 400 `Common.ValidationFailed` — mã validation mới (`src/Application/Common/Validation/MaterialConsumptionValidationCodes.cs`): `MaterialConsumption.OrchardId.Required`, `.CropSeasonId.InvalidValue`, `.ZoneId.InvalidValue`, `.InventoryItemId.InvalidValue` (uuid rỗng), `.FromDate.OutOfRange`, `.ToDate.OutOfRange`, `.ToDate.BeforeFromDate`; dùng lại `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`; binding `Common.InvalidInputType` (uuid hoặc ngày sai định dạng — model binder từ chối trước validator).
- 400 nghiệp vụ `InventoryItem.InvalidItemType` (bộ lọc là công cụ). 404: `MemberOrchard.NotFound`, `CropSeason.NotFound`, `Zone.NotFound`, `InventoryItem.NotFound`. 401 `Auth.Unauthorized`; 403 `Auth.Forbidden`; 500 qua handler toàn cục. Không mã nghiệp vụ mới.

### 20.8 Lệch SDS §10.14 (Figure 4.99), ngoài phạm vi và tiêu chí kiểm chứng

- Lệch SDS: route theo vườn thay `GET /api/costs/consumption?season&zone&item&from&to` (`CostsController`, không có vườn); đường đọc `IMaterialConsumptionQueries` (Application, trả DTO) thay `OperationalExpenseRepository.GetMaterialConsumptionAsync(orchardId, filter)` → `ConsumptionReportDto` (repository đường ghi trả DTO trái ADR-001b); thêm phân trang dòng, 404 vườn/đích, 400 khi lọc theo công cụ; nhánh alt "no consumption recorded" giữ đúng SDS: 200, FE hiển thị theo `hasConsumption`.
- Ngoài phạm vi: xuất Excel/PDF, biểu đồ, kế hoạch vs thực tế, đơn giá bình quân, danh sách task chi tiết, `groupBy`, dev seed tiêu hao, sửa dashboard hoặc UC-076.
- Ma trận IT-UC077-01…25 của plan là tiêu chí đi kèm: gộp theo vật tư; chỉ tiêu hao thực tế của task `Verified`; loại điều chỉnh kho, công cụ, movement `Consumption`; đơn giá null; đơn vị riêng từng vật tư; từng bộ lọc và kết hợp AND (mùa vụ của zone khác → rỗng); biên kỳ hai đầu và kỳ mở một đầu; Alt 3; vật tư `Retired`; phân trang và thứ tự; khớp §19; cô lập vườn; validation từng mã và binding; 404 từng đích; 400 công cụ; 401/403/404 vườn; oracle OpenAPI chỉ thêm 1 operation; không đổi dữ liệu. Unit test: validator (mọi rule có mã), handler (mỗi nhánh `Result.Failure`). Mutation RED cho kiểm chủ vườn, lọc chỉ task `Verified`, loại điều chỉnh kho.

---

## 21. Bổ sung tầng Application/API — Sắp xếp danh sách mặt hàng tồn kho (v1.12.0, 2026-12-02)

- `GET /api/orchards/{orchardId}/inventory-items` nhận thêm hai query tuỳ chọn: `sortBy` (`InventoryItemSortField`: `ItemName`,
  `ItemType`, `Status`, `OnHandQuantity`, `AvailableQuantity`) và `sortDirection` (`SortDirection`: `Asc`, `Desc`).
- Thiếu `sortBy` → `ItemName`; thiếu `sortDirection` → `Asc`. Không gửi cả hai → thứ tự §10.3 (`ItemName ASC, Id ASC`), không đổi
  hành vi client cũ.
- Khoá phụ để phân trang ổn định: với cột khác `ItemName`, xếp tiếp `ItemName` tăng dần; cuối cùng luôn `Id` tăng dần — khoá phụ không
  đổi theo `sortDirection`.
- `AvailableQuantity` xếp theo đúng giá trị `availableQuantity` của DTO: vật tư `OnHandQuantity − ReservedQuantity`, công cụ cột
  `AvailableQuantity`. `ItemType`/`Status` xếp theo tên giá trị lưu trong DB (chuỗi), trùng thứ tự khai báo enum.
- Giá trị không chuyển được sang enum → 400 `Common.ValidationFailed` với `validationErrors[].code = Common.InvalidInputType`
  (model binding). Validator giữ rule `IsInEnum`: `InventoryItem.SortBy.InvalidValue`, `Common.SortDirection.InvalidValue`.
- Lọc, đếm, sắp xếp, phân trang và projection tại database (ADR-001b). Không migration, không index mới: danh sách đã lọc theo
  `MemberOrchardId` có index, số mặt hàng mỗi vườn nhỏ, cột tính không index được.
- Chỉ đổi endpoint danh sách; `InventoryItemDto`, quyền (chỉ chủ vườn, vườn người khác 404) và các endpoint khác giữ nguyên.
  `feat-inventory-costing-api` §3.4 ("Order ổn định `ItemName ASC, Id ASC`") vẫn đúng cho thứ tự mặc định; SPEC đó không sửa.

## 22. Bổ sung — Quy cách đóng gói có cấu trúc, cỡ bao khi nhập kho, khoá hệ số và chặn trùng tên (v1.13.0, 2026-12-03)

> Căn cứ: quyết định người dùng 2026-12-02 và D01–D13 của plan `.sdd/plans/2026-12-03-fe05-structured-purchase-package.md`, duyệt bằng phản hồi
> "chốt" ngày 2026-12-03. Mô hình: **một mặt hàng vật tư cho mỗi sản phẩm**, tồn dồn chung theo đơn vị tồn; cỡ bao chọn **khi nhập kho**.

### 22.1 Actor, quyền và phạm vi

- Quyền không đổi so với §10.1 / §11.1: chỉ `OrchardOwner` sở hữu vườn; vườn không tồn tại hoặc của người khác → 404 `MemberOrchard.NotFound`
  (kiểm **trước** mọi tra cứu đơn vị, tên, sản phẩm); mặt hàng không thuộc vườn → 404 `InventoryItem.NotFound`; role khác 403; anonymous 401.
- Áp dụng cho: `InventoryItems_CreateItem`, `InventoryItems_UpdateItem`, `InventoryItems_UpdateItemStatus`, `InventoryItems_RecordMaterialReceipt`,
  `InventoryItems_CreateLocalMaterial`, `InventoryItems_CreateLocalTool` (chỉ §22.6), và DTO đọc của `InventoryItems_GetItems`, `InventoryItems_GetItem`,
  `InventoryItems_GetMovements`.

### 22.2 Quy cách mặc định của vật tư

- Quy cách = `PurchasePackageUnitId` (đơn vị bao, FK `Units`, nullable, `ON DELETE RESTRICT`) + `ConversionFactor` (số đơn vị tồn trong một bao, giữ nghĩa
  và miền §5.1 / §10.2).
- WHERE request tạo/sửa vật tư không có đơn vị bao, THE hệ thống SHALL yêu cầu `conversionFactor` bằng 1 (mua theo đơn vị tồn) — validator 400
  `InventoryItem.ConversionFactor.RequiresPackageUnit`. Quy tắc này chỉ ở tầng request: Domain vẫn chấp nhận trạng thái hệ số ≠ 1 không có đơn vị bao vì
  dữ liệu cũ đang ở trạng thái đó (nhập kho của chúng vẫn chạy).
- WHERE đơn vị bao trùng đơn vị tồn, THE hệ thống SHALL yêu cầu hệ số bằng 1 — 400 `InventoryItem.InvalidPackageSize`.
- WHEN chọn **mới** một đơn vị bao, THE hệ thống SHALL yêu cầu đơn vị tồn tại (404 `Unit.NotFound`) và `Active` (409 `InventoryItem.PackageUnitInactive`).
  Mặt hàng giữ được đơn vị bao đã ngưng dùng sau khi chọn (GBR-13). `purchasePackageUnitId` là Guid rỗng → 400 `InventoryItem.PurchasePackageUnitId.InvalidValue`.
- Công cụ (`ReusableTool`) không có quy cách: gửi đơn vị bao → 400 `InventoryItem.InvalidItemType` (mở rộng §10.2, GBR-82).
- Trường `purchasePackage` chữ tự do bị **bỏ khỏi body** create, update và `/materials`. Cột và field DTO đọc `purchasePackage` giữ để hiển thị dữ liệu cũ;
  mặt hàng mới luôn `null`; mọi lần cập nhật định nghĩa thành công (PUT) đặt về `null` (ChangeHistory giữ giá trị cũ). Không chuyển đổi tự động chữ → đơn vị.
- Mặt hàng cũ có hệ số ≠ 1 mà chưa có đơn vị bao: PUT phải gửi đơn vị bao và có thể giữ nguyên hệ số (không vướng §22.3).

### 22.3 Khoá hệ số mặc định

- WHILE mặt hàng đã có ít nhất một movement `MovementType = Receipt` (mọi nguồn, gồm `CooperativeHandover`), THE hệ thống SHALL từ chối đổi
  `ConversionFactor` với 409 `InventoryItem.ConversionFactorLocked`. Kiểm bằng truy vấn EXISTS, không dựa vào collection `Movements` đã nạp; chỉ truy vấn khi
  hệ số gửi lên khác hệ số hiện tại.
- Đơn vị bao mặc định vẫn đổi được sau khoá; movement cũ giữ cỡ bao của chính nó (§22.5). Cỡ bao của từng lần nhập không bị khoá (§22.4).
- Thứ tự lỗi của `UpdateDefinition`: `ItemRetired` → tên rỗng → hệ số ≤ 0 → `InvalidItemType` (công cụ) → `InvalidPackageSize` →
  `UnitCannotBeChanged` → `ConversionFactorLocked`; sau đó mới kiểm tham chiếu (đơn vị tồn, đơn vị bao, sản phẩm) và trùng tên (§22.6).

### 22.4 Nhập kho theo cỡ bao (UC-069)

- Body `POST /api/orchards/{orchardId}/inventory-items/{itemId}/receipts` thêm hai field tuỳ chọn: `packageUnitId` (Guid) và `quantityPerPackage`
  (decimal, > 0, ≤ `99999999999999.9999`, tối đa 4 chữ số thập phân). Gửi cả hai hoặc không gửi: thiếu một → 400 `InventoryItem.QuantityPerPackage.Required`
  / `InventoryItem.PackageUnitId.Required`; Guid rỗng → `InventoryItem.PackageUnitId.InvalidValue`; ngoài miền → `InventoryItem.QuantityPerPackage.OutOfRange`.
  Response vẫn 200 body rỗng. Field cũ giữ nguyên nghĩa.
- Gọi `q` là cỡ bao hiệu lực: `q = quantityPerPackage` nếu gửi, ngược lại `q = ConversionFactor` của mặt hàng; đơn vị bao hiệu lực là `packageUnitId` nếu gửi,
  ngược lại `PurchasePackageUnitId` của mặt hàng (có thể null).
- WHEN có `packageUnitId`, THE hệ thống SHALL yêu cầu đơn vị tồn tại (404 `Unit.NotFound`) và `Active` (409 `InventoryItem.PackageUnitInactive`), kiểm sau
  ownership/rowVersion/loại/trạng thái của §11.4 và trước tiền kiểm. Đơn vị bao hiệu lực trùng đơn vị tồn mà `q ≠ 1` → 400 `InventoryItem.InvalidPackageSize`.
- Công thức §3 giữ nguyên, thay `ConversionFactor` bằng `q`: `stockQuantity = packageQuantity × q`, `unitPriceInStockUnit = packagePrice ÷ q`,
  `Amount = round(packageQuantity × packagePrice, 2, ToEven)`. WAC theo §9 Q4 trên **đơn vị tồn**, làm tròn 4 chữ số ToEven ở bước cuối. Không gửi cỡ bao →
  kết quả trùng khớp hành vi v1.12.0.
- Tiền kiểm §11.3 áp dụng với `q` thay hệ số của mặt hàng (miền decimal(18,4), không mất chính xác ở scale 4, đơn giá sau làm tròn dương, WAC và tổng tiền trong miền)
  → 400 `InventoryItem.ReceiptValueOutOfRange`.
- Audit §11.4 giữ nguyên; snapshot sau thêm `QuantityPerPackage` và `PackageUnitId` của movement mới.

### 22.5 Lưu trữ và migration

- `InventoryItems.PurchasePackageUnitId uniqueidentifier NULL`, FK `Units(Id)` Restrict, index.
- `InventoryMovements.PackageUnitId uniqueidentifier NULL`, FK `Units(Id)` Restrict, index; `InventoryMovements.QuantityPerPackage decimal(18,4) NULL`,
  CHECK `CK_InventoryMovements_QuantityPerPackage_Positive` = `[QuantityPerPackage] IS NULL OR [QuantityPerPackage] > 0` (ADR-019).
- Receipt UC-069 ghi `QuantityPerPackage = q` và `PackageUnitId` = đơn vị bao hiệu lực. Receipt nhận hàng HTX và movement loại khác ghi cả hai `null`.
- Migration mới chỉ thêm cột/FK/index/CHECK; **backfill** `QuantityPerPackage = CAST(Quantity / PackageQuantity AS decimal(18,4))` cho Receipt cũ có
  `PackageQuantity > 0` (giá trị thật của lần nhập, đúng cả khi hệ số mặt hàng đã bị sửa sau đó); `PackageUnitId` cũ để `null`. Không DROP/ALTER cột.

### 22.6 Chặn trùng tên mặt hàng

- Domain chuẩn hoá `ItemName` khi lưu: trim và gộp mọi chuỗi khoảng trắng liên tiếp thành một dấu cách.
- WHEN tạo mặt hàng (create, `/materials`, `/tools`), đổi tên (PUT, chỉ khi tên chuẩn hoá khác tên hiện tại) hoặc dùng lại mặt hàng `Retired`, THE hệ thống SHALL
  từ chối nếu đã có mặt hàng **`Active` khác** cùng vườn (mọi `ItemType`) cùng tên chuẩn hoá — 409 `InventoryItem.DuplicateName`. So sánh bằng `=` trong SQL theo
  collation của DB (không phân biệt hoa thường, phân biệt dấu). Trùng với mặt hàng `Retired` được phép.
- Không có unique index: dữ liệu cũ có thể đã trùng; hai request đồng thời cùng tên có thể cùng thành công (rủi ro chấp nhận). Cặp trùng cũ vẫn sửa được field khác.

### 22.7 DTO đọc (➕ chỉ thêm field)

- `InventoryItemDto`: `purchasePackageUnitId`, `purchasePackageUnitName`, `conversionFactorLocked` (true khi đã có movement `Receipt`).
- `InventoryMovementDto`: `packageUnitId`, `packageUnitName`, `quantityPerPackage`.
- `LocalInventoryItemDto` (`/materials`, `/tools`): `purchasePackageUnitId`.

### 22.8 Lỗi công khai mới

| HTTP | Mã | Khi nào |
| --- | --- | --- |
| 400 | `InventoryItem.InvalidPackageSize` | Đơn vị bao trùng đơn vị tồn mà hệ số / `q` ≠ 1; Domain nhận chỉ một trong hai thông tin cỡ bao |
| 409 | `InventoryItem.ConversionFactorLocked` | §22.3 |
| 409 | `InventoryItem.PackageUnitInactive` | §22.2, §22.4 |
| 409 | `InventoryItem.DuplicateName` | §22.6 |
| 400 (validation) | `InventoryItem.PurchasePackageUnitId.InvalidValue`, `InventoryItem.ConversionFactor.RequiresPackageUnit`, `InventoryItem.PackageUnitId.InvalidValue`, `InventoryItem.PackageUnitId.Required`, `InventoryItem.QuantityPerPackage.Required`, `InventoryItem.QuantityPerPackage.OutOfRange` | §22.2, §22.4 |

Mã `InventoryItem.PurchasePackage.TooLong` giữ trong catalog nhưng không còn được trả về. 404 `Unit.NotFound` dùng lại cho đơn vị bao.

### 22.9 Tiêu chí kiểm chứng

Ma trận integration `IT-FE05B-01` … `IT-FE05B-19` của plan (tạo có/không đơn vị bao, nhập không gửi cỡ bao = hành vi cũ, nhập cỡ bao khác mặc định, lịch sử hai cỡ bao,
khoá hệ số qua nhiều request riêng gồm khoá do nhận hàng HTX, dữ liệu cũ có `purchasePackage` chữ, trùng tên ở tạo/đổi tên/dùng lại/`/materials`/`/tools`,
404 chủ vườn khác, 403/401, field actor thừa); unit Domain + validator + handler cho mỗi nhánh `Result.Failure`; mutation RED cho quy đổi giá theo `q`, tiền kiểm theo `q`,
luật khoá hệ số và kiểm trùng tên.

### 22.10 Ngoài phạm vi

- Phân loại đơn vị (chặn công cụ dùng "kg", ràng buộc đơn vị bao cùng loại) — hoãn theo quyết định người dùng 2026-12-02.
- `InputProduct.PurchasePackage` của danh mục HTX và luồng nhận hàng HTX (FE-01) — giữ nguyên.
- Danh sách cỡ bao khai trước cho từng mặt hàng; frontend (plan riêng ở repo `code_fe`).

## Tình trạng phê duyệt & Hoàn tất đặc tả

- [x] Đã chạy AI review / Navigator review: Kiểm tra tính nhất quán logic, ranh giới schema, ma trận phân quyền và các edge case (`BE-domain-batch3-decision-sync-acceptance-2026-10-23.md`).
- [x] Navigator và Người dùng đã phê duyệt dứt điểm hai đề xuất Q4 (Thuật toán WAC) và Q5 (Amount & ExpenseDate).
- [x] Không còn Câu hỏi chưa giải quyết tại Mục 9.
- [x] Navigator thẩm định và phê duyệt bản SPEC DRAFT đã đồng bộ quyết định.
- [x] Không còn từ ngữ mơ hồ, không có mã lỗi hoặc schema giả định.
- [x] Đổi Status → **APPROVED**, tăng version lên 1.0.0 chính thức bước vào triển khai mã nguồn ngoại tuyến.
