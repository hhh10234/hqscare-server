# SPEC — Quản Lý Công Việc Chăm Sóc, Cổng Nhân Công & Giám Sát Bất Thường (Care Tasks, Worker Portal & Abnormal Findings - feat-care-task)

> Version: 1.2.2 | Owner: Backend Team | Ngày: 2026-10-26  
> Status: APPROVED — Đặc tả kỹ thuật cấp phân hệ (SPEC) cho Đợt 5 (Công việc chăm sóc, Nhân công & Giám sát bất thường) đã được Navigator nghiệm thu nội dung chính thức tại `BE-domain-batch5-spec-acceptance-2026-10-24.md` và đồng bộ delta persistence báo cáo hoàn thành/lịch sử theo nghiệm thu C1 tại `BE-domain-batch5-completion-c1-acceptance-2026-10-24.md`. Bản đặc tả chuẩn hóa toàn diện 9 thực thể, 4 Aggregate Roots, các quyết định kiến trúc Quyết định 7 (Worker theo vườn, phone composite key, 1 worker báo hoàn thành -> Completed, chủ vườn độc quyền Verify) và Quyết định 9 (không tạo Users giả cho Worker, giữ ranh giới actor/audit), bẻ gãy chu trình vòng CareTask -> Finding một chiều, chốt mốc tính recurring theo actualVerifiedDate theo ngày nghiệp vụ Việt Nam (R1), hợp đồng persistence invitation link gồm 3 trường theo State Lifecycle (R2), validation InspectionDate qua TimeProvider ngày Việt Nam (R3), mở khóa ngoại OperationalExpenses.RelatedCareTaskId cơ chế fail-closed (R4), kế hoạch kiểm chứng 6 nhóm Mục 5.3 (R5), các điều chỉnh W1–W4, hợp đồng đối soát W2-R, và hợp đồng persistence báo cáo hoàn thành duy nhất qua cột `CompletionPayload: nvarchar(max) NULL` chứa Current và History (C1). Ngày 2026-10-26, người dùng duyệt delta lưu bền own reservation tại `TaskResources.ReservedQuantity decimal(18,4) NOT NULL DEFAULT 0` cùng CHECK `0 <= ReservedQuantity AND ReservedQuantity <= PlannedQuantity`, theo thiết kế plan §15.33 và Duyệt Navigator mới nhất. Đã có triển khai Batch 5 từng phần; delta reservation này chưa được nghiệm thu triển khai, SQL/runtime vẫn UNVERIFIED và task tổng giữ REVIEW. APPROVED là trạng thái đặc tả, không phải nghiệm thu code/migration/runtime. Delta v1.2.2 ngày 2026-10-26 đã được người dùng duyệt: `CareTasks.ExpectedCareId` giữ nullable nhưng đổi `SET NULL` thành `RESTRICT` (`NO ACTION` trên SQL Server), theo plan §15.34 và hiệu chỉnh tại Duyệt Navigator 12:45:36 +07:00. Người dùng đồng thời duyệt ngoại lệ sửa hẹp migration Batch5 hiện hữu cùng metadata/tests liên quan để xử lý blocker SQL1785 ở fresh chain; chưa nghiệm thu triển khai delta này và chưa cấp chạy lại SQL/reset.

---

> ℹ️ **Phạm vi tài liệu:** Đây là bản đặc tả kỹ thuật cấp phân hệ (SPEC) cho phạm vi **Domain & Persistence** của 9 thực thể thuộc Phân hệ 6 (Mục 4.7) và Phân hệ 7 (Mục 4.8):
> - **Aggregate Root 1:** `CareTask` (cùng 4 child entities: `TaskResource`, `ProgressUpdate`, `CareTaskWorker`, `CareTaskPlant`).
> - **Aggregate Root 2:** `Worker` (Aggregate Root độc lập, thuộc `MemberOrchard`).
> - **Aggregate Root 3:** `InspectionResult` (Aggregate Root độc lập).
> - **Aggregate Root 4:** `Finding` (cùng child entity: `FindingObservation`).
> - **Mở khóa ngoại hoãn:** `OperationalExpenses.RelatedCareTaskId` (Phương án A đã nghiệm thu tại Đợt 3, nay được kích hoạt với referential action `ON DELETE SET NULL` và validation dữ liệu hiện hữu).
> 
> Các phần về API Controllers, MediatR CQRS Handlers, DTOs, Mapping Profile, Worker Portal Web/PWA UI, Azure Blob Storage upload cho ảnh hoàn thành, Background Jobs sinh task tự động, và Phân hệ Thu hoạch / Chế biến (Đợt 6 & 7) được hoãn (deferred) cho các feature spec độc lập tiếp theo.

---

## 1. Bối cảnh & Mục tiêu

- **Bối cảnh:** Phân hệ Quản lý công việc chăm sóc, Cổng nhân công và Giám sát bất thường tại Vườn thành viên HQSCare (`MemberOrchard`) giải quyết bài toán tổ chức thi công thực tế các biện pháp canh tác ngoài vườn (phân biệt với kế hoạch lý thuyết `ExpectedCare`), điều phối lao động thời vụ thông qua thư mời linh hoạt mà không đòi hỏi tài khoản hệ thống phức tạp, đồng thời phát hiện, ghi nhận và xử lý dứt điểm các bất thường sâu bệnh hại xuyên mùa vụ (tuân thủ `GBR-02`, `GBR-04`, `GBR-05`, `GBR-40`, `GBR-50`, `GBR-51`, `GBR-52`, `GBR-53`, `GBR-54`, `GBR-55`, `GBR-56`, `GBR-57`, `GBR-58`, `GBR-59`, `GBR-60`, `GBR-61`, `GBR-62`, `GBR-63`, `GBR-64`, `GBR-65`, `GBR-66`, `GBR-67`, `GBR-68`, `GBR-69`, `GBR-70`, `GBR-71`, `GBR-72`, `GBR-73`, `GBR-74`, `GBR-75`, `GBR-87`, `GBR-88`, `GBR-89`, `GBR-90`, `GBR-91`, `GBR-92`, `GBR-93`, `GBR-100`, `GBR-118`, và các use case `UC-052`, `UC-053`, `UC-054`, `UC-055`, `UC-056`, `UC-057`, `UC-058`, `UC-059`, `UC-060`, `UC-061`, `UC-062`, `UC-063`, `UC-064`, `UC-065`, `UC-066`, `UC-074`).
- **Kế thừa nền tảng đã nghiệm thu:** Kế thừa đầy đủ Master Data đã nghiệm thu tại Đợt 1 (`MemberOrchards`, `Varieties`, `Units`, `InputProducts`), Cấu trúc không gian vườn tại Đợt 2 (`Zones`, `PlantingRows`, `PlantPositions`, `Plants`), Kho vật tư & Chi phí vận hành tại Đợt 3 (`InventoryItems`, `InventoryMovements`, `OperationalExpenses`), và Quy trình chuẩn & Kế hoạch mùa vụ tại Đợt 4 (`VarietyLifecycles`, `CropSeasons`, `CropSeasonStages`, `ExpectedCares`, `CareActions`).
- **Mục tiêu phân hệ Đợt 5:**
  1. **Quản lý Công việc Chăm sóc Thực tế (`CareTask` Aggregate):**
     - Cho phép Chủ vườn (`OrchardOwner`) quyết định và khởi tạo công việc thực tế ngoài vườn (`GBR-50`), phân biệt rõ ràng với kế hoạch dự kiến `ExpectedCare` (`GBR-51`).
     - Phân định rõ hai loại công việc (`TaskType` per `conceptual:451`):
       * `RoutineCare`: Công việc chăm sóc định kỳ theo mùa vụ. Bắt buộc phải gắn với một Mùa vụ đang hoạt động (`CropSeasonId != null` ở trạng thái `Active`) và giai đoạn mùa vụ tương ứng (`CropSeasonStageId != null`) per `F07:13–14`, plan:10316, data dictionary:493.
       * `Corrective`: Công việc khắc phục bất thường sâu bệnh hại (`GBR-71`). Gắn với `FindingId` và biện pháp điều trị được chọn `ChosenTreatment`. `CropSeasonId` là nullable để hỗ trợ xử lý bất thường xuyên mùa vụ hoặc ngoài chu kỳ.
     - Hỗ trợ đa dạng phạm vi mục tiêu (`TargetScope` per `GBR-53`): Vùng (`Zone`), Luống (`Row`), Cây đơn lẻ (`Plant`), hoặc Nhóm cây cụ thể (`SpecificPlants` liên kết qua `CareTaskPlant`). Toàn bộ cây trong `CareTaskPlant` bắt buộc phải thuộc cùng vùng canh tác `TargetZoneId`.
     - Quản lý vòng đời trạng thái nghiêm ngặt (`CareTaskStatus` per `GBR-57`): `Scheduled` -> `InProgress` -> `Completed` -> `Verified` hoặc `Cancelled`. Hỗ trợ công việc kéo dài nhiều ngày (`GBR-54`). Trạng thái quá hạn (`Overdue`) là giá trị suy diễn động lúc truy vấn, không lưu cột trong cơ sở dữ liệu (`GBR-60`).
     - Điều chỉnh lịch thi công (`Reschedule` per `UC-054`): Chỉ cho phép khi task ở trạng thái `Scheduled`. Từ chối nếu task không còn ở `Scheduled` hoặc ngày thực hiện mới là ngày trong quá khứ so với ngày nghiệp vụ Việt Nam (tính theo `TimeProvider` UTC+7, ADR-010).
     - Điều chỉnh chi tiết thi công (`UpdateDetails` per `UC-053`): Khi `Scheduled`, cho phép cập nhật hướng dẫn thi công, ghi chú, định mức vật tư và công cụ (kèm tính toán lại dự trữ). Sau khi công việc đã bắt đầu (`InProgress`), **tuyệt đối khóa không cho sửa chi tiết thi công** (`ExecutionDate`, `TargetScope`, `Targets`, `WorkInstructions`, danh mục vật tư); **chỉ cho phép bổ sung `Notes`**, gửi `ProgressUpdate`, báo cáo hoàn thành, hoặc hủy task (`UC-053:26–28`).
     - Cơ chế làm lại có kiểm soát (`Rework` per `GBR-59`, `F07:83`) & Lưu bền Báo cáo hoàn thành / Lịch sử (C1): Khi chủ vườn kiểm tra không đạt, chuyển từ `Completed` quay về `InProgress`, bắt buộc nhập lý do làm lại `ReworkReason`. Bảng `CareTasks` lưu trữ một cột duy nhất `CompletionPayload: nvarchar(max) NULL` chứa cả Báo cáo hoàn thành hiện tại (`Current`) và Danh sách lịch sử làm lại (`History`). Khi `ReportCompletion`, báo cáo được ghi vào `Current` (gồm `CompletedAt`, `CompletedByWorkerId` nullable khi chủ vườn tự hoàn thành, `CompletionNotes`, và `PhotoAttachmentIds` kiểu `Guid` theo `Attachment.Id`). Khi `Rework`, bản ghi `Current` hiện tại được đóng dấu bổ sung thông tin rework (`ReworkedAt`, `ReworkReason`, `ReworkedByUserId`), chuyển vào danh sách `History`, sau đó làm sạch `Current = null`, bảo toàn nguyên vẹn toàn bộ báo cáo và hình ảnh của lần hoàn thành trước, không xóa trắng hay ghi đè lịch sử. Khi `Verify`, báo cáo `Current` cuối cùng cùng toàn bộ `History` được lưu giữ nguyên vẹn. Cả hai thành phần được lưu và phục hồi qua persistence payload (cột nhận giá trị `NULL` khi chưa có báo cáo `Current` và `History` rỗng).
     - Xử lý bất thường không dứt điểm (`GBR-74`): Nếu biện pháp xử lý của một `Corrective Task` đã hoàn thành và nghiệm thu (`Verified`) nhưng sau đó khi tái đánh giá (qua `FindingObservation`) nhận thấy bất thường vẫn chưa dứt điểm, Chủ vườn lập một `CareTask` khắc phục MỚI liên kết với cùng `FindingId`, **tuyệt đối không mở lại task cũ đã đóng**. Phân biệt rõ với `Rework` (chỉ áp dụng trong quá trình nghiệm thu khi công việc chưa đạt, chuyển từ `Completed` về lại `InProgress` trong cùng task).
     - Hủy công việc minh bạch (`Cancel` per `GBR-61`): Bắt buộc có `CancellationReason`; tự động giải phóng 100% vật tư dự trữ (`GBR-89`). Task bị hủy không được tính là đã chăm sóc và không làm reset chu kỳ lặp lại.
     - Nghiệm thu độc quyền (`Verify` per `GBR-58`, `UC-058`): Chỉ có Chủ vườn mới có quyền nghiệm thu. Khi nghiệm thu: ghi nhận tiêu hao vật tư thực tế, cập nhật trạng thái công cụ (thu hồi/hỏng/mất), giải phóng lượng dự trữ dư thừa (`GBR-90`), và tính toán ngày dự kiến tiếp theo cho chăm sóc định kỳ `NextExpectedDate = actualVerifiedDate + CycleIntervalDays` theo ngày nghiệp vụ Việt Nam (UTC+7, ADR-010, `GBR-52`).
  2. **Điều phối Nhân công & Cổng Nhân công (`Worker` & `WorkerPortal`):**
     - Quản lý hồ sơ nhân công thời vụ gắn với từng Vườn thành viên (`MemberOrchardId` per Quyết định 7), định danh qua số điện thoại `(MemberOrchardId, PhoneNumber)` (`CD-08.cls:79`).
     - Tuân thủ Quyết định 9 và `GBR-02`/`GBR-05`: **Tuyệt đối không tạo tài khoản trong bảng `Users`** cho nhân công. Không có email, không có mật khẩu. Nhân công truy cập Worker Portal qua liên kết/mã QR thư mời với token phiên ngắn hạn mang claim `careTaskId` và `workerId`.
     - Người dùng chốt bổ sung #99 ngày 23/12/2026 cho GBR-55. Ghi mới chỉ nhận một nhân công. Giữ đủ nhân công lịch sử khi đọc công việc và chi phí. Khi nhân công báo cáo hoàn thành kèm ảnh chụp thực địa, task chuyển sang `Completed` (`UC-062`).
     - Hợp đồng Persistence cho thư mời nhân công (R2, W4): Điều khiển hiệu lực theo State Lifecycle (`IsInvitationActive = 1` khi `Scheduled`/`InProgress`, tự hủy khi đóng task). Tách bạch rõ ranh giới kiến trúc:
       * *Domain Entity (`CareTask`):* Cung cấp phương thức `ActivateInvitation(tokenHash, protectedToken)` chỉ nhận và lưu trữ các chuỗi an toàn đã được chuẩn bị từ bên ngoài (`InvitationTokenHash`, `InvitationProtectedToken`) và bật `IsInvitationActive = 1`. Tự động vô hiệu hóa (`IsInvitationActive = 0`) khi task chuyển sang `Completed`, `Verified`, hoặc `Cancelled`. Domain **tuyệt đối không mang dependency vào thư viện/dịch vụ mã hóa hay sinh URL/QR**.
       * *Application Service (`IInvitationLinkService` per `CD-07.cls:182–187`):* Chịu trách nhiệm sinh token ngẫu nhiên, tính mã băm SHA-256 (`HashToken`), mã hóa bảo vệ token qua Data Protection (`Create`), và giải mã an toàn chuỗi ciphertext để lấy lại URL/QR khi mở lại (`Reopen`).
  3. **Quản lý Vật tư & Nhật ký Tiến độ (`TaskResource`, `ProgressUpdate`):**
     - `TaskResource` quản lý định mức vật tư tiêu hao và công cụ làm việc (`GBR-88..90`), liên kết trực tiếp sang kho của vườn `InventoryItemId` (Đợt 3). Áp dụng độ chính xác số học `decimal(18,4)` theo ADR-019.
     - Hợp đồng dự trữ kho (`InventoryReservationService` per `F07:15, 27–28`, `CD-07.cls:144–150`):
       * `Reserve`: Khi tạo task hoặc thêm vật tư, thực hiện dự trữ theo loại kho, phát `ShortageWarning` nếu thiếu và **không chặn việc tạo/lên lịch task** (`GBR-88`, `GBR-91`). Material giữ semantics `Reserve(PlannedQuantity)`: `MaterialAvailableQuantity = OnHandQuantity - ReservedQuantity` có thể âm; cột `AvailableQuantity` của material luôn bằng 0. Tool giữ chỗ phần sẵn có `min(PlannedQuantity, AvailableQuantity)` trong 5 pool Available/Reserved/Damaged/Lost/Retired không âm; không dùng OnHand của tool làm pool.
       * **Kết quả cảnh báo Domain (làm rõ representation, không đổi nghiệp vụ):** `AddPlannedResource` và `UpdatePlannedResourceQuantity` cùng trả `Result<TaskResourceReservationOutcome>`. Outcome là value object Domain bất biến gồm `Resource` (TaskResource) và `ShortageWarning` nullable; warning khác null chỉ khi thao tác thành công nhưng còn thiếu khả dụng sau reserve/recalculate. Warning là value object Domain `TaskResourceShortageWarning` có `InventoryItemId`, `ShortageQuantity > 0`; không phải Error, không đổi `Result` chung hay kênh HTTP. Material tính thiếu hụt `max(0, -MaterialAvailableQuantity)` sau thao tác; tool tính `PlannedQuantity - own` sau thao tác. Đủ khả dụng thì warning null; validation failure vẫn là Result.Failure, không payload Success giả. Outcome/warning không persist, không thêm event/cache hoặc API/Application ở Batch5.
       * **Own reservation lưu bền:** `TaskResources.ReservedQuantity` là phần giữ chỗ thực sự thuộc resource/task, chỉ tăng sau reserve thành công, luôn nằm trong `0..PlannedQuantity`. Phải còn đúng sau Save/new scope/reload; không suy từ planned/global pool, không lưu vào cache/static/CompletionPayload và không giữ DbContext qua requests. Material có thể own bằng planned dù khả dụng âm; tool thiếu hàng có thể own nhỏ hơn planned.
       * `Recalculate`: Khi điều chỉnh `PlannedQuantity` ở `Scheduled`, tính delta từ planned cũ/mới và own thực tế; tăng thì thêm reservation theo loại kho và cảnh báo nếu thiếu, giảm chỉ nhả phần task thực sự sở hữu (`GBR-89`). Khi xóa resource, nhả toàn bộ own, không nhả phần của task khác. Không bắt buộc bù đủ reservation trước Start.
       * `Release`: Khi task bị hủy (`Cancelled`), giải phóng đúng 100% own reservation của từng resource rồi đặt own về 0 (`GBR-89`); material dùng release, tool chuyển Reserved→Available, không gọi release material cho tool.
       * `Reconcile/Consume`: Khi nghiệm thu (`Verified`), ghi nhận tiêu hao thực tế `ActualQuantityUsed` đúng một lần vào tồn kho (`OnHandQuantity` giảm theo lượng thực tế tiêu hao, cho phép tồn kho âm hợp lệ per ADR-019 và `feat-inventory-costing/SPEC.md:58`, không đặt trần `ActualQuantityUsed <= PlannedQuantity`). Chấm dứt và giải phóng 100% phần giữ chỗ (`ReservedQuantity`) của chính task này (bảo đảm sau khi nghiệm thu, task không còn giữ chỗ tồn kho nào, không giải phóng âm và tuyệt đối không ảnh hưởng đến lượng dự trữ của các task khác). Phân biệt rõ vật tư tiêu hao với pool công cụ làm việc: công cụ được hạch toán đầy đủ theo phương trình bảo toàn `PlannedQuantity == ReturnedQuantity + DamagedQuantity + LostQuantity`. (Lưu ý: phương thức `ConsumeMaterial` hiện hữu trong `InventoryItem` chỉ trừ `OnHandQuantity`, việc trừ tồn kho và giải phóng hoàn toàn phần giữ chỗ của task là hợp đồng kết quả phối hợp khi nghiệm thu task).
       * **Đối soát tool:** Đặt `shortage = PlannedQuantity - own`. Trước mọi mutation, kiểm global Reserved đủ own và Available đủ shortage; phân bổ Available→Reserved cho shortage trước khi chuyển Reserved→Available (returned), Reserved→Damaged hoặc Reserved→Lost. Tổng returned+damaged+lost bằng planned=own+shortage; không mượn reservation task khác hoặc dùng hàng vừa trả để bù nguồn thiếu ban đầu. Kết thúc Verify đặt own về 0. Lượng bằng 0 không gọi mutator yêu cầu số dương nhưng vẫn ghi record số 0 hợp lệ.
       * *Bảo toàn Invariant nghiêm ngặt:* `PlannedQuantity > 0`, `0 <= ReservedQuantity <= PlannedQuantity`, actual/returned/damaged/lost không âm. Với tool, planned/reserved/returned/damaged/lost phải là số nguyên; kiểm range trước khi chuyển sang tham số int, không truncate hoặc cast tràn. Cảnh báo thiếu hụt khi lên lịch không cho phép âm pool tool khi đối soát.
       * **Nguyên tử với expected failure:** Tiền kiểm chỉ đọc toàn bộ resource/input/ownership/type/range/pool/FSM/chi phí trước mọi mutation. Verify cần input đúng 1–1 cho các resource; Cancel chỉ cần item cho resource own>0, task không reservation không bị buộc input giả. Từ chối thiếu/null/trùng/extra/ID mismatch/khác vườn, mỗi InventoryItemId dùng một instance chuẩn. Apply đồng bộ cùng instances, không await/callback; không bỏ Result hoặc trả expected Failure sau khi resource trước đã đổi. Failure giữ nguyên task/resources/inventory/movements/Finding; không dùng rollback private setter hay DB transaction để thay cho nguyên tử bộ nhớ.
     - `ProgressUpdate` ghi nhật ký tiến độ làm việc thực địa. Cảnh báo thiếu vật tư (`MaterialShortage`) hoặc hỏng công cụ (`ToolIssue`) chỉ gửi thông báo cho chủ vườn, **tuyệt đối không tự ý thay đổi số liệu tồn kho** (`GBR-92`).
  4. **Kiểm Tra Thực Địa & Giám Sát Bất Thường (`InspectionResult`, `Finding` Aggregate):**
     - `InspectionResult` ghi nhận biên bản kiểm tra thực địa định kỳ hoặc đột xuất, lưu trữ cả trường hợp bình thường (`GBR-65, GBR-66`). Validation ngày kiểm tra không phải ngày tương lai được thực thi tại Application/Domain theo ngày nghiệp vụ Việt Nam (ADR-010), loại bỏ hoàn toàn CHECK `GETDATE()` trên SQL Server (R3).
     - `Finding` theo dõi tình trạng bất thường (sâu bệnh hại, tổn thương) xuyên suốt các mùa vụ cho đến khi giải quyết dứt điểm (`GBR-67..69, GBR-72`). Ràng buộc `CHK_Finding_SingleTarget` bảo đảm đúng một đối tượng mục tiêu (`Zone`, `Row`, `Plant`).
     - Tuân thủ `GBR-40`: **Tuyệt đối không đổi trạng thái sinh học của cây (`Plant.LifecycleStatus`) thành 'Diseased'**. Trạng thái cây chỉ phản ánh sinh học (`Active`, `Dead`, `Removed`, `Ended`); tình trạng sâu bệnh do `Finding` quản lý độc lập.
     - Bẻ gãy chu trình phụ thuộc vòng: `CareTasks.FindingId` trỏ sang `Findings` (`ON DELETE SET NULL`, nullable), bảng `Findings` không chứa `CareTaskId`. Một `Finding` có thể có nhiều `CareTask` khắc phục tuần tự (`GBR-74`).
     - Filtered index `IX_Findings_Unresolved` hỗ trợ hiển thị chỉ báo cảnh báo (Attention Indicator) trên bản đồ số hóa (`GBR-69`). Chỉ Chủ vườn mới có quyền chuyển `Finding` sang `Resolved` (`GBR-72, GBR-75`).
     - `FindingObservation` ghi nhận nhật ký tái đánh giá bất thường của chủ vườn (`UC-065`).
  5. **Mở khóa ngoại hoãn `OperationalExpenses.RelatedCareTaskId` (R4, W3):**
     - Kích hoạt liên kết vật lý `FK_OperationalExpenses_CareTasks_RelatedCareTaskId` với referential action `ON DELETE SET NULL`.
     - Cơ chế fail-closed ở mức Database: Migration thực thi với `WITH CHECK` trên dữ liệu hiện hữu. Nếu phát hiện bản ghi mồ côi (orphan record), migration phải dừng ngay lập tức để xin quyết định xử lý. Tuyệt đối không dùng `WITH NOCHECK`, không tự ý xóa hay nullify dữ liệu.
     - Hợp đồng toàn vẹn ở mức Domain (Plan 15.28.4: 10519–10530): Khi tạo hoặc cập nhật chi phí vận hành có `relatedCareTaskId`, factory method Domain bắt buộc kiểm tra:
       1. Thực thể bắt buộc tồn tại: `relatedCareTaskId.HasValue` nhưng `relatedCareTask == null` -> lỗi `OperationalExpense.RelatedCareTaskRequired`.
       2. ID thực thể phải khớp: `relatedCareTask.Id != relatedCareTaskId.Value` -> lỗi `OperationalExpense.CareTaskMismatch`.
       3. Bảo đảm cùng vườn thành viên (`GBR-04`): `relatedCareTask.MemberOrchardId != memberOrchardId` -> lỗi `OperationalExpense.CrossOrchardCareTask`.

---

## 2. Actor & Quyền

| Actor | Quyền hạn được phép trong nghiệp vụ |
| :--- | :--- |
| **Chủ vườn (`OrchardOwner`)** | - Khởi tạo công việc chăm sóc thực tế (`RoutineCare`, `Corrective`) trên vùng/luống/cây (`UC-052`, `UC-066`).<br>- Điều chỉnh thông tin chi tiết công việc khi `Scheduled` hoặc dời ngày thực hiện (`UC-053`, `UC-054`).<br>- Bổ sung ghi chú `Notes` khi công việc đang tiến hành (`UC-053`).<br>- Hủy công việc kèm lý do bắt buộc (`UC-055`).<br>- Tạo và mở lại thư mời nhân công thời vụ (`UC-056`).<br>- Trực tiếp bắt đầu công việc hoặc tự ghi nhận hoàn thành khi tự làm (`UC-057`).<br>- **Độc quyền nghiệm thu công việc (`Verify`)** và chốt số lượng vật tư tiêu hao thực tế (`UC-058`).<br>- Yêu cầu làm lại (`Rework`) kèm lý do khi kiểm tra không đạt, bảo toàn lịch sử báo cáo hoàn thành trước đó (`UC-058`, `F07:83`).<br>- Khởi tạo công việc khắc phục mới khi biện pháp điều trị trước không hiệu quả (`GBR-74`).<br>- Ghi nhận biên bản kiểm tra thực địa (`UC-063`).<br>- Ghi nhận bất thường sâu bệnh mới (`UC-064`) và cập nhật nhật ký theo dõi (`UC-065`).<br>- Xác nhận giải quyết dứt điểm bất thường (`Resolved`) sau khi tái kiểm tra (`UC-065`).<br>- Ghi nhận chi phí công lao động và chi phí vận hành gắn với task (`UC-074`, `UC-075`). |
| **Nhân công thời vụ (`TemporaryWorker`)** | - Quét mã QR hoặc liên kết thư mời để tham gia vào công việc đang mở (`UC-059`).<br>- Cập nhật nhật ký tiến độ thực địa và phản ánh sự cố thiếu vật tư / hỏng công cụ (`UC-061`).<br>- Báo cáo hoàn thành công việc kèm bằng chứng ảnh thực địa (`UC-062`).<br>- **Giới hạn nghiêm ngặt:** KHÔNG có quyền nghiệm thu công việc (`Verify`), KHÔNG được tự tính chi phí công lao động (`GBR-63`), KHÔNG có tài khoản trong bảng `Users`. |
| **Đại diện Hợp tác xã (`CooperativeRepresentative`)** | - Xem tiến độ công việc chăm sóc và chỉ báo bất thường sâu bệnh của các vườn thành viên khi được cấp quyền (Read-only).<br>- **Giới hạn nghiêm ngặt:** KHÔNG trực tiếp giao việc, phân công nhân công, nghiệm thu task hay can thiệp vào nhật ký theo dõi sâu bệnh nội bộ của từng vườn thành viên. |

**Actor KHÔNG thuộc phạm vi:**
- Người dùng chưa đăng nhập (Anonymous): Không được xem hay thao tác trên bất kỳ dữ liệu công việc hay bất thường nào (trừ màn hình quét thư mời nhập tên/số điện thoại để tham gia Worker Portal).
- Khách hàng / Đối tác thương mại: Không thuộc phạm vi phân hệ sản xuất nội bộ này.

---

## 3. Yêu cầu chức năng (EARS)

### Luôn đúng (Ubiquitous)

- THE hệ thống SHALL tổ chức phân hệ thành đúng **4 Aggregate Roots**:
  1. `CareTask` (quản lý 4 child entities: `TaskResource`, `ProgressUpdate`, `CareTaskWorker`, `CareTaskPlant`).
  2. `Worker` (Aggregate Root độc lập, thuộc `MemberOrchard`).
  3. `InspectionResult` (Aggregate Root độc lập).
  4. `Finding` (quản lý child entity: `FindingObservation`).
- THE hệ thống SHALL ràng buộc `CareTask`, `Worker`, `InspectionResult`, và `Finding` thuộc sở hữu trực tiếp của một Vườn thành viên (`MemberOrchardId`) với `DeleteBehavior.Restrict` (`GBR-04`).
- THE hệ thống SHALL ràng buộc `TaskType` của `CareTask` thuộc 2 loại: `'RoutineCare'` hoặc `'Corrective'` (`conceptual:451`).
- THE hệ thống SHALL ràng buộc tính hợp lệ về Mùa vụ đối với `TaskType`:
  - Nếu `TaskType == 'RoutineCare'`: BẮT BUỘC `CropSeasonId != null` (trỏ tới Mùa vụ đang ở trạng thái `Active`) và `CropSeasonStageId != null` (`F07:13–14`, plan:10316, data dictionary:493).
  - Nếu `TaskType == 'Corrective'`: `CropSeasonId` là nullable (cho phép xử lý bất thường độc lập hoặc xuyên mùa vụ per `GBR-71`).
- THE hệ thống SHALL ràng buộc `TargetScope` của `CareTask` thuộc 4 phạm vi: `'Zone'`, `'Row'`, `'Plant'`, hoặc `'SpecificPlants'` (`conceptual:451`, `GBR-53`).
- THE hệ thống SHALL ràng buộc quan hệ giữa `TargetScope` và các khóa ngoại mục tiêu trong `CareTask`:
  - Nếu `TargetScope == 'Zone'`: Bắt buộc `TargetZoneId != null` và `TargetRowId == null`, `TargetPlantId == null`.
  - Nếu `TargetScope == 'Row'`: Bắt buộc `TargetRowId != null` và `TargetPlantId == null`.
  - Nếu `TargetScope == 'Plant'`: Bắt buộc `TargetPlantId != null`.
  - Nếu `TargetScope == 'SpecificPlants'`: Bắt buộc `TargetZoneId != null` và danh sách cây cụ thể được quản lý qua bảng liên kết `CareTaskPlant`.
- THE hệ thống SHALL ràng buộc toàn bộ cây trong danh sách `CareTaskPlant` bắt buộc phải thuộc cùng vùng canh tác `TargetZoneId` của task (`UC-052 step 4`).
- THE hệ thống SHALL bẻ gãy chu trình phụ thuộc vòng giữa `CareTask` và `Finding` một chiều:
  - Bảng `CareTasks` chứa khóa ngoại `FindingId` (nullable, `ON DELETE SET NULL`) trỏ sang bảng `Findings`.
  - Bảng `Findings` **hoàn toàn không chứa khóa ngoại `CareTaskId`**.
  - Một `Finding` có thể liên kết với nhiều `CareTask` khắc phục tuần tự (`GBR-74`).
  - Nếu biện pháp điều trị của một `Corrective Task` đã hoàn thành và nghiệm thu không mang lại hiệu quả (bất thường vẫn tồn tại khi tái đánh giá), hệ thống cho phép tạo `CareTask` khắc phục MỚI trỏ cùng `FindingId`, **tuyệt đối không mở lại task cũ đã đóng** (`GBR-74`).
- THE hệ thống SHALL áp dụng hợp đồng dự trữ kho không chặn (non-blocking inventory reservation per `GBR-88, GBR-91`):
  - Khi tạo task hoặc điều chỉnh định mức vật tư, thiếu hụt tồn kho khả dụng chỉ phát cảnh báo thiếu hụt (`ShortageWarning`), tuyệt đối không chặn (hard-block) việc tạo hoặc lên lịch công việc.
  - THE hệ thống SHALL lưu bền own reservation của mỗi `TaskResource` trong cột `ReservedQuantity`, ràng buộc `0 <= ReservedQuantity <= PlannedQuantity`, phục hồi nguyên vẹn qua Save/new scope/reload và clear về 0 sau Cancel/Verify mà không ảnh hưởng reservation task khác. Material/tool và tiền kiểm nguyên tử tuân hợp đồng quản lý vật tư tại §1; shortage non-blocking không miễn các guard dữ liệu hoặc pool khi Verify.
- THE hệ thống SHALL ràng buộc hợp đồng liên kết chi phí vận hành `OperationalExpense` với `CareTask`:
  - Khi gán `RelatedCareTaskId`, bắt buộc phải cung cấp thực thể `relatedCareTask` hợp lệ, có `Id` khớp với `RelatedCareTaskId`, và thuộc cùng vườn thành viên (`MemberOrchardId`).
- THE hệ thống SHALL ràng buộc ranh giới thư mời nhân công trong Domain:
  - Domain entity `CareTask` chỉ tiếp nhận `tokenHash` và `protectedToken` thông qua phương thức `ActivateInvitation(tokenHash, protectedToken)` và quản lý cờ trạng thái `IsInvitationActive`; toàn bộ logic sinh token, băm SHA-256 và mã hóa/giải mã Data Protection thuộc về Application Service `IInvitationLinkService`.
- THE hệ thống SHALL áp dụng độ chính xác số học:
  - `decimal(18,4)` cho toàn bộ các trường số lượng vật tư và đơn giá vốn: `PlannedQuantity`, `ReservedQuantity`, `ActualQuantityUsed`, `ReturnedQuantity`, `DamagedQuantity`, `LostQuantity`, `CostBasisAtPosting` (ADR-019); các lượng tool vẫn phải nguyên trước mọi chuyển kiểu/thao tác pool.
  - `decimal(18,2)` cho chi phí nhân công `TotalLaborCost` và chi phí vận hành `OperationalExpense.Amount` (ADR-019).
- THE hệ thống SHALL áp dụng concurrency control thông qua thuộc tính `RowVersion` (`rowversion`) trên hai Aggregate Roots `CareTask` và `Finding`.
- THE hệ thống SHALL ràng buộc tính hợp lệ sinh học per `GBR-40`: **Tuyệt đối không thay đổi thuộc tính `Plant.LifecycleStatus` sang 'Diseased'**; trạng thái sinh học của cây chỉ phản ánh sự tồn tại (`Active`, `Dead`, `Removed`, `Ended`), tình trạng bệnh tật được theo dõi độc lập tại `Finding`.

### Theo sự kiện (Event-driven)

- WHEN Chủ vườn tạo công việc chăm sóc định kỳ `RoutineCare` (`UC-052`), THE hệ thống SHALL bắt buộc cung cấp `CropSeasonId` hợp lệ (đang active) và `CropSeasonStageId`, khởi tạo task ở trạng thái `Scheduled`, lưu trữ `ExecutionDate`, `TargetScope`, các đối tượng mục tiêu, và thực hiện tạm giữ dự trữ theo loại kho tại §1 và lưu own reservation vào `TaskResource.ReservedQuantity` (nếu thiếu tồn kho khả dụng thì phát sinh cảnh báo thiếu hụt nhưng không chặn tạo task per `GBR-87, GBR-88, GBR-91`).
- WHEN Chủ vườn tạo công việc khắc phục `Corrective Task` (`UC-066`), THE hệ thống SHALL bắt buộc cung cấp `FindingId` hợp lệ, biện pháp xử lý được chọn `ChosenTreatment` không được rỗng (`GBR-70`), thực hiện tạm giữ dự trữ vật tư `Reserve`, và tự động chuyển trạng thái của `Finding` tương ứng sang `UnderTreatment` (`GBR-72`).
- WHEN Chủ vườn dời ngày thực hiện công việc `Reschedule` (`UC-054`), THE hệ thống SHALL kiểm tra task đang ở trạng thái `Scheduled` và ngày mới không phải ngày trong quá khứ so với ngày nghiệp vụ Việt Nam (tính theo `TimeProvider` UTC+7, ADR-010), cập nhật `ExecutionDate` và lưu trữ lý do dời ngày (nếu có).
- WHEN Chủ vườn cập nhật chi tiết công việc `UpdateDetails` (`UC-053`):
  - Khi task đang ở `Scheduled`: THE hệ thống SHALL cho phép cập nhật hướng dẫn thi công, ghi chú, định mức vật tư và công cụ `TaskResource`, tự động tính toán lại mức dự trữ kho (`Recalculate` reservation delta: tăng dự trữ nếu tăng, giải phóng nếu giảm per `GBR-89`).
  - Khi task đã bắt đầu (`InProgress`): THE hệ thống SHALL khóa không cho phép sửa chi tiết thi công (`ExecutionDate`, `TargetScope`, `Targets`, `WorkInstructions`, danh mục vật tư), chỉ cho phép bổ sung `Notes` (`UC-053:26–28`).
- WHEN Chủ vườn kích hoạt thư mời nhân công cho task (`UC-056`), THE hệ thống SHALL tiếp nhận `tokenHash` và `protectedToken` đã được Application Service chuẩn bị an toàn, lưu vào `InvitationTokenHash`, `InvitationProtectedToken` và đặt cờ `IsInvitationActive = 1` (R2, W4).
- WHEN Chủ vườn mở lại thư mời đang hiệu lực (`Reopen` per `UC-056.seq:29–35`), tầng Application giải mã an toàn `InvitationProtectedToken` để lấy lại cùng liên kết/mã QR mà không sinh token mới.
- WHEN Nhân công tham gia task qua thư mời (`UC-059`), THE hệ thống SHALL kiểm tra tính hợp lệ của thư mời (`IsInvitationActive == 1` và task ở trạng thái `Scheduled` hoặc `InProgress`); nếu nhân công chưa có trong danh mục vườn thì tạo bản ghi mới trong `Workers` theo cặp `(MemberOrchardId, PhoneNumber)`, sau đó ghi nhận liên kết vào `CareTaskWorker` với thời điểm `JoinedAt`.
- WHEN Chủ vườn bấm bắt đầu (`UC-057`) hoặc khi nhân công gửi bản ghi cập nhật tiến độ đầu tiên (`UC-061`), THE hệ thống SHALL chuyển trạng thái của `CareTask` từ `Scheduled` sang `InProgress` và ghi nhận `StartedAt` (`GBR-57`).
- WHEN Nhân công hoặc chủ vườn cập nhật tiến độ (`UC-061`), THE hệ thống SHALL tạo một bản ghi `ProgressUpdate` gắn với task; nếu có cờ sự cố `IssueFlag` (`MaterialShortage` hoặc `ToolIssue`), hệ thống ghi nhận cờ sự cố để cảnh báo, **tuyệt đối không tự ý thay đổi số lượng tồn kho** (`GBR-92`).
- WHEN Nhân công hoàn thành công việc và tải ảnh thực địa (`UC-062`) hoặc chủ vườn tự ghi nhận hoàn thành (`UC-057`), THE hệ thống SHALL chuyển trạng thái của `CareTask` từ `InProgress` sang `Completed`, ghi nhận `CompletedAt`, lưu trữ báo cáo hoàn thành vào `Current` trong `CompletionPayload` (gồm `CompletedAt`, `CompletedByWorkerId` nullable khi chủ vườn tự hoàn thành, `CompletionNotes`, và `PhotoAttachmentIds` theo `Attachment.Id`), và tự động vô hiệu hóa thư mời nhân công (`IsInvitationActive = 0`).
- WHEN Chủ vườn kiểm tra không đạt và yêu cầu làm lại (`UC-058`), THE hệ thống SHALL chuyển trạng thái của `CareTask` từ `Completed` quay về `InProgress`, bắt buộc nhập lý do làm lại `ReworkReason` (`GBR-59`); đồng thời đóng gói bản ghi hoàn thành hiện tại `Current` kèm `ReworkedAt`, `ReworkReason`, `ReworkedByUserId`, chuyển vào danh sách `History` trong `CompletionPayload` và xóa sạch `Current` (`Current = null`), bảo toàn nguyên vẹn toàn bộ báo cáo và hình ảnh của lần hoàn thành trước (`F07:83`).
- WHEN Chủ vườn nghiệm thu công việc (`UC-058`), THE hệ thống SHALL:
  1. Chuyển trạng thái của `CareTask` sang `Verified`, ghi nhận `VerifiedAt` và định danh chủ vườn nghiệm thu `VerifiedByUserId` (`GBR-58`), đồng thời lưu giữ nguyên vẹn vĩnh viễn báo cáo hoàn thành cuối cùng `Current` cùng toàn bộ danh sách `History` trong `CompletionPayload`.
  2. Cập nhật số lượng vật tư tiêu hao thực tế `ActualQuantityUsed`, trạng thái công cụ `ReturnedQuantity`, `DamagedQuantity`, `LostQuantity` trong `TaskResource`.
  3. Ghi nhận xuất kho tiêu hao thực tế và đối soát tồn kho: trừ `ActualQuantityUsed` khỏi `OnHandQuantity` của kho đúng một lần (`Consume`, cho phép tồn kho âm hợp lệ per ADR-019, không áp trần `actual <= planned`), chấm dứt toàn bộ phần giữ chỗ (`ReservedQuantity`) của chính task này mà không giải phóng số âm hay làm ảnh hưởng đến lượng dự trữ của các task khác, đồng thời chốt đơn giá vốn `CostBasisAtPosting` (`GBR-93, GBR-118`). Đối với công cụ, xác nhận kiểm kê đầy đủ `PlannedQuantity == ReturnedQuantity + DamagedQuantity + LostQuantity`.
  4. Nếu là công việc chăm sóc định kỳ (`RoutineCare` có `ExpectedCareId`), tính toán mốc ngày dự kiến tiếp theo `NextExpectedDate = actualVerifiedDate + CycleIntervalDays` theo ngày nghiệp vụ Việt Nam (UTC+7, ADR-010) (`GBR-52`, R1).
- WHEN Chủ vườn hủy công việc (`UC-055`), THE hệ thống SHALL chuyển trạng thái của `CareTask` sang `Cancelled`, bắt buộc nhập lý do hủy `CancellationReason` (`GBR-61`), tự động giải phóng 100% vật tư dự trữ (`Release` per `GBR-89`), và vô hiệu hóa thư mời nhân công (`IsInvitationActive = 0`).
- WHEN Chủ vườn ghi nhận biên bản kiểm tra thực địa `InspectionResult` (`UC-063`), THE hệ thống SHALL xác thực ngày kiểm tra `InspectionDate` không vượt quá ngày nghiệp vụ hiện tại của Việt Nam (ADR-010, R3), kiểm tra duy nhất một đối tượng mục tiêu khớp với `Scope`, và lưu trữ biên bản ngay cả khi không phát hiện bất thường (`GBR-66`).
- WHEN Chủ vườn ghi nhận bất thường sâu bệnh `Finding` (`UC-064`), THE hệ thống SHALL khởi tạo finding ở trạng thái `OpenMonitoring` (`GBR-68`), lưu trữ mô tả chi tiết, liên kết với đợt kiểm tra `InspectionResultId` (nếu có), và bảo đảm bản ghi được bao phủ bởi filtered index `IX_Findings_Unresolved` để hỗ trợ hiển thị chỉ báo cảnh báo trên bản đồ số hóa vườn (`GBR-69`).
- WHEN Chủ vườn rà soát và tái đánh giá bất thường (`UC-065`), THE hệ thống SHALL bổ sung bản ghi `FindingObservation` vào `Finding`; nếu bất thường đã được xử lý triệt để, chủ vườn chuyển trạng thái sang `Resolved`, ghi nhận `ResolvedDate`, và bản ghi tự động ra khỏi filtered index `IX_Findings_Unresolved` (`GBR-72, GBR-75`).

### Theo trạng thái (State-driven)

- WHILE `CareTask.Status == 'Scheduled'`, THE hệ thống SHALL cho phép dời ngày thực hiện (`Reschedule` với ngày mới không quá khứ), cập nhật chi tiết công việc (`UpdateDetails`: hướng dẫn, ghi chú, định mức vật tư kèm tính toán lại dự trữ), tạo thư mời nhân công, bắt đầu task hoặc hủy task.
- WHILE `CareTask.Status == 'InProgress'`, THE hệ thống SHALL cho phép nhân công và chủ vườn gửi nhật ký tiến độ `ProgressUpdate`, bổ sung ghi chú `Notes`, báo cáo hoàn thành, hoặc hủy task; **tuyệt đối KHÔNG cho phép dời ngày thực hiện (`Reschedule`) hoặc sửa đổi chi tiết thi công** (`UC-053:26–28`, `UC-054`).
- WHILE `CareTask.Status == 'Completed'`, THE hệ thống SHALL khóa không cho phép nhân công gửi thêm `ProgressUpdate` hoặc báo cáo hoàn thành lặp lại; chỉ cho phép Chủ vườn thực hiện Nghiệm thu (`Verify`) hoặc Yêu cầu làm lại (`Rework`).
- WHILE `CareTask.Status == 'Verified'`, THE hệ thống SHALL khóa bất biến (read-only) toàn bộ thông tin công việc, vật tư tiêu hao, và nhân công tham gia; không cho phép sửa đổi hay hủy task.
- WHILE `CareTask.Status == 'Cancelled'`, THE hệ thống SHALL khóa bất biến task, không tính task này là đã hoàn thành và không làm reset chu kỳ chăm sóc lặp lại (`GBR-61`).
- *Ghi chú 2026-11-11 (người dùng duyệt qua plan `2026-11-10-uc074-task-labor-cost`):* quy tắc khoá khi `Completed`/`Verified` ở trên không áp dụng cho chi phí nhân công `TotalLaborCost` và ghi chú `LaborCostNote` — Chủ vườn được ghi/sửa hai giá trị này khi task `Completed` hoặc `Verified` (`UC-074`). Đặc tả đầy đủ ở `feat-inventory-costing/SPEC.md` §16 (v1.7.0).
- WHILE `Finding.Status == 'OpenMonitoring'`, THE hệ thống SHALL duy trì bản ghi trong filtered index `IX_Findings_Unresolved` và cho phép chủ vườn theo dõi thêm hoặc lập `Corrective CareTask`.
- WHILE `Finding.Status == 'UnderTreatment'`, THE hệ thống SHALL duy trì bản ghi trong filtered index `IX_Findings_Unresolved` và liên kết với các `CareTask` khắc phục đang thực hiện.
- WHILE `Finding.Status == 'Resolved'`, THE hệ thống SHALL đưa bản ghi ra khỏi filtered index `IX_Findings_Unresolved`, giữ nguyên toàn bộ lịch sử theo dõi và các task điều trị liên quan.

### Xử lý lỗi & edge case (Unwanted) ★

- WHERE `TaskType == 'RoutineCare'` nhưng `CropSeasonId == null`, THE hệ thống SHALL trả về lỗi `CareTask.CropSeasonRequiredForRoutineCare`.
- WHERE dời ngày thực hiện `Reschedule` nhưng `CareTask.Status != 'Scheduled'`, THE hệ thống SHALL trả về lỗi `CareTask.CannotRescheduleNonScheduledTask` (`UC-054`).
- WHERE dời ngày thực hiện `Reschedule` nhưng `newDate` là ngày trong quá khứ so với ngày nghiệp vụ Việt Nam (tính theo `TimeProvider` UTC+7), THE hệ thống SHALL trả về lỗi `CareTask.PastExecutionDateNotAllowed` (`UC-054`).
- WHERE cố gắng sửa đổi chi tiết thi công khi `CareTask.Status == 'InProgress'`, THE hệ thống SHALL trả về lỗi `CareTask.ExecutionDetailsLockedAfterStart` (`UC-053`).
- WHERE `TargetScope == 'Zone'` nhưng `TargetZoneId == null`, THE hệ thống SHALL trả về lỗi `CareTask.ZoneRequired`.
- WHERE `TargetScope == 'SpecificPlants'` nhưng có cây trong `CareTaskPlant` không thuộc `TargetZoneId`, THE hệ thống SHALL trả về lỗi `CareTask.PlantNotInZone`.
- WHERE `TaskType == 'Corrective'` nhưng `FindingId == null` hoặc `ChosenTreatment` rỗng, THE hệ thống SHALL trả về lỗi `CareTask.FindingTreatmentRequired`.
- WHERE chuyển trạng thái `CareTask` không tuân thủ FSM (ví dụ: nhảy từ `Scheduled` trực tiếp sang `Verified`), THE hệ thống SHALL trả về lỗi `CareTask.InvalidStatusTransition`.
- WHERE yêu cầu làm lại `Rework` nhưng `ReworkReason` rỗng, THE hệ thống SHALL trả về lỗi `CareTask.ReworkReasonRequired`.
- WHERE hủy task nhưng `CancellationReason` rỗng, THE hệ thống SHALL trả về lỗi `CareTask.CancellationReasonRequired`.
- WHERE người thực hiện nghiệm thu `Verify` không phải là Chủ vườn sở hữu (`MemberOrchard.OwnerId != currentUser.Id`), THE hệ thống SHALL từ chối và trả về lỗi `CareTask.OnlyOwnerCanVerify`.
- WHERE nhân công quét thư mời nhưng `IsInvitationActive == 0` hoặc task không ở `Scheduled`/`InProgress`, THE hệ thống SHALL trả về lỗi `CareTask.InvitationInactiveOrExpired`.
- WHERE nghiệm thu công cụ nhưng `PlannedQuantity != ReturnedQuantity + DamagedQuantity + LostQuantity`, THE hệ thống SHALL trả về lỗi `TaskResource.ToolQuantityMismatch`.
- WHERE `InspectionDate` là ngày trong tương lai so với ngày nghiệp vụ hiện tại của Việt Nam (tính theo `TimeProvider` UTC+7), THE hệ thống SHALL trả về lỗi `Inspection.FutureDateNotAllowed`.
- WHERE biên bản kiểm tra vi phạm ràng buộc mục tiêu (có nhiều hơn 1 hoặc không có mục tiêu nào trong 3 trường `TargetZoneId`, `TargetRowId`, `TargetPlantId`), THE hệ thống SHALL trả về lỗi `Inspection.InvalidTargetScope`.
- WHERE ghi nhận bất thường vi phạm ràng buộc mục tiêu (không đúng 1 trong 3 trường `AffectedZoneId`, `AffectedRowId`, `AffectedPlantId` khác NULL), THE hệ thống SHALL trả về lỗi `Finding.InvalidTargetScope`.
- WHERE cố gắng chuyển trạng thái `Finding` sang `Resolved` khi chưa có bản ghi quan sát nào hoặc không phải chủ vườn, THE hệ thống SHALL trả về lỗi `Finding.OnlyOwnerCanResolve`.
- WHERE chi phí vận hành có `relatedCareTaskId.HasValue` nhưng không cung cấp thực thể `relatedCareTask` (`relatedCareTask == null`), THE hệ thống SHALL trả về lỗi `OperationalExpense.RelatedCareTaskRequired`.
- WHERE chi phí vận hành có `relatedCareTask.Id != relatedCareTaskId.Value`, THE hệ thống SHALL trả về lỗi `OperationalExpense.CareTaskMismatch`.
- WHERE liên kết chi phí vận hành `OperationalExpense.RelatedCareTaskId` trỏ sang task thuộc vườn khác (`relatedCareTask.MemberOrchardId != operationalExpense.MemberOrchardId`), THE hệ thống SHALL từ chối và trả về lỗi `OperationalExpense.CrossOrchardCareTask`.

---

## 4. Yêu cầu phi chức năng

- **Toàn vẹn quan hệ & Chống Cascade Cycles:**
  - 100% quan hệ giữa các Aggregate Roots độc lập (`CareTask`, `Worker`, `InspectionResult`, `Finding`, `MemberOrchard`, `CropSeason`, `InventoryItem`) đặt `DeleteBehavior.Restrict` hoặc `DeleteBehavior.SetNull`.
  - Tuyệt đối không phát sinh lỗi SQL Server 1785 (multiple cascade paths).
  - Riêng `CareTasks.ExpectedCareId` nullable dùng `DeleteBehavior.Restrict` (`ON DELETE NO ACTION` trên SQL Server), không `SET NULL`: khi còn CareTask tham chiếu, xóa ExpectedCare trực tiếp hoặc cascade xóa cha chứa ExpectedCare bị FK chặn, không tự gỡ liên kết. Hủy/chuyển trạng thái task không tự xóa FK này. Giữ nguyên `CropSeasonId SET NULL`, `CropSeasonStageId RESTRICT` và các quan hệ khác; không mở thêm use case gỡ liên kết trong phạm vi này.
  - Chỉ các quan hệ sở hữu nội bộ cha - con trong cùng Aggregate (`CareTask` -> `TaskResource`, `CareTaskPlant`, `CareTaskWorker`, `ProgressUpdate`; `Finding` -> `FindingObservation`) mới đặt `DeleteBehavior.Cascade`.
- **Hiệu năng truy vấn & Chỉ mục Khóa ngoại:**
  - 100% foreign keys trong mô hình metadata EF Core đều có chỉ mục (`IIndex`) tương ứng để ngăn chặn table scan.
  - Filtered Unique Index `IX_CareTasks_InvitationTokenHash` trên `InvitationTokenHash WHERE [InvitationTokenHash] IS NOT NULL` tối ưu hóa tốc độ quét mã QR/link tham gia.
  - Filtered Index `IX_Findings_Unresolved` trên `(MemberOrchardId, Status) WHERE [Status] <> 'Resolved'` tối ưu hóa truy vấn hiển thị chỉ báo cảnh báo trên bản đồ số hóa vườn.
- **Ranh giới Actor & Bảo Mật Dữ Liệu:**
  - Tuân thủ Quyết định 9: Nhân công không có tài khoản `Users`, không đưa vào `ICurrentUser`. Các trường audit của `BaseAuditableEntity` (`CreatedBy`, `ModifiedBy`) giữ nguyên nullable. Danh tính nhân công được lưu trữ minh bạch tại trường nghiệp vụ `WorkerId`.
  - Hợp đồng bảo vệ thư mời: `InvitationProtectedToken` lưu chuỗi ciphertext được mã hóa bảo vệ qua dịch vụ Data Protection của backend. Domain entity chỉ lưu trữ chuỗi đã mã hóa và quản lý cờ trạng thái `IsInvitationActive`; không mang trực tiếp dependency vào hạ tầng mã hóa.
- **Tính toán tiền tệ & Vật tư:**
  - Tuân thủ ADR-019: Toàn bộ số lượng vật tư lưu trữ `decimal(18,4)`; chi phí nhân công và chi phí vận hành lưu trữ `decimal(18,2)`.

---

## 5. Dữ liệu (Schema, Data Types, Constraints, Indexes)

### 5.1. Bảng `Workers` (Aggregate Root)
```
Id: uniqueidentifier — PK, NOT NULL
MemberOrchardId: uniqueidentifier — FK trỏ MemberOrchards(Id), RESTRICT, NOT NULL
Name: nvarchar(100) — NOT NULL
PhoneNumber: nvarchar(20) — NOT NULL
CreatedAt: datetimeoffset — NOT NULL
```
- **Ràng buộc:** `UQ_Worker_Orchard_Phone` trên `(MemberOrchardId, PhoneNumber)`.
- **Chỉ mục:** `IX_Workers_MemberOrchardId`.

### 5.2. Bảng `CareTasks` (Aggregate Root)
```
Id: uniqueidentifier — PK, NOT NULL
MemberOrchardId: uniqueidentifier — FK trỏ MemberOrchards(Id), RESTRICT, NOT NULL
CropSeasonId: uniqueidentifier — FK trỏ CropSeasons(Id), SET NULL, NULL (Bảo vệ bởi Domain Invariant: Bắt buộc NOT NULL khi TaskType == 'RoutineCare')
TaskType: varchar(20) — NOT NULL, CHK IN ('RoutineCare', 'Corrective')
TargetScope: varchar(20) — NOT NULL, CHK IN ('Zone', 'Row', 'Plant', 'SpecificPlants')
TargetZoneId: uniqueidentifier — FK trỏ Zones(Id), RESTRICT, NULL
TargetRowId: uniqueidentifier — FK trỏ PlantingRows(Id), RESTRICT, NULL
TargetPlantId: uniqueidentifier — FK trỏ Plants(Id), RESTRICT, NULL
ExpectedCareId: uniqueidentifier — FK trỏ ExpectedCares(Id), RESTRICT (SQL Server: NO ACTION), NULL
CropSeasonStageId: uniqueidentifier — FK trỏ CropSeasonStages(Id), RESTRICT, NULL
FindingId: uniqueidentifier — FK trỏ Findings(Id), SET NULL, NULL
ExecutionDate: date — NOT NULL
WorkInstructions: nvarchar(max) — NULL
Notes: nvarchar(1000) — NULL
ExecutionMethod: varchar(20) — NOT NULL, DEFAULT 'Personal', CHK IN ('Personal', 'Worker')
Status: varchar(20) — NOT NULL, DEFAULT 'Scheduled', CHK IN ('Scheduled', 'InProgress', 'Completed', 'Verified', 'Cancelled')
StartedAt: datetimeoffset — NULL
CompletedAt: datetimeoffset — NULL
VerifiedAt: datetimeoffset — NULL
VerifiedByUserId: uniqueidentifier — FK trỏ Users(Id), RESTRICT, NULL
ReworkReason: nvarchar(500) — NULL
CancellationReason: nvarchar(500) — NULL
ChosenTreatment: nvarchar(500) — NULL
InvitationTokenHash: varchar(128) — NULL
InvitationProtectedToken: nvarchar(max) — NULL
IsInvitationActive: bit — NOT NULL, DEFAULT 0
CompletionPayload: nvarchar(max) — NULL
TotalLaborCost: decimal(18,2) — NULL, CHK TotalLaborCost >= 0
LaborCostNote: nvarchar(500) — NULL (thêm 2026-11-11, feat-inventory-costing §16 v1.7.0, UC-074)
RowVersion: rowversion — NOT NULL
```
- **Ràng buộc:**
  * `CHK_CareTasks_TargetScope`: Ràng buộc tương hỗ giữa `TargetScope` và `TargetZoneId`, `TargetRowId`, `TargetPlantId`.
- **Hợp đồng lưu bền `CompletionPayload` (C1):** Cột duy nhất dạng JSON container lưu trữ cấu trúc thống nhất:
  * `Current` (`TaskCompletionRecord?`): Báo cáo hoàn thành hiện tại gồm `CompletedAt` (datetimeoffset), `CompletedByWorkerId` (uniqueidentifier, nullable khi chủ vườn tự hoàn thành), `CompletionNotes` (nvarchar, nullable), và `PhotoAttachmentIds` (mảng uniqueidentifier theo `Attachment.Id`).
  * `History` (`IReadOnlyList<TaskCompletionRecord>`): Danh sách lịch sử các lần hoàn thành trước đó đã qua rework, mỗi bản ghi lưu thông tin hoàn thành kèm `ReworkedAt` (datetimeoffset), `ReworkReason` (nvarchar(500)), và `ReworkedByUserId` (uniqueidentifier).
  * Cột nhận giá trị `NULL` khi chưa có báo cáo hoàn thành (`Current == null`) và danh sách lịch sử rỗng (`History` trống). Cả hai thành phần được lưu bền và khôi phục nguyên vẹn qua persistence payload.
- **Chỉ mục:**
  * `IX_CareTasks_MemberOrchardId`
  * `IX_CareTasks_CropSeasonId`
  * `IX_CareTasks_TargetZoneId`
  * `IX_CareTasks_TargetRowId`
  * `IX_CareTasks_TargetPlantId`
  * `IX_CareTasks_ExpectedCareId`
  * `IX_CareTasks_CropSeasonStageId`
  * `IX_CareTasks_FindingId`
  * `IX_CareTasks_VerifiedByUserId`
  * `IX_CareTasks_ExecutionDate`
  * Filtered Unique Index `IX_CareTasks_InvitationTokenHash` trên `InvitationTokenHash WHERE [InvitationTokenHash] IS NOT NULL`.

### 5.3. Bảng `CareTaskPlants` (Child Entity / Join)
```
Id: uniqueidentifier — PK, NOT NULL
CareTaskId: uniqueidentifier — FK trỏ CareTasks(Id), CASCADE, NOT NULL
PlantId: uniqueidentifier — FK trỏ Plants(Id), RESTRICT, NOT NULL
TreatedAt: datetimeoffset — NULL
```
- **Ràng buộc:** `UQ_CareTaskPlant` trên `(CareTaskId, PlantId)`.
- **Chỉ mục:** `IX_CareTaskPlants_CareTaskId`, `IX_CareTaskPlants_PlantId`.

### 5.4. Bảng `CareTaskWorkers` (Child Entity / Join)
```
Id: uniqueidentifier — PK, NOT NULL
CareTaskId: uniqueidentifier — FK trỏ CareTasks(Id), CASCADE, NOT NULL
WorkerId: uniqueidentifier — FK trỏ Workers(Id), RESTRICT, NOT NULL
JoinedAt: datetimeoffset — NOT NULL
CompletedAt: datetimeoffset — NULL
```
- **Ràng buộc:** `UQ_CareTaskWorker` trên `(CareTaskId, WorkerId)`.
- **Chỉ mục:** `IX_CareTaskWorkers_CareTaskId`, `IX_CareTaskWorkers_WorkerId`.

### 5.5. Bảng `TaskResources` (Child Entity)
```
Id: uniqueidentifier — PK, NOT NULL
CareTaskId: uniqueidentifier — FK trỏ CareTasks(Id), CASCADE, NOT NULL
InventoryItemId: uniqueidentifier — FK trỏ InventoryItems(Id), RESTRICT, NOT NULL
PlannedQuantity: decimal(18,4) — NOT NULL, CHK PlannedQuantity > 0
ReservedQuantity: decimal(18,4) — NOT NULL, DEFAULT 0, CHK 0 <= ReservedQuantity AND ReservedQuantity <= PlannedQuantity
ActualQuantityUsed: decimal(18,4) — NULL, CHK ActualQuantityUsed >= 0
ReturnedQuantity: decimal(18,4) — NULL, CHK ReturnedQuantity >= 0
DamagedQuantity: decimal(18,4) — NULL, CHK DamagedQuantity >= 0
LostQuantity: decimal(18,4) — NULL, CHK LostQuantity >= 0
CostBasisAtPosting: decimal(18,4) — NULL
```
- **Ràng buộc:** `UQ_TaskResource_Task_Item` trên `(CareTaskId, InventoryItemId)`.
- **Chỉ mục:** `IX_TaskResources_CareTaskId`, `IX_TaskResources_InventoryItemId`.
- **Own reservation:** Cột `ReservedQuantity` giữ phần resource thực sự sở hữu theo §1, không phải planned hay pool toàn kho; DEFAULT 0 chỉ đúng cho resource mới chưa reserve.
- **Migration/legacy fail-closed:** Giữ nguyên migration hiện hữu; thêm migration bổ sung/designer/snapshot, không DROP/RENAME/đổi kiểu cột cũ hoặc thêm bảng. Scaffold ngoại tuyến không phải quyền áp DDL. Trước runtime phải có quyền kiểm dữ liệu riêng và xác nhận không có legacy TaskResources cần phân bổ reservation. Nếu legacy chưa xác định được ownership từ nguồn đáng tin, dừng trước DDL và trước dùng mặc định 0 cho Cancel/Verify; không tự backfill bằng planned/global pool, chỉnh pool hoặc reset DB. Phương án dữ liệu/reset test phải được duyệt riêng.

### 5.6. Bảng `ProgressUpdates` (Child Entity)
```
Id: uniqueidentifier — PK, NOT NULL
CareTaskId: uniqueidentifier — FK trỏ CareTasks(Id), CASCADE, NOT NULL
WorkerId: uniqueidentifier — FK trỏ Workers(Id), RESTRICT, NULL
UpdateTime: datetimeoffset — NOT NULL
Note: nvarchar(1000) — NOT NULL
IssueFlag: varchar(30) — NOT NULL, DEFAULT 'None', CHK IN ('None', 'MaterialShortage', 'ToolIssue')
```
- **Chỉ mục:** `IX_ProgressUpdates_CareTaskId`, `IX_ProgressUpdates_WorkerId`.

### 5.7. Bảng `InspectionResults` (Aggregate Root)
```
Id: uniqueidentifier — PK, NOT NULL
MemberOrchardId: uniqueidentifier — FK trỏ MemberOrchards(Id), RESTRICT, NOT NULL
InspectionDate: date — NOT NULL
Scope: varchar(20) — NOT NULL, CHK IN ('Zone', 'Row', 'Plant')
TargetZoneId: uniqueidentifier — FK trỏ Zones(Id), RESTRICT, NULL
TargetRowId: uniqueidentifier — FK trỏ PlantingRows(Id), RESTRICT, NULL
TargetPlantId: uniqueidentifier — FK trỏ Plants(Id), RESTRICT, NULL
PlannedCareActionId: uniqueidentifier — FK trỏ CareActions(Id), SET NULL, NULL
Result: varchar(30) — NOT NULL, CHK IN ('NoAbnormality', 'AbnormalityFound')
Notes: nvarchar(1000) — NULL
```
- **Ràng buộc:**
  * `CHK_InspectionResult_SingleTarget`: Đúng 1 trong 3 trường `TargetZoneId`, `TargetRowId`, `TargetPlantId` khác NULL, khớp với `Scope`.
- **Chỉ mục:**
  * `IX_InspectionResults_MemberOrchardId`
  * `IX_InspectionResults_TargetZoneId`
  * `IX_InspectionResults_TargetRowId`
  * `IX_InspectionResults_TargetPlantId`
  * `IX_InspectionResults_PlannedCareActionId`
  * `IX_InspectionResults_InspectionDate`

### 5.8. Bảng `Findings` (Aggregate Root)
```
Id: uniqueidentifier — PK, NOT NULL
MemberOrchardId: uniqueidentifier — FK trỏ MemberOrchards(Id), RESTRICT, NOT NULL
InspectionResultId: uniqueidentifier — FK trỏ InspectionResults(Id), SET NULL, NULL
AffectedScope: varchar(20) — NOT NULL, CHK IN ('Zone', 'Row', 'Plant')
AffectedZoneId: uniqueidentifier — FK trỏ Zones(Id), RESTRICT, NULL
AffectedRowId: uniqueidentifier — FK trỏ PlantingRows(Id), RESTRICT, NULL
AffectedPlantId: uniqueidentifier — FK trỏ Plants(Id), RESTRICT, NULL
Description: nvarchar(1000) — NOT NULL
Notes: nvarchar(1000) — NULL
Status: varchar(30) — NOT NULL, DEFAULT 'OpenMonitoring', CHK IN ('OpenMonitoring', 'UnderTreatment', 'Resolved')
RecordedDate: date — NOT NULL
ResolvedDate: date — NULL
RowVersion: rowversion — NOT NULL
```
- **Ràng buộc:**
  * `CHK_Finding_SingleTarget`: Đúng 1 trong 3 trường `AffectedZoneId`, `AffectedRowId`, `AffectedPlantId` khác NULL, khớp với `AffectedScope`.
- **Chỉ mục:**
  * `IX_Findings_MemberOrchardId`
  * `IX_Findings_InspectionResultId`
  * `IX_Findings_AffectedZoneId`
  * `IX_Findings_AffectedRowId`
  * `IX_Findings_AffectedPlantId`
  * Filtered Index `IX_Findings_Unresolved` trên `(MemberOrchardId, Status) WHERE [Status] <> 'Resolved'`.

### 5.9. Bảng `FindingObservations` (Child Entity)
```
Id: uniqueidentifier — PK, NOT NULL
FindingId: uniqueidentifier — FK trỏ Findings(Id), CASCADE, NOT NULL
ObservationDate: date — NOT NULL
Observation: nvarchar(1000) — NOT NULL
```
- **Chỉ mục:** `IX_FindingObservations_FindingId`.

### 5.10. Kích Hoạt Khóa Ngoại Hoãn `OperationalExpenses.RelatedCareTaskId`
```sql
ALTER TABLE [OperationalExpenses] 
WITH CHECK ADD CONSTRAINT [FK_OperationalExpenses_CareTasks_RelatedCareTaskId] 
FOREIGN KEY ([RelatedCareTaskId]) REFERENCES [CareTasks] ([Id]) ON DELETE SET NULL;
```

---

## 6. Sơ đồ trạng thái

### 6.1. Máy Trạng Thái `CareTask`
```text
[Scheduled] ────Bắt đầu / ProgressUpdate đầu tiên────► [InProgress]
     │                                                     │
     │                                                     │
     │                                         Báo cáo hoàn thành (Worker/Owner)
     │                                                     ▼
     │                                               [Completed] ◄──────┐
     │                                                │        │        │
     │                                      Nghiệm thu│        │Yêu cầu │
     │                                      (Verify)  │        │làm lại │
     │                                                ▼        │(Rework)│
     │                                           [Verified]    └────────┘
     │                                                         (về InProgress,
     ▼                                                          bảo toàn lịch sử)
[Cancelled] ◄────────────────────── Hủy task ──────────────────────┘
```

**Chuyển trạng thái HỢP LỆ:**
- `Scheduled -> InProgress`: Khi Chủ vườn bấm bắt đầu (`UC-057`) hoặc khi Worker gửi bản ghi `ProgressUpdate` đầu tiên (`UC-061:36`).
- `InProgress -> Completed`: Khi Worker gửi báo cáo hoàn thành kèm ảnh (`UC-062:47`) hoặc Chủ vườn tự hoàn thành (`UC-057:71`). Ghi nhận thông tin báo cáo vào `Current` của `CompletionPayload` (thời điểm, worker ID nullable khi chủ vườn tự hoàn thành, ghi chú, định danh ảnh theo `Attachment.Id`). Tự động vô hiệu hóa thư mời nhân công (`IsInvitationActive = 0`).
- `Completed -> InProgress`: Khi Chủ vườn kiểm tra không đạt và yêu cầu làm lại (`UC-058`), bắt buộc cung cấp `ReworkReason` (`GBR-59`); đóng gói bản ghi `Current` hiện tại kèm `ReworkedAt`, `ReworkReason`, `ReworkedByUserId` vào danh sách `History` của `CompletionPayload` và đặt lại `Current = null`, bảo toàn nguyên vẹn toàn bộ báo cáo và hình ảnh của lần hoàn thành trước (`F07:83`).
- `Completed -> Verified`: Độc quyền do Chủ vườn thực hiện (`GBR-58`, `UC-058`). Lưu giữ vĩnh viễn báo cáo hoàn thành cuối cùng `Current` cùng toàn bộ danh sách `History` trong `CompletionPayload`. Chốt tiêu hao vật tư, công cụ và tính mốc lặp lại tiếp theo.
- `Scheduled -> Cancelled` / `InProgress -> Cancelled`: Bắt buộc cung cấp `CancellationReason` (`GBR-61`), tự động giải phóng toàn bộ vật tư dự trữ (`GBR-89`) và đóng thư mời nhân công.

**Chuyển trạng thái CẤM:**
- `Scheduled -> Completed` (phải qua `InProgress`).
- `Scheduled -> Verified` (phải qua `InProgress` và `Completed`).
- `InProgress -> Verified` (phải qua `Completed`).
- `Verified -> InProgress` / `Verified -> Cancelled` (Trạng thái `Verified` là bất biến, không thể đảo ngược).
- `Cancelled -> InProgress` / `Cancelled -> Completed` (Task đã hủy là điểm kết thúc, không thể kích hoạt lại).

### 6.2. Máy Trạng Thái `Finding`
```text
[OpenMonitoring] ────Tạo Corrective Task────► [UnderTreatment]
       │                                             │
       │                                             │
       └─────────── Chủ vườn xác nhận giải quyết ─────┴────────► [Resolved]
                    (ResolvedDate, gỡ khỏi IX_Findings_Unresolved)
```

**Chuyển trạng thái HỢP LỆ:**
- `OpenMonitoring -> UnderTreatment`: Tự động kích hoạt khi Chủ vườn tạo một `CareTask` kiểu `Corrective` liên kết với `Finding` này (`UC-066`, `GBR-71`).
- `OpenMonitoring -> Resolved`: Khi Chủ vườn rà soát nhận thấy bất thường đã tự khỏi hoặc không còn nguy hại (`UC-065`).
- `UnderTreatment -> Resolved`: Khi Chủ vườn kiểm tra lại sau quá trình điều trị và xác nhận bất thường đã được dứt điểm (`UC-065`, `GBR-72, GBR-75`).
- **Quy tắc điều trị không hiệu quả (`GBR-74`):** Nếu một `Corrective Task` đã hoàn thành và nghiệm thu (`Verified`) nhưng bất thường vẫn chưa dứt điểm khi tái đánh giá (qua `FindingObservation`), hệ thống cho phép tạo một `CareTask` khắc phục MỚI trỏ cùng `FindingId`, **tuyệt đối không mở lại task cũ đã đóng**.

---

## 7. Tiêu chí nghiệm thu (Acceptance Criteria)

### 7.1. Domain Invariants & Logic Nghiệp Vụ
- [ ] **AC-01 (Tạo CareTask Routine & Dự trữ vật tư non-blocking):** Khởi tạo `CareTask` kiểu `RoutineCare`. Kiểm tra invariant bắt buộc: nếu thiếu `CropSeasonId` thì từ chối với lỗi `CareTask.CropSeasonRequiredForRoutineCare`. Khi có mùa vụ hợp lệ, khởi tạo task ở trạng thái `Scheduled`. Thêm `TaskResource` với `PlannedQuantity > 0`, kiểm tra dự trữ theo loại material/tool tại §1: nếu tồn kho khả dụng không đủ, hệ thống phát cảnh báo thiếu hụt (`ShortageWarning`) nhưng **tuyệt đối không chặn việc tạo task** (`GBR-88, GBR-91`). Cập nhật `PlannedQuantity` khi `Scheduled` kiểm tra tự động tính toán lại mức dự trữ (`Recalculate` reservation delta per `GBR-89`). Kiểm material reserve planned dù khả dụng âm; tool reserve phần Available và warning khi own<planned. Sau Save/new scope/reload, own đúng lượng reserve thành công, không lấy planned/global pool thay thế; giảm/xóa resource chỉ nhả phần own. Cả Add và Update trả outcome tại §1: thành công thiếu khả dụng có ShortageWarning chứa đúng InventoryItemId/ShortageQuantity, đủ thì warning null; cảnh báo không biến thành Failure hoặc Error. Kiểm cả material (khả dụng sau thao tác âm) và tool (planned>own), gồm update tăng/giảm theo trạng thái sau thao tác.
- [ ] **AC-02 (Tạo CareTask Corrective & Chuyển trạng thái Finding):** Khởi tạo `CareTask` kiểu `Corrective` gắn với `FindingId` và `ChosenTreatment`. `CropSeasonId` có thể null. Xác nhận task được tạo thành công và trạng thái của `Finding` chuyển sang `UnderTreatment` (`GBR-71, GBR-72`).
- [ ] **AC-03 (Bắt đầu công việc & Khóa chi tiết thi công sau start):** Chuyển task từ `Scheduled` sang `InProgress` qua `Start()` hoặc `ProgressUpdate` đầu tiên (`GBR-57`). Xác nhận task duy trì `InProgress` qua nhiều ngày không phát sinh lỗi (`GBR-54`). Khi task ở `InProgress`, từ chối dời ngày thực hiện (`CareTask.CannotRescheduleNonScheduledTask`) và từ chối sửa chi tiết thi công (`CareTask.ExecutionDetailsLockedAfterStart`), chỉ cho phép bổ sung `Notes` (`UC-053:26–28`, `UC-054`).
- [ ] **AC-04 (Báo cáo hoàn thành, ghi nhận Current và vô hiệu hóa thư mời):** Gọi `ReportCompletion()` từ Worker (kèm `workerId`) hoặc Chủ vườn (`workerId = null`) kèm ghi chú và danh sách định danh ảnh `PhotoAttachmentIds` (theo `Attachment.Id`). Xác nhận task chuyển sang `Completed`, dữ liệu báo cáo được ghi nhận vào `Current` của `CompletionPayload`, và `IsInvitationActive` chuyển thành `false` (`UC-062, UC-057`). Xác nhận sau khi reload qua DbContext, báo cáo hoàn thành hiện tại trong `Current` được khôi phục nguyên vẹn.
- [ ] **AC-05 (Yêu cầu làm lại Rework, chuyển Current sang History & bảo toàn lịch sử):** Gọi `RequestRework()` từ trạng thái `Completed`. Bắt buộc `ReworkReason` không rỗng; xác nhận task quay về `InProgress` (`GBR-59`). Bản ghi báo cáo hoàn thành hiện tại `Current` được đóng dấu thông tin rework (`ReworkedAt`, `ReworkReason`, `ReworkedByUserId`), chuyển an toàn vào danh sách `History` của `CompletionPayload` và `Current` được đặt lại về `null` (`F07:83`). Xác nhận sau khi reload qua DbContext, toàn bộ lịch sử các lần hoàn thành kèm ảnh thực địa được bảo toàn nguyên vẹn.
- [ ] **AC-05b (Quy tắc GBR-74 khi điều trị không hiệu quả):** Xác minh khi một `Corrective Task` đã nghiệm thu (`Verified`) nhưng bất thường chưa dứt điểm sau khi tái đánh giá (qua `FindingObservation`), hệ thống cho phép tạo `CareTask` khắc phục MỚI trỏ cùng `FindingId` và từ chối mở lại task cũ đã đóng (`GBR-74`).
- [ ] **AC-06 (Nghiệm thu độc quyền của Chủ vườn, lưu giữ hồ sơ hoàn thành & đối soát tồn kho vật tư/công cụ):** Gọi `Verify()` bởi người dùng không phải chủ vườn sở hữu -> trả về lỗi `CareTask.OnlyOwnerCanVerify`. Gọi bởi Chủ vườn -> chuyển sang `Verified`, ghi nhận `VerifiedAt`, `VerifiedByUserId`, lưu giữ vĩnh viễn báo cáo hoàn thành cuối cùng `Current` cùng toàn bộ `History` trong `CompletionPayload`. Chốt `ActualQuantityUsed`, ghi nhận tiêu hao thực tế trừ vào `OnHandQuantity` đúng một lần (cho phép tồn kho âm hợp lệ per ADR-019, không đặt trần `actual <= planned`), chấm dứt toàn bộ phần giữ chỗ (`ReservedQuantity`) của chính task đã nghiệm thu mà không giải phóng âm và không ảnh hưởng đến reservation của task khác; hạch toán công cụ (`PlannedQuantity == ReturnedQuantity + DamagedQuantity + LostQuantity`), và tính `NextExpectedDate = actualVerifiedDate + CycleIntervalDays` theo ngày Việt Nam (`GBR-52, GBR-58`). Save/new scope/reload trước Verify phải giữ own; sau Verify/reload own bằng 0 và reservation task khác giữ nguyên. Tool planned>own phải kiểm và phân bổ đủ shortage từ Available trước đối soát. Thiếu item/pool hoặc input sai ở resource cuối phải thất bại trước mọi mutation của resource trước, task và movements; kiểm số nguyên/range, zero-call và actual material>planned theo hợp đồng §1.
- [ ] **AC-07 (Hủy task & Giải phóng 100% vật tư):** Gọi `Cancel()` từ `Scheduled` hoặc `InProgress`. Bắt buộc `CancellationReason` không rỗng; xác nhận task chuyển sang `Cancelled`, toàn bộ dự trữ vật tư được giải phóng 100% (`Release` per `GBR-89`), vô hiệu hóa thư mời nhân công (`IsInvitationActive = 0`), và không reset chu kỳ định kỳ (`GBR-61`). Save/new scope/reload trước Cancel phải giữ own thực; chỉ nhả own rồi clear về 0, không nhả planned hoặc reservation task khác. Thiếu item/type sai/pool thiếu ở resource cuối giữ nguyên toàn bộ task/resources/inventory/movements; own=0 không bắt item giả hoặc gọi release số 0.
- [ ] **AC-08 (Hợp đồng thư mời nhân công trong Domain):** Gọi `CareTask.ActivateInvitation(tokenHash, protectedToken)` xác nhận gán đúng 3 trường và bật `IsInvitationActive = true`. Khi task chuyển sang `Completed`, `Verified` hoặc `Cancelled` thì `IsInvitationActive` tự động chuyển về `false`. (Ranh giới Application Service `IInvitationLinkService` sinh token, băm SHA-256 và mã hóa Data Protection thuộc tầng Application được hoãn theo ranh giới kỹ thuật per `CD-07.cls:182–187`).
- [ ] **AC-09 (Nhân công tham gia trong Domain & Persistence):** Xác minh tạo join child entity `CareTaskWorker` với `JoinedAt`, ràng buộc khóa tự nhiên `(MemberOrchardId, PhoneNumber)` của `Worker`, và từ chối khi `IsInvitationActive == false` hoặc task không ở `Scheduled`/`InProgress` (`UC-059`). (Giới hạn ở tầng Domain & Persistence, không kiểm tra client UI quét QR).
- [ ] **AC-10 (Cập nhật tiến độ & Cảnh báo sự cố non-blocking):** Gọi `AddProgress()` kèm `IssueFlag = MaterialShortage` hoặc `ToolIssue`. Bản ghi `ProgressUpdate` được tạo; xác nhận không làm biến động số lượng tồn kho của `InventoryItem` (`GBR-92`). (Không yêu cầu notification dispatcher).
- [ ] **AC-11 (Biên bản kiểm tra thực địa & Ràng buộc target):** Khởi tạo `InspectionResult` với ngày kiểm tra `InspectionDate` không vượt quá ngày hiện tại của Việt Nam (ADR-010). Xác nhận đúng 1 target khác NULL khớp với `Scope`; lưu trữ thành công cả trường hợp không có bất thường (`GBR-66`).
- [ ] **AC-12 (Ghi nhận bất thường Finding & Attention Indicator Metadata):** Khởi tạo `Finding` ở trạng thái `OpenMonitoring`. Xác nhận đúng 1 affected target khác NULL. Filtered index `IX_Findings_Unresolved` bao gồm bản ghi này (`GBR-69`). (Không yêu cầu render bản đồ).
- [ ] **AC-13 (Bảo toàn ranh giới sinh học cây):** Ghi nhận `Finding` trên một cây cụ thể; kiểm tra thuộc tính `Plant.LifecycleStatus` của cây đó vẫn giữ nguyên trạng thái sinh học (`Active`), tuyệt đối không bị đổi sang 'Diseased' (`GBR-40`).
- [ ] **AC-14 (Rà soát & Giải quyết bất thường Resolved):** Thêm `FindingObservation` trong quá trình theo dõi (`UC-065`). Gọi `Resolve()` bởi Chủ vườn -> `Status` chuyển sang `Resolved`, ghi nhận `ResolvedDate`, và bản ghi tự động ra khỏi filtered index `IX_Findings_Unresolved` (`GBR-72`). (Không yêu cầu gỡ marker UI trên bản đồ).
- [ ] **AC-15 (Hợp đồng mở FK OperationalExpenses cùng vườn):** Gọi `OperationalExpense.Create` kiểm tra đầy đủ 3 bước hợp đồng: thực thể bắt buộc tồn tại (`RelatedCareTaskRequired`), ID khớp (`CareTaskMismatch`), và cùng vườn (`CrossOrchardCareTask`). Kiểm tra migration SQL kích hoạt constraint với `WITH CHECK` (fail-closed nếu có orphan record).

### 7.2. Persistence & Migration (Đầy Đủ 6 Nhóm Kiểm Chứng Mục 5.3)
- [ ] **AC-16 (Nhóm 1 — Fresh Database Test):** Áp dụng toàn bộ chuỗi migration từ migration khởi đầu `20260922043905_InitialAuthAndUsers` tuần tự tới migration latest của Batch 5 trên cơ sở dữ liệu test trống hoàn toàn bằng `MigrateAsync()`. 100% lệnh DDL, 9 bảng mới và các ràng buộc CHECK tĩnh thực thi thành công, không phát sinh lỗi cú pháp hay lỗi phụ thuộc.
- [ ] **AC-17 (Nhóm 2 — Baseline Upgrade & Data Preservation):**
  - Khởi tạo DB test từ baseline migration gốc `20260929044954_RemoveRefreshTokenCreatedByIp` (chuỗi bắt đầu từ `20260922043905_InitialAuthAndUsers`), seed dữ liệu tài khoản (`Users`, `RefreshTokens`), sau đó upgrade lên latest Batch 5; bảo toàn nguyên vẹn dữ liệu Auth, không mất cột, không drop bảng ngoài ý muốn.
  - Bảo toàn dữ liệu Spatial (SRID 4326, `Zone` Polygon, `PlantingRow` LineString, `PlantPosition` Point, `Plant` giữ quan hệ cây) từ baseline Batch 2 `20261022153545_AddSpatialHierarchyAndPlants` lên latest migration.
  - Bảo toàn dữ liệu Inventory & Financial (decimal 18,4, `InventoryItem`, `OperationalExpense` Category EquipmentRental, `RelatedCareTaskId = NULL`) từ baseline Batch 3 `20261023052600_AddInventoryAndExpenses` lên latest migration.
  - Bảo toàn dữ liệu Lifecycle & Crop Seasons (CropSeasons, Stages, CK_CropSeasons_Dates) từ baseline Batch 4 `20261023155910_AddLifecycleAndCropSeasons` lên latest migration.
- [ ] **AC-18 (Nhóm 3 — Delta Upgrade Riêng Batch 4 -> Batch 5):** Nâng cấp schema từ Batch 4 (`20261023155910_AddLifecycleAndCropSeasons`) lên migration latest của Batch 5 trên DB đã có dữ liệu Batch 4. Xác nhận 9 bảng mới được sinh đầy đủ, khóa ngoại `FK_OperationalExpenses_CareTasks_RelatedCareTaskId` được kích hoạt an toàn với cơ chế validation dữ liệu hiện hữu (`WITH CHECK`).
- [ ] **AC-19 (Nhóm 4 — Token Transition & Session Continuity Option A):** Xác minh các pre-migration access tokens và refresh tokens tiếp tục duy trì hiệu lực và hoạt động bình thường trên các endpoint bảo mật (`/api/auth/refresh-token`, `/api/account/me`) sau khi cơ sở dữ liệu được nâng cấp lên latest migration (Batch 5).
- [ ] **AC-20 (Nhóm 5 — Foreign Key Delete Actions & Missing Index Check):** Duyệt toàn bộ quan hệ trong EF Core Model Metadata: 100% quan hệ giữa các Aggregate Roots độc lập đặt `DeleteBehavior.Restrict` hoặc `DeleteBehavior.SetNull`, không phát sinh chu trình cascade cycles (SQL Server Error 1785); 100% foreign keys có chỉ mục (`IIndex`) tương ứng chứa các cột của khóa ngoại. Riêng FK `CareTasks.ExpectedCareId` phải nullable và `DeleteBehavior.Restrict` (`NO ACTION` trên SQL Server), đồng bộ config/migration/TargetModel/snapshot. Delta một FK giữ tổng toàn hệ thống68 (Cascade17/SetNull10/Restrict41), delta Batch5 tổng30 (Cascade5/SetNull5/Restrict20); không giảm/bỏ assertions. Khả năng tạo FK trên SQL Server thật vẫn cần fresh/upgrade execution được cấp quyền riêng, không suy từ metadata hoặc Check tài liệu.
- [ ] **AC-21 (Nhóm 6 — Migration Cleanliness, Pending Check & Model Drift Detection):**
  - `(await context.Database.GetPendingMigrationsAsync()).Any() == false` (danh sách pending migrations hoàn toàn rỗng sau khi migrate lên latest).
  - `context.Database.HasPendingModelChanges() == false` (so sánh model snapshot của DbContext với cấu trúc entity để xác nhận model drift = false).
  - Bảng `Users` chuyển đổi đúng role sang `Roles.CooperativeRepresentative` và `Roles.OrchardOwner`, cột `Username` tồn tại và có filtered unique index `WHERE [IsDeleted] = 0`.
  - Metadata và migration bổ sung của `TaskResources.ReservedQuantity` khớp kiểu decimal(18,4), NOT NULL, DEFAULT 0 và CHECK `0 <= ReservedQuantity AND ReservedQuantity <= PlannedQuantity`; fresh/upgrade/roundtrip chỉ được nhận sau quyền SQL riêng, giữ guard legacy tại §5.5.

---

## 8. Ngoài phạm vi (Out of Scope) ★

- *Ghi chú 2026-11-11 (người dùng duyệt qua plan `2026-11-11-ycfe01-executed-care-tasks`):* API quản lý CareTask nay đặc tả ở `feat-care-task-management-api/SPEC.md` (PR #45); hai endpoint chi phí nhân công UC-074 ở `feat-inventory-costing/SPEC.md` §16 và endpoint chỉ đọc danh sách task đã thực hiện (lối vào UC-074) ở §17 (v1.8.0). Các mục dưới đây giữ nguyên làm lịch sử phạm vi Domain & Persistence.

- **KHÔNG triển khai API Endpoints & CQRS Handlers:** Phân hệ hiện tại chỉ giới hạn trong phạm vi Domain & Persistence layer. Toàn bộ Controllers, MediatR Commands/Queries, Validators, DTOs, AutoMapper Profiles được hoãn cho feature spec độc lập tiếp theo.
- **KHÔNG xây dựng giao diện Worker Portal:** Giao diện Web/PWA để nhân công quét QR, xem hướng dẫn và tải ảnh thuộc về frontend repository (Angular 21), giao tiếp thuần túy qua REST API.
- **KHÔNG tích hợp dịch vụ lưu trữ đám mây Azure Blob Storage:** Việc tiếp nhận file upload ảnh hoàn thành thực địa của nhân công, nén ảnh, sinh thumbnail và lưu trữ Blob Storage được xử lý ở tầng Application Service / Infrastructure Service trong feature spec tiếp theo.  
  *(Ghi chú kỹ thuật tham chiếu: Giới hạn dung lượng tối đa và định dạng tệp ảnh tải lên thực địa — ví dụ: tối đa 5 ảnh, mỗi ảnh $\le$ 10MB JPEG/PNG — thuộc về cấu hình của tầng Web API / Application Service trong Feature Spec tiếp theo).*
- **KHÔNG chốt cấu hình thời lượng phiên Worker JWT:** Token phiên làm việc của nhân công sẽ do AuthService cấu hình riêng, không gắn cứng thời lượng (như 12h–24h) vào tầng Domain.  
  *(Ghi chú kỹ thuật tham chiếu: Nguồn cấu hình thời hạn phiên Worker Portal JWT — qua `appsettings.json` hay cấu hình động theo từng Vườn thành viên — thuộc phạm vi cấu hình của tầng Security / AuthService trong Feature Spec tiếp theo).*
- **KHÔNG triển khai logic mã hóa thư mời và sinh URL/QR:** Logic tạo raw token, băm SHA-256 (`HashToken`), mã hóa Data Protection và giải mã (`IInvitationLinkService`) thuộc tầng Application Service, được hoãn cho feature spec tiếp theo.
- **KHÔNG tự động hóa Background Jobs sinh CareTask:** Việc tự động quét `ExpectedCare` đến hạn để sinh `CareTask` hoặc nhắc nhở rà soát sâu bệnh thuộc phạm vi Background Jobs (`JOB-02`, `JOB-03`), không nằm trong nghiệp vụ lõi của các Entity.
- **KHÔNG triển khai Phân hệ Thu hoạch & Chế biến (Đợt 6 & 7):** Các thực thể `HarvestBatch`, `ProcessingBatch`, `QualityInspection` thuộc các phân hệ độc lập tiếp theo.

---

## 9. Câu hỏi chưa giải quyết

Hiện tại không còn câu hỏi kỹ thuật nào chưa giải quyết trong phạm vi Domain & Persistence của Đợt 5. Toàn bộ các yêu cầu về schema 9 thực thể, 4 Aggregate Roots, các ràng buộc dữ liệu, FSM, và kế hoạch kiểm chứng persistence đã được chuẩn hóa đầy đủ và sẵn sàng cho bước rà soát nghiệm thu SPEC.
