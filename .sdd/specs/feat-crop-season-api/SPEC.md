# SPEC — API mùa vụ: mở, áp kế hoạch và rà soát giai đoạn (UC-047/048/050)

## VietGAP #99 · Bổ sung 1B · VG-01

**Status:** APPROVED · Người dùng chốt D1–D3 trong Session 3, chốt phụ lục 1B và giao cập nhật ba SPEC backend. Nội dung dưới đây mở triển khai BE 1B, chưa xác nhận nghiệm thu.

- Tạo vụ, cập nhật thiết lập và áp kế hoạch kiểm Actor qua ICurrentUser, quyền vườn qua Zone, đúng giống và cây hoạt động, rồi xét grant, trạng thái và khoảng ngày Việt Nam tương đương truy vấn đọc. ID từ client không cấp quyền. Giữ thứ tự 404 cho tài nguyên riêng ngoài quyền và các ProblemDetails đã duyệt cho bản chưa phát hành, chưa tới hoặc đã hết hiệu lực và ngoài phạm vi áp.
- Giữ khóa giao dịch 1A giữa publish và tạo/sửa vụ hoặc áp kế hoạch. Kết quả phải phù hợp một thứ tự commit và không sinh kế hoạch trùng. Vụ đã áp giữ BaselineLifecycleId, stage và lịch sử, chi tiết đọc theo pin. Vụ chưa áp có chi phí giữ nguyên và trả lỗi khi pin không còn quyền áp mới. Cơ chế chuyển phiên bản có duyệt dành cho đợt 2, UC049 ngoài phạm vi.

## VietGAP #99 · Bổ sung ngày 21/12/2026 · VG-01

**Phạm vi được người dùng duyệt** — Thiết kế UC045–048 và hợp đồng 1A theo hồ sơ Navigator 20261221-r1, mục A–E. Người dùng chốt “chốt, thực hiện đi” trong phiên 21/12/2026, ghi nhận lúc 20:37 +07:00. Mô hình áp dụng là một HTX trên một database, mỗi chủ tối đa một vườn theo GBR-12. Không mở quyền xuyên HTX.

### UC047–048 · Chọn, sửa và áp

Thay nội dung mâu thuẫn tại §1–7 về ownership của baseline, so detail.MemberOrchardId, lựa chọn current và kiểm hiệu lực. Phạm vi này bao gồm PUT thay thiết lập hiện có. Giữ nguyên §9 UC050, validator giai đoạn, OneTime, coverage, khóa sửa và giao dịch lịch sử.

1. Chỉ OrchardOwner. Lấy actor từ ICurrentUser. Kiểm vườn đích thuộc actor, zone thuộc vườn. Với vụ có sẵn truy từ ID thật qua Zone.MemberOrchard. 401 thiếu JWT, 403 sai role, 404 tài nguyên riêng ngoài quyền trước stale token hay trạng thái. Không dùng ID người dùng làm ID vườn.
2. POST /api/crop-seasons, PUT /api/crop-seasons/{id} khi đổi setup và POST /api/crop-seasons/{id}/care-plan phải kiểm lại phạm vi, trạng thái, ngày VN và phiên bản theo [UC045–046](../feat-variety-lifecycle-api/SPEC.md). Kiểm cây hoạt động đúng giống trong khu, stage và initialSeasonalStageId thuộc đúng cây. Kiểm lại dưới khóa khi có ghi cạnh tranh. Không tự cấp quyền cho AllVarietyOrchards. Chỉ đổi tên theo rule cũ không bắt chọn lại.
3. Không tin StartDate, cờ UI hoặc ID gửi trực tiếp. Trước 17:00 UTC ngày 21/12/2026 không được dùng bản hiệu lực 22/12 VN. Từ đúng mốc này dùng được nếu đủ quyền, kể cả khi worker chưa chạy. Kết quả phải khớp list/current và detail cùng ngữ cảnh. Không ghi dở adoption, kế hoạch, nghĩa vụ hoặc audit khi lỗi.
4. Với đối tượng được xem, trả 409 CropSeason.ProtocolNotEffective khi chưa đến ngày hoặc không còn là bản được chọn mới, CropSeason.ProtocolNotPublished khi trạng thái không cho phép, CropSeason.ProtocolScopeExcluded khi bị loại. Giữ 400 CropSeason.NoActivePlantsInZone, 409 CropSeason.EditFieldsLocked và ProblemDetails. Apply lại với token cũ trả 409 Common.ConcurrencyConflict, token mới trả 409 CropSeason.CarePlanAlreadyApplied trước kiểm chọn mới.
5. Sau khi mở, đọc đúng baselineLifecycleId theo ngữ cảnh vườn, giữ phiên bản và lịch sử dù current đã đổi. Không áp sang ID khác. Chưa áp và V1 không còn hợp lệ thì chặn, giữ chi phí và hồ sơ để giải quyết chuyển tiếp đợt 2. Không dùng FirstAppliedCropSeasonId hoặc Adopted do chuyển đổi làm bằng chứng duy nhất của việc đã áp.

**Hiệu lực tài liệu** — Bổ sung này ưu tiên trong phạm vi nêu trên. Giữ nguyên các điều khoản khác và lịch sử duyệt bên dưới. Các dấu kiểm cũ không nghiệm thu thay đổi mới. 1B chỉ chốt hướng thiết kế, chưa cho phép migration hoặc triển khai. Các đợt sau chỉ nêu ranh giới nghiệp vụ.

---

> Version: 1.1.0 | Owner: Navigator | Ngày: 2026-11-22
> Status: UC-047/048 giữ nghiệm thu kỹ thuật 2026-11-08 và các gate delivery riêng; UC-050 §9 APPROVED DESIGN ONLY 2026-11-22, implementation/runtime/test execution UNVERIFIED, không DONE.
> Issue: [#37](https://github.com/hhh10234/hqscare-server/issues/37)
> Plan: `.sdd/plans/2026-11-08-crop-season-care-plan-api.md`, mục 10 Duyệt.

## 1. Phạm vi và nguồn

Mở đúng bốn operations owner: tạo CropSeason, apply SeasonalCarePlan ban đầu, detail và list phân trang. Đây là feature API độc lập tiếp nối phần deferred của `feat-crop-season/SPEC.md` v1.0.0; không thay approval Domain/Persistence, schema/index hay thuật toán đã nghiệm thu. Phạm vi issue37 là prerequisite A của issue36, không phải toàn phân hệ mùa vụ.

Nguồn: UC-047/048; GBR-04/44/45/47/50/78; SPEC nền mục 3; `.rules/result.md`, `.rules/api-contract.md`, ADR-001/001b,003/004/006,009/010/014,015–019/021/022. Plan giữ HOW và test strategy; SPEC này khóa WHAT/contract. Những chỉnh lý giới hạn tại mục 5/8 dưới đây ưu tiên hơn pseudo-code/example cũ trong plan, không cần mở thêm vòng DRAFT.

Baseline UC-047/048 không mở UC049/051/081, điều chỉnh/chuyển/đóng mùa, jobs/notification, scheduling sau nghiệm thu task, inventory CRUD, CareTask hoặc worker. Ngoại lệ additive ngày2026-11-22: §9 đặc tả UC-050 rà soát/chuyển giai đoạn trong mùa, không chuyển/đóng mùa; chỉ APPROVED DESIGN để hoàn thiện tài liệu test. §9 nêu dependency phối hợp task-writers, không cấp quyền sửa CareTask/source hoặc execution. Không migration/package/config/project/rules/ADR, không sửa Domain entities/invariants. Quyền triển khai lịch sử §8 chỉ thuộc baseline047/048, không áp sang050.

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

## 9. UC-050 — Rà soát giai đoạn mùa vụ (APPROVED DESIGN ONLY)

### 9.1. Nguồn, quyền và giới hạn

2026-11-22 — Navigator duyệt contract riêng UC-050 sau review R1–R3 và snapshot trước Duyệt `reviews/uc050-contract-before-approval-20261122/manifest.json` tại workspace Navigator, runner542 PASS/exit0. Masterplan `2026-11-17-fe03-fe04-focused-testing`, review `reviews/2026-11-22-remaining-api-contract-proposal-review.md`. Các quyết định tại §9 ưu tiên hơn alternatives/pseudo-code proposal BatchB. §5/7/8 và acceptance047/048 giữ nguyên; không dùng acceptance cũ cho050.

Nguồn Domain worktree UC049: `CropSeason.ReviewStageTransition` (`CropSeason.cs:1259–1399`), `CropSeasonStage`, `StageReview`, `ExpectedCare`; Domain SPEC feat-crop-season §3 UC050. Factory StageReview trim strings nhưng không enforce max constants: length validation ở API/Application là thiết kế bổ sung. Root OCC/lock protocol dưới đây là seam đề xuất, chưa có bằng chứng implementation. Chỉ tài liệu test trong lượt hiện hành, không source/NUnit/build/test/runtime/SQL/Git, không đổi Domain/schema/DB options hoặc ADR/rules.

> Đồng bộ ngày 13/12/2026 theo [quyết định #99, MC-01–04](../../plans/2026-12-06-vietgap-mandatory-care-task.md). Các quy định về phiếu bắt buộc, nghĩa vụ, quyền bố trí và danh sách ID dưới đây áp dụng cho §9. Giữ nguyên trạng thái phê duyệt thiết kế và nghiệm thu riêng của từng AC.

### 9.2. Route, actor và wire

`POST /api/crop-seasons/{id}/stages/{stageId}/reviews` SHALL chỉ JWT role OrchardOwner; actor từ ICurrentUser.Id. Ownership SHALL resolve `CropSeason.Zone.MemberOrchard.OwnerId`, không nhận actor từ request. Season missing/foreign trả404 CropSeason.NotFound trước token/state. Actual stageId là CropSeasonStage.Id thuộc season, không baseline SeasonalStage.Id. Không inline Guid route constraint; malformed route Guid SHALL binding400, không generic404 do constraint.

JSON camelCase, enum string, DateOnly `yyyy-MM-dd`, token Base64 giải mã đúng8byte. Mọi lỗi theo `.rules/api-contract.md`: Content-Type application/problem+json, `type=https://datatracker.ietf.org/doc/html/rfc9457`, root errorCode/traceId. Validation400 có `errors` và `validationErrors:[{field,code,message}]`; mã binding/field nằm ở child `code`, không child `errorCode`. Messages tiếng Anh. Result/business errors dùng root errorCode, không bọc thành Common.ValidationFailed.

### 9.3. Request và validation

| Field | Kiểu request | Rule / child code ở validation400 |
|---|---|---|
| id, stageId (route) | Guid | Guid.Empty → CropSeason.Id.Required / CropSeason.StageId.Required; malformed → Common.InvalidInputType |
| reviewDate | DateOnly? | missing/null → CropSeason.ReviewDate.Required; malformed → Common.InvalidInputType |
| fieldObservations | string? | Trim trước kiểm length; blank/missing/null → CropSeason.Observations.Required; >1000 → CropSeason.Observations.TooLong |
| decision | string? | Chỉ literal chính xác Keep hoặc Transition; missing/null/empty → CropSeason.Decision.Required; string khác kể cả whitespace/case khác/numeric-string → CropSeason.Decision.Invalid. JSON number/object/array → Common.InvalidInputType. Không nullable-enum converter thay oracle này, không default Transition=0 |
| reason | string? | Trim; Keep blank/missing/null → CropSeason.ReviewReason.Required; nếu có sau trim >500 ở cả hai decision → CropSeason.ReviewReason.TooLong |
| nextReviewDate | DateOnly? | Keep missing/null → CropSeason.NextReviewDate.Required; khi cả hai ngày có giá trị, <=reviewDate → CropSeason.NextReviewDate.Invalid. Transition bỏ qua và normalize null trước gọi Domain/persist/response |
| nextStageOneTimeDates | Dictionary<Guid,DateOnly>? | Malformed Guid key/DateOnly value/null value → Common.InvalidInputType; Keep bỏ qua nội dung sau binding, không membership/date validation. Transition theo §9.4 |
| rowVersion | string? | missing/null/blank → CropSeason.RowVersion.Required; invalid Base64 hoặc decoded length khác8 → CropSeason.RowVersion.InvalidFormat |

Malformed JSON → child Common.InvalidJsonFormat theo hợp đồng chung. Các field kiểu ngày dù thuộc nhánh ignored vẫn phải bind được nếu gửi; ignored không cho phép invalid JSON/type. Field-only checks gồm conditional Keep required/local date comparison SHALL chạy trước resource lookup, không DB query để làm validator. API SHALL không để required value types thiếu âm thầm thành Guid.Empty/default enum/DateOnly.MinValue. Ngày `0001-01-01` explicit là ngày parse được, không đồng nhất với missing; áp bounds tài nguyên.

### 9.4. Thứ tự lỗi và nghiệp vụ

1. Authentication401 → role403 Auth.Forbidden → binding/field-only400 root Common.ValidationFailed.
2. Season missing/foreign404 CropSeason.NotFound → stale token precheck409 Common.ConcurrencyConflict → stage không thuộc season404 CropSeason.StageNotFound → season not Active400 CropSeason.SeasonNotActive → stage not Active400 CropSeason.InvalidStageTransition. Stage lookup trước state là quyết định API, không sửa thứ tự Domain method.
3. Stage.StartDate null, reviewDate<stage.StartDate hoặc reviewDate>season.EndDate (nếu có) →400 CropSeason.InvalidDates.
4. Keep: nextReviewDate>season.EndDate (nếu có) →400 **root CropSeason.InvalidDates** theo Domain1303–1305; không dùng NextReviewDate.Invalid ở resource bound. Hợp lệ append đúng một StageReview, giữ stage Active và ExpectedReviewDate, không tạo ExpectedCare/CareTask. Gate task không chặn Keep.
5. Transition: theo đúng thứ tự **task gate → next stage → pinned baseline hierarchy → map membership → coverage → map dates** dưới đây; không validate ngày map lạ trước membership hoặc lấy latest baseline. Mỗi nhóm phải đạt mới sang nhóm sau.
6. Commit OCC conflict409 Common.ConcurrencyConflict; lỗi persistence/audit khác không tự map business409 hoặc retry, giữ pipeline hiện hành. Mọi thất bại không partial mutation.

Cổng kiểm tra công việc xét các CareTask của giai đoạn hiện tại ở mọi mức bắt buộc, trừ `PendingScheduling`. Trạng thái chờ bố trí được kiểm qua nghĩa vụ ExpectedCare. Với các phiếu đã bố trí, trạng thái kết thúc hợp lệ là `Verified` hoặc (`Cancelled` và CancellationReason không null/blank/whitespace). Scheduled/InProgress/Completed và Cancelled thiếu reason đều unfinished →400 CropSeason.UnfinishedTasksRemain. Khi không có phiếu thuộc diện kiểm, cổng công việc đạt. Vẫn phải kiểm nghĩa vụ ở bước Domain. Domain nhận bool `allTasksFinishedOrCancelled = !HasUnfinishedTasksForStageAsync(...)`; Application gọi query/repository abstraction, EF/predicate ở Infrastructure, không DbContext/EF LINQ trong handler. Domain Cancel bình thường enforce reason; ca abnormal Cancelled thiếu reason chỉ kiểm ở cấp doubles/in-memory phù hợp, không tự tạo SQL data trái invariants.

Next stage là NotStarted có StageOrder>current theo StageOrder tăng dần đầu tiên; không có →400 CropSeason.InvalidStageTransition. Không tự đóng mùa ở stage cuối. Baseline lấy theo BaselineLifecycleId đã pin, kiểm null → BaselineLifecycleRequired; Id không khớp → BaselineLifecycleMismatch; CurrentLifecycleStageId không thuộc baseline → LifecycleStageNotFound; nextStage.SeasonalStageId không thuộc lifecycle stage đó → SeasonalStageNotFound. Tất cả mã có prefix CropSeason., status400, là Result errors.

Transition map: tập hợp hợp lệ là IDs **OneTime** actions của next seasonal stage trong pinned baseline. Bất kỳ extra/wrong-stage/Recurring key →400 CropSeason.InvalidCareActionInOneTimeDates. Sau membership, thiếu bất kỳ OneTime key →400 CropSeason.OneTimeExpectedDateRequired. Không có OneTime: null/omitted/empty đều hợp lệ, bất kỳ key đều invalid. Sau coverage, mọi mapped date SHALL>=reviewDate và<=season.EndDate nếu có; vi phạm →400 CropSeason.InvalidDates. Reject extra là API bổ sung theo UC048, không claim Domain foreach hiện đã reject.

Hợp lệ: current.Close(reviewDate) →Closed/EndDate=reviewDate; next.Activate(reviewDate) →Active/StartDate=reviewDate; sinh đúng một ExpectedCare cho mỗi action của next stage, Recurring date=reviewDate, OneTime date=map[action.Id]. Giữ ExpectedReviewDate theo Domain, thêm đúng một StageReview, trim reason khi có và đặt nextReviewDate bằng null.

Sau các bước kiểm tra của Application, trước khi chuyển giai đoạn, Domain chặn với HTTP 409 `CropSeason.UnresolvedMandatoryObligations` nếu có ExpectedCare mức Mandatory của giai đoạn hiện tại với `DueWindowStart <= reviewDate` chưa Verified và chưa ExceptionApproved. Mốc chưa đến hạn hoặc có ngoại lệ được duyệt không chặn tại bước này. Phiếu chờ của giai đoạn đã đóng giữ nguyên lịch sử và có `canSchedule=false`.

Trong cùng giao dịch, mỗi ExpectedCare mới mức Mandatory sinh đúng một RoutineCare ở trạng thái `PendingScheduling` gắn đúng mốc và kỳ, gồm OneTime và kỳ đầu Recurring. Không sinh cho mức khác, Keep hoặc giai đoạn chưa kích hoạt. Khi chủ vườn bố trí, phiếu giữ nguyên ID và chuyển sang Scheduled. Thử lại với token cũ trả 409 và không tạo phiếu thứ hai. Chỉ lần xác minh thực sự mới được tính Verified.

### 9.5. Response200

| Field | Type / nullability / meaning |
|---|---|
| stageReviewId | Guid, review vừa append |
| cropSeasonId | Guid, season.Id |
| cropSeasonStageId | Guid, actual current stage vừa review |
| reviewDate | DateOnly string |
| fieldObservations | string đã trim |
| decision | Keep hoặc Transition |
| reason | nullable string đã trim, theo Domain |
| nextReviewDate | DateOnly?; Keep ngày hợp lệ, Transition null |
| currentStageStatus | Active khi Keep, Closed khi Transition |
| nextActivatedStage | null khi Keep; object dưới đây khi Transition |
| rowVersion | Base64 8byte, SQL-generated root token **của chính commit này** |

nextActivatedStage: `{stageId:Guid,stageName:string,stageOrder:int,status:"Active",startDate:DateOnly,expectedReviewDate:DateOnly,expectedCaresCount:int,pendingCareTaskIds:Guid[]}`. expectedCaresCount đếm mốc mới tạo của lần Transition, không đếm CareTask hoặc lịch tương lai. `pendingCareTaskIds` chứa ID các phiếu bắt buộc vừa sinh, có thể là mảng rỗng. Không có trường activatedTasksCount. Token lấy từ EF generated property/deferred accessor sau successful SaveChanges, không SELECT arbitrary latest token sau commit; request khác commit sau không được làm response request này mang token của họ.

### 9.6. Persistence/OCC, serialization và dependency task-writers

Application SHALL dùng abstraction; repository Infrastructure nạp season + Zone.MemberOrchard + pinned baseline tree + actual stages/children và gắn root OriginalValue từ token request. Sau ownership precheck stale bằng bytes. Seam **đề xuất** TrackStageReview SHALL mark root scalar SeasonName Modified để SQL UPDATE kiểm token/xoay rowversion, track đúng StageReview/ExpectedCare mới Added, đúng stage có thay đổi; không mark toàn graph hoặc stage Keep không đổi chỉ vì pseudo-code proposal. Chỉ children Added/Modified không tự xoay root token. Không giả định DML root chạy trước children. Root+review+stages+expected cares+phiếu bắt buộc mới+audit commit nguyên tử một UoW SaveChanges; handler không EF/SaveChanges/two-flush. Failure không xoay persisted token hoặc lưu partial. Deferred DTO accessor đọc season.RowVersion do SQL UPDATE của own commit, không latest reload.

**Phương án A được chọn, chưa implement/verify:** Transition và mọi task-writer có thể thêm/rebind task unfinished vào stage SHALL phối hợp cùng row CropSeasonStages bằng UPDLOCK,HOLDLOCK trong **cùng explicit transaction bắt đầu trước protected reads**, giữ tới commit/rollback. UnitOfWork SaveChanges transaction mặc định chỉ bao writes không đủ; cần seam abstraction quản lý transaction bao protected read + mutation. Không nested independent transaction, không tự SQL/runtime/DB options ở lượt tài liệu.

- Review: sau field checks và ownership, acquire lock actual stage trước gate; sau acquire SHALL resolve fresh stage/root/next state từ DB, không tái dùng tracked Active cũ hoặc snapshot trước wait. Nếu cần reload tracked entities, implementation phải cập nhật đúng current values nhưng giữ OriginalValue token request; không silently nhận token mới. Recheck stale/membership/state theo §9.4 trên state vừa resolve, rồi gate, Domain mutation và commit. Lock SQL phải parameterized; không EF/SQL ở Application.
- Task-writer hiện hữu cần phối hợp: `CreateRoutineCareTaskCommandHandler` (source33–59 kiểm season/actual stage Active). Acquire cùng stage trước check Active/insertion; sau wait đọc state tươi gồm season condition, không identity-map cũ. Nếu review thắng trước, writer thấy Closed và không INSERT, trả existing task-writer stage eligibility error (không tạo mã StageClosed giả định ở đây). Nếu task-writer thắng trước, review sau wait thấy task mới, trả400 CropSeason.UnfinishedTasksRemain.
- Lệnh bố trí cùng phối hợp khóa giai đoạn và đọc lại trạng thái sau khi lấy khóa. Khi giai đoạn đã đóng, thao tác bố trí phiếu cũ trả 409 `CareTask.InvalidStatusTransition`. Khi bố trí thành công trước, Transition xét phiếu Scheduled theo cổng công việc.
- `RequestCareTaskReworkCommandHandler` chuyển Completed→InProgress; cả hai unfinished, không đổi gate từ empty sang nonempty, không tự yêu cầu endpoint này tham gia protocol. Verified/valid-Cancelled→unfinished (nếu có writer), insert/rebind khác trong tương lai đều phải tham gia; không claim placeholder UpdateCareTask là handler live.
- UC066 corrective creation gắn stage là dependency tương lai, chưa có runtime guarantee. Rebind tương lai phải acquire từng stage liên quan theo một thứ tự StageId thống nhất ở mọi participant; **ORDER BY trong một SELECT không tự chứng minh thứ tự acquire/deadlock-free**. Không mở rebind endpoint, deadlock mapping1205/1222, retry hoặc migration. Phương ánB versioncolumn bị loại.
- Hai review cùng token: một success200, một stale/commit409; giữ error precedence bằng token recheck sau wait, không trả stage-state400 thay stale409. Các SQL stage unique/DML-order interactions và transaction seam thực tế cần chứng minh khi có quyền triển khai/runtime; không suy lock/root Modified đã chứng minh chúng. Nếu không giữ được contract trong UoW hiện hành, báo BLOCKED, không nới assertion/error hoặc mở flush thứ hai.

### 9.7. Audit

Keep và Transition SHALL thêm ChangeHistory cùng transaction: EntityType CropSeason, EntityId season.Id, Action Update, ActorId ICurrentUser.Id, ActorType User, Timestamp TimeProvider.GetUtcNow(). IP lấy provider/policy hiện hành ADR022, không đổi retention/schema/log secrets. Snapshot gồm stageReviewId,cropSeasonStageId,decision,reviewDate,nextReviewDate,previousStageStatus,newStageStatus,nextActivatedStageId (null Keep),expectedCaresGeneratedCount (0 Keep). Audit failure rollback root/children/history; không nhận chỉ inspect tracker thay persisted atomicity proof.

### 9.8. AC50 — chưa chạy, chỉ Navigator nghiệm thu

- [ ] AC50-01: JWT401/role403, ownership404 trước token/state, actual stage ID thuộc season; không lộ foreign resource.
- [ ] AC50-02: Active season/stage, review date bounds kể cả StartDate null, next NotStarted và pinned hierarchy/errors đúng §9.4; stage cuối không tự đóng mùa.
- [ ] AC50-03: Required/null/default, string decision/binding, trim/max1000/500, token8byte và route/map malformed; errors/validationErrors[].code/precedence đúng §9.2–9.4.
- [ ] AC50-04: Keep chỉ append một review, giữ Active/ExpectedReviewDate, nextReviewDate valid; không sinh expected care/task, không task-gate block Keep.
- [ ] AC50-05. Kiểm các phiếu đã bố trí theo §9.4 ở mọi mức. PendingScheduling được xét qua nghĩa vụ. Kiểm đủ nghĩa vụ đến hạn chưa giải quyết (409), đã Verified, đã duyệt ngoại lệ và chưa đến hạn.
- [ ] AC50-06. Transition đóng và mở đúng ngày, sinh đúng một ExpectedCare cho mỗi action theo ngày Recurring hoặc OneTime và đúng một phiếu PendingScheduling cho mỗi mốc Mandatory mới trong cùng giao dịch. Kiểm ID đã lưu, mảng rỗng khi không có phiếu, số mốc và kiểu trả về theo §9.5. Keep giữ nextActivatedStage bằng null và không sinh mốc hay phiếu.
- [ ] AC50-07: Map extra/wrong-stage/Recurring→InvalidCareActionInOneTimeDates trước coverage→OneTimeExpectedDateRequired trước dates→InvalidDates; no-OneTime null/empty/omitted đạt, Keep ignored sau binding.
- [ ] AC50-08: Root OCC stale/true same-token race một200/một409, own-commit response token; cả hai winner schedules của stage/task coordination; audit/DB fault atomicity và failure không partial/token mutation. Transaction seam/DML interactions/task-writer participation cần evidence thật trước nghiệm thu.

Status tất cả AC50: Not Run/UNVERIFIED; APPROVED DESIGN không thay runtime acceptance hoặc task DONE. Tài liệu test phải truy vết các AC/nhánh trên ở cấp phù hợp, không suy test execution từ contract hoặc suite lịch sử. Report trước NUnit/code; round tuần tự, chỉ Failed mới sửa/retest round kế tiếp, Passed thì dừng và round sau Not Required. Không ghi PASS chưa có case evidence.

