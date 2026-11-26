# SPEC — CareTask Management API (UC-052–055, Issue #36)

> Version: 1.0.0 | Owner: Backend Navigator | Ngày: 2026-11-09
> Status: APPROVED — Navigator nghiệm thu S1 §33 và S2 W1–W5/audit/coverage §57. Baseline đã tích hợp develop được nhận: schema/determinism §116, compile/full integration §119, source commit §121 và PR body/CI §123 (2026-11-10). PR #45 đang mở, chưa publication trước merge develop; W6 và nghiệm thu cuối toàn issue còn mở. Không chứng nhận deployment, health API dev hoặc FE E2E/sync.
> Plan: `.sdd/plans/2026-11-08-care-task-management-api.md`.

## 1. Bối cảnh và phạm vi

Cung cấp API Chủ vườn đọc công việc và thực hiện Routine create, sửa details/notes, reschedule, cancel. Kế thừa Domain/Persistence tại `feat-care-task/SPEC.md` v1.2.2, không sửa invariant/schema. API trước đây deferred được đặc tả riêng tại đây. Bổ sung thiết kế lõi UC063–066 tại §10: Inspection, Finding, Observation, Resolve và Corrective create; không mở toàn bộ Worker Portal hoặc quản lý ảnh Finding. Bổ sung thiết kế lịch hợp nhất UC051 tại §11, không thay GET actual-only của §3. §2–6 giữ contract và nghiệm thu lịch sử của bảy endpoint CareTask; §10/§11 có gate riêng, không kế thừa trạng thái runtime ACCEPTED.

Baseline thiết kế: `5ea9597061da9fb4c15d973d0cee397927a94047`. Reuse API mùa vụ/kế hoạch #37 và inventory #38, không tạo selector riêng CareTask. Các SPEC Domain/Persistence cũ giữ phạm vi lịch sử; SPEC này quy định API mới, không tuyên bố lại nghiệm thu lịch sử.

Hai lát: **S1 đường đọc M/Medium**, rồi **S2 mutation L/Medium**. Estimate gồm triển khai, tests, review và kiểm chứng; chưa có ngày mục tiêu hay thời gian chờ SQL cố định. Phê duyệt thiết kế S2 không tự cấp quyền thực thi S2.

## 2. Actor và quyền

- THE hệ thống SHALL yêu cầu JWT và role `OrchardOwner` cho cả bảy endpoints; actor chỉ từ `ICurrentUser.Id`.
- THE hệ thống SHALL yêu cầu `memberOrchardId` explicit cho list; không chọn vườn đầu tiên.
- THE hệ thống SHALL che list vườn thiếu/foreign bằng 404 `MemberOrchard.NotFound`; task thiếu/foreign bằng 404 `CareTask.NotFound`.
- THE hệ thống SHALL kiểm ownership từ nguồn bền trước đọc dữ liệu riêng hay mutate. Write load task không Include MemberOrchard phải lookup `IMemberOrchardRepository.GetByIdAsync(task.MemberOrchardId,ct)`, không dựa navigation chưa load.
- THE hệ thống SHALL suy orchard của create từ season/target owned, không nhận actor hoặc orchard override trong body.
- WHERE reference thiếu/foreign, THE hệ thống SHALL trả 404 theo catalog reference; WHERE các reference đều owned nhưng sai quan hệ, SHALL trả 400 theo invariant/catalog hiện hữu. Không trả dữ liệu foreign hay dùng ID target làm actor.

## 3. Hợp đồng đọc — Slice 1

### 3.1 Routes và lọc

| Method/route | Kết quả |
| --- | --- |
| GET `/api/care-tasks` | 200 `PaginatedList<CareTaskSummaryDto>` |
| GET `/api/care-tasks/{id:guid}` | 200 `CareTaskDetailDto` |

List query: `memberOrchardId` Guid bắt buộc; `pageNumber` default1; `pageSize` default10/max100; optional `status`, `taskType`, `zoneId`, `cropSeasonId`, `fromDate`, `toDate`, `isOverdueOnly` defaultfalse. Status enum string: Scheduled/InProgress/Completed/Verified/Cancelled. TaskType enum string: RoutineCare/Corrective; đọc Corrective hiện hữu không cấp tạo Corrective.

- THE hệ thống SHALL lọc conjunction trong SQL trước count/page, `ExecutionDate` nằm trong `[fromDate,toDate]` inclusive khi có biên. Zone/season filters so khớp foreign keys trên task, không suy task nhắm cây tự thành Zone task khác.
- THE hệ thống SHALL order `ExecutionDate ASC, Id ASC`; dùng SQL pagination, direct DTO projection, không `SELECT *` hoặc nạp toàn bộ rồi page in-memory.
- THE hệ thống SHALL trả đúng `{items,metadata:{pageNumber,pageSize,totalCount,totalPages,hasPreviousPage,hasNextPage}}`; trang hợp lệ nhưng ngoài kết quả trả items rỗng với metadata đúng, không clamp.
- WHERE pageNumber<1, pageSize ngoài1..100, offset tính bằng long vượt int.MaxValue, ID bắt buộc rỗng, enum invalid hoặc fromDate>toDate, SHALL trả400 validation trước truy vấn chính. Query/route type mismatch theo pipeline hiện hữu.
- THE hệ thống SHALL tính `isOverdue = ExecutionDate < todayInVietnam && Status thuộc {Scheduled,InProgress}`. Hôm nay không quá hạn; Completed/Verified/Cancelled không quá hạn. Không thêm status Overdue/cột DB. Đây là quá hạn, khác chỉ báo spatial careAttention bao gồm cả đến hạn hôm nay.
- THE hệ thống SHALL lấy `TimeProvider.GetUtcNow()` một lần cho operation, đổi UTC+7 lấy DateOnly; cùng ngày đó dùng cho filter và response, không gọi đồng hồ hệ thống.

### 3.2 DTO công khai

Tên field camelCase; enum string; ngày lịch `yyyy-MM-dd`; lượng JSON number; rowVersion base64 của đúng8bytes đã lưu. Null giữ nhất quán, collection rỗng là `[]`. Không trả entity, token thư mời, protected token/hash, IP, thông tin worker riêng hoặc completion payload trong DTO này.

**CareTaskSummaryDto**: `id` Guid; `taskType`; `status`; `targetScope` (Zone/Row/Plant/SpecificPlants); `targetDescription` string (tên mục tiêu phục vụ hiển thị, không dùng làm key); `executionDate` DateOnly; `executionMethod` (Personal/Worker theo enum nguồn); `isOverdue` bool; `cropSeasonName` string?; `cropSeasonStageName` string?; `plannedResourceCount` int; `rowVersion` string. Tên season/stage nullable cho dữ liệu Corrective không gắn mùa vụ; không ép record thành Routine.

**CareTaskDetailDto**: `id`, `memberOrchardId`, `taskType`, `status`, `targetScope`, `targetZoneId` Guid?, `targetRowId` Guid?, `targetPlantId` Guid?, `specificPlantIds` Guid[], `executionDate`, `executionMethod`, `workInstructions` string?, `notes` string?, `cropSeasonId` Guid?, `cropSeasonStageId` Guid?, `expectedCareId` Guid?, `findingId` Guid?, `chosenTreatment` string?, `cycleIntervalDays` int?, `isOverdue`, `resources` ResourceDto[], `rowVersion`.

**ResourceDto**: `inventoryItemId`, `inventoryItemName`, `itemType`, `unitName`, `plannedQuantity` decimal, `reservedQuantity` decimal (own reservation lưu trên TaskResource, không pool reserved toàn kho), `isShortage` bool, `shortageQuantity` decimal. Đọc projection theo nguồn Domain `CreateReservationOutcome`: tool shortage = planned-own; material shortage = max(0,-MaterialAvailableQuantity) của pool hiện tại. Không trừ planned-own cho material vì material reserve đủ planned dù pool âm. Tính cảnh báo không mutate/reserve lại kho.

THE hệ thống SHALL trả CycleIntervalDays đang lưu trên task; GET không tái giải policy, không apply adjustment, không đổi ExpectedCare, không audit mutation hoặc SaveChanges.

## 4. Hợp đồng ghi — Slice 2, runtime W1–W5 ACCEPTED theo Duyệt §57; W6 còn gate

| Method/route | Body | Success |
| --- | --- | --- |
| POST `/api/care-tasks` | CreateRoutineCareTaskRequestDto | 201 + Location `/api/care-tasks/{id}`; `{id,status,shortageWarnings,rowVersion}` |
| PUT `/api/care-tasks/{id:guid}/details` | UpdateCareTaskDetailsRequestDto | 200 `{id,shortageWarnings,rowVersion}` |
| PATCH `/api/care-tasks/{id:guid}/notes` | `{notes,rowVersion}` | 200 `{id,notes,rowVersion}` |
| PATCH `/api/care-tasks/{id:guid}/reschedule` | `{newExecutionDate,reason,rowVersion}` | 200 `{id,executionDate,rowVersion}` |
| POST `/api/care-tasks/{id:guid}/cancel` | `{cancellationReason,rowVersion}` | 200 `{id,status,cancellationReason,rowVersion}` |

Create body: `targetScope`, target IDs và `specificPlantIds` theo Domain scope; `executionDate`, `executionMethod`, `cropSeasonId`, `cropSeasonStageId` bắt buộc; optional `expectedCareId`, `workInstructions`, `notes`, `plannedResources`. Không có memberOrchardId/taskType/findingId/chosenTreatment/cycleIntervalDays. Mỗi planned resource `{inventoryItemId,plannedQuantity}`.

Details body: `workInstructions`, `notes`, `executionMethod`, `plannedResources`, `rowVersion`; không đổi target/season/expectedCare/cycle. Nullable instructions/notes normalize whitespace vềnull; max2000/1000 ký tự. Quantity >0, decimal18,4; tool nguyên dương; duplicate inventoryItemId bị từ chối. Không silently round/truncate.

### 4.1 Resources và lifecycle

- THE hệ thống SHALL áp matrix: linked create null/omitted resources lấy cấu trúc defaultInventoryItemId/defaultQuantity của CareAction từ baseline đã pin; linked `[]` explicit không tài nguyên; linked array explicit thay toàn bộ default. Unlinked null/omitted/[] không tài nguyên. Details null/omitted giữ hiện tại; [] giải phóng toàn bộ own; array full replacement/delta.
- THE hệ thống SHALL dùng Domain operation hiện hữu, material reserve đủ planned cho phép availability âm và cảnh báo không chặn; tool reserve phần available, không âm pool, 0<=own<=planned; giảm/hủy chỉ release own.
- THE hệ thống SHALL tạo Routine với season/stage Active và relations đúng; ExpectedCare optional nhưng khi có phải thuộc đúng stage/season. Defaults lấy cấu trúc baseline, không parse rule text.
- WHILE Scheduled, SHALL cho details/reschedule. WHILE Scheduled/InProgress, SHALL cho notes. WHERE Completed/Verified/Cancelled, notes SHALL trả409 `CareTask.InvalidStatusTransition` trước notes/audit/reservation mutation. Details sau start dùng409 `CareTask.DetailsLockedAfterStart`; reschedule theo Domain catalog hiện hữu.
- WHERE reschedule ngày quá khứ theo ngày VN, SHALL trả400 theo catalog hiện hữu; thành công giữ CycleIntervalDays snapshot, không reset chu kỳ/ExpectedCare.
- WHEN cancel hợp lệ theo Domain, SHALL bắt buộc reason, chuyển Cancelled, release đúng own và deactivate invitation; không reset chu kỳ. Không mở start/complete/verify endpoint tại đây.

### 4.2 Snapshot chu kỳ create

THE hệ thống SHALL thực hiện policy sau chỉ cho linked recurring; OneTime và unlinked trả/lưu null:
1. As-of là ngày tạo VN, TimeProvider đọc một lần; baseline đúng CropSeason.BaselineLifecycleId, không lấy latest lifecycle.
2. Candidates đúng SeasonalCarePlan/CareActionId, EffectiveDate<=asOf, NewCycleIntervalDays nonnull. Null là text-only, không che structural trước và không tham gia tie.
3. Bất kỳ structural candidate hiệu lực<=0: fail-closed HTTP400 `CareTask.InvalidStructuralAdjustmentInterval`.
4. Chọn EffectiveDate lớn nhất trong candidates dương;>=2candidate chính ngày thắng: fail-closed HTTP400 `CareTask.AmbiguousCarePlanAdjustment`, không chọn Guid/loadorder/fallback.
5. Không structural candidate: dùng recurring baseline hợp lệ. Future adjustment chưa áp dù executionDate tương lai. Không parse OriginalRule/AdjustedRule.

Chỉ thêm đúng2members business errors trên file CareTaskErrors.cs hiện hữu khi S2 được mở: `InvalidStructuralAdjustmentInterval` và `AmbiguousCarePlanAdjustment`, code như trên, Error.Validation→400. Không tạo entity/parser/migration hay sửa Domain invariant. Policy không giải quyết trước UC049/Verify/UC058.

### 4.3 Concurrency, UoW, audit

- THE hệ thống SHALL yêu cầu rowVersion8bytes base64 cho update/reschedule/cancel. Missing/null/malformed/wronglength→400 validation; token stale→409 `Common.ConcurrencyConflict`.
- THE hệ thống SHALL giữ EF chỉ ở Infrastructure, không handler SaveChanges/two-flush; UnitOfWorkBehaviour kiểm saveResult và map failure đúng. CareTask/InventoryItem/history cùng transaction; commit lỗi rollback toàn bộ, không phantom reservation/orphan audit.
- THE hệ thống SHALL trả token sau commit thực qua deferred DTO provider theo pattern nguồn; response token dùng được cho mutation tuần tự kế tiếp, token cũ409.
- THE hệ thống SHALL ghi ChangeHistory actor JWT, ActorType.User, timestamp TimeProvider, `clientIpProvider.ClientIp` qua named argument vào cột riêng ClientIp theo ADR021/022; không body IP, không IP trong JSON snapshot/log sink, không custom normalizer/fallback.

## 5. Errors và phi chức năng

- THE hệ thống SHALL giữ RFC9457 `application/problem+json`, errorCode và traceId; validation thêm errors/validationErrors, camelCase field, codes3đoạn từ Application catalog. Business codes từ Domain catalog. Không inline code/mapping format riêng.
- THE hệ thống SHALL trả401 thiếu/sai auth;403 role sai theo pipeline;404 owner masking. Mọi method metadata success/error đúng contract, không204/message success tự chế.
- THE hệ thống SHALL không nới assertions, suppress warning, hạ TLS hoặc thêm package để làm xanh. Business logic mới coverage>=80%, build0warning/error, ArchitectureTests giữ nguyên độ mạnh. Không đặt SLO/benchmark chưa có căn cứ.
- THE hệ thống SHALL cập nhật API-CHANGELOG và generated schema cùng thay đổi API trước publication; source commit/hash/schema bytes và publication theo cùng feature PR. Draft spec/metadata controller chưa phải publication cho FE.

## 6. Acceptance Criteria — Navigator nghiệm thu theo từng lát

### S1 Read — ACCEPTED theo Duyệt §33 ngày 2026-11-09
- [x] R1: Hai GET role OrchardOwner; list thiếu/empty orchard400, foreign/missing orchard404; missing/foreign task404; hai vườn owned không bị chọn First. Oracle explicit ID dùng unit fake hai orchard cùng owner; SQL kiểm isolation giữa hai owner theo unique OwnerId hiện hành, không claim schema hỗ trợ đa vườn cùng owner.
- [x] R2: List conjunction filters/range inclusive, enum/type errors400; stable ExecutionDate+Id, bounded page/overflow400, exact metadata và empty page đúng; SQL OFFSET/FETCH không SELECT* và không pageinmemory.
- [x] R3: Fixed TimeProvider quanh biên ngày UTC/VN; yesterday active overdue, today/future false, terminal false; isOverdueOnly và response dùng cùng ngày.
- [x] R4: Detail/summary project nguồn thật; own reservation khác pool đúng, material/tool shortage như §3.2; nulls/collections/enums/token đúng; không lộ invitation/IP/worker secrets và không tạo writes.
- [x] R5: Build0warnings; unit tests mới/Architecture/offline contract đạt; SQL/API qua fixture26/26 hai lượt, query coverage98/98 và14/14branches; generated schema được kiểm độc lập, required orchard chỉ document metadata, giữ runtime validator. Evidence/review tại plan§25/27/29/31/33 và runner86. Không nghiệm thu standalone deployment, FE sync hoặc publication từ fixture/schema local.

### S2 Mutations — W1–W5 ACCEPTED theo Duyệt §57 ngày 2026-11-09

Nguồn nghiệm thu: plan §35–55 (review source/oracles), §56 và Navigator §57; hai lượt SQL sạch logs204/205 mỗi lượt49/49, actual precommit fault và fresh-context rollback/concurrency assertions, kiểm độc lập runner210. Mutation coverage369/429=86.01%, query98/98. Không dùng logs171/172 có state-repair làm acceptance; W6 chưa hoàn tất.

- [x] W1: Routine Active season/stage, ownership/relations; create201+Location, defaults pin đúng; zero resources và đầy đủ matrix null/omitted/[]/explicit.
- [x] W2: Chu kỳ text-only không che structural (14→7→text vẫn7), winning tie400, interval0/-1 hiệu lực400, alltext fallback14; future không áp; OneTime/unlinkednull; reschedule giữsnapshot.
- [x] W3: Details Scheduled only; notes Scheduled/InProgress, terminal409 zero mutation/history/reservations; reschedule past400; cancel mandatoryreason/release own/deactivate invitation.
- [x] W4: Material shortage nonblocking/tool bounded; freshcontext taskA release không đụng own taskB; rollback task/inventory/audit cùng nhau.
- [x] W5: True simultaneous same-task và same-inventory writes, một commit/một409; stale token409 và sequential committed response token reuse thành công; malformed8byte validation400.
- [ ] W6: Audit đúng actor/IPseparate; ProblemDetails/schema/changelog không drift; coverage>=80%, full suites theo gate SQL tuần tự, publication và independent review trước DONE. Audit/coverage đã nhận §57: mutations369/429=86.01%, queries98/98=100%; targeted SQL204/205 mỗi lượt49/49. Baseline merged thay baseline full408 trước tích hợp: offline Domain570/Application1408/Architecture269 tổng2247; Architecture574269/269; isolated Release build627 sạch0warning/error; full6291334passed/0failed/1skipped/1335total exit0, workers0, không filter. Skip hiện hữu Expenses `Create_OwnedCrossOrchardMismatch_Returns400CrossOrchardExpense`; không biến project runs thành một lệnh root solution. Schema merged §116:1471576rawbytes/SHA256 `732d69f835914dea2b72045dc1ab49ffacb83f12eed1a2b4a507c7d4b7d30149`,95operations/72paths;587b/589 byte-identical là hai generation, không phải hai clean solution builds. PR #45 chứa source commit thật `1e272df07c45da819aedea6fe5b7c94ba5e3e44f` và metadata pin tại head `62587586050c46cf4c7f85f3c782a7b51db792fe`; Navigator690b nhận body/readback và CI COMPLETED/SUCCESS. Chưa tick: cần commit metadata nghiệm thu này trong cùng feature PR, CI trên head cuối, xác minh merge develop/publication và bàn giao cuối; không claim deployment/API dev health/FE E2E từ các evidence trên.

## 7. Ngoài phạm vi và gate

Baseline §2–6 không mở Corrective create/UC066 hoặc Findings/Treatment; phần thiết kế lõi đó được mở riêng ở §10, chưa cấp triển khai/thực thi. Vẫn ngoài phạm vi: ảnh Finding (dependency UNVERIFIED, chưa đủ nghiệm thu toàn UC), Worker Portal/invitation generation/upload, start/progress/complete/verify, UC049/jobs, full UC068/stock receipt/tool purchase, migration/config/packages/rules/ADR đổi, FE code/deploy. Không chạy lại acceptance prerequisite37/38 chỉ vì reuse.

Quyền runtime/SQL/services/Git/publication không đi theo Status APPROVED của SPEC; chỉ theo Duyệt mới nhất của plan. Chưa API FE sync hoặc bảo đảm runtime. Chỉ Navigator tick AC/DoD/DONE. Không còn câu hỏi thiết kế chặn S1; S2 giữ gate thực thi riêng, không được suy là đã cấp. UC051 §11 chỉ APPROVED DESIGN: write-path GBR52 chưa hoàn thiện; không cấp sửa Verify, bật SNAPSHOT DB, triển khai hay chạy test. Giữ gate Worker/ảnh/runtime độc lập, không blanket-block tài liệu core.

## 10. Thiết kế lõi Application/API UC063–066 — APPROVED DESIGN, 2026-11-23

Navigator duyệt riêng thiết kế lõi sau snapshot572 tại workspace Navigator `reviews/slice-c-contract-before-approval-20261123/`; masterplan `2026-11-17-fe03-fe04-focused-testing.md`, review `2026-11-22-slice-c-contract-review.md`. Đây không phải nghiệm thu implementation/runtime/photo/toànUC. Proposal §3.3 là hồ sơ lý do; contract normative là §10 này, không dùng các ví dụ/claim proposal để đổi baseline §2–6. Không source/NUnit/build/test/SQL/Git trong lượt thiết kế.

### 10.1 Actor, routes và wire chung

THE hệ thống SHALL yêu cầu JWT OrchardOwner, actor từ ICurrentUser.Id; thiếu/sai JWT401, role sai403 Auth.Forbidden. SHALL kiểm MemberOrchard.OwnerId trước disclosure; missing/foreign orchard404 MemberOrchard.NotFound; inspection/finding thiếu hoặc không thuộc orchard404 Inspection.NotFound/Finding.NotFound. Reference thiếu/foreign dùng404 catalog Zone.NotFound/PlantingRow.NotFound/Plant.NotFound/CareAction.NotFound/InventoryItem.NotFound. Không trả dữ liệu foreign.

| Method và route (không inline Guid constraint) | Request / response | Success và Location |
| --- | --- | --- |
| POST /api/orchards/{orchardId}/inspections | CreateInspection / InspectionDetail | 201; /api/orchards/{orchardId}/inspections/{id} |
| GET /api/orchards/{orchardId}/inspections | InspectionListQuery / page InspectionSummary | 200 |
| GET /api/orchards/{orchardId}/inspections/{inspectionId} | route / InspectionDetail | 200 |
| POST /api/orchards/{orchardId}/findings | CreateFinding / FindingDetail | 201; /api/orchards/{orchardId}/findings/{id} |
| GET /api/orchards/{orchardId}/findings | FindingListQuery / page FindingSummary | 200 |
| GET /api/orchards/{orchardId}/findings/{findingId} | route / FindingDetail | 200 |
| POST /api/orchards/{orchardId}/findings/{findingId}/observations | AddObservation / FindingObservationDto | 201; /api/orchards/{orchardId}/findings/{findingId} |
| POST /api/orchards/{orchardId}/findings/{findingId}/resolve | ResolveFinding / FindingDetail | 200 |
| POST /api/orchards/{orchardId}/findings/{findingId}/corrective-tasks | CreateCorrective / CareTaskCreatedResponseDto | 201; /api/care-tasks/{id} |

Field camelCase; enum exact case-sensitive string, không nhận numeric/whitespace enum; dates yyyy-MM-dd, timestamp DateTimeOffset theo convention hiện hành (không đổi persisted instant); quantity JSON number. Required date dùng DateOnly? + NotNull, không default MinValue. Optional null collections normalize [] trong response. Text trim trước length; optional blank thànhnull, required blank bị Required. Token string Base64 đúng8bytes; non-string binding, missing/null/blank Required, malformed/wronglength InvalidFormat. Mỗi operation đọc TimeProvider một lần, lấy business todayUTC+7 cho guards; không dùng DateTime.Now.

Route Guid.Empty:400 Common.ValidationFailed với child Common.OrchardId.Invalid/ Common.InspectionId.Invalid/ Common.FindingId.Invalid, field đúng orchardId/inspectionId/findingId. Chỉ áp parameter thực có của9routes. **Không thêm Common.CareTaskId.Invalid cho GET /api/care-tasks/{id} hiện hữu**: Location trỏ contract §3.1, không cấp đổi validator/route/baseline của GET đó.

### 10.2 Request và validation

**CreateInspection**: inspectionDate DateOnly? required; scope string required Zone/Row/Plant; targetZoneId/targetRowId/targetPlantId Guid?; result string required NoAbnormality/AbnormalityFound; plannedCareActionId Guid? optional; notes string? max1000. Đúng1 target ID theo scope,2trường khác null; ID được chọn khôngempty. Optional plannedCareActionId nếu có khôngempty. Application nạp graph CareAction → SeasonalStage → LifecycleStage → VarietyLifecycle.MemberOrchardId và kiểm orchard; không giả SeasonalStage→CropSeason, không tự thêm compatible-zone/variety guard. Domain factory chỉ kiểm action object/id, ownership là API policy. **inspectionDate>today SHALL bị chặn field-only trướcDB**, trả400 business root Inspection.FutureDateNotAllowed (giữ catalog Domain hiện hành, không biến thành child2đoạn); không lấy việc Domain cũng check để đẩy field-only guard sau ownership.

**CreateFinding**: recordedDate DateOnly? required <=today; affectedScope string Zone/Row/Plant required; affectedZoneId/affectedRowId/affectedPlantId Guid? đúng1theo scope; inspectionResultId Guid? optional khôngempty nếu có; description string required max1000; notes string? max1000. Linked inspection phải owned cùngorchard. Future Finding date là API policy mới, không gán Domain đã kiểm.

**AddObservation**: observationDate DateOnly? required <=today; observation string required max1000; rowVersion string required. **ResolveFinding**: resolvedDate DateOnly? required <=today; concludingObservation string? max1000 sau trim/blanknull; rowVersion required. Concluding blank/null không tạo child; nonblank tạo đúng1child khi Resolve thành công. Domain Finding/Observation/Resolve không có date guard; đây là APIpolicy mới. Không tự áp recordedDate<=observationDate<=resolvedDate khi chưa có requirement.

**CreateCorrective**: executionDate DateOnly? required >=today (không trần1năm); chosenTreatment string required max500; workInstructions string? max2000; notes string? max1000; findingRowVersion string required; plannedResources array? optional. Client không override orchard/finding/actor/target/taskType/status; target scope/ID kế thừa Finding (Zone→Zone,Row→Row,Plant→Plant); executionMethod Personal theo factory default. CareTask.CreateCorrective tạo Scheduled, không Pending. Không thêm taskName. Chỉ mở unlinked Corrective đối với season/expectedCare: không tự lấy Routine defaults.

plannedResources null/omitted/[] khôngreserve; explicit array mỗi item {inventoryItemId Guid?, plannedQuantity decimal?}, bắt buộc item nonnull, ID nonempty, quantity nonnull và 0<quantity<=99_999_999_999_999.9999, scale<=4; duplicate ID reject, không round/truncate. Field-only guards trướcDB. Sau owned inventory lookup, ReusableTool quantity phải nguyên dương, sai400 business root CareTask.InvalidResourceQuantity. Gọi task.AddPlannedResource sau factory cùngUoW: material reserve đủplanned, cho availability âm/shortage khôngblocking; tool own=min(planned,available), không âm pool, shortage=planned-own. Material shortage=max(0,-MaterialAvailableQuantity). Warning đúng {inventoryItemId Guid,shortageQuantity decimal>0}; khôngunitName. Không tự gọi internal TaskResourceInventoryPlan từ Application; mô tả invariant, reuse domain public seam.

**Error oracle**: RFC9457 application/problem+json, root errorCode/traceId; field validators root Common.ValidationFailed + validationErrors:[{field,code,message}] camelCase (nested resource field plannedResources[i].inventoryItemId/plannedResources[i].plannedQuantity, null element plannedResources[i], duplicate plannedResources). Message English, không inline format/codes ngoài catalog. Mã chưa có dưới đây là **proposed Application catalog**, không đổi/xóa catalog hiện hữu.

| Condition / field | Child code (HTTP400, root Common.ValidationFailed trừ business đã nêu) |
| --- | --- |
| missing inspectionDate / scope / result | Inspection.Date.Required / Inspection.Scope.Required / Inspection.Result.Required |
| invalid scope / result wire | Inspection.Scope.Invalid / Inspection.Result.Invalid |
| inspection single-target mismatch (field scope) | Inspection.TargetScope.InvalidTarget |
| empty selected targetZoneId/targetRowId/targetPlantId | Inspection.TargetZoneId.Invalid / Inspection.TargetRowId.Invalid / Inspection.TargetPlantId.Invalid |
| empty plannedCareActionId / notes too long | Inspection.PlannedCareActionId.Invalid / Inspection.Notes.TooLong |
| missing recordedDate / affectedScope / description | Finding.RecordedDate.Required / Finding.Scope.Required / Finding.Description.Required |
| invalid affectedScope / single-target mismatch(field affectedScope) | Finding.Scope.Invalid / Finding.AffectedScope.InvalidTarget |
| empty affectedZoneId/affectedRowId/affectedPlantId | Finding.AffectedZoneId.Invalid / Finding.AffectedRowId.Invalid / Finding.AffectedPlantId.Invalid |
| empty inspectionResultId / description or notes too long | Finding.InspectionResultId.Invalid / Finding.Description.TooLong / Finding.Notes.TooLong |
| future recordedDate/observationDate/resolvedDate | Finding.RecordedDate.FutureDateNotAllowed / Finding.ObservationDate.FutureDateNotAllowed / Finding.ResolvedDate.FutureDateNotAllowed |
| missing observationDate / observation / resolvedDate | Finding.ObservationDate.Required / Finding.Observation.Required / Finding.ResolvedDate.Required |
| observation or concludingObservation too long | Finding.Observation.TooLong (field theo request thực) |
| missing/malformed rowVersion | Finding.RowVersion.Required / Finding.RowVersion.InvalidFormat |
| missing executionDate / past executionDate | CareTask.ExecutionDate.Required / CareTask.ExecutionDate.PastDateNotAllowed |
| missing/too long chosenTreatment | CareTask.Treatment.Required / CareTask.Treatment.TooLong |
| too long workInstructions / notes | CareTask.WorkInstructions.TooLong / CareTask.Notes.TooLong |
| missing/malformed findingRowVersion | CareTask.FindingRowVersion.Required / CareTask.FindingRowVersion.InvalidFormat |
| null item / duplicate inventory ID / missing-or-empty item ID | CareTask.PlannedResources.ElementRequired / CareTask.PlannedResources.DuplicateItem / CareTask.PlannedResources.ItemIdRequired |
| missing/nonpositive/scale/range quantity | CareTask.PlannedResources.InvalidQuantity |
| pageNumber<1 / pageSize outside1..100 / long offset>intMax | Common.PageNumber.Invalid / Common.PageSize.Invalid / Common.PageNumber.OutOfRange |
| invalid query scope/result/affectedScope/status | Inspection.Scope.Invalid / Inspection.Result.Invalid / Finding.Scope.Invalid / Finding.Status.Invalid |
| invalid fromDate>toDate | Inspection.DateRange.Invalid / Finding.DateRange.Invalid (field fromDate) |
| incompatible status+isUnresolved | Finding.StatusFilter.Conflicting (field status) |

Binding JSON syntax Common.InvalidJsonFormat; wrong type/date/Guid/non-string enum-token Common.InvalidInputType child, cùngroot Common.ValidationFailed; required null do validator, không binding. Precedence: auth401/role403 → binding400 → field-only/date/length/enum/token/IDs/paging/single-target guards trướcDB → orchardownership404 → owned-resource/reference404 → ownedrelation400 → stale409 Common.ConcurrencyConflict → terminal409 Finding.AlreadyResolved → resource/business guards → onecommit; commitOCC409. Owned wrong relation dùng child TargetScope.InvalidTarget/AffectedScope.InvalidTarget theo request, không trả foreigndetails trước masking. Các codes2đoạn Domain không làm childvalidator. Nếu nhiều field-errors, trả collection theo pipeline; không hứa thứ tự item, không dùng root của lỗi sauDB cho field-only.

### 10.3 Queries, DTO và bounded response

List pageNumber default1,pageSize default20,max100. Long offset=((long)pageNumber-1)*pageSize; vượtintMax400 trướcDB, valid out-of-range200items[] khôngclamp. Page shape duy nhất {items,metadata:{pageNumber,pageSize,totalCount,totalPages,hasPreviousPage,hasNextPage}} theo api-contract. Inspection filters scope/result/fromDate/toDate; Finding filters status comma-list/isUnresolved bool?/affectedScope/fromDate/toDate. Enum exact, blank/empty token trong list invalid; omitted/null khônglọc; status list là union, mọi activefilters AND trongSQL trướcCOUNT/page. isUnresolved=true thêmStatus<>Resolved; false/null khôngthêmfilter; nếu status list chứaResolved cùngtrue thì400Conflicting, không tựgiữ phầncòn lại. Duplicate validstatus khôngđổi tập kết quả. Dates inclusive khi cóbiên. Order InspectionDateDESC,IdASC hoặc RecordedDateDESC,IdASC; SQLprojection khôngloadall/pageinmemory/SELECT*. Không hứa queryplanner chắc chọn filteredindex.

Mọi DTO public sau đây dùng typed fields; Guid,DateOnly,enumstring/tokenstring nonnull trừ ghi ?. IDs persisted đúng1target, khôngđiền ancestor vào2IDsnull. Nullable ancestor chỉprojection/display, khôngkeys. Collections[] nếu rỗng. timestamp không đổi sourceinstant để biến timezone presentation thành invariant persistence.

- InspectionSummary: id,inspectionDate,scope,targetZoneId Guid?,targetRowId Guid?,targetPlantId Guid?,targetDisplayName string,result,hasPlannedCareAction bool,notesSnippet string?,createdAt DateTimeOffset.
- InspectionDetail: id,memberOrchardId,inspectionDate,scope,targetZoneId Guid?,targetRowId Guid?,targetPlantId Guid?,ancestorZoneName string?,ancestorRowName string?,targetPlantCode string?,plannedCareActionId Guid?,result,notes string?,createdAt DateTimeOffset.
- FindingSummary: id,recordedDate,status,affectedScope,affectedZoneId Guid?,affectedRowId Guid?,affectedPlantId Guid?,targetDisplayName string,descriptionSnippet string,observationCount int,hasLinkedCorrectiveTasks bool,resolvedDate DateOnly?.
- FindingDetail: id,memberOrchardId,inspectionResultId Guid?,affectedScope,affectedZoneId Guid?,affectedRowId Guid?,affectedPlantId Guid?,ancestorZoneName string?,ancestorRowName string?,affectedPlantCode string?,description string,notes string?,status,recordedDate,resolvedDate DateOnly?,rowVersion string,totalObservationCount int,isObservationListTruncated bool,observations ObservationItem[],totalCorrectiveTaskCount int,isCorrectiveTaskListTruncated bool,linkedCorrectiveTasks LinkedTaskItem[].
- ObservationItem: id Guid,observationDate DateOnly,observation string. Top50 orderObservationDateDESC,IdDESC; totalcount toàn bộ/cờtotal>50. LinkedTaskItem: taskId Guid,chosenTreatment string,status enumstring,executionDate DateOnly. Top20 orderExecutionDateDESC,IdASC; totalcount toàn bộ/cờtotal>20. Không ngụý trảđủ khi bịtruncate.
- FindingObservationDto: id,findingId,observationDate,observation string,updatedFindingRowVersion string.
- CareTaskCreatedResponseDto: id,taskType string=Corrective,status string=Scheduled,targetScope enumstring,targetZoneId Guid?,targetRowId Guid?,targetPlantId Guid?,executionDate,findingId,chosenTreatment string,workInstructions string?,notes string?,rowVersion string,updatedFindingRowVersion string,shortageWarnings Warning[]. Warning đúng2field ở§10.2.
- notesSnippet null nếu source null; snippets lấy150ký tựđầu, nếu dài hơn thêm... tổngmax153; <=150khôngsuffix. Fulltext theo requestbounds, khôngDomaintruncate âmthầm ởAPI.

### 10.4 OCC, atomicity, audit và gate ảnh

THE hệ thống SHALL bảo vệ mọi3Findingwriters AddObservation/Resolve/CreateCorrective bằng request8byteexpectedtoken. Freshload và stalecheck trước terminal; stale409Common.ConcurrencyConflict, tokenđúng nhưngResolved409Finding.AlreadyResolved. Infrastructure seam IFindingRepository.TouchRowVersion(finding,expectedRowVersion) đặt OriginalValue rowversion=requesttoken và force **Status.IsModified=true**; không shadowproperty tùyý/schema mới. Child-only AddObservation và no-opUnderTreatmentCorrective vẫn rootUPDATE/tokenrotate; OpenMonitoringCorrective cũng trackexpectedtoken khiMarkUnderTreatment, Resolve trackexpectedtoken/Status+ResolvedDate/optionalchild. Child mớiAdded trong requestcontext. Handler chỉabstraction, khôngEF/DbContext/SaveChanges.

OneUoW/oneSaveChanges transaction chứaFinding/Observation/CorrectiveTask/InventoryReservations/ChangeHistory; auditJWT ActorType.User/TimeProvider theoADR021, khôngIPtrongJSON. CommitOCClose hoặc lỗi rollback zero persisteddeltas, giữ trạng tháiDB trướcrequest, không luônOpenMonitoring. Response xây deferred sauSaveChanges từ SQLgeneratedvalue chínhcommit, khôngreloadarbitrarylatest; AddObservation vàCorrective trảupdatedFindingRowVersion, FindingDetail trảrowVersion, tasktoken từchínhcommit. Đây là thiết kế UNIMPLEMENTED, chưa có SQL/raceproof.

ẢnhFinding tách thành subresource UC-064 (`§10.6`): `DocumentKind.FindingPhoto = 5`, tối đa 10 ảnh/Finding, upload 2 bước qua `DecoderWorker` (`SkiaSharp`) và download private auth (`private, no-store`), ghi `ChangeHistory` (`ChangedFields = "Photos"`) trong cùng transaction. KhôngrawstorageURL/secretkeys.

### 10.5 Acceptance Criteria lõi — tất cả chưa nghiệm thu thực thi

- [ ] AC63-01: 9routes auth401/role403/owner404 và foreignreference masking đúng; no disclosure/mutation.
- [ ] AC63-02: CreateInspection201/detail/Locationresolvable vàGETlist/detail đúngsource/wire/target.
- [ ] AC63-03: Single-target/enum/required/date/optionalCareActiongraph/codes vàprecedence§10.2; futureinspection400businessroot trướcDB.
- [ ] AC64-01: CreateFinding201/OpenMonitoring/token/single-target; unresolvedlist unionOpenMonitoring+UnderTreatment theofiltersSQL/bounds/metadata§10.3, khôngchứngnhậnplanner.
- [ ] AC64-02: Required/length/trim/date/ownedinspectionreference cóoracle duy nhất§10.2; no silenttruncate.
- [ ] AC65-01: AddObservation201/parentLocation/childAdded/forcedrootUPDATE/owncommittoken; stale/terminal/raceOCC vàrollback đúngprotocol.
- [ ] AC65-02: Resolve200/Resolved/date/optionalnonblankchild/token; stale trướcterminal; unresolvedqueryloạiResolved; zero partialdeltas khi lỗi.
- [ ] AC66-01: Corrective201/Scheduled/inheritedtarget/Reserve/shortage/owncommittokens, null-[]resourcepolicy, decimal18,4/toolwhole/textbounds vàerrors§10.2; khôngRoutinefallback.
- [ ] AC66-02: Finding+task+inventory+audit oneUoW atomicity/rollback/concurrentwriters; nohandlerEF/twoflush.

Duyệtthiếtkế khôngtick cácACruntime trên. Tiếp theo chỉ HOW/dedup/mapping testreport theo masterplan, chưa triểnkhaiNUnit/code hoặc chạytest. Baseline lịch sử §2–6 và lịch sử Git/PR giữ nguyên, khôngchứngnhận lại từ§10.

### 10.6 UC-064 Finding Photos — APPROVED DESIGN & CONTRACT

- **Endpoints (`FindingsController`, `[Authorize(Roles = Roles.OrchardOwner)]`, không dùng ràng buộc `:guid` trên route):**
  - `POST /api/orchards/{orchardId}/findings/{findingId}/photos` (`operationId: Findings_UploadPhoto`, `[DisableFormValueModelBinding]`, `[RequestSizeLimit(12 MiB)]`, `multipart/form-data` trường `file`, hỗ trợ header `Idempotency-Key` tối đa 64 ký tự):
    - Ownership & state gate trước ingress/stream: orchard không tồn tại hoặc không thuộc `currentUser.Id` → `404 MemberOrchard.NotFound`; finding không tồn tại hoặc khác orchard → `404 Finding.NotFound`; finding ở trạng thái `Resolved` → `409 Finding.AlreadyResolved`.
    - Giới hạn tối đa 10 ảnh (`EntityType == "Finding"`, `DocumentKind == DocumentKind.FindingPhoto`): yêu cầu mới vượt quá 10 ảnh → `400 Finding.TooManyPhotos` (business root `errorCode`, không kèm `validationErrors`); idempotent replay cho `Idempotency-Key` đã commit của ảnh thứ 10 vẫn hợp lệ và trả `200 OK` nếu khớp SHA-256 (`422 CareTask.PhotoAttachment.IdempotencyKeyPayloadMismatch` nếu sai payload).
    - Tái sử dụng bảng `TaskPhotoUploadReservations` (`TaskId = findingId`, `ActorType = User`, `WorkerSessionId = null`), two-tier `sp_getapplock` (`Global_StorageVolume_Accounting` + `Finding_Upload_{findingId:N}`), `IIngressUploadConcurrencyGate`, `IImageValidator` (`SkiaSharp` trong `DecoderWorker`, chỉ nhận `image/jpeg`, `image/png`, `image/webp` tĩnh, tối đa `4096x4096`), và `StorageVolumeAccountings` / `DailyStorageIngestionLedgers`.
    - Finalize ghi `Attachment` (`EntityType = "Finding"`, `DocumentKind = DocumentKind.FindingPhoto`, `FileType = FileType.Photo`), chuyển reservation sang `UploadReservationStatus.Referenced` + `ChargeAccountingState.Allocated`, cập nhật `StorageVolumeAccounting`, và ghi `ChangeHistory` (`EntityType = "Finding"`, `Action = "Update"`, `ChangedFields = "Photos"`) trong cùng SQL transaction.
    - Upload mới thành công trả `201 Created` + header `Location: /api/orchards/{orchardId}/findings/{findingId}/photos/{id}` và body `FindingPhotoAttachmentDto`; replay trả `200 OK`.
  - `GET /api/orchards/{orchardId}/findings/{findingId}/photos/{photoId}` (`operationId: Findings_GetPhoto`):
    - Orchard missing/foreign → `404 MemberOrchard.NotFound`; finding missing/cross-orchard → `404 Finding.NotFound`; attachment không tồn tại hoặc sai `EntityType`/`EntityId`/`FileType`/`DocumentKind`/`ActorType`, hoặc blob thiếu vật lý → `404 Finding.PhotoNotFound`; I/O lỗi storage → `503 Storage.BlobUnavailable`.
    - Trả `200 OK` binary (`image/jpeg` / `image/png` / `image/webp`) với `Cache-Control: private, no-store`, `X-Content-Type-Options: nosniff`, `Content-Disposition: inline; filename="..."`.
- **Chi tiết Finding (`Findings_GetById` / `FindingDetailDto`):**
  - Mở rộng `FindingDetailDto` thêm `Photos` (`IReadOnlyList<FindingPhotoItemDto>`, mặc định `[]`), nạp từ `Attachments` (`EntityType == "Finding"`, `FileType == Photo`, `DocumentKind == FindingPhoto`), sắp xếp `UploadedAt ASC, Id ASC`, giới hạn `Take(10)`.

## 11. Lịch hợp nhất UC051 — APPROVED DESIGN, 2026-11-23

Navigator duyệt thiết kế sau snapshot601 (`reviews/slice-d-contract-before-approval-20261123/` tại workspace Navigator), review `2026-11-23-slice-d-contract-review.md`, cùng masterplan `2026-11-17-fe03-fe04-focused-testing.md`. §11 là contract normative, thay các ví dụ/claim mâu thuẫn trong proposal §3.4; không thay baseline §2–6 hoặc §10. Chưa implementation/runtime/SQL/publication/FE acceptance, không tick AC thực thi.

### 11.1 Actor, scope và request

THE hệ thống SHALL cung cấp canonical GET `/api/orchards/{orchardId}/care-schedule` (không inline Guid constraint). Convenience GET `/api/crop-seasons/{cropSeasonId}/care-schedule` có cùng semantics/DTO với canonical được lọc season, ownership suy qua season.Zone, không tạo contract thứ hai. JWT OrchardOwner, actor ICurrentUser.Id: thiếu/sai auth401 Auth.Unauthorized; role sai403 Auth.Forbidden; orchard thiếu/foreign404 MemberOrchard.NotFound; season thiếu/foreign hoặc không thuộc orchard404 CropSeason.NotFound. Kiểm field-only trước truy vấn chính, kiểm ownership trước disclosure; alias không làm lộ season foreign.

Overview gồm actual tasks của vườn thuộc season Active/Closed hoặc null-season, không filter ngầm season status. Expected chỉ của active stage thuộc season Active có plan. season filter optional; Closed season giữ actual lịch sử, không expected. Season chưa plan trả200, hasSeasonalPlan=false, expected rỗng nhưng giữ actual; overview hasSeasonalPlan=null, season cụ thể có plan=true. Reconciliation không bao giờ loại actual ngoài display filters/page. GET `/api/care-tasks` actual-only giữ nguyên.

| Parameter | Type/default | Validation child (root Common.ValidationFailed, HTTP400) |
| --- | --- | --- |
| orchardId route | Guid required | Guid.Empty: Common.OrchardId.Invalid |
| cropSeasonId/zoneId/stageId query | Guid? null | Empty: Common.CropSeasonId.Invalid / Common.ZoneId.Invalid / Common.StageId.Invalid |
| fromDate/toDate | DateOnly? null, yyyy-MM-dd | Wrong type: Common.InvalidInputType, field tương ứng |
| fromDate>toDate | field dateRange; trướcDB | CareSchedule.DateRange.Invalid |
| pageNumber | int default1, >=1 | Common.PageNumber.Invalid |
| pageSize | int default20, 1..100 | Common.PageSize.Invalid |
| long offset=((long)pageNumber-1)*pageSize>int.MaxValue | trướcDB, field pageNumber | Common.PageNumber.OutOfRange |
| careType | string? null; Recurring/OneTime, trim/case-insensitive | CareSchedule.CareType.Invalid |
| status | string? null; comma-list Scheduled/InProgress/Completed/Verified/Cancelled/Planned | CareSchedule.Status.Invalid |
| operationalState | string? null; comma-list WaitingVerification/Overdue/Due/Normal | CareSchedule.OperationalState.Invalid |

Binding Guid/int/date wrong type dùng child Common.InvalidInputType, không coi Guid.Empty là binding failure. Lists trim/case-insensitive, OR trong list, AND giữa filters; omitted/null không filter, blank/commas-only zero-valid-token hoặc token numeric/ngoài danh mục trả400 child theo field, không bypass filter. Codes mới là proposed Application catalog, không sửa catalog nguồn trong lượt thiết kế. from/to inclusive khi có biên. Trang hợp lệ ngoài kết quả trả200 items=[] và metadata giữ requested pageNumber, không clamp.

Wire RFC9457 application/problem+json: type=https://datatracker.ietf.org/doc/html/rfc9457, title/ detail từ error.Description, status theo HTTP, errorCode/traceId. Binding/field validation root Common.ValidationFailed, có errors Dictionary<string,string[]> và validationErrors [{field,code,message}] camelCase; dateRange không là business root. Lỗi503 ở§11.4 là business root, không ép thành field validation. Không hardcode title Bad Request hoặc đổi pipeline.

### 11.2 Reconciliation, flags và read-only

Với từng expected thuộc đúng tenant/season/stage, xét toàn bộ linked tasks đúng quan hệ/ExpectedCareId TRƯỚC display filters/page:

| Linked set | Expected result |
| --- | --- |
| Có Scheduled/InProgress, hoặc Completed (kể cả mixed terminal) | Ẩn expected |
| Chỉ Verified/Cancelled, ít nhất một Verified và ExpectedDate>max Verified.ExecutionDate | Hiện expected Planned tại persisted ExpectedDate |
| Chỉ Verified/Cancelled, ít nhất một Verified và ExpectedDate<=max Verified.ExecutionDate | Ẩn expected cũ |
| Không task, hoặc tất cả Cancelled | Hiện expected Planned |

Mọi actual giữ ExecutionDate/status/source, sau filters/page. Phương án A ID-subsumption là quy tắc display: dời ExpectedDate10→20 giữ ID, task Scheduled ngày10 còn mở thì ẩn expected20; không proof cùng occurrence, không schema/write mới. Terminal projection dựa persisted dates, không sinh recurring-next hoặc dùng task.NextExpectedDate thay expected.ExpectedDate. Verify hiện chỉ ghi CareTask.NextExpectedDate; apply-adjustment mới cập nhật persisted ExpectedDate. GBR52 write-path là requirement/dependency gate chưa hoàn thiện, không hạ thành mục tiêu dài hạn hoặc nghiệm thu tự động lăn kỳ.

TimeProvider đọc một lần/operation, lấy DateOnly UTC+7 làm asOfDate. Actual isOverdue=(ExecutionDate<asOfDate && status Scheduled/InProgress); expected isOverdue=(ExpectedDate<asOfDate && status Planned). isDue=(scheduledDate==asOfDate && status Scheduled/InProgress/Planned), không cửa sổ7ngày. isWaitingVerification chỉ ActualTask Completed. operationalState precedence WaitingVerification > Overdue > Due > Normal; terminal không overdue/due. Không thêm persisted enum/cột DB.

GET SHALL read-only: không SaveChanges, ExpectedDate mutation, apply adjustment, tạo task hoặc audit ChangeHistory; Infrastructure đọc no-tracking. Không tự sửa write-path GBR52.

### 11.3 Typed response và filters

Tên camelCase, dates yyyy-MM-dd, enum string; nullable giữ null, collection rỗng []. Fields nonnull trừ ghi ?. Không trả entity/secrets/invitation/IP.

- CareScheduleResponseDto: orchardId Guid; orchardName string từ MemberOrchard.OrchardName; cropSeasonId Guid? và cropSeasonName string? theo season filter; hasSeasonalPlan bool? theo§11.1; asOfDate DateOnly; summaryMetrics CareScheduleSummaryDto; pagedTimeline PagedTimelineDto.
- CareScheduleSummaryDto: totalItems, overdueCount, dueCount, waitingVerificationCount, completedVerifiedCount, plannedCount (int). Đếm trên cùng tập đã lọc TRƯỚC page: total mọi item; overdue/due theo eligible flags§11.2 và không overlap nhau; waiting actual Completed; completedVerified actual Completed/Verified; planned ExpectedCare/Planned. waiting có thể overlap completedVerified, không cộng các metric thành total.
- CareScheduleItemDto: id Guid (entity ID); itemKind string ActualTask/ExpectedCare; scheduledDate DateOnly (ExecutionDate/ExpectedDate); status string (actual5statuses/Planned); operationalState string; isOverdue/isDue/isWaitingVerification bool theo§11.2; taskType string? RoutineCare/Corrective chỉ actual; careActionId Guid? và careActionName string? từ expected hoặc actual linked ExpectedCare, null unlinked; cropSeasonId Guid?, cropSeasonName string?, cropSeasonStageId Guid?, cropSeasonStageName string?; targetScope string Zone/Row/Plant/SpecificPlants (expected Zone từ season); targetDescription string? display; executionMethod string? Personal/Worker actual, null expected; expectedCareId Guid? (expected=id, actual persisted nullable); rowVersion string? (actual SQL-generated Base64 đúng8bytes, expected null).
- PagedTimelineDto: items CareScheduleItemDto[]; metadata {pageNumber int,pageSize int,totalCount int,totalPages int,hasPreviousPage bool,hasNextPage bool}.

SHALL áp mọi active predicate status/operationalState/fromDate/toDate/cropSeasonId/stageId/careType/zoneId trên CẢ HAI NHÁNH sau qualification, trước summary/count/page. Expected status Planned, active-stage source; status filter không Planned loại expected. Actual unlinked careType=null, bị loại khi careType filter active; không lấy taskType thay recurrence. Expected zone=CropSeason.ZoneId; actual Zone TargetZoneId, Row TargetRow.ZoneId, Plant TargetPlant.PlantPosition.PlantingRow.ZoneId, SpecificPlants Any(tp=>tp.Plant.PlantPosition.PlantingRow.ZoneId==zoneId) / EXISTS, không double-count task có nhiều cây cùng zone. Tenant season qua CropSeason.Zone.MemberOrchardId, không property trực tiếp ảo.

### 11.4 SQL qualification và consistency boundary

SHALL qualify server-side qua correlated EXISTS/aggregate join đúngtenant/season/stage/expected, không materialize toàn expected IDs/groups/history về Application, không IN-list toàn vườn hoặc page/reconcile in-memory. LINQ qua query abstraction, EF/DbContext chỉ Infrastructure. CareTask.Status persistence HasConversion<string> lưu Scheduled/InProgress/Completed/Verified/Cancelled, không sốCLR trong SQL; enum LINQ do EF translate. Display predicates áp trongSQL trước global summary/COUNT/page, direct DTO projection, không SELECT*. Order scheduledDate ASC, ItemKindOrder ASC (ActualTask1/ExpectedCare2), id ASC.

Toàn ownership/qualification/summary/count/items trong cùng transaction IsolationLevel.Snapshot. Prerequisite ALLOW_SNAPSHOT_ISOLATION ON chỉ kiểm ở implementation được giao, không cấp bật DB. Thiếu capability fail-closed503 business root CareSchedule.ConsistentReadUnavailable, message "Consistent read snapshot isolation is unavailable."; không fallback READ COMMITTED/retry/sleep. CTE/AsNoTracking/tie-break không tự tạo snapshot. Stable order trong một request không hứa repeatable offset pages giữa các request độc lập có concurrent writes.

HOW phải đề xuất oracle concurrent writer cho same-request summary/count/items, capability-unavailable503 và no-writes với SQL Server; fixtures/seams chưa có ghi proposed UNVERIFIED. Không tắt DB capability thật để điền report trong lượt docs-only, không tự thêm KPI/index/package hoặc thực thi test.

### 11.5 Acceptance Criteria — chưa nghiệm thu thực thi

- [ ] AC51-01: Overview có actual Active/Closed/null-season, expected active-stage; season/no-plan200 giữ actual và hasSeasonalPlan đúng.
- [ ] AC51-02: Toàn matrix§11.2 (mixed statuses/date projection/no-task/allCancelled), A display rule, bảo tồn actual; mọi filter trên hai nhánh sau qualification trước summary/count/page.
- [ ] AC51-03: Request/defaults/wire/root-child§11.1; long overflow400 khác valid empty-page200, blank/numeric list400, no-clamp và metadata đủ.
- [ ] AC51-04: Global SQL ordering scheduledDate/ItemKindOrder/id, không page/reconcile in-memory/load-all; typed DTO/source/token và GET no-writes theo§11.2–4.
- [ ] AC51-05: Một TimeProvider/asOfDateUTC+7, eligible overdue/due today/waiting/precedence đúng, summary trên cùng filtered set.
- [ ] AC51-06: JWT/role/ownership/resource404 đúng§11.1, không disclosure foreign orchard/season/targets.
- [ ] AC51-07: Whole-request SNAPSHOT; proposed concurrent-writer oracle summary/count/items, thiếu capability503 đúngbusinessroot/no fallback; không hứa cross-request repeatable paging.

Chỉ duyệt thiết kế và nối HOW tài liệu; chưa report authoring approval, NUnit/code/runtime/SQL/Git/publication hoặc toàn UC051/FE03FE04 DONE. Giữ dependency GBR52/Worker/photo và lịch sử execution/Failed độc lập.

