# SPEC — Quy Trình Mẫu & Kế Hoạch Mùa Vụ Thực Tế (Variety Lifecycle & Seasonal Care Planning - feat-crop-season)

## VietGAP #99 · Bổ sung 1B · VG-01

**Status:** APPROVED · Người dùng chốt D1–D3 trong Session 3, chốt phụ lục 1B và giao cập nhật ba SPEC backend. Phạm vi này ưu tiên trên phần 1A khi xét grant cho từng vườn. Nghiệm thu implementation và phát hành production cần bằng chứng riêng.

- Mỗi chủ tối đa một vườn, mỗi HTX một database. Phiên bản áp mới phải có grant hợp lệ cho vườn, giống và ngày Việt Nam, gồm hai đầu khoảng. V2 chỉ cấp cho A giữ quyền V1 của B khi B còn hạn và chưa bị loại. Vườn mới chờ rà soát, vườn ngừng không áp mới. Khi không có grant hợp lệ thì không chọn bản thay thế tự động.
- Mở/sửa thiết lập vụ và áp kế hoạch kiểm quyền theo Zone, MemberOrchard, giống và cây hoạt động. Giữ các khóa phiên bản và giao dịch của 1A. Vụ đã áp giữ pin, cây giai đoạn và liên kết kế hoạch, công việc, chi phí, vật tư, nhật ký và truy xuất. Vụ chưa áp có chi phí giữ nguyên setup khi pin mất quyền áp mới. Giao quy trình, xác nhận, áp vào vụ và chứng nhận là các sự kiện riêng.
- Chuyển dữ liệu theo hướng bổ sung. Giữ ID và FK cũ, chỉ backfill theo chứng cứ kiểm được; pin, adoption lịch sử, mốc migration và cây hiện tại không tự tạo grant. Vụ có chi phí nhưng chưa áp là ca riêng khi kiểm migration. Giữ UC049 và ranh giới đợt 2 trở đi.

## VietGAP #99 · Bổ sung ngày 21/12/2026 · VG-01

**Phạm vi được người dùng duyệt** — Thiết kế UC045–048 và hợp đồng 1A theo hồ sơ Navigator 20261221-r1, mục A–E. Người dùng chốt “chốt, thực hiện đi” trong phiên 21/12/2026, ghi nhận lúc 20:37 +07:00. Mô hình áp dụng là một HTX trên một database, mỗi chủ tối đa một vườn theo GBR-12. Không mở quyền xuyên HTX.

### UC045–048 · Quyền và bất biến

Thay các điều khoản mâu thuẫn tại §1–5, §7–8 về actor, quyền trên quy trình, quan hệ trực tiếp quy trình–vườn và current. Giữ quy tắc sinh lịch, rà soát giai đoạn, liên kết chi phí cùng vườn và các giới hạn quyền khác.

- Đại diện HTX quản trị, sửa nháp và phát hành quy trình theo giống trong HTX. Không vì thế được sửa kế hoạch hộ. Chủ vườn tiếp nhận, xác nhận, mở vụ và áp trong phạm vi của mình. Worker không quản trị. Chi tiết tại [UC045–046](../feat-variety-lifecycle-api/SPEC.md) và [UC047–048](../feat-crop-season-api/SPEC.md).
- Mỗi bộ vườn, giống và ngày VN có tối đa một bản được chọn mới. Không có quyền thì không chọn. ID và số phiên bản phục vụ truy vết. Không dùng cờ current toàn giống, trạng thái Published riêng lẻ hoặc bản mới nhất để suy quyền. Kiểm khu thuộc vườn và cây hoạt động đúng giống khi mở, đổi thiết lập và áp.
- 1A lấy cùng một instant qua TimeProvider cho quyết định, quy đổi ngày VN. Bao gồm 00:00 ngày bắt đầu. Cho xem trước bản tương lai trong phạm vi, không cho dùng sớm bằng StartDate hoặc ID. Không tạo trạng thái mùa vụ mới. 1A không đổi schema. Nếu phạm vi không tương đương, chặn thay thế thiếu căn cứ.
- Đích 1B là V2 thay V1 cho A từ D, B giữ V1 nếu còn quyền và hạn. Loại B cần quyết định rõ, không tìm ngược phiên bản khi bị thu hồi. Ngày hết hạn là ngày cuối được dùng, ngày rà soát chỉ nhắc. Hai bản cùng ngày không được chồng phạm vi chưa phân giải. Phân biệt giao, xác nhận chủ động, ghi nhận khi áp và từng vụ thực sự có kế hoạch. Không suy sự kiện từ adoption do migration 05/12 tạo từ baseline.
- Vụ đã áp giữ nguyên BaselineLifecycleId, cây giai đoạn, phiên bản, nghĩa vụ, phiếu và dữ liệu đã ghi. Thay đổi thường không tự sinh lại. Vụ chưa áp bị thay giữ chi phí và các liên kết. Đợt 2 mới cho chuyển tiếp có quyền rõ, không vượt hạn cứng hoặc đình chỉ.
- Khi có nguy cơ an toàn phải giữ ngay thao tác hoặc lô liên quan trên mọi phiên bản, vẫn ghi nhận sự thật. Không giảm PHI. Trước khi có tự động hóa đợt 3, vận hành phải dừng phần bị ảnh hưởng. Hiệu lực giấy độc lập với quy trình. Khi giấy hết hạn hoặc thu hẹp, không tự hủy vụ hay xác nhận VietGAP khi chưa đủ căn cứ. Nghiệp vụ giấy thuộc đợt 4.

**Hiệu lực tài liệu** — Bổ sung này ưu tiên trong phạm vi nêu trên. Giữ nguyên các điều khoản khác và lịch sử duyệt bên dưới. Các dấu kiểm cũ không nghiệm thu thay đổi mới. 1B chỉ chốt hướng thiết kế, chưa cho phép migration hoặc triển khai. Các đợt sau chỉ nêu ranh giới nghiệp vụ.

---

> Version: 1.0.0 | Owner: Backend Team | Ngày: 2026-10-23  
> Status: APPROVED — Đặc tả kỹ thuật cấp phân hệ (SPEC) cho Đợt 4 (Variety Lifecycle & Crop Season) đã được Navigator và Người dùng chính thức phê duyệt ngày 2026-10-23 (căn cứ `BE-domain-batch4-scheduling-sync-acceptance-2026-10-23.md` và `BE-domain-batch4-scheduling-decisions-2026-10-23.md`). Đồng bộ toàn diện các quyết định F1 (lưu giữ lựa chọn stage ban đầu qua `InitialSeasonalStageId`), F3 (bỏ ép `StageOrder` liên tục), F4 (đồ thị 38 FKs và 16 CHECK constraints), hợp đồng nghiệm thu GBR-52/61, cùng toàn bộ thuật toán sinh lịch đã chọn (mốc đầu tại StartDate, neo đổi chu kỳ tại lần nghiệm thu gần nhất, horizon một mốc kế tiếp, ngày OneTime nhập thủ công khi kích hoạt stage) trong các điều khoản SHALL, luồng/edge case, mô tả dữ liệu và AC. Ràng buộc cùng vườn cho `OperationalExpenses.RelatedCropSeasonId` được xác lập tại ranh giới nghiệp vụ per GBR-04 và UC-075 alt 4.3; KPI hiệu năng chưa chốt chờ đo đạc tải thực tế. Hồ sơ đã hoàn tất phê duyệt, sẵn sàng cho pha triển khai ngoại tuyến.

---

> ℹ️ **Phạm vi tài liệu:** Đây là bản đặc tả kỹ thuật cấp phân hệ (SPEC) cho phạm vi **Domain & Persistence** của 10 thực thể thuộc Phân hệ 5 (Mục 4.6, Mục 5.2):
> - **Aggregate Root 1:** `VarietyLifecycle` (cùng 3 child entities: `LifecycleStage`, `SeasonalStage`, `CareAction`).
> - **Aggregate Root 2:** `CropSeason` (cùng 5 child entities: `SeasonalCarePlan`, `CropSeasonStage`, `CarePlanAdjustment`, `ExpectedCare`, `StageReview`).
> - **Mở khóa ngoại hoãn:** `OperationalExpenses.RelatedCropSeasonId` (Phương án A đã nghiệm thu tại Đợt 3).
> 
> Các phần về API Endpoints, MediatR CQRS, DTOs, Mapping, Background Jobs (`JOB-02`, `JOB-03`), và phân hệ Công việc chăm sóc thực địa ngoài vườn (`CareTasks` - Phân hệ 6 thuộc Đợt 5) được hoãn (deferred) cho các feature spec độc lập tiếp theo.

---

## 1. Bối cảnh & Mục tiêu

- **Bối cảnh:** Phân hệ quản lý quy trình mẫu và kế hoạch mùa vụ thực tế tại Vườn thành viên HQSCare (`MemberOrchard`) giải quyết bài toán tiêu chuẩn hóa quy trình chăm sóc nông nghiệp theo từng giống cây trồng, đồng thời theo dõi và điều chỉnh kế hoạch canh tác thực tế theo từng mùa vụ, đảm bảo tính kế thừa qua nhiều năm và minh bạch chi phí vận hành (tuân thủ `GBR-13`, `GBR-41`, `GBR-42`, `GBR-43`, `GBR-44`, `GBR-45`, `GBR-46`, `GBR-47`, `GBR-48`, `GBR-49`, `GBR-50`, `GBR-51`, `GBR-52`, `GBR-61`, `GBR-64`, `GBR-76`, `GBR-77`, `GBR-78`, `GBR-79`, `GBR-80`, `GBR-83`, `GBR-101`, và các use case `UC-045`, `UC-046`, `UC-047`, `UC-048`, `UC-049`, `UC-050`, `UC-051`, `UC-075`, `UC-081`).
- **Kế thừa nền tảng đã nghiệm thu:** Kế thừa đầy đủ Master Data đã nghiệm thu tại Đợt 1 (`Varieties`, `MemberOrchards`, `Units`, `InputProducts`), Cấu trúc không gian vườn tại Đợt 2 (`Zones`, `PlantingRows`, `PlantPositions`, `Plants`), và Kho vật tư & Chi phí vận hành tại Đợt 3 (`InventoryItems`, `InventoryMovements`, `OperationalExpenses`).
- **Mục tiêu phân hệ Đợt 4:**
  1. **Quy trình chuẩn mẫu của Giống cây trồng (Variety Lifecycle Template):**
     - Cho phép Chủ vườn (`OrchardOwner`) định nghĩa một lần quy trình chăm sóc chuẩn cho từng giống tại vườn của mình (`GBR-41`, `GBR-45`, `UC-045`), có tính kế thừa và tái sử dụng qua nhiều mùa vụ.
     - Phân định rõ hai tầng sinh học & vận hành (`GBR-42`, `GBR-76`):
       * Vòng đời sinh học dài hạn (`LifecycleStage`): mô tả các giai đoạn phát triển nhiều năm của cây (ví dụ: Cây con - Young, Cây trưởng thành - Mature, Cây kinh doanh/cho trái - Productive, Cây già cỗi - Old) kèm hướng dẫn kỹ thuật chuyên sâu (`TechnicalGuidance`).
       * Các giai đoạn mùa vụ lặp lại (`SeasonalStage`): đối với các giai đoạn cho thu hoạch (như Productive), định nghĩa các pha mùa vụ 8–12 tháng (như Nuôi hoa/Đậu trái, Nuôi trái, Thu hoạch, Phục hồi sau thu hoạch per `GBR-76`).
     - Định nghĩa các hành động chăm sóc chuẩn (`CareAction` per `GBR-43`): hỗ trợ cả công việc định kỳ lặp lại theo chu kỳ ngày (`Recurring` với `CycleIntervalDays > 0`) và công việc phát sinh theo mốc sinh trưởng (`OneTime` tại `Milestone`), bao gồm cả công việc kiểm tra định kỳ (`Periodic Inspection` per `GBR-64`).
     - Tích hợp kho vật tư vườn (`GBR-83` & Quyết định 10): Cột `CareAction.DefaultInventoryItemId` trỏ trực tiếp tới `InventoryItem` của vườn (`MemberOrchardId`) để hỗ trợ đồng thời cả vật tư dùng chung cấp HTX lẫn vật tư cục bộ do vườn tự mua, với số lượng định mức mặc định `DefaultQuantity`.
     - Quản lý phiên bản bất biến (`GBR-13`, `GBR-45`, `UC-046`): Mỗi lần cập nhật quy trình chuẩn tạo ra một `Version` mới kèm `EffectiveDate`, giữ nguyên toàn bộ lịch sử các phiên bản cũ để các kế hoạch mùa vụ đã lập trước đó không bị hồi tố hay sai lệch.
  2. **Kế hoạch Mùa vụ & Theo dõi Canh tác Thực tế (Seasonal Care Planning & Crop Season Execution):**
     - Mở mùa vụ canh tác (`CropSeason` per `GBR-44`, `UC-047`): quản lý theo cặp `Zone + Variety`, gắn với giai đoạn sinh học hiện tại của cây (`CurrentLifecycleStageId`), quy trình chuẩn baseline (`BaselineLifecycleId`), và giai đoạn mùa vụ khởi đầu do chủ vườn lựa chọn (`InitialSeasonalStageId` theo UC-047:599 step 3 để bảo toàn dữ kiện qua ranh giới persist trước khi lập kế hoạch tại UC-048 — F1).
     - Trạng thái mùa vụ tinh gọn (`GBR-78`): Vòng đời chỉ gồm 2 trạng thái `Active -> Closed`. Không có trạng thái `Harvesting` riêng trong baseline; mùa vụ duy trì `Active` xuyên suốt chăm sóc, thu hoạch và phục hồi sau thu hoạch cho tới khi chủ vườn chủ động đóng mùa (`UC-081`, `GBR-78`).
     - Bản sao kế hoạch mùa vụ độc lập (Quyết định 8, `GBR-45`, `UC-048`): Khi lập kế hoạch `SeasonalCarePlan`, hệ thống sao chép các `SeasonalStage` của quy trình chuẩn thành các thực thể con `CropSeasonStage` trong mùa vụ thực tế; kích hoạt đúng stage được chọn ban đầu (`InitialSeasonalStageId`) sang `Active` (F1). Kế hoạch mùa vụ có thể điều chỉnh linh hoạt theo thời tiết thực địa mà không làm biến dạng baseline gốc.
     - Lịch sử điều chỉnh kế hoạch (`CarePlanAdjustment` per `GBR-46`, `UC-049`): Mọi thay đổi về chu kỳ, định mức hoặc hướng dẫn kỹ thuật trong mùa đều phải ghi nhận quy tắc gốc (`OriginalRule`), quy tắc điều chỉnh (`AdjustedRule`), lý do bắt buộc (`Reason`) và ngày hiệu lực (`EffectiveDate`).
     - Hợp đồng kế hoạch chăm sóc dự kiến (`ExpectedCare` per `GBR-47`, `GBR-50`, `GBR-52`, `GBR-61` và quyết định người dùng Q1–Q4): Chỉ có giai đoạn mùa vụ đang kích hoạt (`CropSeasonStage.Status = 'Active'`) mới điều khiển sinh mốc chăm sóc dự kiến `ExpectedCare`. Sinh đúng một mốc dự kiến kế tiếp (`Rolling Single Next Expected Date`) cho mỗi hành động recurring trong active stage (Q3). Mốc đầu tiên phát sinh ngay tại ngày bắt đầu giai đoạn `ExpectedDate = activeStage.StartDate` (Q1). Khi công việc được nghiệm thu thực tế ngoài vườn, mốc tiếp theo tính từ `CareTask.VerifiedDate + effectiveInterval` (`GBR-52`); công việc bị hủy `Cancelled` không reset chu kỳ (`GBR-61`). Khi có điều chỉnh chu kỳ `CarePlanAdjustment`, điểm neo tính toán là ngày nghiệm thu thực tế gần nhất (Q2); nếu chưa từng nghiệm thu trong giai đoạn thì giữ mốc đầu tại `StartDate` (Q2a); nếu mốc tính lại rơi vào trước ngày hiệu lực thì giữ nguyên ngày đó để thể hiện đến hạn/quá hạn, không chặn tại `EffectiveDate` (Q2b). Đối với hành động `OneTime`, chủ vườn nhập mốc ngày cụ thể khi kích hoạt giai đoạn, không tự suy đoán từ chuỗi `Milestone` (Q4).
     - Cơ chế rà soát & chuyển pha mùa vụ có kiểm soát (`StageReview` per `GBR-48`, `GBR-49`, `GBR-77`, `UC-050`): Khi đến ngày rà soát dự kiến `ExpectedReviewDate`, hệ thống nhắc nhở chủ vườn; giai đoạn không tự động chuyển. Chủ vườn kiểm tra thực địa, ghi nhận quan sát (`FieldObservations`), quyết định chuyển pha (`Transition`) hoặc giữ pha hiện tại (`Keep` kèm `Reason` và `NextReviewDate`). Điều kiện chuyển pha bắt buộc toàn bộ công việc trong pha hiện tại phải được nghiệm thu (`Verified`) hoặc hủy có lý do (`Cancelled`).
  3. **Mở khóa ngoại hoãn `OperationalExpenses.RelatedCropSeasonId`:**
     - Thiết lập liên kết vật lý `FK_OperationalExpenses_CropSeasons_RelatedCropSeasonId` với referential action `ON DELETE SET NULL`.
     - Ràng buộc nghiệp vụ cùng vườn (`GBR-04`, `UC-075 alt 4.3`): Chi phí vận hành khi gắn `RelatedCropSeasonId` bắt buộc phải trỏ tới một mùa vụ thuộc cùng vườn thành viên (`MemberOrchardId`) với bản ghi chi phí đó; việc xác thực cùng vườn được thực thi chặt chẽ tại ranh giới nghiệp vụ (Application / Domain validation) trước khi lưu.
     - Phân định giữa kiểm tra nghiệp vụ và cơ chế bảo vệ của cơ sở dữ liệu: Khóa ngoại vật lý chỉ đảm bảo tính toàn vẹn tham chiếu cấp database (xóa Season thì tự động SET NULL chi phí), không thay thế việc kiểm tra nghiệp vụ và không tự sinh mã lỗi Domain 404.
     - Thực thi tiền kiểm tra fail-closed trong migration script, bảo đảm không có bản ghi mồ côi trước khi kích hoạt ràng buộc vật lý (nhận định dữ liệu hiện hữu NULL chỉ là suy luận từ Domain factory chứ không phải kết quả probe DB thực tế).
     - Cập nhật EF Core Fluent API và đồng bộ model snapshot, đảm bảo 0 model drift. Cột `RelatedCareTaskId` tiếp tục giữ trạng thái hoãn chờ Đợt 5.

---

## 2. Actor & Quyền

| Actor | Quyền hạn được phép trong nghiệp vụ |
| :--- | :--- |
| **Chủ vườn (`OrchardOwner`)** | - Định nghĩa và quản lý các quy trình chuẩn của giống cây trồng thuộc vườn mình sở hữu (`MemberOrchard.OwnerId == currentUser.Id`) (`UC-045`, `UC-046`).<br>- Khởi tạo mùa vụ canh tác trên vùng (`ZoneId`) với giống tương ứng (`UC-047`).<br>- Thiết lập kế hoạch mùa vụ từ quy trình chuẩn (`UC-048`).<br>- Thực hiện điều chỉnh kế hoạch mùa vụ khi thời tiết/sâu bệnh biến động (`UC-049`).<br>- Ghi nhận kết quả quan sát thực địa và ra quyết định rà soát giai đoạn (`UC-050`).<br>- Thực hiện đóng mùa vụ canh tác khi hoàn tất chu kỳ (`UC-081`).<br>- Ghi nhận chi phí vận hành trực tiếp gắn với mùa vụ (`UC-075`). |
| **Đại diện Hợp tác xã (`CooperativeRepresentative`)** | - Xem danh mục quy trình chuẩn và tiến độ mùa vụ của các vườn thành viên khi được cấp quyền (Read-only per `GBR-41`).<br>- **Giới hạn nghiêm ngặt:** KHÔNG có quyền can thiệp hay sửa đổi trực tiếp quy trình chuẩn hoặc kế hoạch mùa vụ nội bộ của từng vườn thành viên. |

**Actor KHÔNG thuộc phạm vi:**
- Người dùng chưa đăng nhập (Anonymous): Không được xem hay chỉnh sửa bất kỳ dữ liệu quy trình hay mùa vụ nào.
- Lao động thời vụ (`TemporaryWorker`): Thao tác theo nhiệm vụ chăm sóc/thu hoạch (Đợt 5), không quản lý cấu hình quy trình hay kế hoạch mùa vụ.
- **Ranh giới thực thi:** Tại phạm vi Đợt 4 (Domain & Persistence), quyền hạn actor được phân định ở ranh giới nghiệp vụ; việc phân quyền qua API Controllers/JWT claims được hoãn (deferred) cho feature SPEC độc lập tiếp theo.

---

## 3. Yêu cầu chức năng (EARS)

### Luôn đúng (Ubiquitous)

- THE hệ thống SHALL tổ chức phân hệ thành đúng **2 Aggregate Roots**:
  1. `VarietyLifecycle` (gồm 3 Child Entities: `LifecycleStage`, `SeasonalStage`, `CareAction`).
  2. `CropSeason` (gồm 5 Child Entities: `SeasonalCarePlan`, `CropSeasonStage`, `CarePlanAdjustment`, `ExpectedCare`, `StageReview`).
- THE hệ thống SHALL ràng buộc `VarietyLifecycle` thuộc sở hữu trực tiếp của một Vườn thành viên (`MemberOrchardId`) và một Giống cây trồng (`VarietyId`) với `DeleteBehavior.Restrict` (`GBR-04`, `GBR-41`).
- THE hệ thống SHALL quản lý phiên bản `VarietyLifecycle` thông qua các thuộc tính `Version >= 1`, `EffectiveDate` (`DateOnly`), và cờ `IsCurrent` (`bool`). Mỗi cặp `(MemberOrchardId, VarietyId)` có thể có nhiều phiên bản lịch sử nhưng tại một thời điểm chỉ có tối đa một phiên bản có `IsCurrent = 1` thông qua Filtered Unique Index `UQ_Current_VarietyLifecycle_Orchard_Variety` (`GBR-13`, `GBR-45`).
- THE hệ thống SHALL ràng buộc mỗi `VarietyLifecycle` phải có ít nhất 1 `LifecycleStage`, và ít nhất 1 `LifecycleStage` phải chứa các `SeasonalStages` (`UC-045:576 step 1`).
- THE hệ thống SHALL ràng buộc thứ tự giai đoạn `StageOrder` trong `LifecycleStages`, `SeasonalStages`, và `CropSeasonStages` là số nguyên dương (`StageOrder > 0`), có tính thứ tự (`ordered`), và **duy nhất không trùng lặp trong cùng phạm vi cha** (`UQ_LifecycleStage_Order`, `UQ_SeasonalStage_Order`, `IX_CropSeasonStages_CropSeasonId_StageOrder`); **tuyệt đối KHÔNG ÉP buộc `StageOrder` phải liên tục** (`1, 2, 3...`), cho phép các giá trị cách quãng (như `10, 20, 30...`) per GBR-42, `conceptual:369, 378`, UC-045:576, UC-046:588 (F3).
- THE hệ thống SHALL phân loại hành động chăm sóc `CareAction` thành 2 kiểu tuần tự qua thuộc tính `Recurrence`: `'Recurring'` hoặc `'OneTime'` (`GBR-43`).
- THE hệ thống SHALL ràng buộc quy tắc tương hỗ theo `Recurrence` trong `CareAction`:
  - Nếu `Recurrence == 'Recurring'`: Bắt buộc `CycleIntervalDays > 0` và `Milestone = null`.
  - Nếu `Recurrence == 'OneTime'`: Bắt buộc `Milestone` không rỗng và `CycleIntervalDays = null`.
- THE hệ thống SHALL cho phép `CareAction.DefaultInventoryItemId` trỏ khóa ngoại tới `InventoryItems` của cùng vườn thành viên (`MemberOrchardId`) với `DeleteBehavior.SetNull` theo Quyết định 10; định mức mặc định `DefaultQuantity` nếu có phải `> 0` (`decimal(18,4)` per ADR-019).
- THE hệ thống SHALL ràng buộc mỗi mùa vụ `CropSeason` thuộc về một Vùng canh tác (`ZoneId`), một Giống cây trồng (`VarietyId`), một Giai đoạn sinh học hiện tại (`CurrentLifecycleStageId`), và một Quy trình chuẩn căn cứ (`BaselineLifecycleId`) với `DeleteBehavior.Restrict` (`GBR-44`, `GBR-45`).
- THE hệ thống SHALL **lưu giữ lựa chọn giai đoạn mùa vụ ban đầu** do chủ vườn chọn tại thời điểm tạo mùa vụ (UC-047:599 step 3) thông qua khóa ngoại bắt buộc `CropSeason.InitialSeasonalStageId` (`uniqueidentifier`, NOT NULL, FK trỏ `SeasonalStages(Id)`, `DeleteBehavior.Restrict`, có index `IX_CropSeasons_InitialSeasonalStageId`) để bảo toàn dữ kiện qua ranh giới persist trước khi lập kế hoạch tại UC-048 (F1).
- THE hệ thống SHALL ràng buộc tại thời điểm tạo mùa vụ, `InitialSeasonalStageId` bắt buộc phải thuộc danh sách `SeasonalStages` của `CurrentLifecycleStageId` thuộc `BaselineLifecycleId` (F1).
- THE hệ thống SHALL quản lý trạng thái mùa vụ `CropSeason.Status` theo đúng **2 trạng thái: `'Active'` hoặc `'Closed'`** (`GBR-78`). Tại một thời điểm, mỗi cặp `(ZoneId, VarietyId)` chỉ được phép có tối đa một mùa vụ ở trạng thái `'Active'` thông qua Filtered Unique Index `UQ_ActiveCropSeason_Zone_Variety` (`GBR-44`).
- THE hệ thống SHALL ràng buộc quan hệ 1-1 giữa `CropSeason` và `SeasonalCarePlan` thông qua Unique Index `UQ_SeasonalCarePlan_CropSeason` trên `CropSeasonId`.
- THE hệ thống SHALL quản lý trạng thái giai đoạn mùa vụ thực tế `CropSeasonStage.Status` theo 3 trạng thái: `'NotStarted'`, `'Active'`, hoặc `'Closed'`. Tại một thời điểm, mỗi mùa vụ chỉ được phép có tối đa một stage ở trạng thái `'Active'` thông qua Filtered Unique Index `UQ_ActiveStage_Per_Season` (`GBR-47`).
- THE hệ thống SHALL ràng buộc mọi bản ghi điều chỉnh kế hoạch `CarePlanAdjustment` bắt buộc phải có lý do `Reason` không rỗng (`GBR-46`) và ngày hiệu lực `EffectiveDate` nằm trong phạm vi thời gian mùa vụ.
- THE hệ thống SHALL chỉ cho phép giai đoạn mùa vụ đang ở trạng thái `'Active'` (`CropSeasonStage.Status = 'Active'`) tham gia sinh các mốc chăm sóc dự kiến `ExpectedCare` (`GBR-47`).
- THE hệ thống SHALL chỉ sinh duy nhất **01 mốc dự kiến kế tiếp (`Rolling Single Next Expected Date`)** cho mỗi hành động chăm sóc định kỳ (`Recurring`) trong giai đoạn mùa vụ đang hoạt động per Q3 và `GBR-47`; tuyệt đối không sinh trước toàn bộ lịch chăm sóc trải dài suốt giai đoạn. Khi công việc được nghiệm thu thực tế ngoài vườn per `GBR-52`, mốc tiếp theo mới được tính từ ngày nghiệm thu thực tế.
- THE hệ thống SHALL xác định **mốc dự kiến đầu tiên (`Initial ExpectedDate`) của hành động chăm sóc định kỳ phát sinh ngay tại ngày bắt đầu giai đoạn: `ExpectedDate = activeStage.StartDate`** per Q1; tuyệt đối không cộng thêm một khoảng chu kỳ `CycleIntervalDays` cho mốc đầu.
- THE hệ thống SHALL tính mốc chăm sóc dự kiến tiếp theo sau khi một công việc chăm sóc định kỳ được nghiệm thu thực tế ngoài vườn từ ngày nghiệm thu thực tế cộng chu kỳ hiệu lực: `next ExpectedDate = CareTask.VerifiedDate + effectiveInterval`, tuyệt đối không tính từ ngày dự kiến cũ (`GBR-52`, Q3).
- THE hệ thống SHALL KHÔNG reset chu kỳ chăm sóc lặp lại khi một công việc chăm sóc bị hủy (`Cancelled`) (`GBR-61`).
- THE hệ thống SHALL tái tính toán mốc chăm sóc khi có điều chỉnh kế hoạch `CarePlanAdjustment` bằng cách **neo vào ngày nghiệm thu thực tế gần nhất** (`VerifiedDate + chu kỳ mới`) per Q2:
  - Nếu hành động chăm sóc chưa từng được nghiệm thu thực tế trong giai đoạn, hệ thống giữ nguyên mốc đầu tiên tại `StartDate` theo Q1, không dời mốc chỉ vì thay đổi chu kỳ (Q2a); sau lần nghiệm thu đầu tiên, mốc tiếp theo mới áp dụng `VerifiedDate + chu kỳ mới`.
  - Nếu mốc tính toán lại (`VerifiedDate + chu kỳ mới`) rơi vào thời điểm trước ngày hiệu lực `EffectiveDate`, hệ thống giữ nguyên ngày tính ra đó để thể hiện công việc đã đến hạn hoặc quá hạn khi điều chỉnh có hiệu lực; tuyệt đối không chặn ngày tại `EffectiveDate`, không tự dời ngày hoặc sinh thêm mốc (Q2b).
- THE hệ thống SHALL yêu cầu **chủ vườn nhập mốc ngày cụ thể (`ExpectedDate`) cho các hành động chăm sóc một lần (`OneTime`) tại thời điểm kích hoạt giai đoạn mùa vụ** per Q4; hệ thống tuyệt đối không tự suy diễn ngày từ chuỗi văn bản `Milestone`.
- THE hệ thống SHALL hỗ trợ nhiều bản ghi rà soát `StageReview` cho một giai đoạn mùa vụ (`conceptual:441`). Nếu `Decision == 'Keep'`: bắt buộc có lý do `Reason` không rỗng và ngày rà soát tiếp theo `NextReviewDate > ReviewDate` (`GBR-49`). Nếu `Decision == 'Transition'`: bắt buộc toàn bộ công việc chăm sóc trong giai đoạn hiện tại phải ở trạng thái đã nghiệm thu (`Verified`) hoặc hủy có lý do (`Cancelled`) trước khi chuyển pha (`GBR-77`).
- THE hệ thống SHALL sử dụng `RowVersion` (`rowversion` / `byte[]`) làm concurrency token trên cả hai Aggregate Root: `VarietyLifecycles` và `CropSeasons`.
- THE hệ thống SHALL áp dụng cấu hình xóa tầng cơ sở dữ liệu (Referential Actions) bảo đảm **chính xác 38 khóa ngoại vật lý (12 CASCADE, 5 SET_NULL, 21 non-cascading / RESTRICT / NO_ACTION)**, không có multiple cascade paths và 0 cascade cycles (ngăn ngừa 100% lỗi SQL Server 1785 per F4).
- THE hệ thống SHALL áp dụng **chính xác 16 CHECK constraints trên 10 bảng mới của Đợt 4**; bảng `OperationalExpenses` không bổ sung CHECK constraint mới (F4).
- THE hệ thống SHALL áp dụng tiền kiểm tra fail-closed kiểm tra dữ liệu mồ côi trong migration script trước khi gắn khóa ngoại vật lý `FK_OperationalExpenses_CropSeasons_RelatedCropSeasonId` với `ON DELETE SET NULL`, bảo đảm 100% không tự ý xóa hay nullify dữ liệu người dùng (F4). Cột `RelatedCareTaskId` tiếp tục giữ nguyên trạng thái hoãn chờ Đợt 5.

### Theo sự kiện (Event-driven)

- WHEN tạo mới một quy trình chuẩn giống cây trồng (`UC-045`), THE hệ thống SHALL:
  - Yêu cầu `MemberOrchardId` và `VarietyId` hợp lệ.
  - Khởi tạo phiên bản đầu tiên `Version = 1`, `EffectiveDate` hợp lệ, `IsCurrent = true`.
  - Tiếp nhận danh sách các giai đoạn sinh học dài hạn `LifecycleStages` với `StageOrder > 0` duy nhất trong quy trình.
  - Tiếp nhận danh sách các giai đoạn mùa vụ mẫu `SeasonalStages` với `StageOrder > 0` duy nhất trong từng giai đoạn sinh học.
  - Tiếp nhận danh sách các hành động chăm sóc chuẩn `CareActions` tương ứng cho từng giai đoạn mùa vụ.
- WHEN cập nhật quy trình chuẩn giống cây trồng (`UC-046`), THE hệ thống SHALL:
  - Sinh một bản ghi `VarietyLifecycle` mới với `Version = previous.Version + 1`, `EffectiveDate` mới, `IsCurrent = true`.
  - Cập nhật bản ghi phiên bản cũ thành `IsCurrent = false`.
  - Sao chép toàn bộ cây cấu trúc giai đoạn và hành động chăm sóc mới vào phiên bản mới.
  - Bảo toàn nguyên vẹn lịch sử phiên bản cũ để các mùa vụ đã lập không bị ảnh hưởng (`GBR-13`, `GBR-45`).
- WHEN mở một mùa vụ canh tác mới (`UC-047`), THE hệ thống SHALL:
  - Tiếp nhận `ZoneId`, `VarietyId`, `CurrentLifecycleStageId`, `BaselineLifecycleId`, `InitialSeasonalStageId`, `SeasonName`, và `StartDate`.
  - Xác thực giống `VarietyId` phù hợp với giống cây trồng đang quản lý trong vùng `ZoneId` (`GBR-44`, `UC-047:599 step 4`).
  - Xác thực chưa có mùa vụ nào khác đang ở trạng thái `Active` cho cặp `(ZoneId, VarietyId)` (`GBR-44`).
  - Xác thực `InitialSeasonalStageId` thuộc danh sách `SeasonalStages` của `CurrentLifecycleStageId` thuộc `BaselineLifecycleId` (F1).
  - Khởi tạo mùa vụ với `Status = 'Active'`, lưu giữ `InitialSeasonalStageId`, và `EndDate = null`.
- WHEN lập kế hoạch mùa vụ từ quy trình chuẩn (`ApplyCarePlan` per `UC-048`), THE hệ thống SHALL:
  - Kiểm tra mùa vụ đang ở trạng thái `Active` và chưa từng áp dụng kế hoạch (`SeasonalCarePlan` chưa tồn tại).
  - Tạo một bản ghi `SeasonalCarePlan` (1-1 với `CropSeason`) lưu `AppliedLifecycleVersion = baseline.Version` và `CreatedDate`.
  - Sao chép toàn bộ các `SeasonalStages` của `CurrentLifecycleStageId` từ quy trình chuẩn thành các thực thể con `CropSeasonStage` trong mùa vụ thực tế (Quyết định 8, `GBR-45`).
  - Đối chiếu `cropSeason.InitialSeasonalStageId`: Kích hoạt đúng stage có `SeasonalStageId == cropSeason.InitialSeasonalStageId` sang `Status = 'Active'` và gán `StartDate = cropSeason.StartDate`; toàn bộ các stage khác khởi tạo ở `Status = 'NotStarted'` (F1, `UC-048:611 step 4`).
  - Thiết lập ngày rà soát dự kiến `ExpectedReviewDate` cho các giai đoạn.
  - Khởi tạo các mốc chăm sóc dự kiến `ExpectedCare` cho giai đoạn được kích hoạt:
    * Đối với mỗi hành động định kỳ (`Recurring`): sinh đúng 01 mốc dự kiến đầu tiên (`Rolling Single Next Expected Date`) với `ExpectedDate = activeStage.StartDate` (Q1, Q3).
    * Đối với mỗi hành động một lần (`OneTime`): tiếp nhận mốc ngày cụ thể do chủ vườn nhập khi kích hoạt giai đoạn, gán vào `ExpectedCare.ExpectedDate` (Q4).
- WHEN điều chỉnh kế hoạch mùa vụ (`AdjustCarePlan` per `UC-049`), THE hệ thống SHALL:
  - Yêu cầu bắt buộc nhập lý do điều chỉnh `Reason` không rỗng (`GBR-46`).
  - Ghi nhận `OriginalRule` (quy tắc gốc), `AdjustedRule` (quy tắc mới), và ngày hiệu lực `EffectiveDate`.
  - Ghi đè quy tắc baseline từ ngày `EffectiveDate` trở đi khi tính toán lịch chăm sóc trong mùa vụ mà không làm biến dạng baseline gốc (`GBR-45, GBR-46`).
  - Tái tính toán mốc chăm sóc dự kiến tiếp theo của hành động định kỳ bị điều chỉnh: neo vào ngày nghiệm thu thực tế gần nhất `lastTaskVerifiedDate + chu kỳ mới` (Q2); nếu chưa từng có task nghiệm thu trong giai đoạn thì giữ nguyên mốc đầu tại `StartDate` (Q2a); nếu mốc tính lại trước `EffectiveDate` thì giữ nguyên ngày tính ra đó để thể hiện đến hạn/quá hạn, không chặn tại `EffectiveDate` (Q2b).
- WHEN thực hiện rà soát giai đoạn mùa vụ (`ReviewStageTransition` per `UC-050`), THE hệ thống SHALL:
  - Yêu cầu bắt buộc nhập ghi nhận quan sát thực địa `FieldObservations` không rỗng.
  - Nếu quyết định là giữ giai đoạn (`Decision == 'Keep'`):
    * Bắt buộc nhập lý do `Reason` không rỗng và ngày rà soát tiếp theo `NextReviewDate > ReviewDate` (`GBR-49`).
    * Duy trì giai đoạn hiện tại ở trạng thái `Active`.
  - Nếu quyết định là chuyển giai đoạn (`Decision == 'Transition'`):
    * Xác thực toàn bộ công việc chăm sóc thuộc giai đoạn hiện tại đã được nghiệm thu (`Verified`) hoặc hủy có lý do (`Cancelled`) (`GBR-77`).
    * Cập nhật giai đoạn hiện tại: `Status = 'Closed'`, gán `EndDate = ReviewDate`.
    * Tìm giai đoạn kế tiếp theo thứ tự `StageOrder`: Cập nhật `Status = 'Active'`, gán `StartDate = ReviewDate`.
    * Khởi tạo các mốc `ExpectedCare` cho giai đoạn mới được kích hoạt: sinh đúng 01 mốc dự kiến đầu tiên cho mỗi hành động định kỳ với `ExpectedDate = newStage.StartDate` (Q1, Q3); tiếp nhận mốc ngày cụ thể do chủ vườn nhập cho các hành động `OneTime` (Q4).
- WHEN đóng mùa vụ canh tác (`CloseSeason` per `UC-081`), THE hệ thống SHALL:
  - Xác thực mùa vụ đang ở trạng thái `Active`.
  - Xác thực toàn bộ công việc chăm sóc trong toàn bộ mùa vụ đã hoàn tất hoặc hủy (`GBR-79`).
  - Cập nhật mùa vụ: `Status = 'Closed'`, gán `EndDate` bằng ngày đóng mùa (`GBR-78`, `UC-081:1027 step 2`).
- WHEN xóa một bản ghi `CropSeason`, THE hệ thống SHALL:
  - Cascade xóa toàn bộ `SeasonalCarePlans`, `CarePlanAdjustments`, `CropSeasonStages`, `ExpectedCares`, và `StageReviews` thuộc mùa vụ.
  - Tự động gán `SET NULL` cho cột `OperationalExpenses.RelatedCropSeasonId` mà không xóa bản ghi chi phí vận hành.
- WHEN xóa một bản ghi `Varieties`, `Zones`, hoặc `LifecycleStages` đang có `CropSeason` tham chiếu, THE hệ thống SHALL từ chối xóa qua cơ chế `RESTRICT` (`SqlException` 547) để bảo toàn tính toàn vẹn dữ liệu.

### Xử lý lỗi & Edge cases (Unwanted) ★

- WHERE tạo quy trình chuẩn mà không có giai đoạn sinh học dài hạn nào, THE hệ thống SHALL từ chối và trả về lỗi `VarietyLifecycle.StagesRequired` (400).
- WHERE tạo giai đoạn sinh học kinh doanh mà không có giai đoạn mùa vụ nào, THE hệ thống SHALL từ chối và trả về lỗi `VarietyLifecycle.SeasonalStagesRequired` (400).
- WHERE phát hiện trùng lặp `StageOrder` trong cùng phạm vi cha, THE hệ thống SHALL từ chối và trả về lỗi `VarietyLifecycle.DuplicateStageOrder` (400).
- WHERE `CareAction` có `Recurrence == 'Recurring'` nhưng `CycleIntervalDays` không hợp lệ (null hoặc <= 0), THE hệ thống SHALL từ chối và trả về lỗi `VarietyLifecycle.InvalidCycleInterval` (400).
- WHERE `CareAction` có `Recurrence == 'OneTime'` nhưng `Milestone` rỗng, THE hệ thống SHALL từ chối và trả về lỗi `VarietyLifecycle.MilestoneRequired` (400).
- WHERE `CareAction` có `DefaultQuantity` không hợp lệ (<= 0), THE hệ thống SHALL từ chối và trả về lỗi `VarietyLifecycle.InvalidDefaultQuantity` (400).
- WHERE `CareAction.DefaultInventoryItemId` trỏ tới vật tư không thuộc cùng vườn thành viên, THE hệ thống SHALL từ chối và trả về lỗi `VarietyLifecycle.InventoryItemOrchardMismatch` (400).
- WHERE tạo mùa vụ mới nhưng cặp `(ZoneId, VarietyId)` đã có mùa vụ đang `Active`, THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.ActiveSeasonAlreadyExists` (409).
- WHERE giống `VarietyId` không khớp với giống đang quản lý trong vùng `ZoneId`, THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.VarietyZoneMismatch` (400).
- WHERE `CurrentLifecycleStageId` không thuộc quy trình chuẩn căn cứ `BaselineLifecycleId`, THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.LifecycleStageNotFound` (404).
- WHERE `InitialSeasonalStageId` không thuộc danh sách giai đoạn mùa vụ của `CurrentLifecycleStageId`, THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.InitialStageMismatch` (400) (F1).
- WHERE mùa vụ có ngày kết thúc nhỏ hơn ngày bắt đầu (`EndDate < StartDate`), THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.InvalidDateRange` (400).
- WHERE áp dụng kế hoạch cho mùa vụ đã có kế hoạch trước đó, THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.CarePlanAlreadyApplied` (400).
- WHERE điều chỉnh kế hoạch nhưng thiếu lý do `Reason`, THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.AdjustmentReasonRequired` (400).
- WHERE điều chỉnh kế hoạch với `EffectiveDate` nằm ngoài phạm vi mùa vụ, THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.AdjustmentDateOutsideSeason` (400).
- WHERE rà soát với quyết định `Keep` nhưng thiếu lý do hoặc `NextReviewDate <= ReviewDate`, THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.KeepReviewReasonRequired` hoặc `CropSeason.NextReviewDateRequired` (400).
- WHERE rà soát với quyết định `Transition` nhưng vẫn còn công việc chăm sóc chưa hoàn tất hoặc chưa hủy, THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.UnverifiedTasksExist` (400).
- WHERE rà soát với quyết định `Transition` nhưng không còn giai đoạn kế tiếp nào để chuyển pha, THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.StageTransitionInvalid` (400).
- WHERE đóng mùa vụ khi mùa vụ đã ở trạng thái `Closed`, THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.SeasonAlreadyClosed` (400).
- WHERE đóng mùa vụ khi còn công việc chăm sóc chưa hoàn tất hoặc chưa hủy, THE hệ thống SHALL từ chối và trả về lỗi `CropSeason.UnverifiedTasksExist` (400).
- WHERE tạo bản ghi `OperationalExpense` với `RelatedCropSeasonId` chỉ định một mùa vụ không thuộc cùng vườn thành viên (`MemberOrchardId`) hoặc không tồn tại, THE hệ thống SHALL từ chối ở ranh giới nghiệp vụ (Application / Domain validation per `GBR-04`, `UC-075 alt 4.3`).
- WHERE một bản ghi `OperationalExpense` vi phạm toàn vẹn khóa ngoại vật lý tại cơ sở dữ liệu (ví dụ: raw SQL chèn `RelatedCropSeasonId` không tồn tại trong bảng `CropSeasons`), database engine SQL Server SHALL kích hoạt ngoại lệ khóa ngoại (`SqlException` 547) từ chối thao tác; hệ thống phân định rõ ràng giữa kiểm tra nghiệp vụ cùng vườn/tồn tại ở tầng ứng dụng và cơ chế bảo vệ tính toàn vẹn vật lý của database (khóa ngoại vật lý chỉ bảo đảm toàn vẹn dữ liệu, không tự sinh mã lỗi Domain 404).
- WHERE tạo bản ghi `OperationalExpense` với `RelatedCareTaskId` non-null, THE hệ thống SHALL tiếp tục từ chối fail-closed thông qua domain validation `OperationalExpenseErrors.DeferredTargetNotSupported` (400) chờ Đợt 5.

---

## 4. Yêu cầu phi chức năng

- **Thời gian phản hồi:** KPI hiệu năng cho các thao tác Domain & DbContext SaveChanges hiện chưa được chốt (chờ xác định benchmark khi có cấu hình môi trường và đo đạc tải thực tế).
- **Đồng thời (Concurrency):** Sử dụng `RowVersion` (`rowversion` / `byte[]`) trên cả `VarietyLifecycles` và `CropSeasons` để kiểm soát xung đột sửa đổi đồng thời (Optimistic Concurrency Control).
- **Lưu trữ thời gian:** Sử dụng kiểu dữ liệu `DateOnly` trong C# và kiểu `date` trong SQL Server cho toàn bộ các trường mốc ngày nghiệp vụ (`EffectiveDate`, `StartDate`, `EndDate`, `ExpectedReviewDate`, `ReviewDate`, `NextReviewDate`, `ExpectedDate`, `CreatedDate`) theo ADR-010. Tuyệt đối không lưu giờ phút gây sai lệch múi giờ.
- **Độ chính xác số học (Precision):**
  - Định mức vật tư `CareAction.DefaultQuantity`: Lưu `decimal(18,4)` theo ADR-019.
- **Chống chu trình khóa ngoại (No Cascade Cycles):**
  - Thiết kế đồ thị khóa ngoại đảm bảo 0 multiple cascade paths và 0 cascade cycles (ngăn ngừa 100% lỗi SQL Server Error 1785 per F4).
  - 100% foreign keys phải có chỉ mục (`IIndex`) bao phủ.

---

## 5. Dữ liệu (Schema & Quan hệ Bảng)

### 5.1. Danh mục 10 Bảng Mới Đợt 4 & Ràng Buộc Khóa Ngoại

```text
[VarietyLifecycles] (Root)
  └── 1:N [LifecycleStages] (ON DELETE CASCADE)
        └── 1:N [SeasonalStages] (ON DELETE CASCADE)
              └── 1:N [CareActions] (ON DELETE CASCADE) ──(0..1:1, SET_NULL)──> [InventoryItems]

[CropSeasons] (Root) ──(0..1:1, SET_NULL)──< [OperationalExpenses.RelatedCropSeasonId]
  ├── (N:1, RESTRICT)──> [SeasonalStages] (InitialSeasonalStageId - F1)
  ├── 1:1 [SeasonalCarePlans] (ON DELETE CASCADE)
  │     └── 1:N [CarePlanAdjustments] (ON DELETE CASCADE) ──(N:1, RESTRICT)──> [CareActions]
  └── 1:N [CropSeasonStages] (ON DELETE CASCADE) ──(N:1, RESTRICT)──> [SeasonalStages]
        ├── 1:N [ExpectedCares] (ON DELETE CASCADE) ──(N:1, RESTRICT)──> [CareActions]
        └── 1:N [StageReviews] (ON DELETE CASCADE)
```

1. **`VarietyLifecycles`** (Root):
   - `Id` (`uniqueidentifier`, PK, NOT NULL)
   - `MemberOrchardId` (`uniqueidentifier`, FK `MemberOrchards`, NOT NULL, `ON DELETE RESTRICT`)
   - `VarietyId` (`uniqueidentifier`, FK `Varieties`, NOT NULL, `ON DELETE RESTRICT`)
   - `Version` (`int`, NOT NULL, CHK >= 1)
   - `EffectiveDate` (`date`, NOT NULL)
   - `IsCurrent` (`bit`, NOT NULL, DEFAULT 1)
   - `RowVersion` (`rowversion`, NOT NULL)
   - Unique Index: `UQ_VarietyLifecycle_Orchard_Variety_Version` trên `(MemberOrchardId, VarietyId, Version)`
   - Filtered Unique Index: `UQ_Current_VarietyLifecycle_Orchard_Variety` trên `(MemberOrchardId, VarietyId)` WHERE `IsCurrent = 1`

2. **`LifecycleStages`** (Child of VarietyLifecycle):
   - `Id` (`uniqueidentifier`, PK, NOT NULL)
   - `VarietyLifecycleId` (`uniqueidentifier`, FK `VarietyLifecycles`, NOT NULL, `ON DELETE CASCADE`)
   - `StageOrder` (`int`, NOT NULL, CHK > 0)
   - `StageName` (`nvarchar(100)`, NOT NULL)
   - `TechnicalGuidance` (`nvarchar(max)`, NULL)
   - Unique Index: `UQ_LifecycleStage_Order` trên `(VarietyLifecycleId, StageOrder)`

3. **`SeasonalStages`** (Child of LifecycleStage):
   - `Id` (`uniqueidentifier`, PK, NOT NULL)
   - `LifecycleStageId` (`uniqueidentifier`, FK `LifecycleStages`, NOT NULL, `ON DELETE CASCADE`)
   - `StageOrder` (`int`, NOT NULL, CHK > 0)
   - `StageName` (`nvarchar(100)`, NOT NULL)
   - Unique Index: `UQ_SeasonalStage_Order` trên `(LifecycleStageId, StageOrder)`

4. **`CareActions`** (Child of SeasonalStage):
   - `Id` (`uniqueidentifier`, PK, NOT NULL)
   - `SeasonalStageId` (`uniqueidentifier`, FK `SeasonalStages`, NOT NULL, `ON DELETE CASCADE`)
   - `CareType` (`nvarchar(100)`, NOT NULL)
   - `Recurrence` (`varchar(20)`, NOT NULL, CHK IN ('Recurring', 'OneTime'))
   - `CycleIntervalDays` (`int`, NULL)
   - `Milestone` (`nvarchar(150)`, NULL)
   - `Instructions` (`nvarchar(max)`, NULL)
   - `DefaultInventoryItemId` (`uniqueidentifier`, FK `InventoryItems`, NULL, `ON DELETE SET NULL`)
   - `DefaultQuantity` (`decimal(18,4)`, NULL, CHK NULL OR > 0)
   - Index: `IX_CareActions_DefaultInventoryItemId`

5. **`CropSeasons`** (Root):
   - `Id` (`uniqueidentifier`, PK, NOT NULL)
   - `ZoneId` (`uniqueidentifier`, FK `Zones`, NOT NULL, `ON DELETE RESTRICT`)
   - `VarietyId` (`uniqueidentifier`, FK `Varieties`, NOT NULL, `ON DELETE RESTRICT`)
   - `CurrentLifecycleStageId` (`uniqueidentifier`, FK `LifecycleStages`, NOT NULL, `ON DELETE RESTRICT`)
   - `BaselineLifecycleId` (`uniqueidentifier`, FK `VarietyLifecycles`, NOT NULL, `ON DELETE RESTRICT`)
   - `InitialSeasonalStageId` (`uniqueidentifier`, FK `SeasonalStages`, NOT NULL, `ON DELETE RESTRICT` — delta F1)
   - `SeasonName` (`nvarchar(150)`, NOT NULL)
   - `StartDate` (`date`, NOT NULL)
   - `EndDate` (`date`, NULL)
   - `Status` (`varchar(20)`, NOT NULL, DEFAULT 'Active', CHK IN ('Active', 'Closed'))
   - `RowVersion` (`rowversion`, NOT NULL)
   - Filtered Unique Index: `UQ_ActiveCropSeason_Zone_Variety` trên `(ZoneId, VarietyId)` WHERE `Status = 'Active'`
   - Indexes: `IX_CropSeasons_CurrentLifecycleStageId`, `IX_CropSeasons_BaselineLifecycleId`, `IX_CropSeasons_InitialSeasonalStageId`

6. **`SeasonalCarePlans`** (Child of CropSeason):
   - `Id` (`uniqueidentifier`, PK, NOT NULL)
   - `CropSeasonId` (`uniqueidentifier`, FK `CropSeasons`, NOT NULL, `ON DELETE CASCADE`)
   - `AppliedLifecycleVersion` (`int`, NOT NULL, CHK >= 1)
   - `CreatedDate` (`date`, NOT NULL)
   - Unique Index: `UQ_SeasonalCarePlan_CropSeason` trên `(CropSeasonId)`

7. **`CropSeasonStages`** (Child of CropSeason):
   - `Id` (`uniqueidentifier`, PK, NOT NULL)
   - `CropSeasonId` (`uniqueidentifier`, FK `CropSeasons`, NOT NULL, `ON DELETE CASCADE`)
   - `SeasonalStageId` (`uniqueidentifier`, FK `SeasonalStages`, NOT NULL, `ON DELETE RESTRICT`)
   - `StageOrder` (`int`, NOT NULL, CHK > 0)
   - `StageName` (`nvarchar(100)`, NOT NULL)
   - `Status` (`varchar(20)`, NOT NULL, DEFAULT 'NotStarted', CHK IN ('NotStarted', 'Active', 'Closed'))
   - `ExpectedReviewDate` (`date`, NOT NULL)
   - `StartDate` (`date`, NULL)
   - `EndDate` (`date`, NULL)
   - Filtered Unique Index: `UQ_ActiveStage_Per_Season` trên `(CropSeasonId)` WHERE `Status = 'Active'`
   - Indexes: `IX_CropSeasonStages_SeasonalStageId`, `IX_CropSeasonStages_CropSeasonId_StageOrder`

8. **`CarePlanAdjustments`** (Child of SeasonalCarePlan):
   - `Id` (`uniqueidentifier`, PK, NOT NULL)
   - `SeasonalCarePlanId` (`uniqueidentifier`, FK `SeasonalCarePlans`, NOT NULL, `ON DELETE CASCADE`)
   - `CareActionId` (`uniqueidentifier`, FK `CareActions`, NOT NULL, `ON DELETE RESTRICT`)
   - `OriginalRule` (`nvarchar(max)`, NOT NULL)
   - `AdjustedRule` (`nvarchar(max)`, NOT NULL)
   - `Reason` (`nvarchar(500)`, NOT NULL, CHK LEN(TRIM([Reason])) > 0)
   - `EffectiveDate` (`date`, NOT NULL)
   - Indexes: `IX_CarePlanAdjustments_SeasonalCarePlanId`, `IX_CarePlanAdjustments_CareActionId`, `IX_CarePlanAdjustments_EffectiveDate`

9. **`ExpectedCares`** (Child of CropSeasonStage):
   - `Id` (`uniqueidentifier`, PK, NOT NULL)
   - `CropSeasonStageId` (`uniqueidentifier`, FK `CropSeasonStages`, NOT NULL, `ON DELETE CASCADE`)
   - `CareActionId` (`uniqueidentifier`, FK `CareActions`, NOT NULL, `ON DELETE RESTRICT`)
   - `ExpectedDate` (`date`, NOT NULL)
   - Indexes: `IX_ExpectedCares_CropSeasonStageId`, `IX_ExpectedCares_CareActionId`, `IX_ExpectedCares_ExpectedDate`
   - *Đặc tả dữ liệu theo quyết định lịch chăm sóc (Q1–Q4):*
     * Chỉ lưu trữ duy nhất 01 mốc dự kiến kế tiếp (`Rolling Single Next Expected Date`) cho mỗi hành động định kỳ trong active stage (Q3). Không lưu trạng thái persisted (ExpectedCare là mốc kế hoạch, không phải task per GBR-50).
     * Mốc đầu tiên của hành động recurring có `ExpectedDate = activeStage.StartDate` (Q1).
     * Mốc kế tiếp sau nghiệm thu tính từ `CareTask.VerifiedDate + effectiveInterval` (GBR-52); task bị `Cancelled` không reset chu kỳ (GBR-61).
     * Khi có điều chỉnh chu kỳ `CarePlanAdjustment`: neo vào ngày nghiệm thu thực tế gần nhất (Q2); nếu chưa từng nghiệm thu trong giai đoạn thì giữ nguyên mốc đầu tại `StartDate` (Q2a); nếu mốc tính lại rơi vào trước `EffectiveDate` thì giữ nguyên ngày đó thể hiện quá hạn, không chặn tại `EffectiveDate` (Q2b).
     * Mốc cho hành động `OneTime` lưu ngày cụ thể do chủ vườn nhập khi kích hoạt stage, không tự suy từ chuỗi `Milestone` (Q4).

10. **`StageReviews`** (Child of CropSeasonStage):
    - `Id` (`uniqueidentifier`, PK, NOT NULL)
    - `CropSeasonStageId` (`uniqueidentifier`, FK `CropSeasonStages`, NOT NULL, `ON DELETE CASCADE`)
    - `ReviewDate` (`date`, NOT NULL)
    - `FieldObservations` (`nvarchar(1000)`, NOT NULL, CHK LEN(TRIM([FieldObservations])) > 0)
    - `Decision` (`varchar(20)`, NOT NULL, CHK IN ('Transition', 'Keep'))
    - `Reason` (`nvarchar(500)`, NULL)
    - `NextReviewDate` (`date`, NULL)
    - Indexes: `IX_StageReviews_CropSeasonStageId`, `IX_StageReviews_ReviewDate`

### 5.2. Danh Sách Chính Xác 16 CHECK Constraints Đợt 4 (F4)

1. `CK_VarietyLifecycles_Version`: `[Version] >= 1`
2. `CK_LifecycleStages_StageOrder`: `[StageOrder] > 0`
3. `CK_SeasonalStages_StageOrder`: `[StageOrder] > 0`
4. `CK_CareActions_Recurrence`: `[Recurrence] IN ('Recurring', 'OneTime')`
5. `CK_CareActions_RecurrenceRule`: `([Recurrence] = 'Recurring' AND [CycleIntervalDays] IS NOT NULL AND [CycleIntervalDays] > 0 AND [Milestone] IS NULL) OR ([Recurrence] = 'OneTime' AND [Milestone] IS NOT NULL AND [CycleIntervalDays] IS NULL)`
6. `CK_CareActions_DefaultQuantity`: `[DefaultQuantity] IS NULL OR [DefaultQuantity] > 0`
7. `CK_CropSeasons_Status`: `[Status] IN ('Active', 'Closed')`
8. `CK_CropSeasons_Dates`: `[EndDate] IS NULL OR [EndDate] >= [StartDate]`
9. `CK_SeasonalCarePlans_Version`: `[AppliedLifecycleVersion] >= 1`
10. `CK_CropSeasonStages_Status`: `[Status] IN ('NotStarted', 'Active', 'Closed')`
11. `CK_CropSeasonStages_StageOrder`: `[StageOrder] > 0`
12. `CK_CropSeasonStages_Dates`: `([StartDate] IS NULL AND [EndDate] IS NULL) OR ([StartDate] IS NOT NULL AND ([EndDate] IS NULL OR [EndDate] >= [StartDate]))`
13. `CK_CarePlanAdjustments_Reason`: `LEN(TRIM([Reason])) > 0`
14. `CK_StageReviews_Decision`: `[Decision] IN ('Transition', 'Keep')`
15. `CK_StageReviews_Observations`: `LEN(TRIM([FieldObservations])) > 0`
16. `CK_StageReviews_KeepRule`: `([Decision] = 'Keep' AND [Reason] IS NOT NULL AND LEN(TRIM([Reason])) > 0 AND [NextReviewDate] IS NOT NULL AND [NextReviewDate] > [ReviewDate]) OR ([Decision] = 'Transition')`

### 5.3. Cập nhật Bảng `OperationalExpenses`

- Bổ sung quan hệ khóa ngoại vật lý:
  ```csharp
  builder.HasOne<CropSeason>()
      .WithMany()
      .HasForeignKey(x => x.RelatedCropSeasonId)
      .OnDelete(DeleteBehavior.SetNull);
  ```
- Ràng buộc nghiệp vụ cùng vườn (`GBR-04`, `UC-075 alt 4.3`): Việc xác thực `RelatedCropSeasonId` (nếu có) phải thuộc cùng vườn thành viên (`MemberOrchardId`) với bản ghi chi phí được thực thi tại tầng nghiệp vụ (Application / Domain validation) trước khi lưu. Database engine SQL Server chỉ quản lý toàn vẹn dữ liệu vật lý với `ON DELETE SET NULL`.
- Migration script thực hiện tiền kiểm tra fail-closed dữ liệu mồ côi trước khi tạo FK:
  ```sql
  IF EXISTS (SELECT 1 FROM [OperationalExpenses] WHERE [RelatedCropSeasonId] IS NOT NULL AND [RelatedCropSeasonId] NOT IN (SELECT [Id] FROM [CropSeasons]))
      THROW 50000, 'Orphan RelatedCropSeasonId detected in OperationalExpenses table prior to creating foreign key constraint.', 1;
  ```

---

## 6. Sơ đồ trạng thái

### 6.1. Trạng thái Mùa Vụ (`CropSeasonStatus` per GBR-78)

```text
[Active] ──CloseSeason()──► [Closed]
```

- **Chuyển trạng thái HỢP LỆ:**
  - `Active` → `Closed`: khi chủ vườn gọi `CloseSeason(...)` và toàn bộ công việc chăm sóc đã hoàn tất/hủy (`GBR-78, 79`).
- **Chuyển trạng thái CẤM:**
  - `Closed` → `Active`: Mùa vụ đã đóng là bất biến, không thể mở lại (`GBR-80`).
- **Bất biến:**
  1. Chỉ có tối đa 1 mùa vụ `Active` cho mỗi cặp `(ZoneId, VarietyId)`.
  2. Mùa vụ ở trạng thái `Closed` bắt buộc có `EndDate >= StartDate`.

### 6.2. Trạng thái Giai Đoạn Mùa Vụ Thực Tế (`CropSeasonStageStatus`)

```text
[NotStarted] ──Kích hoạt ban đầu (UC-048) / Chuyển pha (UC-050)──► [Active] ──Review: Transition──► [Closed]
```

- **Chuyển trạng thái HỢP LỆ:**
  - `NotStarted` → `Active`: Khi áp dụng kế hoạch (cho stage có `SeasonalStageId == InitialSeasonalStageId` per F1) hoặc khi chuyển pha từ giai đoạn trước (`Decision == 'Transition'`).
  - `Active` → `Closed`: Khi chuyển pha (`Decision == 'Transition'`) hoặc khi đóng mùa vụ.
- **Chuyển trạng thái CẤM:**
  - `Closed` → `Active` hoặc `Closed` → `NotStarted`: Giai đoạn đã đóng không thể kích hoạt lại.
- **Bất biến:**
  1. Chỉ có tối đa 1 stage ở trạng thái `Active` trong một mùa vụ (`UQ_ActiveStage_Per_Season`).
  2. Stage ở trạng thái `Active` hoặc `Closed` bắt buộc có `StartDate` khác null.

---

## 7. Tiêu chí nghiệm thu

### 7.1. Domain Unit Tests

- [ ] `VarietyLifecycle` khởi tạo thành công khi có ít nhất 1 `LifecycleStage` và ít nhất 1 `SeasonalStage` trong stage kinh doanh (`UC-045`).
- [ ] `VarietyLifecycle` từ chối khi không có giai đoạn sinh học dài hạn (`StagesRequired`) hoặc không có giai đoạn mùa vụ (`SeasonalStagesRequired`).
- [ ] Chấp nhận các giá trị `StageOrder` cách quãng (như 10, 20, 30) và từ chối khi trùng lặp `StageOrder` trong cùng phạm vi cha (F3).
- [ ] `CareAction` bắt buộc `CycleIntervalDays > 0` và `Milestone = null` khi `Recurring`; bắt buộc `Milestone` không rỗng và `CycleIntervalDays = null` khi `OneTime` (`GBR-43`).
- [ ] `CareAction` từ chối khi `DefaultQuantity <= 0`.
- [ ] `UpdateLifecycle` tăng `Version = previous.Version + 1`, gán `previous.IsCurrent = false`, `new.IsCurrent = true`, bảo toàn lịch sử bản ghi cũ (`UC-046`).
- [ ] `CropSeason` khởi tạo thành công khi `InitialSeasonalStageId` thuộc `CurrentLifecycleStageId` của `BaselineLifecycleId`, gán `Status = 'Active'` và lưu giữ `InitialSeasonalStageId` (F1).
- [ ] `CropSeason` từ chối khi `InitialSeasonalStageId` không thuộc `CurrentLifecycleStageId` được chọn (`InitialStageMismatch` per F1).
- [ ] `CropSeason` từ chối khi `EndDate < StartDate`.
- [ ] `ApplyCarePlan` sao chép các giai đoạn mẫu thành `CropSeasonStage`, kích hoạt đúng stage có `SeasonalStageId == InitialSeasonalStageId` sang `Active` (các stage khác giữ `NotStarted`), gán `StartDate = season.StartDate`, sinh đúng 01 mốc dự kiến đầu tiên cho mỗi hành động recurring với `ExpectedDate = activeStage.StartDate` (không cộng thêm cycle per Q1, Q3), và tiếp nhận mốc ngày cụ thể cho hành động `OneTime` do chủ vườn nhập (Q4, F1, UC-048).
- [ ] `ApplyCarePlan` từ chối khi mùa vụ đã có kế hoạch trước đó (`CarePlanAlreadyApplied`).
- [ ] `ExpectedCare` tính mốc tiếp theo cho hành động recurring từ `CareTask.VerifiedDate + effectiveInterval` (`GBR-52`, Q3); công việc bị `Cancelled` không reset chu kỳ (`GBR-61`).
- [ ] `AdjustCarePlan` bắt buộc có lý do `Reason` không rỗng, lưu vết `OriginalRule`, `AdjustedRule`, và ghi đè rule baseline từ ngày `EffectiveDate` (`UC-049`).
- [ ] `AdjustCarePlan` tái tính toán mốc dự kiến kế tiếp của hành động recurring neo theo ngày nghiệm thu thực tế gần nhất `lastTaskVerifiedDate + chu kỳ mới` (Q2).
- [ ] `AdjustCarePlan` khi chưa từng có task nào được nghiệm thu trong giai đoạn thì giữ nguyên mốc đầu tại `StartDate`, không dời mốc chỉ vì thay đổi chu kỳ (Q2a).
- [ ] `AdjustCarePlan` khi mốc tính lại (`VerifiedDate + chu kỳ mới`) nhỏ hơn `EffectiveDate` thì giữ nguyên ngày tính ra đó để thể hiện quá hạn khi điều chỉnh có hiệu lực, không chặn tại `EffectiveDate` (Q2b).
- [ ] `ReviewStageTransition` với quyết định `Keep` bắt buộc có lý do và `NextReviewDate > ReviewDate` (`GBR-49`).
- [ ] `ReviewStageTransition` với quyết định `Transition` đóng active stage, kích hoạt stage kế tiếp sang `Active`, gán `StartDate` bằng ngày chuyển đổi, sinh đúng 01 mốc dự kiến đầu tiên cho hành động recurring trong stage mới với `ExpectedDate = newStage.StartDate` (Q1, Q3), tiếp nhận ngày cụ thể cho hành động `OneTime` (Q4), và từ chối nếu còn công việc chưa nghiệm thu/hủy (`GBR-77`).
- [ ] `CloseSeason` chuyển `Status = 'Closed'`, gán `EndDate`, và từ chối nếu còn công việc chưa hoàn tất hoặc đã đóng trước đó (`GBR-78, 79`).
- [ ] `OperationalExpense` khi mở liên kết `RelatedCropSeasonId` chỉ chấp nhận mùa vụ thuộc cùng vườn thành viên (`MemberOrchardId`) per `GBR-04` và `UC-075 alt 4.3`; từ chối ở ranh giới nghiệp vụ khi chỉ định mùa vụ của vườn khác.

### 7.2. Architecture Tests

- [ ] Toàn bộ 10 thực thể Đợt 4 là class `sealed`, constructor `internal`, factory method `public`, không reference `Microsoft.EntityFrameworkCore` (ADR-001).
- [ ] Cột `CareAction.DefaultQuantity` có kiểu `decimal(18,4)` (ADR-019).
- [ ] Toàn bộ 100% foreign keys Đợt 4 đều có `IIndex` bao phủ.
- [ ] Các Filtered Unique Indexes (`UQ_Current_VarietyLifecycle_Orchard_Variety`, `UQ_ActiveCropSeason_Zone_Variety`, `UQ_ActiveStage_Per_Season`) tồn tại trong model metadata.
- [ ] Toàn bộ chính xác 16 CHECK constraints trên 10 bảng mới tồn tại trong model metadata (F4).
- [ ] Toàn bộ các mã lỗi Domain mới trong `VarietyLifecycleErrors` và `CropSeasonErrors` tuân thủ quy ước 2 đoạn và được đăng ký vào OpenApi catalog.

### 7.3. Persistence Integration Tests

- [ ] Lưu và nạp lại toàn bộ cây 4 tầng của `VarietyLifecycle` nguyên vẹn qua DbContext reload.
- [ ] Lưu và nạp lại `CropSeason` cùng `SeasonalCarePlan`, các `CropSeasonStages`, xác minh bảo toàn `InitialSeasonalStageId` và trạng thái `Active` của stage tương ứng qua DbContext reload (F1).
- [ ] Cơ sở dữ liệu từ chối chèn 2 mùa vụ cùng `Active` trong cùng một vùng canh tác cho cùng một giống (`UQ_ActiveCropSeason_Zone_Variety`).
- [ ] Cơ sở dữ liệu từ chối chèn 2 stage cùng `Active` trong cùng một mùa vụ (`UQ_ActiveStage_Per_Season`).
- [ ] Cơ sở dữ liệu từ chối vi phạm CHECK constraints trên `CareActions`, `CropSeasons`, `StageReviews`.
- [ ] Gán `OperationalExpenses.RelatedCropSeasonId` hợp lệ thuộc cùng vườn thành viên, thực thi raw SQL `DELETE` trên `CropSeasons` khi dependent không được tracked, chứng minh chính database engine SQL Server tự động cascade `SET NULL` cột `RelatedCropSeasonId`.
- [ ] Thực thi raw SQL `DELETE` trên `Varieties` hoặc `Zones` khi có `CropSeason` tham chiếu, chứng minh database engine kích hoạt `SqlException` 547 (`RESTRICT`) từ chối xóa và bảo toàn dữ liệu.

### 7.4. Kiểm Chứng Migration Mục 5.3 Cho Đợt 4

- [ ] Áp dụng migration chuỗi từ đầu đến migration 04 `AddLifecycleAndCropSeasons` trên DB test rỗng thành công (Fresh Migration).
- [ ] Nâng cấp từ baseline cũ `20260929`, seed Users/RefreshTokens/Phase1/Batch2/Batch3, nâng cấp lên migration 04 bảo toàn 100% dữ liệu (Upgrade Baseline).
- [ ] Xác nhận toàn bộ 38 khóa ngoại vật lý và model metadata không có multiple cascade paths và 0 cascade cycles (12 CASCADE, 5 SET_NULL, 21 non-cascading — F4).
- [ ] Xác nhận 38/38 khóa ngoại đều có index bao phủ.
- [ ] Xác nhận `GetPendingMigrationsAsync() == 0` và `HasPendingModelChanges() == false`.

---

## 8. Ngoài phạm vi (Out of Scope) ★

- **KHÔNG làm:** Tạo REST API Controllers, Endpoints, hoặc Routes cho quy trình mẫu và mùa vụ (`/api/variety-lifecycles`, `/api/crop-seasons`) — lý do: Scope Đợt 4 tập trung hoàn thiện tầng Domain Model & SQL Persistence theo Mục 5.2. API contract và controllers sẽ được phát triển trong feature SPEC riêng.
- **KHÔNG làm:** Tạo MediatR Commands, Queries, Handlers, DTOs hoặc AutoMapper profiles cho các use case `UC-045` đến `UC-051`, `UC-081` — lý do: Tách biệt ranh giới CQRS/API với Domain/Persistence.
- **KHÔNG làm:** Tạo các thực thể Công việc chăm sóc thực tế `CareTasks`, Phân công lao động `Workers`, Tài nguyên công việc `TaskResources` (Phân hệ 6 thuộc Đợt 5) — lý do: Thuộc phạm vi Đợt 5 per Mục 5.2. Khóa ngoại `OperationalExpenses.RelatedCareTaskId` tiếp tục giữ trạng thái hoãn (NULL).
- **KHÔNG làm:** Tạo các thực thể và use case Thu hoạch, Doanh thu, Báo cáo tài chính mùa vụ (`UC-078` đến `UC-080`, `UC-082`, `UC-087`) — lý do: Thuộc phạm vi Đợt 6.
- **KHÔNG làm:** Tạo Background Jobs tự động nhắc việc chăm sóc (`JOB-02`) hoặc tự động nhắc rà soát giai đoạn (`JOB-03`) — lý do: Dịch vụ nền thuộc tầng Infrastructure/Worker sẽ được tích hợp sau khi hoàn tất tầng nghiệp vụ.
- **KHÔNG tự đổi:** Ranh giới Aggregate của `SeasonalCarePlan` (giữ là child entity 1-1 của `CropSeason` per Quyết định 8 đã chốt).
- **KHÔNG tự đổi:** Kiểu dữ liệu mốc ngày (giữ `DateOnly` trong C# và `date` trong SQL Server per ADR-010 đã chốt).
- **KHÔNG tự đổi:** Đích trỏ của `CareAction.DefaultInventoryItemId` (giữ trỏ tới kho vật tư của vườn `MemberOrchardId` per Quyết định 10 đã chốt).

---

## 9. Quyết định Nghiệp vụ Lịch Chăm sóc (Scheduling Decisions — Resolved F2)

> ✅ **Toàn bộ 4 câu hỏi nghiệp vụ Q1–Q4 cùng 2 trường hợp mở rộng Q2a/Q2b đã được Người dùng trực tiếp lựa chọn và phê duyệt chính thức bằng văn bản ngày 2026-10-23 (`BE-domain-batch4-scheduling-decisions-2026-10-23.md`):**

- [x] **Q1: Mốc dự kiến đầu tiên (`Initial ExpectedDate`):** ĐÃ CHỐT — Phát sinh **ngay ngày bắt đầu giai đoạn**: `ExpectedDate = activeStage.StartDate`. Tuyệt đối không cộng thêm một khoảng chu kỳ `CycleIntervalDays` cho mốc đầu.
- [x] **Q2: Điểm neo khi đổi chu kỳ (`CarePlanAdjustment`):** ĐÃ CHỐT — Neo vào **ngày nghiệm thu thực tế gần nhất** (`lastTaskVerifiedDate + chu kỳ mới`); không dùng ngày dự kiến cũ hoặc tự đặt lại neo tại ngày hiệu lực điều chỉnh.
  - [x] **Q2a: Trường hợp chưa từng nghiệm thu trong giai đoạn:** ĐÃ CHỐT — Giữ mốc đầu tại `StartDate` theo Q1, không dời mốc chỉ vì thay đổi chu kỳ. Sau lần nghiệm thu đầu tiên, mốc tiếp theo mới áp dụng `VerifiedDate + effectiveInterval`.
  - [x] **Q2b: Mốc tính lại rơi vào trước ngày hiệu lực:** ĐÃ CHỐT — Giữ nguyên ngày tính ra từ `VerifiedDate + chu kỳ mới` để thể hiện công việc đã đến hạn/quá hạn khi điều chỉnh có hiệu lực. Tuyệt đối không chặn ngày tại `EffectiveDate`, không tự dời ngày hoặc sinh thêm mốc.
- [x] **Q3: Chân trời lập lịch (`Scheduling Horizon`):** ĐÃ CHỐT — Sinh **đúng 01 mốc kế tiếp (`Rolling Single Next Expected Date`)** cho mỗi hành động recurring trong giai đoạn đang `Active`; tuyệt đối không sinh trước toàn bộ lịch. Khi công việc được nghiệm thu ngoài thực địa per `GBR-52` tại Đợt 5, mốc kế tiếp mới được tính từ ngày nghiệm thu thực tế.
- [x] **Q4: Mốc ngày cho hành động `OneTime` có `Milestone` dạng chuỗi:** ĐÃ CHỐT — **Chủ vườn nhập mốc ngày cụ thể khi kích hoạt giai đoạn**. Hệ thống không tự suy ngày từ chuỗi `Milestone` dạng chữ và không chọn cơ chế sự kiện quan sát thực địa.

*Ràng buộc nền tảng giữ nguyên:*
- `GBR-52`: Next expected date của recurring care tính từ ngày CareTask được Verified thực tế + effective interval, không từ ngày dự kiến cũ.
- `GBR-61`: Cancelled không tính là đã thực hiện và không reset chu kỳ chăm sóc.
- Điều chỉnh chỉ áp dụng theo ngày hiệu lực, không làm biến dạng baseline gốc.
- Chỉ giai đoạn `Active` tham gia sinh `ExpectedCare`. CareTask/jobs/API/CQRS vẫn ngoài phạm vi Đợt 4.
- "Một mốc kế tiếp" không tự cấp quyền xóa lịch sử, thay đổi mô hình dữ liệu hoặc triển khai Đợt 5.

---

## 10. Trước khi chuyển sang APPROVED

- [x] Các câu hỏi Q1, Q2 (kèm Q2a, Q2b), Q3, Q4 tại Mục 9 đã được Người dùng phê duyệt chính thức bằng văn bản ngày 2026-10-23 (`BE-domain-batch4-scheduling-decisions-2026-10-23.md`).
- [x] Các thuật toán sinh lịch đã thống nhất được chuyển hóa toàn diện thành các điều khoản `SHALL`, luồng/edge case, mô tả dữ liệu và tiêu chí nghiệm thu cụ thể trong Mục 3, Mục 5.1 và Mục 7.
- [x] Toàn bộ các issue phát hiện trong quá trình AI review (F1, F2, F3 của Đợt 4) đã được xử lý triệt để trong SPEC DRAFT.
- [x] Không còn từ ngữ mơ hồ ("hợp lý", "phù hợp", "tự động").
- [x] Navigator thực hiện review chính thức tài liệu SPEC bản đồng bộ quyết định lịch chăm sóc và xác nhận đạt yêu cầu ngày 2026-10-23 (`BE-domain-batch4-scheduling-sync-acceptance-2026-10-23.md`).
- [x] Đổi `Status: DRAFT` → `Status: APPROVED`, tăng Version lên `1.0.0` (Đã công bố ngày 2026-10-23).
- [ ] Commit tài liệu: Chưa thực hiện commit vì lệnh Git vẫn đang bị cấm dưới mọi hình thức theo chính sách an toàn của dự án.
