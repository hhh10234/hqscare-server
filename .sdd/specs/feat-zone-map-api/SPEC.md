# SPEC — Zone map reads and server-generated codes

> Version: 1.0.0 | Owner: hhh10234 | Ngày: 2026-11-05
> Status: **APPROVED — Phase C đúng issue27 và approval có giới hạn của Navigator**
> Issue: hhh10234/hqscare-server#27
> Task: T-20261105-zone-map-api-evolution
> Writer/approver: Backend Navigator theo quyền người dùng; agent triển khai không tự sửa SPEC hoặc tick nghiệm thu.

## 1. Bối cảnh và phạm vi

Map Workspace cần đọc toàn bộ Zone của một orchard được phép truy cập mà không hiểu nhầm trang đầu là tập đầy đủ; form tạo Zone mới không buộc người dùng đặt mã nội bộ. Baseline source là merge UC036 `6c5ade1d9d04fa8883dad2b7e8d2d4d1e5b8d2c2` trên worktree Zone riêng. Đây SPEC mới cho issue27, không phục hồi hoặc gán lại trạng thái APPROVED cho SPEC UC034 lịch sử đang thiếu, không thay §10–13 của spatial SPEC hoặc dirty SPEC tại main.

Nguồn quyết định: issue27; Navigator reviews `zone-map-api-plan-review-r1-20261105.md`, `zone-map-phase-m-approval-20261105.md`, `zone-map-phase-m-review-20261105.md` trong workspace Navigator; plan cùng task tại worktree. Phase M được chấp nhận **khảo sát có giới hạn**, không chứng minh production endpoint, SLA hay capacity browser.

## 2. Actor và quyền

- Hệ thống SHALL giữ authentication và role `OrchardOwner` hiện hành của `OrchardsController`.
- Hệ thống SHALL lấy actor/owner hiện hành từ JWT qua `ICurrentUser`, không nhận actor từ body/query.
- Khi orchard không tồn tại hoặc không thuộc actor, hệ thống SHALL trả cùng `404 MemberOrchard.NotFound`, không lộ count/geometry hay khác biệt owner.
- Không có authentication trả401; authenticated không đủ role trả403 theo pipeline hiện hành. Không mở quyền Admin/staff/member hoặc bypass filter mới.

## 3. GET toàn bộ Zone — hợp đồng bắt buộc

### 3.1. Route và shape

- Hệ thống SHALL thêm `GET /api/orchards/{orchardId:guid}/zones/all`, operationId `Orchards_GetAllZones`.
- Thành công SHALL trả200 `application/json`, `ZoneMapListDto` có duy nhất wrapper `items: ZoneDto[]` ở mức contract mới. Không metadata phân trang, continuation token, aggregate Row/Plant hoặc cờ completeness giả.
- Mỗi item SHALL có `id`, `orchardId`, `zoneName`, `zonePolygon`, `rowVersion` như `ZoneDto` hiện hành. Polygon SHALL giữ outer ring, mọi interior ring, điểm đóng vòng, double gốc và thứ tự coordinate `[longitude, latitude]`; không simplify/round để lọt budget.
- RowVersion SHALL là base64 riêng của từng Zone từ cùng lần raw copy, không dùng orchard/aggregate version thay thế.
- Items SHALL được order `ZoneName`, rồi `Id` tại SQL theo collation/order hiện hành. Không hứa .NET Ordinal hoặc natural numeric sequence.
- GETpaged `/zones` và defaults pageNumber1/pageSize10, GET detail và aggregate `/api/orchardmap` SHALL giữ route/defaults, quyền và hình học; bỏ mã ở mọi shape.

### 3.2. Empty, giới hạn và lỗi

- Owned orchard không có Zone SHALL trả200 `{"items":[]}`, kể cả chưa có Boundary. Không bắt Boundary cho read.
- Hệ thống SHALL áp dụng ba cap độc lập, inclusive:

| Budget | Tối đa được nhận | Cách đếm |
| --- | ---: | --- |
| Zone count | 250 | SQL `COUNT_BIG`/`LongCount` của Zone thuộc orchard |
| Total polygon coordinate pairs | 20000 | Tổng `STNumPoints()` gồm outer/interior rings và closure, cast bigint trước SUM |
| JSON UTF-8 bytes | 1572864 | Toàn bộ representation của wrapper+items+properties+IDs+strings+base64+coordinates, theo options JSON MVC hiệu dụng |

- Khi **bất kỳ** giá trị lớn hơn cap, hệ thống SHALL trả409 `Zone.MapReadLimitExceeded` với ProblemDetails hiện hành và extension `errorCode`; không trả422, 200partial, truncate, fallback sang trang đầu hoặc tiếp tục query hydrate khi scalar cap đã vượt.
- Các cap không phải create-storage quota: orchard có dữ liệu lớn hơn vẫn tồn tại và các endpoint cũ không bị áp cap mới. Count/points hợp lệ không bảo đảm bytes hợp lệ. Không config override hoặc ngưỡng do client chọn trong task này.
- Khi orchardId là Guid.Empty đã qua route, query validator SHALL dùng `Zone.OrchardId.Required`/400 theo catalog hiện hành. Chuỗi không match `{guid}` giữ404 route constraint thực của framework, không gán thành lỗi400 tự tạo.
- Endpoint SHALL khai OpenAPI200/400/401/403/404/409 đúng typed DTO/ProblemDetails. Không hứa errorCode nghiệp vụ cho route-level404 framework.

### 3.3. Read consistency và ranh giới layer

- Ownership → grouped LongCount/SUM bigint scalar check → raw projection SHALL nằm cùng short SQL Serializable transaction. Read consistency là locking/range-lock protocol, không snapshot-at-start/nonblocking guarantee.
- Khi scalar guard vượt cap, hệ thống SHALL dừng trước hydrate Polygon. Aggregate vẫn có chi phí đọc SQL, không constant-cost theorem.
- Khi scalar guard qua, hệ thống SHALL copy chỉ fields cần cho ZoneDto, không Include Rows/Plants hoặc children; commit/dispose transaction trước mapping, JSON byte counting và HTTP serialization.
- Empty grouped aggregate SHALL được diễn giải count0/points0, không null crash hoặc int narrowing. Tổng points SHALL cộng kiểu long/bigint trước SUM, không tràn int rồi mới cast.
- Application SHALL dùng abstraction hẹp typed cho envelope ZoneMapListDto để kiểm UTF-8 budget; API adapter SHALL resolve/clone MVC JsonOptions hiệu dụng. Infrastructure SHALL không phụ thuộc MVC/API hoặc tự dựng Web defaults khác cấu hình thật.
- Byte guard SHALL đếm vào discard/count-only stream long, checked và cancellable, không allocate full JSON byte array trước check và không ghi Response.Body khi preflight. Khi MVC Encoder null, adapter SHALL sử dụng encoder hiệu dụng của formatter, không mutate options toàn cục.
- Vượt cap ở byte guard SHALL trở thành Result conflict nói trên, không ngoại lệ limit thoát ra thành500. Các lỗi không phải vượt cap không được blanket-catch rồi đổi thành409.
- Guard SHALL hoàn tất trước bắt đầu response thành công; không cắt stream HTTP đang gửi. Byte cap định nghĩa **JSON representation UTF-8**, không compressed bytes, framing/TLS hoặc đảm bảo mọi wire encoding được negotiation có cùng độ dài. Không đổi negotiation/media-type behavior cũ vì task này.

## 4. POST tạo Zone — tên và mã cấp nội bộ

- Giữ route, operationId, 201/Location, `zoneName`, `zonePolygon` và ID cha. Không có `zoneCode` trong request, response hay OpenAPI.

- Trường JSON dư không bind và không được dùng khi kiểm tên hoặc ghi audit.

- **Baseline trước Drop:** allocator `ZN-` + 32 hex, tối đa năm candidate và index mã theo vườn chỉ áp dụng cho runtime còn ghi `ZoneCode`. AC4/5 của issue27 là kết quả lịch sử.
- **Sau Drop:** không có `Zones.ZoneCode` hoặc `IX_Zones_MemberOrchardId_ZoneCode`; tạo/đổi tên không sinh, dò hoặc ghi mã. Giữ transaction/applock của `ISpatialCommand` cùng vườn.
- Giữ `Zone.ZoneCodeAllocationFailed` trong metadata công khai B6; sau Drop không còn nhánh runtime hết candidate.
- SQL giữ unique `(MemberOrchardId, NormalizedNameKey)` và phân loại đúng index/entry V1; lỗi index khác không được báo nhầm là trùng tên.
- Đường tạo bằng tên SHALL giữ ownership404, Boundary-required409, polygon validity/SRID4326/containment/nonoverlap, current-user audit, rowversion/deferred response lifecycle. Baseline issue27 từng cho phép trùng tên. Ở schema đích Issue #48, tạo hoặc đổi tên (mọi writer tương thích schema tương ứng) SHALL duy nhất theo khóa tên chuẩn hóa trong cùng `MemberOrchardId` (§3.1 Master Data); khác vườn được phép. Xung đột trả 409 `Zone.NameAlreadyExists`, không lưu thay đổi hoặc audit của bên thua.
- Kiểm `zoneCode` vắng trong cả properties/required và raw JSON của GET/POST/PUT.

## 5. Lỗi, dữ liệu và bảo vệ baseline

- Thêm đúng hai error codes409: `Zone.MapReadLimitExceeded`, `Zone.ZoneCodeAllocationFailed`, metadata/catalog đúng layer hiện hành và English descriptions. Trùng tên dùng `Zone.NameAlreadyExists`, phân biệt với lỗi allocator.
- ProblemDetails SHALL dùng pipeline chung, không tạo envelope lỗi riêng hoặc thay auth/validation codes cũ. Không thêm count/geometry/PII vào limit409.
- Issue27/B6 giữ cột/index mã ở baseline; bước Drop Issue #48 loại riêng cột/index mã nêu ở §4, không đổi `ZoneName`, `NormalizedNameKey`, rowVersion, FK/SRID hay lịch sử audit. Không chạy migration trên DB đang phục vụ từ quyền duyệt SPEC.
- Update/Delete Zone SHALL giữ concurrency, rows containment, cannot-delete-with-rows/history và các lỗi hiện hành. GET không tạo audit record.

## 6. Phi chức năng và đo đạc

Caps là policy phòng vệ hữu hạn ban đầu, dựa synthetic E3 đã đo:250 zones/20000points; MVC byte lengths552061 Normal/930221 persisted stress/1145511 serializer-only stress. Dữ liệu đo và execution nằm evidence04/05, review Navigator nêu limits.

Không suy P95/SLA/production capacity/browser UX từ hai local runs. Per-thread allocations qua await không peak/total memory; các mẫu double không universal worst-case. Đếm độ dài bằng nhau không byte-for-byte content proof. Production tests SHALL kiểm payload JSON và UTF-8 byte length thật, bao gồm quote/backslash/control/Unicode chứ không dùng riêng dataset `<>&'Ấệ` để claim bao phủ mọi escaping.

Cancellation SHALL truyền qua DB query, mapping/counting theo conventions; checked arithmetic và capped read SHALL không bị giảm assertion/retry/sleep để xanh. Không services/runtime mới/cổng FE khi kiểm chứng; mọi dotnet qua canonical runner, shared DB test exclusive theo plan đã duyệt.

## 7. Tiêu chí nghiệm thu

Các checkbox issue27 dưới đây là lịch sử của contract trước B6, không chứng minh API mới.

- [x] AC1: Owned GET all trả đầy đủ >10 Zone, deterministic SQL order, full holes/closure/own versions; empty kể cả no Boundary đúng200; GETpaged/detail/aggregate không đổi.
- [x] AC2: Auth/role/foreign/missing/Guid.Empty/malformed-route giữ đúng wire semantics và không leak ownership; error catalog/schema typed đủ branches.
- [x] AC3: Scalar 250/20000 và byte1572864 nhận equality/reject overflow, độc lập; count/points check trước hydrate; Serializable coherence; không partial200 và error body đúng409.
- [x] AC4: POST omitted/null auto; empty/whitespace400; manual trim/uppercase/length/duplicate giữ; generated format35 đúng; không unique-name hoặc rename-code side effect.
- [x] AC5: Deterministic bounded5 candidate checks/exhaustion; concurrency cùng orchard; actual unique insert conflict exact mapping; rollback/no audit leak; other index errors không bị map nhầm.
- [x] AC6: Geometry/auth/audit/update/delete/concurrency regressions giữ; build0warnings/0errors, architecture/full regression/coverage>=80% theo rules và approved test scope; không thêm package/migration/config hoặc đụng FE runtime.
- [x] AC7: OpenAPI required/nullable+operation/error changes thực, generated schema/changelog và source commit/hash publication cùng featurePR; FE nhận precise wire semantics, không proposal-as-live hoặc raw evidence upload.
- [ ] AC8: Navigator acceptance có source/evidence/provenance/snapshot/approval; agent dừng REVIEW. Issue chỉ hoàn tất khi acceptance và merge thực, không CI/merge thay acceptance.

AC bổ sung Issue #48 (không thay lịch sử nghiệm thu issue27): tạo/đổi tên trùng khóa chuẩn hóa trong cùng vườn qua writer tương thích schema bị từ chối kể cả khi ghi đồng thời; khác vườn được phép, audit lịch sử không đổi. Sau Drop, tạo/đổi tên không cần cột mã; giữ uniqueness V1 và chỉ ghi audit cho giao dịch thành công. Các giới hạn unique ZoneName/migration ở §8 dưới đây thuộc baseline issue27, không phủ định ngoại lệ hẹp §4–5.

- [ ] **B6 — chưa nghiệm thu:** GET/paged/detail/POST/PUT vắng zoneCode, SQL sort theo tên rồi ID; POST theo tên, mã dư không bind; cạnh tranh trong cùng vườn chỉ một winner và bên thua 409 `Zone.NameAlreadyExists`, không lộ mã hay ghi audit thừa. Kiểm OpenAPI sinh từ app.

## 8. Ngoài phạm vi

Không UC037/038 trong implementation issue27; không UC039; không FE UI/client sync/shared map rewrite; không simplify geometry, pagination/fallback/throttle mới, service restart/deploy, schema migration, sequential counter, auth-code entropy claim, unique ZoneName, broad UoW remapping, packages/rules/ADR/process normalization hoặc sửa SPEC spatial lịch sử.

## 9. Gate duyệt

Navigator đã đối chiếu plan Phase C HOW/exact allowlist/test strategy và review logic gap, snapshot trước approval qua canonical runner log14 ngày2026-11-05. SPEC chuyển1.0.0 APPROVED; mở implementation đúng approval `C:/Users/hhhtt/Downloads/hqscare-navigator/reviews/zone-map-phase-c-approval-20261105.md`, không feature acceptance hoặc DONE. Snapshot SPEC13264bytes/SHA256 `5293a917444ba0a99d6ffd9c83b5e34d8193f021fedd07d77a10d1bf86dc6af4`, plan144880bytes/SHA256 `0e2d2ab3641276a0be342890556edbe53015afdeef0f8f529315cb872600e04b`; nguồn local `reviews/zone-map-spec-before-approval-20261105.md` và `reviews/zone-map-phase-c-plan-before-approval-20261105.md` tại Navigator. Không có SLA placeholder hoặc business question mở. Đây lịch sử approval, không phải acceptance tại thời điểm đó. Ngày2026-11-06 Navigator nghiệm thu kỹ thuật integratedsource, tickAC1–AC6 theo review local `zone-map-integrated-acceptance-20261106.md`; AC7publicationmetadata+FEhandoff đã chốt tại source `fa9ab9b56515fa018df52ab8fdd8f348ed54a07d` (950681rawschema bytes/SHA256 `0ebbd2bc6a73c96337446256db5c61f4d21898a1e6daf20ed2a803408b9d0477`), có hiệu lực khi cùng featurePR được merge; AC8acceptance+merge chưa hoàn tất. FullAPI91 đỏ bootstrap Redis trước request;91b806PASS và targeted9256PASS thực thi race assertions, buildNavigator1000/0. Nguyên nhân Redis sâu hơn chưa xác định, không claim đã sửa hoặc runtime ổn định; giữ log đỏ và giới hạn kết luận.

Review đã làm rõ: adapter internal test qua DI không thêm visibility; exact byte boundaries được thử với synthetic DTO/component+actual MVC, HTTP409 seam nếu valid persisted dataset dưới scalarcaps không thể vượt bytecap phải ghi đúng seam, không giả unreachable geometry thành production overflow. Concurrency phải có controlled interleaving, không timing sleep/retry; source conventions/schema nullability theo runtime thật. Agent không sửa SPEC, Git hoặc tự DONE; source/schema/changelog và publication do Navigator chốt trong cùng featurePR sau đủ gate.
