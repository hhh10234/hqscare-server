# SPEC — FE-07 Monitoring & Reporting (UC-083–UC-087)

> Version: 1.0.0 | Owner: Navigator backend | Ngày: 2026-11-05
> Status: APPROVED — Navigator phê duyệt theo ủy quyền trực tiếp của người dùng ngày 2026-11-04, sau review độc lập của agent hqscare-server-5d và đối chiếu nguồn trực tiếp. Approval yêu cầu chức năng/giới hạn bên dưới, không chứng nhận code hoặc runtime đã đạt. Commit hoãn; không tự stage/commit/push.

## 1. Bối cảnh & Mục tiêu

Người dùng giao triển khai FE-07 backend sau khi ủy quyền Navigator trực tiếp duyệt plan, phối hợp agent code và nghiệm thu. Trong lượt này FE-07 là phạm vi Monitoring & Reporting gồm UC-083–UC-087 tại mục 11 của `C:/Users/ADMIN/Downloads/Agent/CoreFeature/uc-specifications.md`; không nhận bảng Report1 (chỉ FE01–06) đã định nghĩa FE07.

Nguồn nghiệp vụ: UC-083–UC-087; GBR-01,03,04,13,17,29,47–52,58,60,69,87,90,93,94,99–104,110,114–118; conceptual-data-model mục Notification và SeasonProductionSummary. Nền tảng: các SPEC APPROVED hiện hành, đặc biệt `feat-harvest` (snapshot công bố yield-only), `feat-care-task` và `feat-inventory-costing`. Các SPEC này chủ yếu Domain/Persistence, không được diễn giải rằng đã duyệt API FE-07.

Phân loại CORE do kết hợp phân quyền đọc dữ liệu riêng, tính chỉ số tiền và ghi trạng thái publication/read. SPEC này chỉ bổ sung phạm vi Application/API FE-07 và điều phối đọc/ghi cần thiết; không sửa invariant hoặc mở rộng workflow FE01–06 đã có.

## 2. Actor & Quyền

| Actor | Được làm gì |
| --- | --- |
| OrchardOwner | Xem dashboard và so sánh season thuộc vườn mình; đọc thông báo của chính mình; preview/công bố summary season thuộc vườn mình. |
| CooperativeRepresentative | Xem dashboard nghiệp vụ chung và snapshot được chủ vườn công bố; đọc thông báo của chính mình. |

- THE hệ thống SHALL lấy actor từ JWT đã xác thực qua `ICurrentUser`, không nhận owner/actor/user/tenant từ request.
- THE hệ thống SHALL resolve quyền sở hữu từ quan hệ DB hiện hành; tài nguyên riêng không tồn tại hoặc không thuộc actor trả 404 cùng contract, không tiết lộ sự tồn tại.
- THE hệ thống SHALL từ chối anonymous bằng 401 và role không được phép bằng 403 theo pipeline hiện hành.
- THE hệ thống SHALL không cấp quyền underlying records từ quyền đọc notification hoặc published summary.
- Scope HTX SHALL bám mô hình tenant/cooperative thực tế của repo; không tự thêm tenant hoặc coi role HTX là quyền đọc mọi private orchard record.

Không thuộc phạm vi: TemporaryWorker, buyer/supplier portal, public/anonymous reporting.

## 3. Yêu cầu chức năng (EARS)

### 3.1 Luôn đúng

- THE hệ thống SHALL tách đường đọc DTO và đường ghi aggregate theo ADR-001b; EF Core chỉ ở Infrastructure.
- THE hệ thống SHALL chỉ trả dữ liệu nghiệp vụ thuộc phạm vi actor; DTO HTX riêng, không có revenue, material/labor/direct expense, margin, token hoặc private history.
- THE hệ thống SHALL inject `TimeProvider`, dùng múi giờ Việt Nam tập trung theo `.rules/datetime.md`; lọc timestamp bằng khoảng nửa mở. Ngày thuần giữ `DateOnly`, không áp offset như timestamp.
- THE hệ thống SHALL giữ lịch sử, không sửa state nghiệp vụ khi đọc dashboard/compare/preview/list.
- THE hệ thống SHALL có giới hạn collection, thứ tự ổn định với tie-breaker ID và phân trang chuẩn `items`/`metadata` cho danh sách phân trang. Không âm thầm truncate mà không có count/paging chỉ dẫn.

### 3.2 UC-083 — Dashboard vận hành chủ vườn

- WHEN OrchardOwner yêu cầu overview, THE hệ thống SHALL trả công việc hôm nay/sắp tới, due/overdue care, Completed chờ Verified, Finding chưa Resolved, thiếu vật tư và current season/stage từng Zone, yield/revenue/cost của current season.
- THE hệ thống SHALL phân biệt ExpectedCare của active stage/active season với CareTask thực tế; không tự tạo task, không dùng Completed thay Verified.
- THE hệ thống SHALL suy overdue theo deadline/execution và state; không gắn trạng thái persisted Overdue mới. Verified/Cancelled không thành việc chờ thực hiện.
- THE hệ thống SHALL phân biệt shortage theo khả dụng `OnHandQuantity - ReservedQuantity` và discrepancy tồn âm; reservation không thành tiêu hao/chi phí.
- WHEN không có active season, THE hệ thống SHALL biểu đạt không có active season và vẫn trả các chỉ số khác có dữ liệu; không thất bại toàn dashboard.
- WHEN actor yêu cầu drilldown một indicator, THE hệ thống SHALL cung cấp dữ liệu liên quan qua endpoint hiện có hoặc endpoint đọc mới trong FE07, vẫn kiểm quyền; chỉ trả count không đáp ứng đầy đủ drilldown.

### 3.3 UC-084 — Dashboard điều phối HTX

- UC-084: mục vườn chưa công bố dùng ID và tên vườn; không dùng mã vườn làm nhãn phụ.
- THE hệ thống SHALL hiển thị InputCampaign đang hoạt động với participation/purchase/allocation/handover; Requested/Allocated/Received quantities khác nhau không được thay thế nhau hoặc cộng quantity khác đơn vị.
- THE hệ thống SHALL hiển thị OutputContract và deadline/fulfillment dựa trên AcceptedQuantity sau QC, không lấy commitment/delivered hoặc harvest yield thay accepted.
- THE hệ thống SHALL hiển thị open SupplementaryRequest bù sản lượng ĐẦU RA; không nhầm thành yêu cầu vật tư.
- THE hệ thống SHALL chỉ đọc SeasonProductionSummary đã công bố và child snapshot, không tái tổng hợp từ private HarvestRecord lúc HTX xem.
- THE hệ thống SHALL biểu đạt member orchards chưa có summary đã công bố mà không tiết lộ private season/cost/history của các orchard đó.
- THE hệ thống SHALL hỗ trợ xem chi tiết nghiệp vụ chung trong đúng cooperative scope; không có endpoint drilldown từ summary đến private harvest/task/inventory.

### 3.4 UC-085 — So sánh cùng Zone

- WHEN OrchardOwner chọn Zone và các season, THE hệ thống SHALL xác thực tất cả season tồn tại, cùng Zone và thuộc vườn actor trước khi trả bất kỳ số liệu nào.
- THE hệ thống SHALL yêu cầu ít nhất hai season KHÁC NHAU; Guid.Empty/ID trùng hoặc vượt giới hạn được chốt trong API contract bị validation 400, không silently deduplicate để vượt điều kiện tối thiểu.
- THE hệ thống SHALL trả cho mỗi season total normalized kg, yield by grade, recorded revenue, estimated operational cost và estimated margin; active season được biểu đạt provisional.
- THE hệ thống SHALL bao gồm cả quantity bị QC reject trong harvest yield; không trừ lại QC rejection.
- THE hệ thống SHALL không ranking/so sánh chéo member orchards, không bắt chỉ chọn Closed season nếu nghiệp vụ chưa yêu cầu.

### 3.5 Quy tắc tính chỉ số chi phí

- THE hệ thống SHALL tính EstimatedMargin = RecordedRevenue - EstimatedOperationalCost, biểu đạt đây là operational estimate không phải accounting profit.
- THE hệ thống SHALL dùng actual verified consumable consumption và cost basis snapshot tại posting/verification; không lấy planned/reserved quantity, không dùng WAC hiện tại hồi tố task cũ.
- WHERE actual consumed quantity > 0 nhưng snapshot cost thiếu, THE hệ thống SHALL trả estimated cost/margin nullable với cờ unknown rõ ràng, không `null ?? 0` tạo lãi giả.
- WHERE không có phát sinh tiêu hao, THE hệ thống SHALL không tự coi đó là unknown material cost chỉ vì WAC hiện tại null; phân biệt known-empty và unknown valuation.
- THE hệ thống SHALL cộng task labor và direct operational expense được gắn đúng season theo nguồn và attribution được duyệt; không phân bổ toàn chi orchard cho mọi season hoặc đếm trùng chi phí có nhiều liên kết.
- THE hệ thống SHALL hiển thị tool purchase spending riêng đúng attribution có thể chứng minh, không trộn operating cost hoặc tính depreciation/tool usage cost. Không bịa attribution season nếu bảng nguồn không có quan hệ hợp lệ.
- THE hệ thống SHALL dùng decimal và kiểm overflow/precision trên tổng hợp; domain publication phải giữ miền decimal(18,4) và scale của snapshot hiện hành. Không để tổng ngoài miền SQL hoặc mất chính xác thành công giả.

### 3.6 UC-086 — Thông báo trong hệ thống

- THE hệ thống SHALL list notification thuộc `UserId == currentUser.Id`, newest-first với ID tie-breaker, read/unread và reference. Bản ghi người khác không xuất hiện trong count/paging.
- WHEN user mở một notification thuộc mình, THE hệ thống SHALL mark read idempotently và kiểm quyền riêng với business target trước khi cấp tham chiếu mở dữ liệu.
- WHERE notification không tồn tại/không thuộc actor, THE hệ thống SHALL trả 404 và không mutate notification người khác.
- WHERE target bị xóa/không tồn tại/ngoài scope/loại không hỗ trợ, THE hệ thống SHALL biểu đạt target unavailable, không trả private record hoặc URL tự do; notification hợp lệ của actor vẫn có thể marked read theo UC.
- THE hệ thống SHALL dùng danh sách target types cho phép và resolve authorization theo loại; không reflection/dynamic table/URL từ request.
- THE hệ thống SHALL không dùng GET đọc danh sách để thay đổi read state; mutation đi qua command/UoW/audit theo pattern repo.
- THE hệ thống SHALL khai báo trung thực coverage producer hiện có/thiếu: không nhận end-to-end tạo thông báo nếu test chỉ seed Notification. Các background jobs của FE04/FE01 không tự được mở thành task mới qua SPEC này.
- API read-all, email/SMS/push, generic notification CRUD hoặc user chọn recipient không thuộc UC086.

### 3.7 UC-087 — Preview và công bố snapshot

- WHEN owner preview, THE hệ thống SHALL kiểm ownership, có harvest và chưa công bố; trả total yield kg và yield-by-grade hiện tại không revenue/cost/private records; không ghi publication.
- WHEN owner xác nhận publish, THE hệ thống SHALL kiểm lại ownership/no-harvest/already-published và tính snapshot trên server; không tin yield/grade/actor do client đưa.
- THE hệ thống SHALL tái dùng `SeasonProductionSummary.Create`, `SeasonProductionSummaryErrors`, repository và unique index hiện có; không tạo catalog trùng hoặc sửa migration cũ.
- THE hệ thống SHALL lưu root/child snapshot trong cùng transaction, ghi publisher từ actor, timestamp từ clock và publication date theo giờ VN.
- THE hệ thống SHALL bảo đảm root total và grade quantities của lần publish nhất quán trước concurrency/correction; cách isolation/locking theo transaction hiện hành phải được review trước code.
- WHERE hai request publish đồng thời cùng season, THE hệ thống SHALL chỉ lưu một root/child snapshot, request còn lại nhận lỗi catalog/unique conflict có mapping 409 hiện hành, không 500 hoặc lưu child dở dang.
- WHILE đã công bố, THE hệ thống SHALL không ghi đè/tái công bố; trả lỗi cùng thông tin ngày công bố qua contract đọc được chốt; correction sau đó không đổi total/GradeName/grade quantity đã đóng băng.

### 3.8 Lỗi và ranh giới

- THE hệ thống SHALL trả ProblemDetails RFC9457 với errorCode/traceId; validation codes 3 đoạn; lỗi nghiệp vụ dùng catalog layer hiện có, không tự tạo format lỗi.
- THE hệ thống SHALL xử lý null/thiếu request/Guid.Empty/invalid enum/invalid bounds nhất quán với FluentValidation và model binding repo.
- THE hệ thống SHALL không trả 204, message thành công tự chế hoặc khai báo OpenAPI khác runtime; create trả 201/Location đúng tài nguyên đọc được, query/data/mark-read trả 200 theo rule.
- THE hệ thống SHALL không suy test coverage >=80% từ số test; phải đo đúng business logic mới bằng tooling có sẵn, không tự thêm package để xanh.
- WHERE dependency chưa có hoặc scope mâu thuẫn SPEC hiện có, THE agent SHALL ghi blocker cụ thể, không implement dummy/0 hoặc nhận toàn UC đã DONE.

## 4. Yêu cầu phi chức năng

Không tự đặt SLA p95 chưa có dữ liệu. Query projection/filter/aggregate tại DB, tránh N+1/materialize toàn lịch sử; truyền CancellationToken. Một writer, build/test tuần tự qua runner. Audit thay đổi dữ liệu theo baseline; không log PII/secret. Cache chưa có yêu cầu, không tự thêm cache.

## 5. Dữ liệu & hợp đồng

Tái dùng schema Domain/Persistence hiện có. Money VND decimal(18,2), snapshot quantity kg decimal(18,4); DTO public camelCase, enum string. Đọc entity có optimistic concurrency phải có rowVersion nếu API expose entity update; report aggregate không giả rowVersion tổng hợp. API endpoint/status/bounds và source mapping đã chốt tại §9 của bản 1.0.0; các route khác của plan DRAFT chưa được duyệt nếu trái §9.

## 6. Trạng thái

Notification Unread → Read, mở lại Read không đổi ngược. SeasonProductionSummary chỉ tạo Published một lần, không Unpublish/Republish. Dashboard/compare/preview không mutate mùa vụ/công việc/kho.

## 7. Tiêu chí nghiệm thu

- [ ] Owner A không thấy dữ liệu owner B trên overview/drilldown/compare/preview/publish; 401/403/404 đúng contract.
- [ ] UTC17:00 boundary và DateOnly đúng ngày VN, Completed chờ Verified, active expected care tách task, không active season vẫn có chỉ số khác.
- [ ] HTX quantity Requested/Allocated/Received tách biệt, fulfillment chỉ accepted, supplementary output đúng nguồn, no summary vẫn có trạng thái orchard chưa chia sẻ.
- [ ] So sánh >=2 distinct season cùng Zone; thiếu/mixed/foreign IDs không trả partial data; harvest bao gồm QC rejected.
- [ ] Snapshot material unknown khác known empty, không hồi tố WAC, không đếm trùng direct expense, tool separate, margin đúng và provisional rõ.
- [ ] Notification paging/filter/ownership/idempotent mark read và target unavailable/unauthorized/unknown type không lộ dữ liệu.

- [ ] **B6 — chưa nghiệm thu:** So JSON overview/drilldown và schema; mã thử của vườn không xuất hiện trong nhãn phụ, quyền HTX và bounded paging giữ nguyên.
- [ ] Preview không ghi; publish có harvest và actor đúng; duplicate/concurrent requests chỉ một snapshot; correction/rename grade không thay snapshot công bố.
- [ ] Integration test exercise SQL thật/HTTP và failure/concurrency branches, không chỉ mock/seed happy-path; producer limits báo đúng.
- [ ] Build 0 warning/error, toàn suite PASS gồm ArchitectureTests; đo business coverage >=80%; OpenAPI regenerate và changelog đồng bộ.
- [ ] Evidence qua runner tên log mới, excerpt bằng tool và final Check PASS tool-last mỗi lượt; Navigator review nguồn mới, kiểm chứng và nghiệm thu DONE riêng.

## 8. Ngoài phạm vi

Không frontend changes, commit/push/deploy; không đổi auth core/roles/secret/TLS/packages/rules/ADR/CONSTITUTION; không sửa migration cũ; không khởi động/dừng API FE. Không mở thêm FE01–06, payroll, fruit ledger, CRM/công nợ, export PDF/Excel, chart UI, cross-orchard ranking, sửa dữ liệu thật. Background event producers chưa triển khai phải được ghi phụ thuộc, không âm thầm loại khỏi kết luận đầy đủ.

## 9. Quyết định đã chốt sau review — không còn câu hỏi nghiệp vụ mở

### 9.1 Source mapping và chính sách tính toán

Navigator trực tiếp kiểm các file dưới đây; không kế thừa những tên member/enum agent ghi nhầm trong plan DRAFT.

- `TaskResource.cs:34,42,83–95`: consumable cost chỉ lấy resource của task `Verified`, actual quantity dương × `CostBasisAtPosting`; actual = 0 hoặc không resource là known-empty 0. Positive consumption thiếu cost basis là unknown, không lấy current WAC. Không tính tool Returned/Damaged/Lost thành chi phí sử dụng công cụ.
- `CareTask.cs:124,153`: task `Completed` hoặc `Verified` có `TotalLaborCost` được cộng đúng một lần. Null labor là chưa ghi nhận: trả `HasUnrecordedLaborCost`/count riêng và giữ chỉ số là tổng recorded cost, không khẳng định đã chi đủ hoặc tự đặt null bằng khoản chi 0 đã xác nhận. `HasUnknownCost` phản ánh unknown material valuation; không đánh đồng hai loại thiếu dữ liệu.
- `OperationalExpense.cs:47–51,86–143`: ghi nhận mỗi expense row đúng một lần. Ưu tiên `RelatedCropSeasonId`; nếu không có thì resolve từ `RelatedCareTaskId -> CareTask.CropSeasonId`. Không nhân bản chi phí từ join nhiều resource, không cộng zone-only/orchard-only cho tất cả season. Nếu explicit season/task season mâu thuẫn, fail-closed phần chỉ số với trạng thái `InconsistentAttribution`/nullable cost thay vì tự chọn số đúng. Expense cùng vườn là bắt buộc. Không nói enum không có Labor chứng minh không đếm trùng.
- ToolPurchase không có attribution season đáng tin cậy thì chỉ hiển thị tổng orchard trong UC083 như một chỉ số RIÊNG `orchardToolPurchaseSpending`, scope all recorded time được ghi rõ, không nhét vào mỗi season hoặc estimated cost. UC085 có `toolPurchaseSpendingAttribution = NotAttributed` và giá trị null, không bịa số 0 theo season. Không tính depreciation/lost-tool cost. Query dùng InventoryMovement ToolPurchase Amount, null amount được biểu đạt unknown, không 0 giả.
- `FindingStatus.cs:5–7`: unresolved = `OpenMonitoring` hoặc `UnderTreatment`, không phải chỉ một trạng thái và không có enum `Open`.
- `InventoryItem.cs:60–86`: consumable shortage khi `OnHandQuantity - ReservedQuantity < 0`, kèm `hasNegativeOnHand` khi onHand < 0; không có `MinimumThreshold`, không thêm ngưỡng reorder mới. ItemType `ReusableTool`, không `Tool`.
- `CropSeasonStage.cs:44,76–86`: stage hiện hành dùng `CropSeasonStageStatus.Active`; không dùng `StageStatus.InProgress` không tồn tại. ExpectedCare lấy từ active stage của active season, due hôm nay/overdue trước ngày VN. Không loại expected care chỉ vì có task Completed; chỉ áp lịch expected hiện hành được workflow cập nhật sau Verified.
- Task hôm nay Scheduled/InProgress có ExecutionDate bằng todayVN; upcoming từ tomorrow đến hết today+7. Overdue Scheduled/InProgress có ExecutionDate trước todayVN. Completed nằm nhóm pending verification, không trộn overdue work. Danh sách due expected care riêng.
- `InputCampaignStatus.cs:5–8`: active dashboard gồm Open/RegistrationClosed/Purchased, loại Draft. Không có InProgress. Requested và allocated lấy `InputDemand.cs:38–40`, purchase dùng quantity đã xác nhận mua trên CampaignItem, supplier deliveries và handover/receipt là các trạng thái khác, không thay thế lẫn nhau. Nhóm theo item/unit, không sum chéo đơn vị.
- `MemberOrchard.cs:54`: dùng `OwnerId`, không `OrchardOwnerId`. Baseline hiện không có cooperative/tenant entity hay tenant ID; shared cooperative workflow ở phạm vi một HTX hiện có, role HTX thấy shared records và published snapshots, tuyệt đối không dùng điều này cấp private access. Không thêm multitenancy trong task.

### 9.2 API contract và bounded drilldown

Các route dưới đây là endpoint MỚI; không sửa shape endpoint cũ. Tất cả return typed DTO trong OpenAPI. Page mặc định 1/20, pageSize 1–100, checked offset validation theo paging baseline. Collection limit overview mặc định 5, cho phép 1–20; mỗi nhóm có totalCount và chỉ dẫn endpoint paginated tương ứng. So sánh 2–20 distinct season IDs, empty/duplicate/invalid bounds 400. Data overflow không trả tổng sai: lỗi catalog riêng 400 có metadata, xác định trước response/snapshot.

| Method/route | Quyền | Kết quả chính |
| --- | --- | --- |
| GET `/api/dashboards/orchard-operational` | Owner | 200 bounded overview, count, active stages/current-season metrics; owner không có orchard trả 404 |
| GET `/api/dashboards/orchard-operational/indicators/{indicator}` | Owner | 200 paginated safe records cho TodayWork/UpcomingWork/OverdueWork/DueCare/OverdueCare/PendingVerification/UnresolvedFindings/InventoryShortages/ActiveSeasons; indicator không hợp lệ 400 |
| GET `/api/dashboards/cooperative-coordination` | HTX | 200 bounded shared overview |
| GET `/api/dashboards/cooperative-coordination/indicators/{indicator}` | HTX | 200 paginated safe records cho ActiveCampaigns/OutputContracts/OpenSupplementaryRequests/PublishedSummaries/UnpublishedOrchards. Riêng `UnpublishedOrchards`: overview vắng `orchardCode`; drilldown giữ `id` và `title` theo tên, không cho mã vườn xuất hiện trong `subtitle`. Không bỏ subtitle của indicator khác. |
| GET `/api/dashboards/records/{recordType}/{recordId}` | Owner/HTX | 200 safe typed record detail theo whitelist, role/scope riêng; unknown type 400, missing/out-of-scope 404 |
| GET `/api/zones/{zoneId}/crop-seasons/compare` | Owner | 200 per-season metrics theo seasonIds; mixed zone/foreign/missing season 404, không partial response |
| GET `/api/notifications` | Owner/HTX | 200 paginated history, optional isRead filter |
| POST `/api/notifications/{id}/open` | Owner/HTX | 200 notification read state + targetAvailability + authorized typed target projection (không ID-only chờ CRUD tương lai) |
| GET `/api/crop-seasons/{cropSeasonId}/production-summary/preview` | Owner | 200 live yield-only preview hoặc 400 no harvest; đã publish 409 theo catalog |
| POST `/api/crop-seasons/{cropSeasonId}/production-summary/publish` | Owner | 201 với typed published summary body và Location tới GET published resource |
| GET `/api/crop-seasons/{cropSeasonId}/production-summary` | Owner/HTX | 200 immutable published snapshot (owner đúng vườn hoặc HTX); chưa publish/missing/foreign owner 404 |

Các endpoint có authentication khai 401, role khai 403, validation khai 400, lookup khai 404, publish/read mutation khai 409 nếu thực tế có conflict. Không tự thêm rate limiter mới; 429 chỉ khai/test nếu pipeline thực tế áp dụng. GET detail chỉ cung cấp projection cần cho drilldown: task instructions/date/status/target/material planned-vs-actual không labor cho HTX; owner thấy tài nguyên thuộc mình; campaign item quantities/state; contract required/accepted/deadline; supplement requested quantity/target contract; snapshot yield/grades. Không trả toàn entity, secret, buyer commercial data cho owner hoặc HTML/URL tùy ý. DTO theo loại rõ ràng (nullable branches/typed records), không object/dynamic/json blob làm schema unknown.

### 9.3 Notification target và producer boundary

Whitelist dùng tên hằng số tập trung: CareTask, CropSeason, Finding, InventoryItem, ExpectedCare, InputCampaign, OutputContract, SupplementaryRequest, SeasonProductionSummary. Owner chỉ đọc private records sở hữu qua DB; HTX không đọc private task/finding/inventory/expected care/season, chỉ shared campaign/contract/supplement và published summary. Owner không được xem toàn commercial OutputContract: notification loại này trả Unavailable; SupplementaryRequest chỉ available khi supply request/allocated orchard thực sự liên quan, trả projection orchard-facing, không commercial detail. InputCampaign cho owner chỉ khi published và active member orchard hợp lệ; HTX theo baseline single-cooperative scope. Unknown type trả UnsupportedType, target không tồn tại hoặc không thuộc quyền CÙNG trạng thái Unavailable (không phân biệt Forbidden/NotFound làm oracle). Reference thiếu/null trả Unavailable. Mở notification hợp lệ vẫn đánh dấu read idempotently và trả 200 khi target unavailable; notification foreign/missing 404 không mutate.

Navigator đã search production src và agent review xác nhận chưa có producer Notification. FE07 triển khai chức năng UC086 đọc/mở lịch sử thực, không tự mở workflow reminder/notification generation ở FE01–04. Đó là dependency integration ghi rõ trong bàn giao; không được claim event-to-notification end-to-end đã hoàn thành. Định nghĩa DONE task FE07 ở mức 5 API use cases trên dữ liệu persisted hợp lệ, KHÔNG có nghĩa toàn hệ thống đã tạo đủ notifications. Không bịa notification production để demo hoặc tự đánh dấu phần producer đã PASS.

### 9.4 Publication transaction và lỗi

Navigator đọc `UnitOfWorkBehaviour.cs:26–33`: handler chạy trước UoW Save; `IUnitOfWork` chỉ SaveChanges, chưa có transaction bao đọc. Do đó unique index chỉ chống duplicate không chứng minh snapshot total/grades nhất quán. Phê duyệt thêm transaction adapter/behavior dành riêng publish nếu cần: transaction bắt đầu trước đọc ownership/harvest/grades và kết thúc sau UoW Save thành công; handler KHÔNG tự SaveChanges. Infrastructure thực hiện isolation/lock parameterized; pipeline thứ tự phải được kiểm bằng integration test barrier deterministic, không retry/sleep may rủi. Chốt kỹ thuật trong plan trước bước code đó; không đổi semantics các command khác. Có thể lựa chọn projection một statement đủ nhất quán nếu chứng minh cùng yêu cầu và đơn giản hơn, nhưng unique index đơn lẻ không đủ.

`UnitOfWork.cs:23–25,105–115` hiện map SQL 2601/2627 chung, không sẵn AlreadyPublished. Chỉ khi exception là unique violation ĐÚNG index UQ_SeasonProductionSummaries_CropSeason mới map AlreadyPublished/409; lỗi DB khác giữ nguyên error handling hiện hành. Metadata catalog AlreadyPublished hiện ghi 400 nhưng ErrorType Conflict: phê duyệt sửa DUY NHẤT metadata này sang 409 cho khớp code, không đổi error code/invariant. Root/children snapshot atomic; concurrent correction không tạo total/grade từ hai trạng thái khác nhau. AlreadyPublished response lỗi không thêm extension mới tùy ý; ngày công bố lấy qua GET published resource. Preview là preview, publish tính lại; không hứa hai request cách nhau bất kỳ sẽ có snapshot giống nhau.

### 9.5 Kiểm chứng và quyền thực thi

Cho phép agent triển khai source/test/DI/OpenAPI/changelog và adapter scoped trên; không migration mới trừ khi chứng minh schema bắt buộc và Navigator duyệt thêm trước thực hiện. Được tạo nhánh local `feat/fe07-monitoring-reporting` sau xác nhận baseline không có thay đổi người khác; không commit/push/fetch/reset. Agent giữ source writer duy nhất.

Được build/test/restore dependencies hiện pin, OpenAPI offline generation qua build, coverage hiện có và test helpers trong phạm vi; mọi dotnet/evidence qua run-evidence.ps1 từng lệnh tuần tự/log mới sau đọc script. SQL chỉ localhost/HQSCareDb_IntegrationTests theo guard factory: cho phép reset/migrate/drop-create DB test này, không DB dev/production/master probes. Redis localhost:6379 chỉ factory prefix test unique, không FLUSHALL/FLUSHDB. Không bật dịch vụ nếu không sẵn, không chạm runtime FE. Test factory baseline có TrustServerCertificate=True; không thêm/bỏ TLS validation hoặc nhân bản cấu hình bypass, không in connection strings/credentials vào evidence. Không sửa file secret/config quyền/hook.

Không có coverlet/XPlat PackageReference trong Application.UnitTests.csproj:12–18 và các project/props đã khảo sát: rút claim XPlat collector có sẵn. Navigator tự duyệt ngoại lệ thêm DUY NHẤT test-only `coverlet.collector` phiên bản pin 6.0.4 (MIT) vào central package management và các test project cần đo, `PrivateAssets=all`; agent kiểm metadata phiên bản/license trước restore, không nâng package runtime hoặc thêm global tool. Nếu metadata không khớp thì báo Navigator trước thay đổi. Đây là ngoại lệ test tooling được duyệt cho hạn chế packages tại §8; không thay coverage >=80% bằng ma trận scenario. Đo cả logic query Infrastructure mới khi business calculation nằm ở đó, không chỉ handler delegate; báo denominator/file filter và missed lines. Không in secret trong process/env probing. Build/test không chạy chồng Navigator/agent; thông báo kết thúc runner trước bàn giao. Final Check tool-last sau REVIEW, Navigator tự kiểm chứng riêng sau bàn giao.

## Review và phê duyệt

- [x] Có review ngoài tác giả: agent hqscare-server-5d review SPEC DRAFT và source mapping; Navigator không nhận toàn đề xuất của agent là đúng, đã trực tiếp sửa các mapping nhầm và bỏ ID-only drilldown.
- [x] Các quyết định nghiệp vụ, source mapping và API scope đã chốt tại §9; không còn câu hỏi nghiệp vụ mở. HOW transaction/coverage là bước kỹ thuật phải trình bằng nguồn trước thực thi tương ứng, không bỏ yêu cầu test.
- [x] Navigator duyệt SPEC 1.0.0 theo ủy quyền người dùng; agent triển khai không tự sửa SPEC. Approval không là DONE/runtime PASS và không tự kích hoạt commit/push.
