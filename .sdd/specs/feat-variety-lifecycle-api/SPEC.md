# SPEC — API quy trình chuẩn theo giống (UC-045/046)

## VietGAP #99 · D-01 · 23/12/2026

Người dùng duyệt công bố chế độ ghi HTX trong Shadow Plan tổng. GET `/api/variety-lifecycles/write-mode?varietyId={uuid}` chỉ dành cho CooperativeRepresentative, không cache. Trả `orchardScopesEnabled` theo cấu hình ghi và `legacyPublicationLocked` khi tắt mà giống đã có phạm vi chốt. Kiểm quyền và trạng thái lại khi ghi. ID giống rỗng trả 400, chưa xác thực 401, sai vai trò 403. Không trả dữ liệu vườn.

POST và PUT có thể gửi `expectedOrchardScopesEnabled`. Sai chế độ trả 409 ScopeConflict, không tự gửi lại hoặc thay lựa chọn. Client cũ bỏ trường này tiếp tục qua các guard hiện hành. Khi tắt, màn tạo ẩn trường 1B và bỏ preview. Khi bật, giữ kiểm token phát hành. Không dùng tín hiệu ghi để thay đổi cách đọc lịch sử.

## VietGAP #99 · Bổ sung 1B · VG-01

**Status:** APPROVED · Phạm vi thiết kế và triển khai BE 1B. Người dùng chốt D1–D3 trong Session 3, sau đó chốt phụ lục 1B và giao cập nhật ba SPEC backend. Phê duyệt này không phải kết quả nghiệm thu implementation hay quyền triển khai production. Nội dung 1B dưới đây ưu tiên ở những điểm thay đổi so với 1A.

- Giữ một HTX trên mỗi database và tối đa một vườn mỗi chủ theo GBR-12. Đại diện HTX tạo/sửa nháp, xem trước và phát hành. Owner đọc và tiếp nhận trong vườn thuộc quyền. Actor lấy từ ICurrentUser, target ngoài quyền trả 404 trước khi kiểm trạng thái hoặc token.
- Mỗi vườn, giống và ngày Việt Nam có tối đa một bản áp mới. EffectiveDate và EffectiveTo tính cả hai đầu, null ở EffectiveTo là chưa có hạn, ReviewOn chỉ để rà soát. Phạm vi cấp quyền thuộc phiên bản và vườn, độc lập với adoption. Khi V2 chỉ thay A từ D, đóng khoảng V1 của A trước D và giữ V1 của B trong khoảng còn quyền/hạn. Loại vườn phải có quyết định rõ và lý do. Vườn mới chờ rà soát, vườn ngừng không được áp mới. Không tự dùng bản cũ khi đã bị loại, đình chỉ hoặc hết hạn. Bản tương lai hiển thị nếu được giao nhưng không được áp trước ngày. Lịch chồng trong cùng vườn và giống phải được xử lý trước phát hành.
- Cây phiên bản đã phát hành bất biến. Tạo nháp sửa đổi bằng ID, version và cây riêng liên kết bản gốc. Cấp version dưới khóa giống, kiểm rowVersion khi sửa, lưu audit. Nháp không gửi thông báo, cấp grant, đổi kế hoạch hoặc sửa bản đã phát hành. Publish giữ kiểm vật tư, PHI và chứng cứ phê duyệt hiện có.
- Thêm `POST /api/variety-lifecycles/preview` cho HTX. Request là đề xuất phát hành đầy đủ, gồm target và rowVersion khi cập nhật. Response 200 có impactToken, quyết định giữ/đổi/loại/chuẩn bị theo vườn, bản trước/sau, vụ hoạt động liên quan và xung đột. Chỉ trả số liệu tổng hợp về vụ khi cần, không trả chi phí hoặc tồn kho hộ. Khi publish 1B, tính lại input và ảnh hưởng trong giao dịch khóa theo giống. Preview cũ hoặc thiếu token trả 409 `VarietyLifecycle.ImpactChanged`, chồng phạm vi không giải quyết được trả 409 `VarietyLifecycle.ScopeConflict`, rowVersion cũ trả 409 `Common.ConcurrencyConflict`. Lỗi validation dùng 400 theo field. Phạm vi, audit và thông báo ghi nguyên tử.
- Giữ POST 201 và PUT 200. Bổ sung effectiveTo, reviewOn, excludedOrchardIds và impactToken theo thao tác. Các operation đọc hiện có bổ sung hạn, nguồn bản nháp và thông tin theo ngữ cảnh. HTX xem phạm vi từng vườn, owner chỉ thấy dữ liệu trong quyền. Current không có bản trả 404, danh sách hợp lệ rỗng trả 200. Khi thiếu orchardId và có nhiều kết quả hiện hành theo vườn, HTX nhận xung đột để chọn vườn. Giữ tương thích khi đưa BE lên trước FE, chỉ bắt buộc token khi bật publish 1B. Ghi breaking change và sinh OpenAPI để FE đồng bộ trước cutover.
- Giữ `POST /{id}/acknowledge-adoption?memberOrchardId`, kiểm ownership, vườn đang hoạt động, grant và hiệu lực. Lặp xác nhận giữ mốc và actor. Phân biệt Explicit, ViaApply và UnknownLegacy. Chỉ thông báo cấp mới một lần theo phiên bản/vườn. Dữ liệu cũ chưa đủ chứng cứ được giữ để đối soát, không cấp quyền từ adoption hoặc pin.

## VietGAP #99 · Bổ sung ngày 21/12/2026 · VG-01

**Phạm vi được người dùng duyệt** — Thiết kế UC045–048 và hợp đồng 1A theo hồ sơ Navigator 20261221-r1, mục A–E. Người dùng chốt “chốt, thực hiện đi” trong phiên 21/12/2026, ghi nhận lúc 20:37 +07:00. Mô hình áp dụng là một HTX trên một database, mỗi chủ tối đa một vườn theo GBR-12. Không mở quyền xuyên HTX.

### UC045–046 · Quyền ban hành

Phần này thay các điều khoản xung đột tại §1–7, gồm quyền owner ghi, HTX nhận 403, quyền dựa vào một MemberOrchardId trên lifecycle, vật tư kho hộ, danh sách trường cũ và current theo cờ vật lý.

| Thao tác | Đại diện HTX | Chủ vườn |
|---|---|---|
| POST tạo, PUT sửa/ban hành, DELETE nháp đủ điều kiện | Được phép trong HTX | 403 |
| Đọc danh sách, current, chi tiết, versions | Trong HTX, gồm nháp theo bộ lọc | Chỉ phạm vi được giao hoặc lịch sử riêng đã ghim, không thấy nháp |
| POST acknowledge-adoption | 403 | Đúng vườn do mình sở hữu, đang hoạt động và có quyền nhận |
| Mở, sửa vụ, áp kế hoạch | 403 | Theo SPEC UC047–048 |

Actor lấy từ ICurrentUser. JWT thiếu hoặc không hợp lệ trả 401, worker và vai trò không được phép trả 403. Tài nguyên riêng ngoài quyền trả 404 trước kiểm token hoặc trạng thái. Kiểm quyền theo từng target kể cả khi client gửi orchardId hoặc memberOrchardId. Không trả danh sách vườn khác cho chủ vườn. Không tạo quyền từ thao tác xác nhận.

Bản phát hành có ID riêng, phiên bản duy nhất theo giống trong HTX. Giữ nguyên cây lịch sử, lý do, người duyệt, chức danh, chứng cứ, chuẩn, tham chiếu kỹ thuật và thời điểm. Dùng defaultInputProductId từ danh mục chuẩn theo #99. Phát hành mới dùng chuẩn 2026, giữ căn cứ cũ khi đọc. Bảo toàn rowVersion, kiểm đồng thời tại DB, audit và rollback nguyên tử.

### Hợp đồng 1A và tiêu chí kiểm tra

- Giữ /api/variety-lifecycles và các route #99. GET danh sách và GET /{id}/versions nhận thêm orchardId UUID tùy chọn như GET /current?varietyId và GET /{id}. Khi thiếu, chỉ suy ra vườn owner nếu duy nhất. HTX không nêu vườn chỉ nhận current khi có kết quả duy nhất. Không cho client đặt ngày quyết định.
- Summary và detail thêm canSelectForNewSeason kiểu boolean do BE tính, false cho lịch sử, bản tương lai hoặc thiếu ngữ cảnh áp. isCurrent phản ánh ngữ cảnh. Danh sách owner lọc bản hiện hành trước đếm và phân trang. Detail và versions lọc từng bản, bao gồm lịch sử ghim được phép đọc. Không có current trả 404 VarietyLifecycle.NotFound, danh sách hợp lệ không có dòng trả 200 rỗng.
- Xét Published, phạm vi và EffectiveDate theo ngày VN. Không dùng IsCurrent lưu sẵn hoặc Version lớn nhất làm bằng chứng. 1A chỉ xử lý thay thế cùng phạm vi có căn cứ. Khi không phân giải được lịch hoặc thay một phần chưa biểu diễn an toàn, chặn phát hành với 409 VarietyLifecycle.ScopeConflict. Không làm mất V1 của B. Đọc lặp và worker trễ không được thay đổi lựa chọn hay nhân đôi thông báo.
- Giữ OpenAPI do BE sinh làm hợp đồng wire. Thay đổi trên chỉ có thể dùng ở FE sau công bố OpenAPI và changelog mới. Nháp sửa đổi độc lập, khoảng hiệu lực theo vườn và preview tác động thuộc thiết kế 1B, chưa triển khai trong 1A.

**Hiệu lực tài liệu** — Bổ sung này ưu tiên trong phạm vi nêu trên. Giữ nguyên các điều khoản khác và lịch sử duyệt bên dưới. Các dấu kiểm cũ không nghiệm thu thay đổi mới. 1B chỉ chốt hướng thiết kế, chưa cho phép migration hoặc triển khai. Các đợt sau chỉ nêu ranh giới nghiệp vụ.

---

> Version: 1.0.1 | Owner: Navigator | Ngày: 2026-11-07
> Status: APPROVED — phê duyệt thiết kế cấp API; chưa nghiệm thu triển khai.
> Issue: [#34](https://github.com/hhh10234/hqscare-server/issues/34)
> Plan: `.sdd/plans/2026-11-07-variety-lifecycle-api.md`, mục 18 Duyệt.

## 1. Phạm vi và nguồn

Feature độc lập tiếp nối phần API đã deferred tại `feat-crop-season/SPEC.md` mục 8. Không đổi approval Domain/Persistence ngày 2026-10-23, aggregate boundary, schema/index hoặc thuật toán mùa vụ đã chốt trong SPEC nền. Approval tại đây chỉ mở UC-045/046 và bốn read endpoints phục vụ editor; không mở API CropSeason, UC-047–051/081, scheduling/jobs, CareTask hoặc quản trị shared catalog.

Nguồn nghiệp vụ: `D:/BMAD/_bmad-output/planning-artifacts/prds/prd-HQSCare-2026-09-28/uc-specifications.md:567–590`; GBR-01/04/13/41/42/43/45/76/83. Kế thừa `.rules/api-contract.md`, `.rules/auth.md`, ADR-001/001b, 003/004/006, 009/010/014, 015–019/021.

Mục tiêu: Chủ vườn tạo quy trình chuẩn tái sử dụng theo giống tại vườn; cập nhật bằng phiên bản mới có ngày hiệu lực, giữ lịch sử và tham chiếu mùa vụ đã lập. Không tự áp phiên bản mới vào mùa vụ hoặc kế hoạch hiện hữu.

## 2. Actor và cô lập vườn

- Cả sáu endpoints chỉ cho `OrchardOwner` đã xác thực. Anonymous/invalid JWT nhận 401; HTX, worker và role khác nhận 403 theo pipeline hiện hành.
- Actor SHALL lấy từ `ICurrentUser.Id`; orchard SHALL resolve bằng `MemberOrchard.OwnerId == currentUser.Id`. Không dùng UserId như OrchardId, không nhận actor/MemberOrchardId trong request ghi.
- Lifecycle không tồn tại/ngoài vườn SHALL cùng trả 404 `VarietyLifecycle.NotFound`; inventory không tồn tại/ngoài vườn SHALL áp cùng 404 masking theo catalog inventory hiện hành. Không tiết lộ chủ sở hữu khác.
- Variety là shared catalog reference, không phải tài nguyên riêng của owner; SHALL kiểm tồn tại, không tạo lại danh mục trong feature này.
- Quyền HTX monitoring tổng thể trong SPEC nền giữ nguyên; không cấp qua các endpoints owner của issue #34.

## 3. Yêu cầu chức năng

### 3.1. Tạo mới — UC-045

WHEN owner gửi một cây hợp lệ, hệ thống SHALL tạo `VarietyLifecycle` tại orchard sở hữu, `Version=1`, `IsCurrent=true`, ngày hiệu lực theo request; ghi cả stages, seasonal stages và care actions trong cùng UoW với ChangeHistory. Nếu đã có current cho cùng orchard+variety, trả 409 `VarietyLifecycle.ActiveLifecycleAlreadyExists`, không ghi một phần.

### 3.2. Phiên bản mới — UC-046

- SHALL resolve đúng lifecycle `{id}` trên route và kiểm ownership trước khi đọc trạng thái/token; không thay mục tiêu bằng current khác theo variety.
- Historical target SHALL bị từ chối 409 `VarietyLifecycle.CannotUpdateHistoricalVersion`, kể cả dùng token mới vừa GET từ historical version.
- Request token SHALL là base64 đúng 8 byte, được kiểm stale và gắn EF OriginalValue qua abstraction repository; so sánh trong memory không thay SQL concurrency check.
- New effectiveDate SHALL >= effectiveDate của target current; ngày nhỏ hơn trả 400 `VarietyLifecycle.EffectiveDatePrecedesCurrent`.
- Thành công SHALL tạo ID mới, Version=previous.Version+1, IsCurrent=true và cây mới theo toàn bộ request; old IsCurrent=false. Chỉ cờ current/metadata nền được cập nhật trên old root; nội dung cây lịch sử và toàn bộ tham chiếu CropSeason/SeasonalCarePlan cũ giữ nguyên.
- Stale/race SHALL trả 409 `Common.ConcurrencyConflict`. Thất bại SHALL rollback old/new/children/audit nguyên tử; không có hai current và không bỏ trống current do ghi dở.

## 4. HTTP và wire contract

| Method/route | Thành công | Payload/quy tắc |
|---|---|---|
| POST `/api/variety-lifecycles` | 201 + Location `/api/variety-lifecycles/{newId}` | Create response |
| PUT `/api/variety-lifecycles/{id}` | 200 | Detail của **phiên bản mới** |
| GET `/api/variety-lifecycles/{id}` | 200 | Detail của version cụ thể, gồm historical |
| GET `/api/variety-lifecycles/current?varietyId=...` | 200 | Detail của current trong orchard owner; không có trả 404 |
| GET `/api/variety-lifecycles` | 200 | Current-only, optional varietyId, pageNumber/pageSize; chuẩn PaginatedList |
| GET `/api/variety-lifecycles/{id}/versions` | 200 | Resolve owned route ID → cùng orchard+variety, tất cả versions DESC |

Request POST: `varietyId`, `effectiveDate`, `stages`.
Request PUT: `effectiveDate`, `rowVersion`, optional `reason`, `stages`; không cho đổi variety của chuỗi bằng PUT.

Cây request (không nhận IDs của child để sửa lịch sử):
- stage: `stageOrder`, `stageName`, nullable `technicalGuidance`, `seasonalStages`.
- seasonal stage: `stageOrder`, `stageName`, `careActions`.
- care action: `careType`, `recurrence` (`Recurring`/`OneTime`), nullable `cycleIntervalDays`, `milestone`, `instructions`, `defaultInventoryItemId`, `defaultQuantity`.

Create response: `id`, `varietyId`, `version`, `effectiveDate`, `isCurrent`, `rowVersion`.
Detail: `id`, `memberOrchardId`, `varietyId`, `varietyName`, `fruitTypeName`, `version`, `effectiveDate`, `isCurrent`, `rowVersion`, `stages`. Cây detail bổ sung `id` ở từng child, giữ các trường request; care action bổ sung đúng `defaultItemName`, `unitCode`, `unitName` (nullable khi không có reference). Không dùng field thay thế `inventoryItemName`.
Summary: `id`, `varietyId`, `varietyName`, `fruitTypeName`, `currentVersion`, `effectiveDate`, `stageCount`, `rowVersion`.
Version item: `id`, `version`, `effectiveDate`, `isCurrent`, `createdAt` (UTC).

Danh sách SHALL sort `Variety.Name ASC, Id ASC`; stages SHALL theo stageOrder trong parent. Pagination dùng giới hạn/default và validation chung hiện hành, không tạo wrapper riêng:

```json
{
  "items": [],
  "metadata": {
    "pageNumber": 1,
    "pageSize": 20,
    "totalCount": 0,
    "totalPages": 0,
    "hasPreviousPage": false,
    "hasNextPage": false
  }
}
```

DateOnly trên wire là `yyyy-MM-dd`; timestamps UTC. POST/PUT SHALL trả SQL-generated rowVersion sau UoW commit thành công, base64 giải mã đúng 8 byte; không token rỗng, giả hoặc trước save. Deferred provider là HOW được duyệt theo pattern hiện hành; handler không tự SaveChanges/query EF.

## 5. Validation và lỗi

Các input required value types SHALL dùng nullable request + NotNull theo contract hệ thống để phân biệt missing. Mọi validation failure trả 400 RFC9457 ProblemDetails cùng `validationErrors`; lỗi domain/application đúng layer, metadata OpenAPI tương ứng. Không NullReference→500 cho nested input thiếu/null.

| Input | Ràng buộc |
|---|---|
| varietyId | Required, khác Guid.Empty, reference tồn tại |
| effectiveDate | Required |
| rowVersion (PUT) | Required; base64 đúng 8 byte; malformed khác stale |
| reason (PUT) | Optional, trim, <=500; null/blank lưu null, không giả reason người dùng |
| stages | Non-null, >=1 phần tử; từng phần tử non-null |
| stageOrder (hai cấp) | >0, unique trong parent; cho phép cách quãng, không ép liên tục |
| stageName (hai cấp) | Nonblank, <=100 |
| seasonalStages | Non-null, có thể rỗng tại một stage; ít nhất một stage có seasonal stage; phần tử non-null |
| careActions | Non-null, có thể rỗng; phần tử non-null |
| careType | Nonblank, <=100 |
| recurrence | Chỉ Recurring/OneTime |
| Recurring | cycleIntervalDays>0, milestone=null |
| OneTime | milestone nonblank <=150, cycleIntervalDays=null |
| defaultInventoryItemId | Nếu có khác Guid.Empty, tồn tại trong cùng orchard |
| defaultQuantity | Nếu có >0, <=99,999,999,999,999.9999, tối đa 4 chữ số thập phân |

Vượt độ dài/precision SHALL từ chối, không truncate/clamp/làm tròn để lưu. Không tự thêm max length cho technicalGuidance/instructions đang không bounded trong schema.

Validation codes SHALL có 3 đoạn `VarietyLifecycle.<Field>.<Rule>` với Field/Rule thống nhất:
- VarietyId.Required; EffectiveDate.Required; RowVersion.Required/Invalid; Reason.TooLong.
- Stages.Required/ElementRequired; StageOrder.Invalid/Duplicate; StageName.Required/TooLong.
- SeasonalStages.NotNull/Required/ElementRequired; SeasonalStageOrder.Invalid/Duplicate; SeasonalStageName.Required/TooLong.
- CareActions.NotNull/ElementRequired; CareType.Required/TooLong; Recurrence.Invalid; RecurringRule.Invalid; OneTimeRule.Invalid.
- DefaultQuantity.Invalid/ScalePrecision; DefaultInventoryItemId.Invalid.

Domain codes hai đoạn: `VarietyLifecycle.NotFound` (404), `CannotUpdateHistoricalVersion` (409), `ActiveLifecycleAlreadyExists` (409), `EffectiveDatePrecedesCurrent` (400), `Common.ConcurrencyConflict` (409); giữ catalog invariant hiện có. HTTP mapping SHALL không biến conflict thành 500 hoặc malformed token thành conflict.

## 6. Audit, persistence và ranh giới kỹ thuật

- ChangeHistory cùng UoW: EntityType VarietyLifecycle, EntityId version mới, Action `Create` khi tạo đầu tiên và `Update` khi tạo phiên bản kế tiếp (đúng tập giá trị CHECK `CK_ChangeHistories_Action` hiện hành); old/new version+effectiveDate, actor từ JWT, TimeProvider UTC, reason theo mục 5, client IP chỉ qua provider/policy hiện hành; không thay policy retention trong issue này.
- Giữ unique orchard+variety+version và filtered unique current hiện hữu; không migration/nới index hay retry request để làm xanh.
- Duyệt nhánh **single SaveChanges tại UoW hiện có**. Integration SQL phải chứng minh sequential v1→v2→v3, create/update race và rollback thực tế; transaction đơn thuần không chứng minh thứ tự UPDATE old trước INSERT new.
- Narrow UoW unique mapping được phép: current-index + added Version1→ActiveLifecycleAlreadyExists; current-index + Version>1 hoặc version-index→ConcurrencyConflict. Không đổi save semantics của command khác.
- Nếu single-save ordering không hoạt động, agent SHALL giữ log đỏ và dừng BLOCKED/REVIEW để Navigator duyệt persistence hẹp. `SaveVersionTransitionAsync`/two-flush trong plan chỉ là đề xuất **chưa được duyệt**; không triển khai shared UoW flush, explicit transaction fallback hoặc retry tự động.
- Không package/config/project/rules/ADR mới; API không giữ connection strings/secrets trong plan/log. Build output cách ly, không chạm runtime FE. SQL/Redis integration chỉ chạy với slot đã xác minh riêng, DB test cách ly và không chồng lượt; không tự bật dịch vụ.

## 7. Acceptance Criteria — Navigator nghiệm thu sau triển khai

- [x] Sáu routes/roles, ownership404, DTO và pagination đúng mục 2/4; OpenAPI sinh từ source và API-CHANGELOG khớp.
- [x] POST hợp lệ trả201/Location/committed token; duplicate và concurrent create chỉ một thành công, còn lại đúng409; audit atomic.
- [x] PUT giữ cây/tham chiếu lịch sử, tạo version mới; historical ID+fresh historical token bị409, stale/malformed/missing tokens phân biệt đúng; date invalid400.
- [x] Response POST/PUT token bằng token persist và dùng được cho next write; sequential v1→v2→v3 thành công trên SQL Server thật.
- [x] Concurrent update một thành công/một409; rollback fault không thay old/new/children/audit; không orphan hoặc mất current.
- [x] Nested nulls/elements, giới hạn chuỗi, enum, recurrence, order duplicate, decimal overflow/scale và cross-orchard inventory bị từ chối đúng; không500 do input malformed.
- [x] Unit/application/integration/architecture tests đạt, coverage nghiệp vụ mới >=80% line+branch, build0warning; giữ bằng chứng thật và red logs.
- [ ] Navigator review độc lập và acceptance; source commit/hash + contract publication cùng PR; CI/merge/issue state xác minh riêng. Check tài liệu không thay runtime/DONE.

## 8. Lịch sử và Duyệt

2026-11-07 — Navigator chốt API-level SPEC v1.0.0 sau delta plan Session19:32, dựa trên review local `UC-045-046-draft-review-20261107.md` và `UC-045-046-draft-delta-review-20261107.md`. Snapshot trước Duyệt: workspace Navigator `reviews/UC-045-046-before-approval-20261107/manifest.json`; runner evidence `001-navigator-before-approval-snapshot.txt` EXIT0. Không đánh dấu AC thực thi từ phê duyệt thiết kế. SPEC nền giữ nguyên scope/historical approval; feature API độc lập này là nguồn normative mới cho issue34.

2026-11-07 — Navigator đính chính v1.0.1 tại thân mục6: audit version transition dùng `Update`, không `VersionUpdate`, theo `ChangeHistoryConfiguration.cs:14` và actual SqlException547 trong run009b. Sai sót chọn action trong approval/SPEC v1.0.0 thuộc Navigator, không quy riêng cho agent đã theo thiết kế. Không mở migration/nới CHECK, không đổi scope/AC hoặc save strategy. Snapshot trước đính chính: `reviews/UC-045-046-before-audit-correction-20261107/manifest.json`, runner010 EXIT0. Chưa chứng nhận ordering/runtime hoặc DONE từ chẩn đoán này.
