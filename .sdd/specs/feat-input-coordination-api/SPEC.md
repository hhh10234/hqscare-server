# SPEC — FE-01 Input Coordination API

> Version: 1.0.0 | Status: APPROVED | Ngày: 2026-11-09
> Người soạn: Codex, theo người dùng duyệt việc soạn đặc tả mới trong hội thoại.
> Quyền hiện tại: người dùng đã duyệt triển khai trong hội thoại, chốt 200 theo repo và thiết kế Q12, sau đó yêu cầu bắt đầu code. Approval thiết kế không phải nghiệm thu implementation/runtime. Các dependency nguồn danh mục/GAP chưa xác minh vẫn phải ghi đúng giới hạn, không được tự nhận đã giải quyết.
> Cập nhật quyết định Q12: người dùng chốt thiết kế kỹ thuật trong hội thoại ngày 2026-11-09; xem §6.1. Quyền triển khai đã được người dùng giao ở phiên trước; không yêu cầu duyệt lại quyết định đã chốt. Trạng thái tài liệu chưa thay cho việc hoàn tất các mục kiểm tra còn lại.
> Baseline source: HEAD `5ea9597061da9fb4c15d973d0cee397927a94047`.
> Plan: `.sdd/plans/2026-11-09-fe01-api-readiness.md`.

## 1. Bối cảnh và phạm vi

FE cần hoàn tất FE-01: quản lý đợt mua chung, đăng ký nhu cầu, tổng hợp, chốt mua và phân bổ, nhận hàng NCC, bàn giao, xác nhận thực nhận và tăng kho cá nhân. Hiện có Domain/Persistence và dashboard đọc số liệu; chưa có API thao tác FE-01. Bốn API local inventory hiện hữu được tái sử dụng.

Nguồn baseline là `.sdd/specs/feat-input-coordination/SPEC.md`, SPEC kho và code hiện tại. Chưa kiểm tra trực tiếp UC-014–UC-022/GBR/Proposal hay định nghĩa GAP-01/GAP-07. Các tham chiếu UC dưới đây kế thừa từ SPEC Domain, không phải chứng nhận đã đối chiếu bản gốc.

Tài liệu này không sửa hiệu lực SPEC Domain. Người dùng đã chuyển từ duyệt soạn sang duyệt triển khai và chốt kỹ thuật; chỉ ghi nhận approval đó, không tự nghiệm thu. Các mâu thuẫn mới với SPEC Domain/kho phải ghi Issues và xử lý theo chính sách; không suy approval này cho phép sửa policy, package hoặc migration đã commit.

Phạm vi kỹ thuật: Application CQRS, queries/repositories, controllers, validation/error catalogs, audit/UoW, persistence/concurrency mới cần thiết, OpenAPI/changelog, tests và tài liệu bàn giao FE. Không thêm package.

    ## 2. Actor và quyền

| Actor                              | Quyền                                                                                                                                                            |
| ---------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| CooperativeRepresentative          | Xem dữ liệu điều phối HTX; tạo/công bố đợt; xem nhu cầu từng vườn; chốt mua/phân bổ; ghi nhận NCC giao; lập/xem phiếu bàn giao.                                  |
| OrchardOwner                       | Xem đợt công bố; đăng ký/sửa/rút nhu cầu của vườn mình; xem phân bổ của mình; xem/xác nhận phiếu bàn giao cho vườn mình; chọn/tạo trước inventory item của mình. |
| Supplier, Anonymous, các role khác | Không được thao tác FE-01. Không có supplier portal.                                                                                                             |

- THE hệ thống SHALL lấy actor từ ICurrentUser với JWT hợp lệ; không bind actor/ConfirmedBy/ConfirmedAt/audit từ request.
- THE hệ thống SHALL kiểm quyền target orchard và item riêng, kể cả ID nằm trong body/route. Target vườn của HTX không được trở thành actor audit.
- WHERE orchard/demand/handover/inventory item riêng không thuộc owner, THE hệ thống SHALL trả 404; không dùng 403 tiết lộ bản ghi tồn tại.
- WHERE chưa xác thực, THE hệ thống SHALL trả 401; WHERE role không được phép, SHALL trả 403. HTX xem scope điều phối không được suy ra quyền truy cập API kho riêng của owner.
- Owner không được xem danh sách nhu cầu/phân bổ chi tiết của vườn khác qua query filter. Số liệu tổng hợp cấp campaign cần chính sách riêng tại §9.

## 3. Hợp đồng HTTP đề xuất

Tên operationId là mục tiêu contract. Sau khi duyệt, mọi thay đổi phải qua API-CHANGELOG và OpenAPI. Route có Guid constraint theo pattern repo, bảng bỏ constraint để dễ đọc.

### 3.1. Danh mục và đọc

| Method / route                                                         | operationId                          | Kết quả 200                                                              |
| ---------------------------------------------------------------------- | ------------------------------------ | ------------------------------------------------------------------------ |
| GET `/api/input-products`                                              | InputProducts_GetPaged               | PaginatedList<InputProductDto>                                           |
| GET `/api/input-products/{id}`                                         | InputProducts_GetById                | InputProductDto                                                          |
| GET `/api/input-campaigns`                                             | InputCampaigns_GetPaged              | PaginatedList<InputCampaignSummaryDto>                                   |
| GET `/api/input-campaigns/{id}`                                        | InputCampaigns_GetById               | InputCampaignDetailDto, không nhét collection tăng trưởng không giới hạn |
| GET `/api/input-campaigns/{id}/items`                                  | InputCampaigns_GetItemsPaged         | PaginatedList<CampaignItemDto>                                           |
| GET `/api/input-campaigns/{id}/my-demands`                             | InputDemands_GetMinePaged            | PaginatedList<InputDemandDto>, chỉ các vườn của actor                    |
| GET `/api/input-campaigns/{id}/demands`                                | InputDemands_GetPaged                | PaginatedList<InputDemandDto>, HTX                                       |
| GET `/api/input-campaigns/{id}/demand-summary`                         | InputCampaigns_GetDemandSummaryPaged | PaginatedList<CampaignItemBalanceDto>, HTX                               |
| GET `/api/input-campaigns/{id}/allocations`                            | InputDemands_GetAllocationsPaged     | PaginatedList<InputDemandDto>, HTX                                       |
| GET `/api/input-campaigns/{id}/supplier-deliveries`                    | SupplierDeliveries_GetPaged          | PaginatedList<SupplierDeliverySummaryDto>, HTX                           |
| GET `/api/input-campaigns/{id}/supplier-deliveries/{deliveryId}`       | SupplierDeliveries_GetById           | SupplierDeliveryDetailDto, HTX                                           |
| GET `/api/input-campaigns/{id}/supplier-deliveries/{deliveryId}/lines` | SupplierDeliveries_GetLinesPaged     | PaginatedList<SupplierDeliveryLineDto>, HTX                              |
| GET `/api/input-handovers`                                             | InputHandovers_GetPaged              | PaginatedList<InputHandoverSummaryDto>, HTX hoặc owner theo scope        |
| GET `/api/input-handovers/{id}`                                        | InputHandovers_GetById               | InputHandoverDetailDto                                                   |
| GET `/api/input-handovers/{id}/lines`                                  | InputHandovers_GetLinesPaged         | PaginatedList<InputHandoverLineDto>                                      |

- GET SHALL không mutate dữ liệu. Dashboard hiện hữu không thay thế các routes này và không bị đổi shape trong feature này.
- Mọi list SHALL có pageNumber mặc định 1, pageSize mặc định 20, miền 1–100; không clamp input sai. Format items + metadata theo Constitution.
- InputProducts filter searchTerm/status/category; searchTerm tối đa 100, category tối đa 50. Sort ProductName ASC, Id ASC. Field tìm kiếm cụ thể được chốt cùng oracle query trước code.
- My-demands/demands/allocations và handovers dùng ID vườn để chọn/lọc và tên để hiển thị; không công khai mã vườn.
- Campaigns filter searchTerm/status/mode, sort CreatedAt DESC, Id DESC. Owner không thấy Draft; detail Draft cho owner trả 404.
- Demands/allocations filter campaignItemId/targetOrchardId; owner không thể mở rộng scope bằng filter. Sort Id ASC. Items và summary sort Id ASC. Handover/delivery sort CreatedAt DESC, Id DESC; lines sort Id ASC.
- Handover list filter campaignId/targetOrchardId/status. Supplier list nằm dưới campaign, filter ngày chưa đưa vào baseline.
- THE hệ thống SHALL tính aggregate tại DB trước materialize, không cộng tổng từ một trang dữ liệu và không cắt ngầm detail ở 20 dòng. Collections có endpoint lines/items riêng.
- MemberOrchards, Units, inventory-items list/detail/create local SHALL reuse API hiện hữu; quyền và filter của chúng cần integration test chứng minh đủ use case FE-01.

### 3.2. Commands

| Method / route                                               | operationId                    | Body chính                                                                                          | Thành công đề xuất                                       |
| ------------------------------------------------------------ | ------------------------------ | --------------------------------------------------------------------------------------------------- | -------------------------------------------------------- |
| POST `/api/input-campaigns`                                  | InputCampaigns_Create          | campaignName, mode, supplierArrangement, registrationDeadline, deliveryWindowNote?, notes?, items[] | 201 + Location detail + ResourceCreatedDto               |
| POST `/api/input-campaigns/{id}/publish`                     | InputCampaigns_Publish         | expectedVersion                                                                                     | 200, body rỗng                                           |
| POST `/api/input-campaigns/{id}/demands`                     | InputDemands_Register          | targetOrchardId, campaignItemId, requestedQuantity                                                  | 201 + Location my-demands có filter + ResourceCreatedDto |
| PUT `/api/input-campaigns/{id}/demands/{demandId}`           | InputDemands_Update            | requestedQuantity, reason, expectedVersion                                                          | 200, body rỗng                                           |
| POST `/api/input-campaigns/{id}/demands/{demandId}/withdraw` | InputDemands_Withdraw          | reason, expectedVersion                                                                             | 200, body rỗng                                           |
| POST `/api/input-campaigns/{id}/confirm-purchase`            | InputCampaigns_ConfirmPurchase | expectedVersion, items[]                                                                            | 200, body rỗng                                           |
| PUT `/api/input-campaigns/{id}/allocations`                  | InputDemands_SetAllocations    | expectedVersion, reason, allocations[]                                                              | 200, body rỗng                                           |
| POST `/api/input-campaigns/{id}/supplier-deliveries`         | SupplierDeliveries_Create      | expectedVersion, deliveryReference, deliveryDate, note?, confirmedExcess, lines[]                   | 201 + Location detail + ResourceCreatedDto               |
| POST `/api/input-campaigns/{id}/handovers`                   | InputHandovers_Create          | expectedVersion, targetOrchardId, handoverCode, handoverDate, notes?, lines[]                       | 201 + Location detail + ResourceCreatedDto               |
| POST `/api/input-handovers/{id}/confirm`                     | InputHandovers_Confirm         | expectedVersion, lines[]                                                                            | 200, body rỗng                                           |

- ResourceCreatedDto đề xuất gồm id: Guid. Các command thành công chỉ trả sau UoW commit; FE GET lại detail/list/kho. expectedVersion và Location cho demand phải chốt tại §9 trước code.
- Create campaign item: inputProductId, unitId, estimatedUnitPrice, offeredQuantity?. Đề xuất 1–100 dòng/create; tạo Draft và items atomic. Không thêm sửa/xoá draft trong baseline.
- Confirm-purchase item: campaignItemId, purchasedQuantity, unitPrice, supplierReference, expectedDeliveryDate. SHALL gửi đủ chính xác mọi item của campaign, không duplicate/unknown/missing item.
- Allocation entry: demandId, allocatedQuantity. Đề xuất patch batch tối đa 100 entries, các demand không gửi giữ nguyên; server kiểm tổng toàn bộ cùng item. Không zero những demand nằm ở trang khác. Một batch lỗi rollback toàn bộ.
- Supplier line: campaignItemId, receivedQuantity, note?. Handover line: campaignItemId, handoverQuantity. Đề xuất 1–100 dòng, không duplicate item trong phiếu.
- Confirm line: handoverLineId, receivedQuantity, discrepancyReason?, inventoryItemId?, expectedInventoryVersion?. SHALL gửi đúng một entry cho mọi dòng phiếu; receivedQuantity > 0 bắt buộc mapping và version kho, = 0 không bắt buộc mapping và không phát sinh movement.
- API SHALL không nhận priorReceived/remainingAllocation/availableStock/tổng nhu cầu/tổng phân bổ từ FE làm dữ liệu tin cậy.

## 4. Yêu cầu chức năng và bất biến

### 4.1. Đợt mua và nhu cầu

- THE hệ thống SHALL giữ đúng modes DemandCollection/QuantityLimitedOffer và status Draft/Open/RegistrationClosed/Purchased.
- WHEN tạo Draft, SHALL kiểm inputProduct/unit tồn tại, Active và mode/item rules. CampaignName 1–200, SupplierArrangement 1–250, DeliveryWindowNote tối đa 500, Notes tối đa 1000; trim trước kiểm giá trị nghiệp vụ.
- WHEN publish, SHALL có ít nhất một item và registrationDeadline > ngày VN hiện tại. Không tự thêm đóng sớm/Completed/Cancelled.
- WHEN đăng ký/sửa/rút, SHALL là owner của target orchard và campaign Open, ngày VN hiện tại <= deadline. Trạng thái/điều kiện orchard Active cần reviewer xác nhận theo nguồn.
- THE hệ thống SHALL giữ một demand hoạt động cho mỗi cặp (MemberOrchardId, CampaignItemId); requestedQuantity > 0 với demand hoạt động. Race đăng ký không được tạo hai nhu cầu.
- WHEN sửa/rút, SHALL ghi OldValue/NewValue/Reason và actor trong ChangeHistory cùng transaction. Cách soft delete/restore cần duyệt tại §9.

### 4.2. Chốt mua và phân bổ

- WHEN chốt mua, SHALL đã quá hạn đăng ký và tuân thủ bước RegistrationClosed trước Purchased. GET không tự đóng đăng ký. Cơ chế đóng được đề xuất tại §9.
- THE hệ thống SHALL chấp nhận purchasedQuantity >= 0 và unitPrice >= 0, bắt buộc supplierReference/expectedDeliveryDate theo baseline; ngày giao dự kiến quá khứ chưa được tự thêm luật từ chối nếu nguồn không yêu cầu.
- WHEN purchasedQuantity == tổng requestedQuantity hoạt động của item, SHALL auto-allocate đúng requested cho từng demand; khi khác, SHALL giữ trạng thái chưa phân bổ rõ bằng null và HTX phân bổ thủ công.
- THE hệ thống SHALL cho allocatedQuantity = 0, cấm âm và tổng allocated > purchased. Không dùng client total hoặc chỉ cộng trang hiện tại.
- WHERE context khác campaign/item hoặc thiếu một phần context cần kiểm invariant, SHALL từ chối toàn bộ trước commit.
- WHEN sửa phân bổ sau có handover, SHALL không giảm dưới tổng đã bàn giao theo đề xuất §9; đây chưa phải nghiệp vụ đã được duyệt.

### 4.3. Giao nhận

- WHEN tạo supplier delivery, SHALL thuộc campaign Purchased; receivedQuantity > 0; hỗ trợ nhiều phiếu. Tổng đã nhận loại trừ phiếu hiện tại để không cộng trùng.
- WHERE tổng nhận > purchased, SHALL yêu cầu đồng thời root note có nội dung và confirmedExcess=true của HTX; không lấy note thay xác nhận.
- WHEN lập handover, SHALL là Purchased, target orchard hợp lệ, mọi item thuộc campaign và có allocation cho đúng vườn. HandoverQuantity > 0, không vượt allocation còn lại hoặc supplier stock chưa bàn giao.
- WHEN confirm, SHALL chỉ owner của target orchard và phiếu WaitingForConfirmation; receivedQuantity >= 0, khác handoverQuantity phải có discrepancyReason. Baseline không đặt receivedQuantity <= handoverQuantity; nhận nhiều hơn vẫn cần reason.
- WHEN confirm thành công, SHALL lưu ConfirmedBy từ actor, ConfirmedAt UTC từ TimeProvider và status Confirmed; mappings và số thực nhận được lưu để truy vết.
- THE hệ thống SHALL không ghi kho hai lần khi confirm lặp hoặc đồng thời. Đề xuất request sau nhận 409, UI GET lại phiếu; không giả vờ trả thành công cho payload khác.
- THE hệ thống SHALL không tự tạo item kho; owner chọn item có sẵn hoặc gọi API tạo trước theo rule mapping đã duyệt. Không tự thay contract local-create InputProductId=null.

### 4.4. Kho và giá vốn

- THE hệ thống SHALL commit phiếu confirm + movements + tồn/giá vốn + audit trong cùng DB transaction. Không dùng eventual consistency cho tăng kho trong baseline này.
- THE hệ thống SHALL đọc dữ liệu unit/factor/price và ownership từ server, không nhận conversion factor tự do từ body confirm.
- receivedQuantity=0 SHALL không gọi RecordStockReceipt, không tạo movement giả và không thay tồn/giá vốn; phiếu vẫn Confirmed với reason.
- unitPrice=0 SHALL được hỗ trợ sau khi scope bảo trì kho được duyệt; không chặn vật tư miễn phí trên FE để né lỗi hiện tại của RecordStockReceipt.
- Đề xuất mapping v1: chỉ nhận stockUnitId == campaignItem.unitId; receivedQuantity được hiểu là stock quantity và đơn giá campaign là giá trên stock unit đó. Không suy unit từ InputProduct.PurchasePackage là text. Contract nhập kho stock-unit mới hoặc phép chuyển sang package phải được thiết kế/duyệt cùng thay đổi kho; chưa coi công thức wrapper là giải pháp đã hoàn tất.
- Đề xuất chỉ map ConsumableMaterial Active thuộc đúng vườn. Khi một phiếu nhiều dòng map vào cùng inventory item, server nhóm cập nhật và bảo vệ tổng; item khác InputProduct/khác quy cách chưa có rule tự hợp nhất, xem §9.

## 5. Dữ liệu và contract FE

- InputProductDto: id, productName, category, purchasePackage, brand?, manufacturer?, activeIngredient?, status. Không bịa Code/UnitId/ConversionFactor chưa có trên entity.
- Campaign summary/detail: id, campaignName, mode, storedStatus, effectiveStatus (nếu duyệt §9), registrationDeadline, supplierArrangement, deliveryWindowNote?, notes?, version, serverBusinessDate; detail không trả thông tin vườn khác.
- CampaignItemDto: id, inputProductId/name, unitId/code/name, estimatedUnitPrice, offeredQuantity?, purchasedQuantity?, unitPrice?, supplierReference?, expectedDeliveryDate?. Giá trị null phân biệt chưa chốt với số 0 đã chốt.
- InputDemandDto: id, campaignItemId, targetOrchardId, orchardName, requestedQuantity, allocatedQuantity?, registrationDate, version; biểu diễn withdrawal chờ §9.
- CampaignItemBalanceDto: item/product/unit, requestedTotal, allocatedTotal, purchasedQuantity?, supplierReceivedTotal, handedOverTotal, confirmedReceivedTotal, unallocatedQuantity?, remainingSupplierStock. Tổng thực nhận và tổng bàn giao là hai đại lượng độc lập.
- Đề xuất remainingSupplierStock = supplierReceivedTotal - tổng HandoverQuantity mọi phiếu pending/confirmed; remainingAllocation = allocatedQuantity - tổng HandoverQuantity cho vườn/item. Thực nhận thiếu/0 không tự trả lại allocation hoặc HTX stock. Luồng xử lý thiếu cần người dùng xác nhận giới hạn tại §9.
- Delivery DTO: id, campaignId, reference/date/note, lineCount. Line DTO có id, campaignItemId, receivedQuantity, note và thông tin product/unit để hiển thị.
- Handover DTO: id, campaignId, targetOrchardId, orchardName, handoverCode/date/notes, status, confirmedBy?, confirmedAt?, version, lineCount. Line DTO có item/product/unit, handoverQuantity, receivedQuantity?, discrepancyReason?, mappedInventoryItemId? và snapshot quy đổi sau confirm.
- InventoryItemDto hiện có chưa trả InputProductId/WeightedAverageCost; baseline FE kiểm số tồn bằng API hiện có. Nếu cần giá vốn/link trong UI hoặc filter mapping, phải duyệt mở rộng contract riêng và ghi breaking/addition rõ, không giả định field đã tồn tại.
- Money decimal(18,2), quantity/factor/WAC decimal(18,4) theo ADR-019. Validator kiểm overflow và meaningful precision, không round input âm thầm; JSON number strict. Ngày DateOnly dạng YYYY-MM-DD, thời điểm UTC ISO 8601; business date VN từ TimeProvider.
- Enum public đề xuất giữ biểu diễn string theo convention OpenAPI hiện tại; schema chốt bằng generated contract, không bắt FE hard-code số enum.
- Version là opaque base64 token của SQL Server rowversion (8 byte). expectedVersion bắt buộc với command có trong bảng; không tái dùng rowVersion của child làm chứng cứ bảo vệ tổng toàn aggregate. Quy tắc nguồn token và serialization được chốt tại §6.1.
- Giới hạn text chưa có trong bảng SHALL lấy từ config/domain hiện hữu và được kê đầy đủ trong contract matrix trước APPROVED; không để SQL exception thay validation.

## 6. Lỗi, concurrency và audit

- Mọi lỗi SHALL trả application/problem+json theo pipeline RFC9457 hiện có, có errorCode/traceId; validationErrors dùng camelCase và index dòng. String message tiếng Anh.
- 400: enum/number/date/page/body sai; quantity/precision/bounds sai; duplicate/missing lines; invariant nghiệp vụ không thoả; excess chưa note/confirm; thiếu discrepancy; mapping unit/type/status không hợp lệ.
- 401/403: auth/role; 404: resource không tồn tại, ownership/scope sai, item không thuộc target campaign theo catalog được duyệt; 409: state transition/concurrency/duplicate demand/confirm lặp. Không tự đổi status của error catalog hiện hữu.
- Reuse catalog Domain InputCampaign/CampaignItem/InputDemand/SupplierDelivery/InputHandover/InventoryItem. Mã mới như concurrency/mapping/withdrawal SHALL được kê chính xác trong matrix trước APPROVED, có validation code `{Aggregate}.{Field}.{Rule}`; không dùng string ad hoc.
- THE hệ thống SHALL bảo vệ server-side tổng demand/allocation/supplier receipts/handovers và inventory khi các request đồng thời. Check số lượng trong memory sau read không đủ.
- Đề xuất mọi command FE-01 viết theo campaign scope phải phối hợp cùng một cơ chế serialization/optimistic version tại DB, còn confirm bảo vệ cả handover và stock items. Khóa/version phải được kiểm/giữ trong transaction bao phủ read-check-write, kể cả command đăng ký không có expectedVersion. Infrastructure-only, không leak EF vào Application.
- Concrete adapter, lock ordering (campaign rồi item IDs theo thứ tự ổn định), timeout/conflict mapping và schema version SHALL được review trước code; không chọn một extension framework hoặc transaction riêng khi chưa xem UoW hiện tại.
- Audit SHALL ghi actor/action/UTC/client IP theo ADR-021/022 hiện hành, cùng transaction; withdrawal không hard delete. Reuse retention/security hiện có, không nhân đôi cơ chế audit theo gap cũ trong Domain SPEC.
- Không retry tự động non-idempotent create nếu client mất response; FE reload tra cứu trước. HandoverCode unique theo model hiện tại; idempotency cho supplier create và các create khác cần §9 quyết định, không dùng DeliveryReference làm unique khi nguồn chưa quy định.

### 6.1. Q12 — thiết kế kỹ thuật người dùng đã chốt

Quyết định: giữ cơ chế UoW hiện hữu; thêm transaction scope riêng cho các command FE-01 theo pattern PublicationTransactionBehaviour/PublicationTransactionManager. Không đưa EF/SQL vào Domain/Application và không đổi transaction của các feature khác. Không thêm package, Redis hoặc Idempotency-Key.

**Contract chung:** queries 200 + DTO; creates 201 + Location + `{ id }`; các command còn lại 200 body rỗng. List mặc định pageNumber=1/pageSize=20, pageSize 1–100. Mỗi write collection 1–100 dòng. Create campaign tối đa 100 items; confirm purchase phải gửi đúng toàn bộ items đã tạo. Allocation là patch, không đặt 0 cho các dòng không gửi. Không giảm size page ở server hoặc cắt ngầm dòng detail.

**Token:** campaign, demand và handover bổ sung RowVersion bằng migration mới. Token invalid base64/sai 8 byte trả 400 qua validator; token đúng định dạng nhưng stale trả 409 Common.ConcurrencyConflict. API không dùng token làm bằng chứng quyền.

| Command                                                                               | expectedVersion đối chiếu với                                                                        |
| ------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------- |
| Publish, confirm-purchase, set-allocations, create-supplier-delivery, create-handover | RowVersion của campaign từ campaign detail/summary                                                   |
| Update/withdraw demand                                                                | RowVersion của đúng demand từ my-demands                                                             |
| Confirm handover                                                                      | RowVersion của đúng handover từ detail                                                               |
| Register demand                                                                       | Không yêu cầu token client; server luôn khóa campaign rồi kiểm trạng thái/deadline/unique/tổng       |
| Stock items trong confirm                                                             | expectedInventoryVersion từng item từ API inventory hiện hữu; các dòng cùng item phải gửi cùng token |

Mỗi command thay đổi dữ liệu FE-01 trong một campaign SHALL tăng một CoordinationRevision trên campaign đúng một lần trong cùng transaction; việc update này làm SQL đổi RowVersion, kể cả command chỉ thêm/sửa child. Revision là bộ đếm kỹ thuật có ý nghĩa cho thay đổi phối hợp, không dùng audit timestamp giả để ép token đổi. Create campaign khởi tạo revision=0; request thất bại không tăng revision. Không dùng ngày hệ thống hoặc random token thay DB rowversion.

**Transaction và khóa:**

1. Sau validation, transaction behaviour bọc ngoài UnitOfWorkBehaviour mở transaction bằng adapter Infrastructure; dùng parameterized `UPDLOCK, HOLDLOCK` trên hàng campaign, giữ đến commit/rollback theo pattern publication hiện có. Khóa phải được lấy trước mọi read trạng thái/tổng dùng để ra quyết định. Mọi command viết trong cùng campaign phải tuân thủ, không có đường ghi bỏ qua khóa.
2. Command chỉ biết demand/handover ID được resolve campaign ID bằng truy vấn ID trước, sau đó khóa campaign và reload/recheck đúng parent + ownership trong transaction. Không dùng dữ liệu resolve trước khóa để ra quyết định hoặc làm lộ tài nguyên.
3. Sau khi khóa, đọc dữ liệu mới, kiểm scope/ownership rồi token, deadline và tổng; apply domain methods; tăng CoordinationRevision; track audit cùng DbContext. Không trả entities qua command/query.
4. Confirm handover sử dụng thứ tự cố định campaign trước, sau đó load inventory IDs theo thứ tự tăng. Inventory có optimistic rowversion bảo vệ cả writer từ feature khác không khóa campaign. Nhiều dòng map cùng item phải cập nhật chung một tracked entity, không load/lưu trong vòng lặp repository.
5. UoW gọi SaveChanges đúng một lần, sau đó transaction scope commit. Lỗi handler/save/commit hoặc cancellation phải rollback và dispose; không phát security side effects/domain events trước outer commit. Cần kiểm thứ tự dispatch hiện hữu khi tích hợp; không tuyên bố SaveChanges đồng nghĩa outer transaction đã commit.
6. Lock wait timeout/deadlock được adapter phân loại tường minh và trả 409 Common.ConcurrencyConflict, không catch mọi SqlException thành conflict. Không retry command tự động; mất kết nối/bug/commit outcome không xác định không giả thành success.

Khóa campaign bảo vệ tổng và trạng thái; token bảo vệ thao tác trên snapshot cũ của FE. Không coi chỉ thêm RowVersion là đã giải quyết write skew giữa các child rows. Confirmation cạnh tranh trên hai campaign cùng inventory phải có một request conflict/rollback nếu dùng cùng inventory version; không mất cập nhật kho.

**Error contract chung và giới hạn:**

| Điều kiện                                                            | HTTP / errorCode                                                                                                                          |
| -------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| Thiếu/sai xác thực; sai role                                         | 401/403 theo catalog/pipeline auth hiện hữu                                                                                               |
| Campaign/item/demand/receipt/handover không tồn tại hoặc ngoài scope | 404, tương ứng InputCampaign.NotFound / CampaignItem.NotFound / InputDemand.NotFound / SupplierDelivery.NotFound / InputHandover.NotFound |
| Target orchard hoặc inventory item của owner không hợp lệ/khác owner | 404, MemberOrchard.NotFound / InventoryItem.NotFound sau kiểm scope theo pattern repo                                                     |
| Token stale hoặc conflict lưu DB, lock timeout/deadlock đã nhận diện | 409 Common.ConcurrencyConflict                                                                                                            |
| Đăng ký demand trùng bản ghi hoạt động                               | 400 InputDemand.DemandAlreadySubmitted theo catalog Domain hiện hữu; không tự đổi thành 409                                               |
| Campaign không Open / quá hạn / chưa đủ điều kiện chốt mua           | 400 InputCampaign.CampaignNotOpen / InputCampaign.RegistrationDeadlineExpired / InputCampaign.CampaignNotReadyForPurchase                 |
| NCC nhận thừa thiếu note / thiếu xác nhận riêng                      | 400 SupplierDelivery.ExcessDeliveryNoteRequired / SupplierDelivery.ExcessReceiptConfirmationRequired                                      |
| Bàn giao vượt hạn mức / hàng thực có                                 | 400 InputHandover.HandoverExceedsAllocation / InputHandover.HandoverExceedsAvailableStock                                                 |
| Thiếu hoặc âm số thực nhận / thiếu lý do chênh lệch                  | 400 InputHandover.ReceivedQuantityRequired / InputHandover.DiscrepancyReasonRequired                                                      |
| Confirm phiếu đã Confirmed                                           | 409 InputHandover.AlreadyConfirmed, mã Conflict mới riêng; giữ nguyên 400 của InputHandover.InvalidHandoverStatus hiện hữu                |
| Mapping khác unit/type hoặc inventory Retired                        | 400 InputHandover.IncompatibleInventoryItem, mã Validation mới                                                                            |
| Giảm allocation dưới tổng đã bàn giao                                | 400 InputDemand.AllocationBelowHandedOverQuantity, mã Validation mới                                                                      |
| Vượt tổng offered của mode giới hạn                                  | 400 InputDemand.RequestExceedsOfferedQuantity, mã Validation mới                                                                          |

Mã mới phải được khai báo trong catalog Domain với ErrorMetadata và test contract, không viết literal tại handler. Validation codes ở Application theo `{Aggregate}.{Field}.{Rule}`: Required, TooLong, InvalidValue, OutOfRange, InvalidFormat, Duplicate theo loại lỗi; index dòng ở field path. Token cần `InvalidFormat`, duplicate IDs cần `Duplicate`; mã cụ thể được khai báo hằng số theo property của mỗi command.

Text limits bám config hiện tại: campaignName 200; supplierArrangement 250; deliveryWindowNote 500; campaign notes 1000; supplierReference 100; deliveryReference 100; supplier root note 1000; supplier line note 500; handoverCode 50; handover notes 500; discrepancyReason 500. Reason sửa/rút/phân bổ bắt buộc, tối đa 500. Các field bắt buộc không được whitespace sau trim. SearchTerm tối đa 100, category filter tối đa 50. Không thêm uniqueness cho deliveryReference vì nguồn chưa quy định; unique handoverCode giữ nguyên.

**FE khi conflict:** hiển thị thông báo dịch từ errorCode, tải lại campaign/demand/handover và inventory liên quan, để người dùng xem và gửi lại chủ động. Không replay payload cũ tự động. Các create mất response phải tra cứu trước khi người dùng chọn tạo lại; v1 chưa bảo đảm exactly-once create.

**Kiểm chứng bắt buộc:** chạy SQL integration với hai request cạnh tranh trên cùng campaign (allocation/handover), hai campaign cùng inventory và hai confirm cùng phiếu; chứng minh không vượt tổng, không lost update hoặc movement kép. Fault trước outer commit sau khi có write, fresh context xác minh rollback tất cả dữ liệu/audit. Chưa có kết quả kiểm thử thì chưa nghiệm thu Q12 ở mức implementation.

## 7. Tiêu chí nghiệm thu

- [ ] AC01: create/publish hai modes; item/unit inactive/missing/duplicate sai bị từ chối; một item lỗi rollback cả create; owner không thấy Draft.
- [ ] AC02: owner chỉ đăng ký vườn mình; foreign target/demand trả 404; duplicate và race register không tạo nhu cầu trùng.
- [ ] AC03: sửa/rút/đăng ký lại đúng quyết định đã duyệt; quá hạn ngày VN bị chặn; audit/history cùng transaction.
- [ ] AC04: GET không mutate; close khi deadline qua và confirm purchase theo cơ chế duyệt, không đóng sớm; boundary hôm nay/ngày mai test qua TimeProvider.
- [ ] AC05: mua đúng tổng auto-allocate; mua ít/nhiều cho manual; allocated 0 hợp lệ; purchased/price 0 hợp lệ; batch lỗi không lưu một phần.
- [ ] AC06: concurrent allocation không vượt purchased, sửa khi có handover không phá allocation bound; không mất thay đổi do client stale version.
- [ ] AC07: nhiều phiếu NCC không cộng trùng; received<=0 bị chặn; excess chỉ hợp lệ khi note và explicit confirmation; race không bỏ qua excess guard.
- [ ] AC08: handover không vượt allocation hoặc supplier stock; item khác campaign bị chặn; hai create cạnh tranh không vượt tổng.
- [ ] AC09: owner confirm đủ dòng, thiếu/duplicate/foreign line bị chặn; discrepancy bắt buộc khi khác số giao; nhận 0 không tạo movement.
- [ ] AC10: mapping inventory của vườn khác trả 404; unit/type/status sai bị chặn; tạo trước bằng API kho hiện hữu rồi confirm thành công theo rule mapping.
- [ ] AC11: giá 0 và quy đổi cho kết quả tồn/WAC đúng bằng fresh context; không round số lượng âm thầm; nhiều dòng cùng stock item không mất cập nhật.
- [ ] AC12: confirm lặp/đồng thời không ghi kho hai lần; lỗi trước commit sau persistence write rollback phiếu/movements/stock/audit; không dùng lỗi sau commit làm chứng minh rollback.
- [ ] AC13: list hơn 20 dòng và nhiều trang duyệt đủ không trùng/bỏ sót; filters không mở rộng quyền; totals không chỉ cộng trang; owner không nhìn demand vườn khác.
- [ ] AC14: mọi operation/schema/errors/status/Location theo contract matrix; FE generate client từ OpenAPI, không viết type tay; 401/403/404/409/validation UI có kịch bản.
- [ ] B6 (AC13/14): kiểm JSON list/detail và schema lồng; giữ phân trang, `version`, `unitCode` và `handoverCode`, không trả `orchardCode`.
- [ ] AC15: build 0 warnings, NUnit + ArchitectureTests + SQL integrations pass; coverage business mới >=80%; evidence runner/excerpts/finalCheck đúng policy; không claim deployment/CI/FE E2E khi chưa chạy.

## 8. Ngoài phạm vi

- Supplier portal, thanh toán/công nợ, hoàn tiền, upload file, export/report mới, notification, cancel/complete campaign, chỉnh/xoá phiếu đã ghi nhận.
- Toàn bộ inventory module, thay đổi local inventory-create ngầm, UI giá vốn khi chưa yêu cầu; mapping khác đơn vị nếu v1 same-unit được duyệt.
- Scheduler/cache/Redis TTL mới, package mới, sửa migrations cũ hoặc chính sách. Nếu chọn scheduler tại §9, cần sửa scope bản nháp trước duyệt.
- Cơ chế claim đã xử lý đủ GAP-01/GAP-07 khi chưa có định nghĩa gốc; tự đóng discrepancy hoặc phát sinh hàng hoàn về HTX từ số vườn nhận thiếu.

## 9. Quyết định và phụ thuộc

Các phương án Q02–Q10 đã được người dùng duyệt triển khai, với Q12 được chốt riêng và cụ thể hoá tại §6.1. Các dòng giữ nguyên lý do/tác động để triển khai và kiểm thử. Q11 là dependency danh mục vận hành, chưa chứng minh đã có người cấp dữ liệu; read API không có quyền tự thêm cơ chế seed production. GAP nguồn chưa xác minh vẫn giữ nguyên.

| ID                     | Câu hỏi / đề xuất để duyệt                                                                                                                                                   | Tác động                                                                                                                                                     |
| ---------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Q01 — đã xác nhận      | Người dùng đã duyệt giao soạn API SPEC mới với SPEC hiện tại làm baseline; GAP-01/07 giữ chưa xác minh.                                                                      | Không hỏi lại quyền soạn/baseline; chỉ khẳng định coverage theo baseline, không chứng nhận nguồn gốc nghiệp vụ.                                              |
| Q02                    | QuantityLimitedOffer: đề xuất chặn tổng demand hoạt động vượt OfferedQuantity ở register/update, kể cả concurrent.                                                           | Cần xác nhận business; có thể cần bổ sung Domain invariant.                                                                                                  |
| Q03                    | Đề xuất không thêm scheduler: GET trả storedStatus và effectiveStatus theo ngày; confirm-purchase tự close quá hạn rồi purchase trong cùng transaction.                      | Nếu lỗi purchase, close cũng rollback; storedStatus có thể Open dù effective RegistrationClosed. Cần owner hiểu hai trạng thái; không sửa im lặng status cũ. |
| Q04                    | Đề xuất withdraw soft delete demand, restore cùng ID khi đăng ký lại, reset dữ liệu phân bổ nếu còn trong Open; audit giữ lịch sử.                                           | Cần thiết kế DeletedAt/query filter và uniqueness; không tự đổi Domain SPEC hoặc migration cũ.                                                               |
| Q05                    | Đề xuất cho sửa allocation sau handover, nhưng không giảm dưới tổng HandoverQuantity đã lập.                                                                                 | Không phải dưới thực nhận; phiếu pending cũng chiếm hạn mức.                                                                                                 |
| Q06                    | Đề xuất nhận thiếu/0 chỉ ghi discrepancy, không tự hoàn tồn HTX hoặc mở lại hạn mức giao.                                                                                    | Nếu bắt buộc giao bù/return/reconcile để hoàn thành FE-01, phải đặc tả luồng bổ sung trước duyệt.                                                            |
| Q07                    | Đề xuất v1 chỉ map ConsumableMaterial Active cùng StockUnit với CampaignItem.Unit; cho map local item do owner chọn, không tự tạo/link InputProduct; khác đơn vị bị từ chối. | Cần xác nhận không làm thiếu use case; trộn nhiều vật tư chuẩn vào một local item cần policy nhận diện rõ.                                                   |
| Q08                    | Đề xuất mở scope bảo trì kho cho stock-unit receipt và giá 0, bảo toàn WAC/rounding, không đổi ngầm semantic package receipt cũ.                                             | Cần review API/domain/storage movement và audit, kế hoạch riêng nếu thay rule kho hiện hữu.                                                                  |
| Q09                    | Đề xuất confirm lặp trả 409; không thêm Idempotency-Key/cache. Chốt cách retry create khi response bị mất.                                                                   | Nếu cần retry-safe create, phải bổ sung persisted request identity/schema trước code; chưa tuyên bố chống duplicate creates.                                 |
| Q10                    | Đề xuất owner chỉ thấy campaign/items công bố và nhu cầu/phân bổ/phiếu của mình; summary và supplier receipts chỉ HTX.                                                       | Không lộ nhu cầu vườn khác; owner vẫn biết giá chốt từ item công bố.                                                                                         |
| Q11                    | Xác nhận ai cấp/quản trị InputProducts ở môi trường thực; đề xuất read-only FE-01, prerequisite quản trị riêng nếu chưa có.                                                  | Không dùng fixtures làm danh mục vận hành.                                                                                                                   |
| Q12 — đã chốt thiết kế | Người dùng chốt phương án rowVersion + campaign transaction lock, UoW atomic, confirm lặp 409 và contract theo repo; chi tiết tại §6.1.                                      | Không hỏi duyệt lại thiết kế này. Triển khai/migration và kiểm thử concurrency/rollback còn phải thực hiện, không đánh dấu nghiệm thu chỉ từ approval.       |

## 10. Trước khi chuyển APPROVED

- [x] Q01: người dùng giao soạn bản nháp với baseline hiện tại.
- [x] Người dùng duyệt triển khai Q02–Q10 và chốt thiết kế Q12; Q11 nguồn danh mục được giữ là dependency vận hành ngoài read API.
- [ ] Đối chiếu các thay đổi với Domain/kho SPEC, xác định người có quyền đồng bộ tài liệu liên quan; không cấp quyền sửa ngoài scope.
- [ ] Hoàn tất exact errorCode/status/DTO/nullability/limits và review concurrency/UoW/stock-unit receipt; traceability operation → AC → màn hình.
- [ ] Có review ngoài tác giả, các gap/mâu thuẫn được giải quyết hoặc loại khỏi phạm vi có phê duyệt.
- [x] Ghi nhận người dùng duyệt thiết kế và yêu cầu bắt đầu triển khai: Status APPROVED/version 1.0.0; delivery Git chỉ khi người dùng yêu cầu riêng. Các checkbox review/test chưa tick không tự coi đã đạt.
