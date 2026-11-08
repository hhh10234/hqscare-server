# SPEC — API mở mùa vụ và áp kế hoạch ban đầu (UC-047/048)

> Version: 1.0.3 | Owner: Navigator | Ngày: 2026-11-08
> Status: APPROVED — Navigator nghiệm thu kỹ thuật triển khai/hợp đồng ngày 2026-11-08; Git/publication/CI/merge và completion vẫn chờ xác minh riêng.
> Issue: [#37](https://github.com/hhh10234/hqscare-server/issues/37)
> Plan: `.sdd/plans/2026-11-08-crop-season-care-plan-api.md`, mục 10 Duyệt.

## 1. Phạm vi và nguồn

Mở đúng bốn operations owner: tạo CropSeason, apply SeasonalCarePlan ban đầu, detail và list phân trang. Đây là feature API độc lập tiếp nối phần deferred của `feat-crop-season/SPEC.md` v1.0.0; không thay approval Domain/Persistence, schema/index hay thuật toán đã nghiệm thu. Phạm vi issue37 là prerequisite A của issue36, không phải toàn phân hệ mùa vụ.

Nguồn: UC-047/048; GBR-04/44/45/47/50/78; SPEC nền mục 3; `.rules/result.md`, `.rules/api-contract.md`, ADR-001/001b,003/004/006,009/010/014,015–019/021/022. Plan giữ HOW và test strategy; SPEC này khóa WHAT/contract. Những chỉnh lý giới hạn tại mục 5/8 dưới đây ưu tiên hơn pseudo-code/example cũ trong plan, không cần mở thêm vòng DRAFT.

Không mở UC049/050/051/081, điều chỉnh/chuyển/đóng mùa, jobs/notification, scheduling sau nghiệm thu task, inventory CRUD, CareTask hoặc worker. Không migration/package/config/project/rules/ADR, không sửa Domain entities/invariants.

## 2. Actor, ownership và lựa chọn đầu vào

- Bốn endpoints SHALL chỉ cho JWT role OrchardOwner. Actor lấy từ ICurrentUser.Id; anonymous401/role khác403 theo pipeline hiện hành.
- Create nhận memberOrchardId là target scope, không phải actor. SHALL kiểm orchard thuộc actor, zone/baseline thuộc actor, Variety tồn tại; tài nguyên private không tồn tại/foreign SHALL masked404 theo catalog tương ứng. Zone/baseline đều owned nhưng khác orchard, hoặc không khớp orchard target SHALL400, không tự chuyển orchard.
- Detail/apply SHALL resolve theo season ID thật và owner từ Zone.MemberOrchardId; include Zone.MemberOrchard hoặc ownership query rõ ràng. Không dựa vào navigation được load tình cờ; owner check trước token/state. List kiểm owned memberOrchardId trước truy vấn.
- Read input dùng endpoint hiện có: `/api/orchards/{orchardId}/zones`, `/api/varieties`, lifecycle paged và detail. SHALL duyệt đủ trang candidate trước kết luận thiếu; detail.MemberOrchardId phải khớp orchard đã chọn. Endpoint lifecycle current theo variety không đảm bảo orchard scoping; chỉ shortcut có kiểm lại detail. Không sửa API UC045/046 trong issue37.
- Sau create, SHALL đọc baseline theo ID đã pin bằng GET lifecycle/{baselineLifecycleId}; không thay bằng latest/current. Không bắt client đoán UUID.

## 3. Chức năng

### 3.1. Create UC-047

WHEN input hợp lệ, hệ thống SHALL tạo CropSeason Active, giữ ZoneId, VarietyId, CurrentLifecycleStageId, BaselineLifecycleId, InitialSeasonalStageId, SeasonName, StartDate và optional EndDate. Zone SHALL có ít nhất một Plant Active đúng Variety. Baseline variety và stage hierarchy SHALL khớp; giữ validation Domain hiện hành.

Chỉ một Active cho cặp Zone+Variety; cùng zone khác variety được phép nếu có cây active đúng giống. Precheck và unique race cùng trả409 CropSeason.ActiveSeasonAlreadyExists. SeasonName nonblank<=150; EndDate null hoặc>=StartDate. Không tự chọn ngày/chuyển vườn.

### 3.2. Apply UC-048

- SHALL dùng đúng baseline đã pin, season Active và chưa có plan. Không phải thao tác idempotent/reapply.
- SHALL tạo SeasonalCarePlan với applied lifecycle version, CreatedDate là ngày VN từ TimeProvider, sao SeasonalStages của current lifecycle stage thành CropSeasonStages và activate đúng InitialSeasonalStageId đã lưu. IDs của stage thực tế khác IDs của baseline; DTO stageId là CropSeasonStage.Id.
- SHALL sinh một mốc đầu cho mỗi Recurring action của active stage tại season.StartDate, không sinh toàn lịch. OneTime lấy ngày nhập explicit; không suy từ Milestone. ExpectedCare không có status.
- oneTimeDates null/omitted normalize empty. Empty hợp lệ khi không có OneTime; nếu có SHALL đủ tất cả OneTime action IDs thuộc initial stage. Key thừa/sai stage/sai loại SHALL400 InvalidCareActionInOneTimeDates; thiếu coverage400 OneTimeExpectedDateRequired. Ngày>=StartDate và<=EndDate nếu EndDate có giá trị.
- expectedReviewDates null/omitted/empty dùng default hiện hành EndDate hoặc StartDate+30 cho key chưa cung cấp. Nếu cung cấp, mọi key SHALL thuộc SeasonalStages của current lifecycle stage đã pin; key lạ400 InvalidSeasonalStageInExpectedReviewDates. Date bounds theo Domain; không thêm chính sách lịch.
- Initial stage không action SHALL200 kèm warnings, không block. Không seasonal stages SHALL400 theo VarietyLifecycle.SeasonalStagesRequired hiện hữu.

## 4. Wire contract

camelCase; enum string; DateOnly yyyy-MM-dd; timestamp UTC; null nhất quán; mọi lỗi RFC9457 application/problem+json có errorCode/traceId. Validation payload theo hợp đồng chung. Không wrapper pagination riêng.

| Method/route | Thành công | Payload |
|---|---|---|
| POST /api/crop-seasons | 201 + Location /api/crop-seasons/{id} | Create result |
| POST /api/crop-seasons/{id}/care-plan | 200 | Apply result |
| GET /api/crop-seasons/{id} | 200 | Detail |
| GET /api/crop-seasons | 200 | PaginatedList<Summary> |

Create request: required memberOrchardId, zoneId, varietyId, currentLifecycleStageId, baselineLifecycleId, initialSeasonalStageId, seasonName, startDate; optional endDate.
Create result: id, seasonName, status, startDate, nullable endDate, initialSeasonalStageId, baselineLifecycleId, rowVersion.

Apply request: required rowVersion; optional oneTimeDates and expectedReviewDates maps Guid→DateOnly theo mục3.
Apply result: cropSeasonId, planId, lifecycleVersion, appliedDate, activeStage, warnings (array, empty khi không cảnh báo), rowVersion. Empty-action warning: `Initial seasonal stage contains no care actions.`
Stage item: stageId (actual CropSeasonStage.Id), stageName, stageOrder, status, nullable startDate, expectedReviewDate, expectedCares array.
ExpectedCare item: expectedCareId, careActionId, careType, recurrence, expectedDate; không status.

Detail: id, memberOrchardId, zoneId, zoneName, varietyId, varietyName, seasonName, status, startDate, nullable endDate, currentLifecycleStageId, currentLifecycleStageName, baselineLifecycleId, baselineLifecycleVersion, **initialSeasonalStageId**, hasCarePlan, stages, rowVersion. Trước apply: hasCarePlan=false, stages rỗng; vẫn đủ ID để re-open apply. Không dùng baseline stage ID làm actual stageId.
Summary: id, seasonName, zoneId, zoneName, varietyName, status, startDate, nullable endDate, hasCarePlan, nullable activeStageName, rowVersion.

List query: memberOrchardId required; optional zoneId/varietyId/status (Active/Closed), pageNumber default1>=1, pageSize default10 trong1..100, offset không overflow. SQL pagination với StartDate DESC, Id ASC. Response `{items,metadata:{pageNumber,pageSize,totalCount,totalPages,hasPreviousPage,hasNextPage}}`; không để các trường metadata ở top level dù sample plan cũ có vậy.

OperationId theo Controller_Action ổn định, không đổi operations cũ. OpenAPI SHALL sinh từ source, metadata statuses và DTO khớp runtime; changelog additive cùng source publication trong PR, không upload raw evidence.

## 5. Validation/error catalog

Required value types trên request SHALL nullable+NotNull và reject Guid.Empty theo rules; missing không âm thầm nhận default. Field length/enum/token/maps invalid SHALL400, không500. rowVersion required base64 giải mã đúng8bytes; malformed khác stale.

Result errors mới SHALL đặt tại Domain/Errors/CropSeasonErrors.cs có ErrorMetadata: CropSeason.NoActivePlantsInZone, CropSeason.InvalidCareActionInOneTimeDates, CropSeason.InvalidSeasonalStageInExpectedReviewDates (400). Không inline factory trong handler, không đổi error codes/invariants cũ.

Field codes tại Application/Common/Validation/CropSeasonValidationCodes.cs có ValidationCodeMetadata: CropSeason.<Field>.Required cho IDs/startDate/seasonName và RowVersion.Required; SeasonName.TooLong, RowVersion.InvalidFormat. Enum status dùng Status.InvalidValue; map keys/date input dùng field codes đúng ADR016 khi validator sinh lỗi; membership/coverage dùng Result errors ở trên. Pagination SHALL tái dùng **CommonValidationCodes.PageNumberOutOfRange/PageSizeOutOfRange**, không tạo bản sao CropSeason.PageNumber/PageSize. Đây là chỉnh lý catalog của Navigator theo result.md:123–139, không đổi scope nghiệp vụ.

HTTP400 giữ existing CropSeason.VarietyMismatch/LifecycleStageNotFound/InitialSeasonalStageMismatch/InvalidDates/CrossOrchardExpense/SeasonNotActive/OneTimeExpectedDateRequired; không tái cấu trúc inline Domain lịch sử trong task này. HTTP409: CropSeason.ActiveSeasonAlreadyExists, CarePlanAlreadyApplied, Common.ConcurrencyConflict. Thứ tự apply: owner404 → stale409 → state/coverage/domain400 hoặc already-applied409. Test reapply với fresh token409 CarePlanAlreadyApplied; old token409 Common.ConcurrencyConflict.

## 6. Persistence, concurrency và audit

- Duyệt seam ICropSeasonRepository.GetWithPlanAndStagesForUpdateAsync(id,originalRowVersion,ct), implementation nạp baseline tree, Zone.MemberOrchard, CarePlan và stages/children cần thiết; giữ current token để precheck và gắn OriginalValue. Sau khi Domain apply thành công, handler gọi seam tường minh TrackNewCarePlan qua repository abstraction: mark một scalar root Modified để SQL kiểm token; chỉ đánh Added cho plan/stages/expected cares mới sinh từ lần apply này (phân biệt bằng snapshot IDs/reference trước apply). Không đổi trạng thái các entity đã có, không hook SavingChanges hay mark toàn graph Modified, không Domain property/migration để ép token. Gọi read/precheck thất bại không tự tạo root mutation. Đây không phải cam kết thứ tự DML/lock của EF; chưa chứng minh ordering thì không khẳng định root UPDATE chạy đầu.
- UoW single SaveChanges hiện hành SHALL commit root UPDATE+children+history nguyên tử. Handler không EF/SaveChanges. Deferred DTO accessor trả token SQL sau commit; create/apply response token SHALL bằng reload DB và thay đổi ở apply.
- Narrow mapping: UQ_ActiveCropSeason_Zone_Variety→ActiveSeasonAlreadyExists; DbUpdateConcurrencyException→Common.ConcurrencyConflict hiện hữu. Với SQL2601/2627 tại đúng IX_CropSeasonStages_CropSeasonId_StageOrder, UQ_ActiveStage_Per_Season hoặc UQ_SeasonalCarePlan_CropSeason, chỉ được phân loại Common.ConcurrencyConflict nếu chứng minh ngữ cảnh Apply cùng một season: root Modified với original token, plan/stages mới Added cùng root và exception entry Added đúng loại tương ứng (stage với hai stage indexes, SeasonalCarePlan với plan index). Chọn root theo CropSeasonId của entry lỗi, không lấy root Modified bất kỳ. SAU rollback của SaveChanges thất bại, đọc DB token không tracking (không identity-map token trong tracker) và thấy token persisted khác original. Token vẫn bằng/thiếu root/không đủ ngữ cảnh giữ mapping cũ: plan index→CarePlanAlreadyApplied, stage indexes→fallback unique; không suy unique=concurrency. Reapply fresh token vẫn CarePlanAlreadyApplied; stale token và true race vẫn Common.ConcurrencyConflict. Không mở catch1205/1222 hay lỗi hạ tầng; lỗi đọc token vẫn exception/cancellation đúng pipeline. Không blanket catch/nới500/retry/two-flush, không tự transaction mới hoặc SaveChanges thêm. Nếu không thực hiện được an toàn trong UoW hiện hành thì giữ log đỏ và bàn giao BLOCKED, không tự mở persistence khác.
- ChangeHistory EntityType CropSeason, EntityId season.Id: Create dùng Action Create, apply dùng Action Update (không ApplyCarePlan). Create snapshot gồm IDs đã nhận, name/dates/status; apply phản ánh CarePlanId, actual ActiveCropSeasonStageId, ExpectedCaresCount từ season.Stages. Actor JWT, timestamp TimeProvider UTC; IP theo provider/policy hiện hành ADR022, không log secret/token hoặc đổi retention. Cùng UoW với mutation.
- DB fault500 khác business/concurrency409; thất bại không lưu một phần. Test failure tại persistence phải chứng minh atomicity bằng fresh context, không chỉ inspect tracker; giữ red logs.

## 7. Acceptance Criteria — chỉ Navigator tick sau kiểm chứng

- [x] Bốn operations/roles/ownership404, owned mismatch400 và DTO/pagination đúng mục2/4; đủ pinned IDs trước apply; không regression routes cũ.
- [x] Create201/Location/SQL token, Active Plants gate, xen canh, duplicate precheck và true create race409; create audit nguyên tử.
- [x] Pinned baseline giữ nguyên khi có version mới; apply copy/activate đúng stage thực tế, Recurring/OneTime/default reviews đúng; recurring-only/empty actions200, null/omitted/empty maps nhất quán và key/coverage/date invalid400.
- [x] Apply root UPDATE kiểm token DB thật; response token mới bằng persist. Create→apply200; stale409, reapply fresh token409; không tạo mutation giả.
- [x] Hai context đã load cùng token rồi apply đồng thời: đúng một200/một409, một plan/bộ children/một audit apply; không partial. DB fault500 trên create/apply rollback cả mutation và history, root token không đổi khi thất bại.
- [x] Fresh-context owner/foreign checks đúng, multi-orchard input sequence không chọn sai baseline; required/null/enum/format/length invalid không500. Schema chỉ cho một orchard/owner: nhánh owned-cross-orchard400 kiểm bằng Application handler doubles cho zone và baseline, kèm foreign404 tương ứng; SQL giữ các ca ownership khả thi. Không tạo dữ liệu SQL trái unique OwnerId, không coi Assert.Ignore là bằng chứng nhánh đã đạt.
- [x] Build0warning, suites liên quan và regression/architecture/OpenAPI đạt; business logic mới coverage>=80%, line+branch báo rõ, không giảm assertion/suppression để xanh.
- [ ] Navigator review source/evidence độc lập, source commit+schema hash/changelog publication cùng PR, CI/approval/merge và issue state được xác minh riêng. Thiết kế/check tài liệu không thay nghiệm thu DONE.

**Navigator acceptance kỹ thuật — 2026-11-08:** Bảy AC kỹ thuật trên đạt theo các review độc lập và Duyệt mục10 plan; SQL119/120 mỗi lượt33PASS/1SKIP/0FAIL, skip có4Application doubles thay thế, async line coverage>=80%/branch báo riêng. Build/nonDB và schema generation125/126 đã đạt;128 xác minh compatibility/hash,131Check tài liệu PASS. Snapshot trước acceptance132 tại workspace Navigator `reviews/UC-047-048-before-delivery-approval-20261108/manifest.json`. AC cuối còn mở: source commit/publication metadata cùng PR, CI/merge/issue state chưa hoàn tất. Chưa task DONE, deployment hoặc FE sync; không đồng nhất nghiệm thu kỹ thuật với delivery.

## 8. Approval và giới hạn thực thi

2026-11-08 — Navigator duyệt thiết kế sau kiểm delta Review3. Snapshot bất biến trước approval: workspace Navigator `reviews/UC-047-048-before-approval-20261108/manifest.json`, runner log001 tại worktree khảo sát EXIT0. Worktree triển khai: D:/HQSCare_CropSeason_Integration, branch feat/issue-37-crop-season-care-plan-api, base3290bf8110b78d13ba24d58939261e0d1b81d5f7 (origin/develop xác minh ngày2026-11-08). Plan DRAFT nguồn ở worktree issue36 là lịch sử khảo sát, không tiếp tục code tại đó.

Chỉnh lý nhỏ được khóa tại thân SPEC thay vì vòng sửa DRAFT mới: initialSeasonalStageId ở detail; standard metadata pagination; Common pagination codes/Status.InvalidValue; candidate traversal đủ trang. Pseudo-code/sample plan không được ghi đè các điều này.

2026-11-08 — v1.0.1: Navigator duyệt delta seam tường minh nhận diện children mới và kiểm owned-cross-orchard bằng handler doubles tại mục6/7; không đổi wire/error contract, không duyệt global1205/1222 mapping hoặc tuyên bố lock ordering chỉ bằng mark Modified. Snapshot trước thay đổi `reviews/UC-047-048-before-sql-delta-approval-20261108/` tại workspace Navigator; runner082/083 EXIT0. Đợt triển khai delta chỉ build/non-DB theo Duyệt mới mục10 plan, SQL cần cấp lại slot. Chưa acceptance/DONE.

2026-11-08 — v1.0.2: log095 xác minh SQL2601 tại stage-order index, batch submitted stage INSERT trước root UPDATE. Navigator duyệt classifier hẹp tại mục6, chỉ khi persisted token khác original và đủ ngữ cảnh Apply; không đổi contract/error assertion, không nhận phương án chấp nhận generic unique cho race hoặc two-flush. Snapshot `reviews/UC-047-048-before-verified-race-approval-20261108/`, runner098 EXIT0. Triển khai/build/test theo Duyệt mới mục10 plan; chưa runtime/acceptance/DONE.

2026-11-08 — v1.0.3: log105:89–94 xác minh cùng true race còn có SQL2601 tại UQ_SeasonalCarePlan_CropSeason. Navigator mở đúng index này vào classifier có điều kiện mục6; fallback plan unique và reapply fresh token giữ CarePlanAlreadyApplied. Không khẳng định SQL đảo thứ tự statement từ submitted batch. Snapshot trước Duyệt `reviews/UC-047-048-before-plan-race-approval-20261108/`, runner109 EXIT0; đây là chỉnh lý HOW để giữ nguyên error contract, không nới assertion/transaction. Kiểm chứng theo Duyệt mới mục10 plan, chưa acceptance/DONE.

Cho phép agent triển khai source/tests trong allowlist plan và catalog hẹp đã chốt, build/unit/architecture bằng runner và output cách ly. API FE không dừng/restart/đụng output runtime. SQL integration/runtime/schema generation chỉ sau xác minh slot/DB test cách ly, không chồng phiên; chưa có slot được cấp qua approval này. Agent phối hợp Navigator trước bước đó, không tự bật SQL/Redis/services. Không đọc secrets/settings.local nội dung, thêm package, commit/push/PR/merge hoặc tự DONE. Khi hoàn tất phạm vi chạy /check-constraints và dừng REVIEW; mọi lệnh dotnet/evidence theo runner, final -Check nếu được giao là tool cuối, kể cả đỏ.
