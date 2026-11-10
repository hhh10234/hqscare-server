# SPEC — CareTask Management API (UC-052–055, Issue #36)

> Version: 1.0.0 | Owner: Backend Navigator | Ngày: 2026-11-09
> Status: APPROVED — Navigator nghiệm thu S1 §33 và S2 W1–W5/audit/coverage §57. Baseline đã tích hợp develop được nhận: schema/determinism §116, compile/full integration §119, source commit §121 và PR body/CI §123 (2026-11-10). PR #45 đang mở, chưa publication trước merge develop; W6 và nghiệm thu cuối toàn issue còn mở. Không chứng nhận deployment, health API dev hoặc FE E2E/sync.
> Plan: `.sdd/plans/2026-11-08-care-task-management-api.md`.

## 1. Bối cảnh và phạm vi

Cung cấp API Chủ vườn đọc công việc và thực hiện Routine create, sửa details/notes, reschedule, cancel. Kế thừa Domain/Persistence tại `feat-care-task/SPEC.md` v1.2.2, không sửa invariant/schema. API trước đây deferred được đặc tả riêng tại đây; không mở toàn bộ Worker Portal/Findings.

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

Không Corrective create/UC066, Findings/Treatment, Worker Portal/invitation generation/upload, start/progress/complete/verify, UC049/jobs, full UC068/stock receipt/tool purchase, migration/config/packages/rules/ADR đổi, FE code/deploy. Read có Corrective không mở write Corrective. Không chạy lại acceptance prerequisite37/38 chỉ vì reuse.

Quyền runtime/SQL/services/Git/publication không đi theo Status APPROVED của SPEC; chỉ theo Duyệt mới nhất của plan. Chưa API FE sync hoặc bảo đảm runtime. Chỉ Navigator tick AC/DoD/DONE. Không còn câu hỏi thiết kế chặn S1; S2 giữ gate thực thi riêng, không được suy là đã cấp.
