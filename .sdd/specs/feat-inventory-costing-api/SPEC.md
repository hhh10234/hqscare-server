# SPEC — Local Inventory Item API (Issue #38, subset UC-068)

> Version: 1.1.0 | Status: APPROVED | Ngày: 2026-11-09
> Writer/Approver: Navigator backend, theo quyền người dùng giao; agent đã review độc lập v0.1 và đồng bộ bản làm rõ v0.2, Navigator trực tiếp bác bỏ rồi kiểm sửa audit IP.
> Thiết kế được duyệt sau snapshot16 và review delta13. Approval thiết kế không thay nghiệm thu implementation, không tự cấp runtime/SQL/Git delivery. Bản cùng nội dung được Navigator đặt trong worktree Issue38 mới.
> Issue: https://github.com/hhh10234/hqscare-server/issues/38
> Đích khi được duyệt: `.sdd/specs/feat-inventory-costing-api/SPEC.md` trên worktree Issue38 mới từ develop đã xác minh. Không thay SPEC Domain/Persistence `feat-inventory-costing`.

## Quyết định hòa giải khi merge develop — 2026-11-09

Người dùng đã duyệt: giữ hợp đồng UC-068 của nhánh feat/uc067-shared-input-product-catalog làm chuẩn, bảo toàn FE đang dùng; tích hợp các bổ sung develop tương thích. Codex ghi nhận quyết định trong vai trò điều phối/đặc tả; Gemini chỉ triển khai. Phần này có ưu tiên khi nội dung lịch sử bên dưới mâu thuẫn với hợp đồng đã tồn tại trên nhánh feature (commit UC-069 2edf502).

- GET danh sách/chi tiết giữ InventoryItems_GetItems và InventoryItems_GetItem, route itemId, InventoryItemDto hiện tại với orchardId, các pool công cụ, weightedAverageCost và rowVersion byte[] (JSON base64); không thay shape hoặc operationId của FE đang dùng. Các thao tác create/update/status và receipt UC-069 đã có được giữ nguyên. Căn cứ đầy đủ: feat-inventory-costing/SPEC.md §10–11.
- Giữ thêm POST /materials và /tools của develop. Tách DTO create-local thành LocalInventoryItemDto để giữ trường memberOrchardId/stockUnitCode/materialAvailableQuantity và deferred rowVersion của hai endpoint mới mà không đổi InventoryItemDto hiện hữu. Location tiếp tục trỏ về GET chi tiết canonical.
- InventoryItem.StockUnitInactive giữ Error.Conflict/HTTP409 nhất quán với nhánh hiện tại, kể cả hai create-local mới; bổ sung metadata409/changelog và điều chỉnh đúng kỳ vọng test cho quyết định hợp đồng này. Không nới các kiểm tra quyền, validation, audit hoặc rollback.
- Các handler/query mới có thể dùng chung query service canonical; hợp nhất interface và tránh đăng ký DI trùng. Không đưa hai GET trùng URL vào controller hoặc registry.
- Giữ cả test UC-068/069 hiện tại và test create-local/develop; fixture trùng tên được tách. Các test đọc phải theo hợp đồng GET canonical đã được người dùng chọn. Không Ignore/xóa assertion để che lỗi.
- Không xử lý follow-up availableQuantity của UC-068 trong merge này. Không đổi chính sách, migration hoặc thêm package. Các số liệu nghiệm thu ở §6 dưới đây là lịch sử của develop trước hòa giải; kết quả merge phải được kiểm chứng mới trong plan 2026-11-09-merge-develop-into-uc069.
Kiểm chứng sau hòa giải ngày 2026-11-09: build 0 warning/error; hai lượt full solution liên tiếp đều 3302 pass, 0 fail, 1 skip đã có sẵn từ develop (CropSeason, giữ nguyên file test). Theo project: Domain543, Application1330, Architecture237, API Integration1192 pass/1 skip. Audit độc lập xác nhận12 operation kho/danh mục vật tư của nhánh hiện tại và79 operation ngoài nhóm kho từ develop không đổi; schema InventoryItemDto và request UC-069 giữ nguyên, schema create-local giữ wire shape dưới tên LocalInventoryItemDto. Bằng chứng và các giới hạn kỹ thuật pipeline lưu trong plan2026-11-09-merge-develop-into-uc069; chưa suy ra CI/deployment/FE sync hoặc nghiệm thu của nhóm.
## 1. Bối cảnh và phạm vi

Cung cấp luồng tạo vật tư/công cụ cục bộ thực sự và đọc theo vườn để Issue36 chọn `InventoryItemId`. Dùng nguyên factory và persistence hiện hữu; không tạo shortcut tồn kho. Đây chỉ là prerequisite B/subset UC-068, không hoàn tất full Inventory Management hoặc Issue36.

Nguồn: plan `D:/HQSCare_CareTask_Integration/.sdd/plans/2026-11-08-local-inventory-item-api.md`; review `issue38-draft-review-20261108.md`; `InventoryItem.cs`, `InventoryItemConfiguration.cs`, `IUnitRepository.cs`, `.rules/api-contract.md`, CONSTITUTION Điều1–3/5–7, ADR-021/022 hiện hành. Survey worktree HEAD3290bf81 không chứa merge Issue37; không dùng làm implementation base.

## 2. Actor và quyền

- THE API SHALL yêu cầu JWT và role `OrchardOwner` cho cả4routes. Thiếu/sai xác thực trả401; role không được phép trả403 theo pipeline hiện hành.
- THE actor SHALL chỉ lấy từ `ICurrentUser.Id`, không nhận actor qua request.
- THE handler SHALL kiểm orchard tồn tại và `OwnerId == currentUser.Id` trước đọc unit hoặc item. Foreign/missing orchard trả404 `MemberOrchard.NotFound`.
- Sau khi orchard hợp lệ, detail item missing hoặc không thuộc orchard trên route trả404 `InventoryItem.NotFound`; không tiết lộ item thuộc vườn khác.
- List SHALL chỉ đọc orchard đã xác thực, không bỏ ownership khi danh sách rỗng.

## 3. Hợp đồng HTTP

| Method và route | Action / operationId | Thành công |
| --- | --- | --- |
| POST `/api/orchards/{orchardId}/inventory-items/materials` | `CreateLocalMaterial` / `InventoryItems_CreateLocalMaterial` |201 + Location + InventoryItemDto|
| POST `/api/orchards/{orchardId}/inventory-items/tools` | `CreateLocalTool` / `InventoryItems_CreateLocalTool` |201 + Location + InventoryItemDto|
| GET `/api/orchards/{orchardId}/inventory-items/{id}` | `GetById` / `InventoryItems_GetById` |200 + InventoryItemDto|
| GET `/api/orchards/{orchardId}/inventory-items` | `GetPaged` / `InventoryItems_GetPaged` |200 + items/metadata|

Controller: `InventoryItemsController`. Guid route constraints theo pattern repo. Location cho cả hai create là `/api/orchards/{orchardId}/inventory-items/{id}`. Không có success message/204. Requests `application/json`; success body `application/json`; errors RFC9457 `application/problem+json` theo transformer/pipeline hiện hành, không sửa runtime media policies.

### 3.1. Tạo material

Body chỉ có `itemName`, `stockUnitId`, `conversionFactor`, `purchasePackage`:
- `itemName` bắt buộc, không whitespace; tối đa150 theo domain constant. Factory Trim.
- `stockUnitId` bắt buộc, khác Guid.Empty.
- `conversionFactor` omitted mặc định1; explicit null trả400. JSON number strict, không nhận chuỗi số.
- THE validator SHALL chấp nhận đúng miền `0 < value <= 99999999999999.9999`, có tối đa4 chữ số thập phân có nghĩa. Không round để lưu. `0.00001` và `100000000000000` trả400 trước SQL; `1.50000` tương đương1.5 hợp lệ, không từ chối chỉ vì scale chứa trailing zeros.
- `purchasePackage` optional/null, tối đa100 theo domain constant; factory Trim và whitespace thànhnull.
- THE handler SHALL dùng `InventoryItem.CreateConsumableMaterial` với `InputProductId=null`.

### 3.2. Tạo tool

Body chỉ có `itemName`, `stockUnitId`; cùng validation name/unit. Request schema không khai conversionFactor/purchasePackage/initial quantities/InputProductId/actor. THE handler SHALL dùng `CreateReusableTool`, defaults factor1/package null, InputProductId null. Không tự thay chính sách toàn cục về unknown JSON properties; không bind các trường ngoài request contract vào domain.

### 3.3. Unit reference và lỗi

Sau orchard ownership, đọc entity Unit qua `IUnitRepository.GetByIdAsync` mới, không dùng fake rowVersion/GetForUpdate để đọc reference:
- Missing unit:404 `Unit.NotFound`.
- Inactive unit:400 `InventoryItem.StockUnitInactive`, bổ sung business error catalog/metadata đúng pattern. Không dùng `Unit.AlreadyInactive`409 (mã của retire).
- Trạng thái Unit chỉ được kiểm tại thời điểm đọc; không bổ sung locking/transaction policy giữ Unit Active sau đó.

Validation dùng catalog Application, WithErrorCode dạng3đoạn; lỗi JSON/model binding theo common codes hiện hữu. Các code cụ thể đã đề xuất trong plan5.3 được giữ, bổ sung rule Required cho explicit null factor và pageNumber/enum/overflow theo pattern catalog hiện hữu nếu chưa liệt kê. Không dùng mã nghiệp vụ409 cho input validation. Mọi400/401/403/404 và lỗi pipeline dùng shape `errorCode`, `traceId`, `errors`/`validationErrors` khi áp dụng; không lộ stack trace.

### 3.4. Đọc/phân trang

- `pageNumber=1`, `pageSize=20` khi omitted. pageNumber>=1, pageSize1..100; invalid/overflow trả400 validation theo pattern repo, KHÔNG clamp âm thầm. Guard offset bằng giới hạn int hiện hữu trước Skip.
- Optional `itemType`: typed `InventoryItemType` (`ConsumableMaterial`, `ReusableTool`). Optional `status`: typed `InventoryItemStatus` (`Active`, `Retired`); null nghĩa không lọc, Active phải truyền tường minh. Enum không hợp lệ trả400 theo binding/validator hiện hành.
- Optional `searchTerm` tối đa100, tìm theo ItemName qua query pattern hiện hữu; không thêm accent/case/collation semantics mới.
- Order ổn định `ItemName ASC, Id ASC`; filter/count/page áp dụng cùng orchard và tiêu chí.
- Body `{ items, metadata: { pageNumber, pageSize, totalCount, totalPages, hasPreviousPage, hasNextPage } }` theo shared pagination hiện hành. Có thể duyệt toàn bộ các trang, không default Active ngầm.

## 4. DTO và dữ liệu

Một `sealed record InventoryItemDto` cho create/detail/list, JSON camelCase:

| Field | Kiểu/ý nghĩa |
| --- | --- |
| id, memberOrchardId, stockUnitId | Guid |
| itemType | typed InventoryItemType, JSON string enum |
| itemName, stockUnitCode, stockUnitName | string |
| conversionFactor | decimal, JSON number |
| purchasePackage | nullable string |
| onHandQuantity, reservedQuantity, availableQuantity, materialAvailableQuantity | decimal, JSON number |
| status | typed InventoryItemStatus, JSON string enum |
| rowVersion | persisted SQL token dạng base64 string |

- Không trả entity hoặc delegate nội bộ trong schema/JSON. Không thêm WAC/cost fields. DTO không claim bao đủ5pool công cụ: Damaged/Lost/Retired không được expose trong subset này.
- THE create SHALL khởi tạo OnHand và5tool pools về0, WACnull, statusActive, không InventoryMovement, không shared product. Fresh DB assertion chứng minh initial state; không thêm migration/domain factory/constraint mới.
- Tên local trùng được phép theo persistence hiện hữu; không tự thêm uniqueness hoặc lỗi duplicate-name.
- SQL rowVersion factory ban đầu rỗng. THE response SHALL đọc token sau UoW SaveChanges thành công bằng deferred getter theo ZoneDto/CreateZone pattern hoặc post-pipeline mapping tương đương. Không snapshot base64 rỗng trước commit, không SaveChanges thủ công hai lần. Create token phải khác rỗng và bằng token fresh DB reload.
- Query interface ở Application trả DTO; repository interface Domain trả entity; implementations Infrastructure. AutoMapper Entity→DTO chỉ thêm khi cần cho query ProjectTo hiện hữu; create deferred token không được biến thành eager mapping. Không thêm Application DI khi assembly scan đủ.

## 5. Audit và atomicity

- THE create SHALL thêm ChangeHistory `entityType=InventoryItem`, `action=Create`, đúng item.Id, changedBy từ JWT, actorTypeUser, time từ TimeProvider UTC.
- Snapshot tối thiểu các fields được tạo (name/type/unit/factor/package và orchard khi cần diễn giải ownership), oldValuesnull; không chứa token/secret hoặc IP. Client IP lấy `IClientIpProvider.ClientIp` và truyền duy nhất qua named argument `clientIp: clientIpProvider.ClientIp` vào `ChangeHistory.Create(...)`, lưu vào property/cột `ClientIp` hiện hữu (`ChangeHistory.cs:65,69–80`; configuration54–59). SHALL NOT sao chép IP vào NewValues/OldValues/Reason/ChangedFields hoặc metadata JSON khác: retention store chỉ null cột ClientIp (`AuditIpRetentionStore.cs:12–24`), không xóa JSON. Không parse header tùy ý; ADR022 nullable/retention30ngày/restricted access tiếp tục áp dụng. Không thêm migration hoặc policy IP mới.
- Item và audit SHALL thuộc cùng UoW/transaction hiện hữu. Không tự thêm transaction production/two-flush/global classifier.
- Rollback test SHALL fault trước commit thật và fresh context xác minh cả item lẫn audit không tồn tại. Hook SavedChanges sau commit không là proof; lỗi repository trước bất kỳ persistence nào đơn thuần cũng không thay bằng chứng rollback transaction nếu chưa có write để rollback. Dùng seam test hiện hữu, không thêm public business/test endpoint.

## 6. Kiểm chứng và nghiệm thu

Navigator nghiệm thu implementation ngày 2026-11-08; publication/CI/merge còn pending nên chưa task DONE. Evidence và lịch sử review lưu local, không upload raw logs:
- [x] Cả4endpoints đúng routes/IDs/status/Location/DTO và security metadata; ownership404 cho create/detail/list, thiếu/sai JWT401 và sai role403 theo pipeline.
- [x] Material/tool dùng factories đúng, local InputProductIdnull, zero state/WACnull/no movements, Trim/package whitespace và không nameunique; fresh DB proof.
- [x] Validation decimal bounds/meaningful precision/trailing zeros/default omitted/null explicit, name/package/unit required; strict JSON numeric và enum/page/search guards, không SQL exception cho invalidfactor.
- [x] Missing/inactive unit đúng404/400 và error catalog; orchard kiểm trướcunit, detail item scope404.
- [x] Query filter/statusnull/order/tie-break/pagination items+metadata đúng, không lẫn orchard và traversal đủtrang.
- [x] Create token base64 không rỗng bằng fresh SQL reload, cùng shape cho reads.
- [x] Audit đúng actor/time/IP/snapshot, sameUoW; precommit fault/fresh context chứng minh item+audit cùngrollback.
- [x] Build0warnings, applicable Domain/Application/Architecture/API tests pass; SQL thật cho cases cần persistence; business line>=80%, branch báo thật, không suppression/reduceassertion/retry-sleep để xanh.
- [ ] Generated OpenAPI khôngdrift; contract matrix/operation-ID registries cập nhật đúng4routes, không làm yếu independent oracle. Publication nguồn commit/schemahash/changelog cùngPR, CI/review/acceptance/merge xác minh, issue completion chỉ sau acceptance+merge.

Cơ sở: Domain528/Application1107/Architecture237 pass; feature SQL30/30 và contract/disk20/20 pass; generation hai lượt cùng SHA256d71c386a250b0effc6701ea1b2768259c6318478f68ca5e7918a5d7d7b7b88d3/1269464bytes; Application382/386lines44/50branches,query113/115lines9/10branches,controller36/36lines4/4branches. Không suy full repository SQL/retention job hoặc deployment/FE sync đã được kiểm.

Danh sách này cụ thể hóa yêu cầu review/issue, không cấp quyền chạy test. Evidence qua runner, tuần tự, log mới; trích Insert-Excerpts; finalCheck toolcuối. SQL cần slot riêng, không tự bật services hoặc chạm API FE. Worktree mới/build/test/Git cần Duyệt riêng trước thực thi.

## 7. Ngoài phạm vi

FullUC068; shared InputProduct mapping; update/retire/changeunit; receipt/purchase/stockadjustment/tool-state workflows; cost/WACreport; initialstock; recurring interval policy Issue36; CareTask implementation; FE/deployment/E2E; backgroundjobs/caching mới; migration/packages/rules/ADR/config/globalJSON changes. Không suy tạo item zero là đã mở luồng nhập kho/đặttrước đủtồn.

## 8. Câu hỏi và gate còn mở

Không còn câu hỏi business cần người dùng chọn trong4routes đã chốt. Review độc lập và correction audit IP hoàn tất ở mức thiết kế; Navigator snapshot16 trước approval, xác minh develop348f9eeb24e32494382db888d35b4ee4c5d4fc86 và tạo worktree D:/HQSCare_InventoryItem_Integration qua17. SPEC này chỉ mở subset API đã nêu, không thay approved Domain/Persistence SPEC. Implementation/build/test được giới hạn riêng trong Duyệt plan; SQL/runtime/restore/services và Git delivery chưa được cấp ở lượt thiết kế này. AC phía trên giữ chưa tick cho tới nghiệm thu thật.
