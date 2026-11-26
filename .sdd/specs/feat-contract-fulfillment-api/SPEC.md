# SPEC — FE-02 Backend: Output Contract & Quality Coordination

> Version hiện hành: 0.4 (v0.2 + [AMENDMENT-v0.3.md](AMENDMENT-v0.3.md) + [AMENDMENT-v0.4.md](AMENDMENT-v0.4.md)) | Owner: Backend Team | Amendment: 2026-11-15, 2026-11-25
> **AMENDMENT-v0.4 (2026-11-25):** người dùng duyệt ("Duyệt đề xuất", "Cho phép ghi SPEC") bổ sung DTO mặt hàng thông báo nhu cầu, `AttachmentMetadataDto`, response hoàn tất UC-031 và lượt kiểm Azure thật; chỉ bổ sung chỗ SPEC chưa định nghĩa, không thay D01–D13.
> Status: APPROVED — thiết kế, không phải nghiệm thu implementation
> **Đọc amendment trước code:** người dùng duyệt D01–D13 ngày 2026-11-14 và cấp quyền đồng bộ G0/duyệt Execution Plan ngày 2026-11-15 bằng “duyệt quyết định cho cả 2 bước”. Phần dưới giữ nội dung v0.2 để truy vết; những đoạn được amendment liệt kê là đã bị thay thế, kể cả nhãn “Đã nghiệm thu”/Q1–Q7. Không dùng chúng làm runtime evidence hoặc chỉ dẫn hiện hành trái amendment.
> Phạm vi: Application/API và điều phối Infrastructure cho UC-023–032; kế thừa Domain/Persistence đã APPROVED.
> Phê duyệt: Người dùng xác nhận “phê duyệt” trong session ngày 2026-11-10, đối với SPEC Version 0.2 được trình ở lượt trước. Đây là phê duyệt đặc tả, không phải nghiệm thu implementation hoặc phê duyệt Execution Plan, NuGet, Azure provisioning hay sửa chính sách.
> Lưu ý triển khai: Các mâu thuẫn phát hiện khi lập Execution Plan phải ghi vào Issues của plan và dừng phần liên quan; không tự sửa nội dung SPEC đã APPROVED.

## 1. Bối cảnh & Mục tiêu

Cung cấp toàn bộ backend cho hợp đồng đầu ra, thông báo thu mua, cam kết, phân bổ, giao lô, QC, bổ sung và bàn giao cuối. Bao gồm lưu/tải chứng từ thực tế qua Azure Blob và producer thông báo FE-02 sử dụng UC-086 hiện hữu. Frontend không thuộc task.

### 1.1. Nguồn và thẩm quyền

- SPEC nền: `../feat-contract-fulfillment/SPEC.md`, Version 1.0.0, APPROVED cho Domain/Persistence. Tài liệu này bổ sung phần orchestration đã hoãn, không tự thay thế invariants đã duyệt.
- SPEC UC-086: `../feat-monitoring-reporting/SPEC.md`, §3.6, §9.2–9.3; kế thừa list/open và kiểm quyền target.
- SRS: `C:/Users/ADMIN/OneDrive/Documents/ChatGPT/Docs/Report-3_Software Requirement Specification (1).docx`: UC-023–032 paragraph XML zero-based 2852–3235; form 5144–5191, 5207–5266; GBR-24–33: 6384–6433; GBR-108: 6804–6808; GBR-110: 6814–6818. Đây không phải số trang Word.
- Nguồn đối chiếu: `C:/Users/ADMIN/Downloads/uc-specifications (1).md`, dòng 293–413.
- Chuỗi quyết định và gap nằm trong plan `../../plans/2026-11-10-fe02-api-spec-preparation.md`.
- Mọi API/schema/thuật toán mới bên dưới là đề xuất DRAFT, chưa phải contract runtime. Code, OpenAPI và API-CHANGELOG chưa thay đổi.

### 1.2. Ba quyết định nghiệp vụ người dùng đã chọn

1. Completion bắt buộc ít nhất một chứng từ bàn giao cuối đã lưu thành công trên Azure Blob và liên kết đúng hợp đồng. Chứng từ thương mại khi tạo hợp đồng vẫn optional.
2. ResponseDeadline giữ DateOnly: hết ngày Việt Nam mới hết hạn. Không đổi thành timestamp theo date-time picker trong SRS.
3. Tạo yêu cầu bổ sung phải trừ lượng bổ sung còn chờ, không chỉ lấy Required trừ Accepted. Công thức và lifecycle cụ thể tại §5.2 vẫn cần duyệt.

Các quyết định này không đồng nghĩa với duyệt schema, package, ADR, môi trường Azure hoặc code.

## 2. Actor & Quyền

| Actor | Quyền |
| --- | --- |
| CooperativeRepresentative | UC-023/024/026/027/029/030/031/032; xem dữ liệu thương mại và chứng từ hợp đồng; xem các lô giao trong nghiệp vụ HTX |
| OrchardOwner | Xem supply request Published cho vườn Active; UC-025, UC-028; xem cam kết/phân bổ/bổ sung/lô/QC thuộc vườn mình |
| System | Ghi thông báo và cleanup dữ liệu tạm theo thiết kế được duyệt; actor hệ thống không giả làm user |

- Actor/audit actor SHALL lấy từ JWT qua ICurrentUser. OrchardId trong route chỉ là target và SHALL kiểm OwnerId.
- Vai trò không được phép: 403. Chưa xác thực: 401. Tài nguyên riêng không tồn tại hoặc thuộc vườn khác: cùng 404.
- Orchard DTO/notification/file SHALL không lộ BuyerName, AgreedUnitPrice, giá trị hợp đồng hoặc chứng từ thương mại. Không serialize entity rồi bỏ vài field bằng điều kiện.
- Tư cách Admin không tự cấp quyền HTX hoặc chủ vườn. Buyer là đối tác ngoài, không có portal/tài khoản trong scope.
- Quyền download SHALL kiểm lại ở mỗi request; sở hữu notification không cấp quyền target hay file.

## 3. Yêu cầu chức năng (EARS)

### 3.1. Luôn đúng

- THE hệ thống SHALL giữ độc lập Commitment, Allocation, Delivered, Accepted và Rejected. Không dùng cam kết làm nghĩa vụ giao, không dùng Delivered làm Accepted.
- THE hệ thống SHALL tính fulfillment chỉ từ Accepted của lô Inspected; lượng bị loại không bị xóa khỏi harvested yield.
- THE hệ thống SHALL dùng decimal chính xác, không làm tròn input để vượt validation; quantity scale <=4, money scale <=2, trong range SQL tương ứng.
- THE hệ thống SHALL lấy current business date theo UTC+7 từ TimeProvider; các mốc audit là DateTimeOffset UTC, ngày lịch là DateOnly.
- THE hệ thống SHALL ghi business mutation và ChangeHistory trong cùng SQL transaction; thất bại không để lại mutation/audit/notification thành công một phần.
- THE hệ thống SHALL nạp trusted context từ persistence, không nhận cờ eligibility/ownership/acceptedTotals do client tự khai.

### 3.2. UC-023 — Create Output Contract

- WHEN HTX tạo hợp đồng, THE hệ thống SHALL kiểm mã, buyer, SigningDate/ExpiryDate, ít nhất một item; ExpiryDate >= SigningDate; item có fruit, unit, criteria, required >0 và agreed price >=0.
- THE hệ thống SHALL kiểm Variety thuộc FruitType khi có; cho nhiều item cùng variety nhưng khác tiêu chuẩn/hạng/deadline.
- WHERE deadline item đã qua ngày VN lúc tạo, THE hệ thống SHALL từ chối theo UC-023; không tự áp guard này vào backfill HandoverDate.
- WHEN có commercial documents, THE hệ thống SHALL chỉ liên kết file đã xác minh và lưu Azure thành công. Nếu thao tác tạo kèm chứng từ thất bại, hợp đồng không được ghi một phần.
- WHEN không có commercial documents, THE hệ thống SHALL vẫn cho tạo Open nếu dữ liệu khác hợp lệ.

### 3.3. UC-024 — Create/Publish Orchard Supply Request

- WHEN HTX lập request, THE hệ thống SHALL chỉ lấy item thuộc hợp đồng Open; lưu Draft để có thể chỉnh trước publish.
- WHEN publish, THE hệ thống SHALL kiểm có item, QuantityNeeded >0, criteria có nội dung, ResponseDeadline >= hôm nay VN và <= DeliveryDeadline; chuyển Draft -> Published một lần.
- THE hệ thống SHALL chỉ cung cấp projection kỹ thuật cho OrchardOwner; phát notification tới owner của vườn Active theo §5.5.
- WHERE Published, THE hệ thống SHALL không cho sửa ngầm nội dung đã công bố hoặc quay về Draft.

### 3.4. UC-025 — Submit/Revise/Withdraw Commitment

- WHEN owner gửi một hoặc nhiều commitment, THE hệ thống SHALL kiểm ownership, request Published, contract Open, từng item còn hạn và quantity >0; batch thất bại thì không ghi một phần.
- WHEN sửa/rút, THE hệ thống SHALL kiểm lại ngày VN dưới transaction, kiểm token cập nhật và giữ lịch sử trước/sau/lý do/actor.
- THE hệ thống SHALL loại cam kết đã rút khỏi tổng; không hard-delete hoặc gán quantity=0 trái invariant quantity >0.
- Đề xuất withdrawal: thêm DeletedAt UTC cho OutputCommitment, giữ unique pair hiện hành; nộp lại trước hạn tái kích hoạt cùng record thông qua method riêng và ChangeHistory. Đây là delta DRAFT cần duyệt, không tự áp global soft-delete vào mọi entity.

### 3.5. UC-026 — Review Aggregated Commitments

- WHEN HTX đọc, THE hệ thống SHALL trả theo contract item: required, totalCommitted, shortage=max(required-totalCommitted,0), surplus=max(totalCommitted-required,0), và chi tiết orchard phân trang.
- THE hệ thống SHALL loại withdrawn, không nhân tổng do join nhiều allocations/lots, thể hiện tổng tạm thời khi còn ít nhất một response window mở.
- WHERE chưa có cam kết, THE hệ thống SHALL trả totals=0 và danh sách rỗng; GET không mutation.

### 3.6. UC-027 — Allocate Contract Quantity

- WHEN HTX phân bổ, THE hệ thống SHALL ghi allocated >=0 tách khỏi commitment, kiểm target orchard và item; unique pair được giữ nguyên.
- WHERE tổng phân bổ dưới target hoặc một phân bổ vượt commitment hiện tại, THE hệ thống SHALL yêu cầu xác nhận có cấu trúc, không tự chặn vĩnh viễn và không tự xác nhận thay người dùng.
- Đề xuất hai cờ confirmBelowTarget/confirmAboveCommitment, gắn allocationSnapshotToken từ read/preview. Server tái tính dưới khóa; snapshot khác trả 409 trước mutation. Preview không ghi dữ liệu.
- THE hệ thống SHALL chỉ cập nhật những pair được request chỉ rõ; pair bỏ qua không ngầm về 0. Tính cảnh báo trên tổng sau cập nhật gồm pair không đổi.
- WHEN cập nhật thành công, THE hệ thống SHALL ghi ChangeHistory và notification cho từng owner có allocation thay đổi; no-op không nhân lịch sử/thông báo.

### 3.7. UC-028 — Record Delivery Lot

- WHEN owner tạo lô, THE hệ thống SHALL yêu cầu SupplyRequestItem, DeliveryDate, quantity >0, CropSeasonId, ZoneId và DeliveryInformation có nội dung; HarvestRecordId optional.
- THE hệ thống SHALL kiểm có allocation hợp lệ hoặc supplementary Open đúng orchard/item; không yêu cầu hai điều kiện đồng thời.
- THE hệ thống SHALL kiểm tra tương thích FruitType và Variety: CropSeason.Variety.FruitTypeId == ContractItem.FruitTypeId; nếu ContractItem có chỉ định VarietyId (khác null) thì bắt buộc CropSeason.VarietyId == ContractItem.VarietyId. Không khớp -> trả về 400 `DeliveryLot.CropSeasonVarietyMismatch`.
- WHERE lô hàng gắn với SupplementaryRequest s: THE hệ thống SHALL kiểm tra s còn hiệu lực (DeliveryDeadline_s >= CurrentDate_VN) và tổng DeliveredQuantity lũy kế của các lô gắn với s không vượt quá AdditionalQuantity (Qs) của s; vượt quá hoặc quá hạn -> trả về 400 `DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota`.
- THE hệ thống SHALL kiểm tra season-zone-orchard, harvest-season-zone và supplementary-orchard-contractItem bằng context DB; dữ liệu foreign/private hoặc không thuộc quyền sở hữu của user trả về HTTP 404 (NotFound) theo nguyên tắc fail-closed của CONSTITUTION Điều 1, không trả về 400 để chống dò quét metadata (Metadata Enumeration).
- THE hệ thống SHALL tham gia giao thức khóa độc quyền OutputContract-scoped lock (sp_getapplock) trước khi kiểm tra trạng thái hợp đồng; nếu OutputContract đã Completed -> trả về 409 `OutputContract.ContractAlreadyCompleted`.
- THE hệ thống SHALL tạo Delivered, lấy DeliveredAt từ TimeProvider; cho nhiều lot theo cùng allocation, không ghi đè lot cũ.
- THE hệ thống SHALL không tự trừ harvest hoặc tăng allocation/required. Không thêm cap delivery <=allocation khi nguồn không quy định.

### 3.8. UC-029 — Inspect Delivery Quality

- WHEN HTX kiểm định, THE hệ thống SHALL kiểm Delivered, QualityResult không trống, accepted/rejected >=0 scale <=4 và accepted+rejected=delivered chính xác; rejected>0 cần reason. Grade optional.
- THE hệ thống SHALL tham gia giao thức khóa độc quyền OutputContract-scoped lock (sp_getapplock) trên parent contract trước khi cập nhật kết quả kiểm định; nếu hợp đồng đã Completed -> trả về 409 `OutputContract.ContractAlreadyCompleted`.
- THE hệ thống SHALL chuyển Inspected một lần, ghi InspectedBy từ ICurrentUser, InspectedAt UTC, lưu QC và thông báo owner cùng SQL commit.
- WHERE state/quality/mass/reason sai, THE hệ thống SHALL giữ nguyên lot, trả HTTP 400 cùng mã Domain đã duyệt. Không đổi toàn bộ lỗi QC thành 409.
- WHERE hai request thực sự tranh ghi, THE hệ thống SHALL trả 409 concurrency cho request thua; request mới cố ý kiểm định lại lot đã Inspected nhận lỗi state HTTP 400.

### 3.9. UC-030 — Request Supplementary Quantity

- WHEN HTX yêu cầu bù cho một contract item và một hoặc nhiều orchards, THE hệ thống SHALL kiểm contract Open, remaining=max(RequiredQuantity-AcceptedQuantity,0)>0, deadline không quá khứ, quantity từng orchard >0, ResponseInformation có nội dung.
- THE hệ thống SHALL kiểm tổng batch <=availableSupplementaryQuantity theo §5.2 trong cùng transaction dưới khóa OutputContract-scoped lock; không tăng RequiredQuantity.
- THE hệ thống SHALL tạo request Open riêng từng orchard, cùng batch all-or-nothing; thông báo đúng owner và giao tiếp qua UC-028, không tạo workflow delivery khác.

### 3.10. UC-031 — Complete Output Contract

- WHEN HTX complete, THE hệ thống SHALL thực hiện chiếm khóa độc quyền OutputContract-scoped lock (sp_getapplock) trong suốt quá trình kiểm tra và cập nhật trạng thái hợp đồng để tuần tự hóa triệt để với các giao dịch tạo lô (UC-028) và kiểm định (UC-029).
- THE hệ thống SHALL tái tính đủ accepted cho từng item, xác nhận không còn lô hàng nào ở trạng thái Delivered (0 pending QC).
- THE hệ thống SHALL kiểm tra HandoverDate có giá trị và không ở tương lai: HandoverDate <= TimeProvider.GetLocalNowDate() (giờ Việt Nam).
- THE hệ thống SHALL kiểm tra danh sách buyerDeliveries đầy đủ đúng từng ContractItem, với ràng buộc bảo toàn vật lý: 0 <= QuantityDeliveredToBuyer <= SUM(AcceptedQuantity của item đó).
- THE hệ thống SHALL bắt buộc có ít nhất một chứng từ FinalDeliveryReceipt hợp lệ đã lưu Azure Blob và liên kết vào hợp đồng (FinalHandoverDocumentRef không được null/rỗng); phương thức Domain OutputContract.Complete trả về lỗi `OutputContract.FinalHandoverDocumentRequired` nếu thiếu chứng từ.
- THE hệ thống SHALL chuyển Open -> Completed cùng một final handover; không mở workflow partial handover hoặc reopen.
- THE hệ thống SHALL kiểm file thuộc chính hợp đồng và document kind đúng; không nhận URL/SAS tùy ý làm bằng chứng.
- WHILE Completed, THE hệ thống SHALL cấm mutation nghiệp vụ và tạo delivery mới; chỉ cho read/download đã được phép.

### 3.11. UC-032 — Monitor Fulfillment

- WHEN HTX đọc tiến độ, THE hệ thống SHALL trả theo item/orchard các lượng độc lập, remaining=max(required-accepted,0) ở cấp item, pending QC, deadlines và overdue.
- THE hệ thống SHALL chỉ so overdue khi ngày VN >deadline và nghĩa vụ còn thiếu; không gọi allocated-delivered là thiếu fulfillment đạt chuẩn.
- THE hệ thống SHALL không cộng quantity của unit khác nhau thành một tổng vật lý không có nghĩa; các tổng theo item/unit.
- Owner SHALL chỉ thấy phần contribution/lots/QC của vườn mình qua Safe DTO, không dùng commercial contract endpoint của HTX.

### 3.12. Lỗi, failure và edge cases

| Tình huống | Hành vi bắt buộc |
| --- | --- |
| Thiếu/null, sai kiểu, số dạng chuỗi, enum không hợp lệ, decimal vượt scale/range | 400 ProblemDetails; validation path camelCase; không truncate/round input |
| Parent-child khác hợp đồng/request | 404 cho path private không khớp; không nạp theo child ID đơn lẻ rồi bỏ qua parent |
| Actor giả trong body/query | Không dùng làm actor; DTO không nhận actor audit |
| Foreign orchard/season/harvest/attachment | 404 Fail-Closed; không mutation hoặc leak metadata |
| Deadline hôm nay VN / ngày mai VN | Hôm nay cho phép, ngày kế tiếp từ chối; kiểm lại sau chờ khóa |
| Duplicate contractCode | 409 OutputContract.CodeAlreadyExists; UnitOfWork ánh xạ từ lỗi 2601/2627 |
| Duplicate commitment pair khi đang active | 409 OutputCommitment.AlreadyCommitted; Filtered Index UX_OutputCommitments_ActivePair bảo vệ |
| Stale rowVersion/snapshot | 409, rollback toàn bộ batch; không silent overwrite |
| Contract đã Completed | 409 OutputContract.ContractAlreadyCompleted (ErrorType.Conflict) cho mutation bị cấm |
| QC state/quality/mass/rejection sai | 400 bằng catalog hiện hành; dữ liệu nguyên vẹn |
| Thiếu accepted, pending QC hoặc chứng từ completion | 400 completion failure (hoặc OutputContract.FinalHandoverDocumentRequired); vẫn Open |
| Withdrawal/re-submit song song | Filtered Index [DeletedAt] IS NULL cho phép nộp lại bản ghi mới qua POST; bản ghi cũ giữ nguyên lịch sử |
| Allocation warning chưa được confirm | 409 ContractAllocation.ConfirmationRequired; không ghi pair/audit/notification |
| Xác nhận trên snapshot cũ | 409 ContractAllocation.SnapshotStale; cần đọc và xác nhận lại |
| Supplement vượt available hoặc hai batch cạnh tranh | 400 SupplementaryRequest.QuantityExceedsRemaining cho vi phạm nghiệp vụ; tranh ghi/stale 409; tổng không vượt cap |
| Lô hàng giao vượt hạn ngạch bổ sung hoặc quá hạn | 400 DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota |
| Giống cây mùa vụ không khớp dòng hợp đồng | 400 DeliveryLot.CropSeasonVarietyMismatch |
| HandoverDate ở tương lai | 400 OutputContract.HandoverDateInFuture |
| Buyer delivery vượt Accepted | 400 OutputContract.BuyerDeliveryExceedsAcceptedQuantity |
| Azure upload thất bại hoặc SQL sau upload thất bại | Không coi file đã linked; không commit nghiệp vụ yêu cầu file; orphan theo §5.4 |
| Download Blob mất/không tới được | Không trả file rỗng/redirect public; lỗi chuẩn trước khi stream hoặc hủy stream có log TraceId nếu đã gửi headers |
| Timeout/cancel trước commit | Rollback; không có thông báo thành công |
| Mất HTTP response sau commit | Đọc lại theo ID/code và token; không hứa exactly-once/replay nếu chưa có receipt durable |
| Sai/thiếu Content-Type, malformed multipart, quá body limit | 400/413/415 ProblemDetails; test cả lỗi framework/proxy |
| Notification target mất quyền/không tồn tại | Kế thừa Available/Unavailable/UnsupportedType của UC-086, không cấp quyền qua notification |

Mã mới trong bảng là tên đề xuất, phải khai đúng layer sinh lỗi theo ADR-017 trước triển khai; mã có sẵn không đổi tên để khớp DRAFT.

## 4. Yêu cầu phi chức năng

- SRS đặt normal actions <=2 giây, standard search <=3 giây trong điều kiện kiểm thử thống nhất, 100 concurrent users; không tự diễn giải thành p95 đã đo. Dataset, percentile và tải cần chốt trước performance acceptance.
- Notification phải thấy qua UC-086 trong <=30 giây từ commit thành công khi hệ thống/dependencies hoạt động. Đề xuất ghi notification cùng transaction nên có thể đọc ngay sau commit; đây chưa phải kết quả đo.
- Mọi mutation FE-02 SHALL ghi actor/action/UTC/client IP theo CONSTITUTION, không chỉ dựa 4 trường audit base. Business ChangeHistory atomic theo ADR-021.
- Đề xuất tái dùng ChangeHistory.ClientIp nullable hiện có và retention ADR-022 (null sau30ngày, restricted access, restore purge-before-use); cần reviewer duyệt phạm vi FE-02 và xác minh retention áp tới rows mới. Không sao chép IP vào JSON snapshots/log thông thường hoặc notification.
- Không log file bytes, SAS, credential, commercial payload hoặc bearer token. Log structured với TraceId, operation, safe IDs, failure stage.
- List mặc định pageNumber=1/pageSize=20, tối đa100 (đề xuất); sort ổn định thêm Id. Query filter/aggregate/project/page ở SQL trước materialize.
- Không cache correctness totals, cap hoặc authorization; không dùng memory lock cho multi-instance correctness.
- Business logic mới coverage >=80%, build 0 warning, full tests gồm ArchitectureTests và hai regression liên tiếp theo rule. Task DRAFT không tuyên bố các gate này đạt.

## 5. Dữ liệu & Thiết kế đề xuất

### 5.1. Kế thừa và delta đã thống nhất

Giữ 8 entity, ba roots, unique pairs và cấm redundant OutputContractId trên allocations/supplements. Không sửa migration đã commit; mọi delta dùng migration mới sau approval.

| Delta đã thống nhất | Ranh giới kỹ thuật & Kiến trúc |
| --- | --- |
| OutputCommitment: DeletedAt nullable UTC + Filtered Unique Index | Thay thế index vô điều kiện hiện tại bằng Filtered Unique Index `[DeletedAt] IS NULL` (`UX_OutputCommitments_ActivePair`). Khi rút: gán `DeletedAt = UtcNow`. Khi nộp lại trước hạn: `POST` tạo bản ghi mới hoàn toàn (`DeletedAt = null`), giữ nguyên bản ghi đã rút làm lịch sử kiểm toán mà không xung đột Unique |
| OutputContract.Complete: Bắt buộc chứng từ hoàn tất | Sửa đổi Domain Entity `OutputContract.Complete`: trả về lỗi `OutputContractErrors.FinalHandoverDocumentRequired` nếu `finalHandoverDocumentRef` null hoặc rỗng, bảo đảm toàn vẹn invariant Domain |
| DeliveryLot: DeliveryInformation nvarchar(1000) NOT NULL | Cột bắt buộc theo SRS; migration đặt default `N'N/A - Migrated Baseline'` cho dữ liệu cũ, sau đó loại bỏ default trong EF Core model để bắt buộc nhập từ Application |
| SupplementaryRequest: ResponseInformation nvarchar(500) NOT NULL | Cột bắt buộc theo SRS; migration đặt default `N'N/A - Migrated Baseline'` cho dữ liệu cũ |
| StagedUploads: Bảng quản lý tệp tạm độc lập | Tạo bảng `StagedUploads` (Id, BlobUri, StoragePath, OriginalFileName, ContentType, FileSize, UploadedBy, Purpose, ExpiresAt, Status, ClaimedAt, RowVersion) tách rời Domain `Attachment`. Entity `Attachment` chỉ được tạo khi claim thành công |
| rowversion cho roots và commitment/allocation | Response base64 string, request cập nhật gửi lại; bảo vệ lạc quan cùng locking giao dịch |
| Typed notification target projections cho SupplyRequest/Allocation/DeliveryLot | Mở rộng `RecordTypeWhitelist` và `NotificationTargetType` với các Safe DTOs riêng biệt, loại bỏ hoàn toàn trường thương mại và kiểm tra quyền fail-closed 404 |

FinalHandoverDocumentRef giữ tham chiếu nội bộ ổn định tới chứng từ chính (không chứa SAS); quan hệ Attachment hỗ trợ nhiều chứng từ, completion nhận danh sách attachment IDs và chỉ rõ primary ID.

### 5.2. Công thức bổ sung còn chờ & Bảo toàn Hạn ngạch (Đã nghiệm thu)

Theo contract item i, lấy snapshot dưới cùng contract transaction:

- $R$ = RequiredQuantity.
- $A$ = tổng AcceptedQuantity của mọi lot Inspected thuộc item, mỗi lot đúng một lần.
- Với supplementary request $s$: $Q_s$ = AdditionalQuantity; $A_s$ = tổng accepted của lot gắn đúng $s$; $J_s$ = tổng rejected của lot Inspected gắn đúng $s$.
- **Công thức tính lượng chờ $O_s$ và Hạn ngạch khả dụng $B$:**
  $$O_s = \begin{cases} \max(Q_s - A_s - J_s, 0) & \text{khi } \text{CurrentDate}_{\text{VN}} \le \text{DeliveryDeadline}_s \text{ và } \sum_{\text{lô đã tạo}} \text{DeliveredQuantity} < Q_s \\ 0 & \text{khi } \text{CurrentDate}_{\text{VN}} > \text{DeliveryDeadline}_s \text{ hoặc đã giao đủ lượt} \end{cases}$$
  Lượng được yêu cầu mới:
  $$B = \max\left(R - A - \sum_{s} O_s, 0\right)$$
- **Giải quyết triệt để 2 rủi ro kiến trúc cốt lõi mà không cần thêm Enum Status vào Domain:**
  1. *Chống Giao trùng / Over-delivery khi QC Reject:* Mỗi SupplementaryRequest $s$ chỉ cấp quyền giao với tổng sản lượng giao lũy kế không vượt quá $Q_s$. Khi lô hàng bị Reject ($J_s > 0$), quyền giao của request $s$ đó KHÔNG được tự động tái cấp. Lượng bị từ chối $J_s$ được giải phóng ngay lập tức vào $B$ để Ban quản trị HTX chủ động điều phối phát hành SupplementaryRequest mới cho vườn khác.
  2. *Chống Khóa vĩnh viễn hạn ngạch (Capacity Deadlock):* Các SupplementaryRequest đã quá hạn giao hàng ($\text{DeliveryDeadline}_s < \text{CurrentDate}_{\text{VN}}$) hoặc đã giao đủ lượt ($\sum \text{DeliveredQuantity} \ge Q_s$) tự động có $O_s = 0$, giải phóng khoản thiếu hụt bị chiếm giữ vĩnh viễn, cho phép HTX phát hành yêu cầu thay thế kịp thời.
- Batch mới chỉ được tạo khi tổng quantity $\le B$. Không cộng $Q$ vào $R$. Không trừ $A_s$ lần hai khỏi $A$.

### 5.3. Concurrency, Locking Protocol & Unit of Work (Đã nghiệm thu)

- **Kiến trúc Application Lock (`sp_getapplock`):**
  Xây dựng abstraction `IContractLockManager` tại Infrastructure sử dụng thủ tục lưu trữ hệ thống của SQL Server:
  ```sql
  EXEC @result = sp_getapplock 
       @Resource = @LockResource, 
       @LockMode = 'Exclusive', 
       @LockOwner = 'Transaction', 
       @LockTimeout = 5000; -- 5 giây timeout
  ```
  Định danh tài nguyên chuẩn hóa: `OutputContract:{outputContractId}`.
- **Phạm vi áp dụng bắt buộc trên 5 Use Case Mutation:**
  1. `CreateDeliveryLotCommand` (UC-028)
  2. `InspectDeliveryLotCommand` (UC-029)
  3. `CreateSupplementaryRequestCommand` (UC-030)
  4. `AllocateContractQuantityCommand` (UC-027)
  5. `CompleteOutputContractCommand` (UC-031)
- **Quy tắc chống Deadlock và loại bỏ Race Condition tạo lô mồ côi:**
  * *Thứ tự chiếm khóa chuẩn hóa:* Luôn chiếm `OutputContract-scoped lock` tại dòng đầu tiên của Transaction trước khi truy vấn hoặc khóa bất kỳ Aggregate con nào (CropSeason, Zone, DeliveryLot).
  * *Kiểm tra lại trạng thái sau khi khóa (Re-check Invariant):* Ngay sau khi chiếm khóa thành công, kiểm tra `OutputContract.Status == OutputContractStatus.Open`. Nếu đã `Completed`, lập tức hủy bỏ giao dịch và trả về HTTP 409 Conflict (`OutputContract.ContractAlreadyCompleted`). Cơ chế này loại bỏ hoàn toàn race condition giữa UC-028 (tạo lô) và UC-031 (hoàn tất hợp đồng), cũng như race condition giữa UC-029 (kiểm định lô cuối) và UC-031.
  * *Xử lý Timeout:* Nếu không chiếm được khóa sau 5 giây (`@result < 0`), bắt `SqlException` và map thành HTTP 409 ProblemDetails với mã lỗi `CommonErrors.ConcurrencyConflict`. Tuyệt đối không để văng lỗi HTTP 500.
- Handler không gọi `SaveChanges`. Pipeline transaction bao ngoài UoW; chỉ commit sau save thành công, release khi commit/rollback. Domain events chỉ dispatch sau transaction commit.

### 5.4. Azure Blob Storage, Staging Ledger & Bảo mật Tệp (Đã nghiệm thu)

1. **Backend nhận upload vào private Azure container theo môi trường;** sinh object key ngẫu nhiên `attachments/{yyyy}/{MM}/{Guid:N}`, tuyệt đối không dùng filename client gửi làm đường dẫn lưu trữ.
2. **Kiểm tra Magic Number (Header Byte chữ ký số):** Bắt buộc kiểm tra chữ ký số thực tế: `%PDF-` cho PDF; `FF D8 FF` cho JPEG; `89 50 4E 47` cho PNG; `PK 03 04` cho DOCX/XLSX. Chặn tuyệt đối SVG và các định dạng có thể nhúng script.
3. **OOXML Bounded Decompression:** Giới hạn giải nén DOCX/XLSX tối đa 50MB, tỷ lệ nén không quá 100:1, cấm xử lý thực thể ngoài DTD/XXE để triệt tiêu nguy cơ Zip Bomb và tấn công XML.
4. **Chặn kích thước tệp chính xác ở mức Kestrel / FormOptions:** Gắn `[RequestSizeLimit(10_000_000)]` trên Controller. Sử dụng `CountingStreamWrapper` ngắt kết nối ngay tại byte thứ 10,000,001 và trả về HTTP 413 ProblemDetails (`Storage.PayloadTooLarge`).
5. **Chuẩn hóa tên tệp và bảo mật phản hồi:** Tên tệp trả về client được làm sạch bằng `Path.GetFileName`, loại bỏ ký tự điều khiển (`char.IsControl`), mã hóa theo RFC 6266 / RFC 5987. Phản hồi tải tệp luôn gắn:
   * `X-Content-Type-Options: nosniff`
   * `Content-Disposition: attachment; filename="<sanitized>"; filename*=UTF-8''<encoded>`
   * `Cache-Control: private, no-store, max-age=0`
6. **Mô hình StagedUpload và Claim nguyên tử:**
   * Bảng `StagedUploads` lưu thông tin tệp tạm (TTL 24 giờ).
   * Lệnh Claim thực hiện cập nhật điều kiện lạc quan trong SQL:
     ```sql
     UPDATE StagedUploads 
     SET Status = 'Claimed', ClaimedAt = @UtcNow 
     WHERE Id = @UploadId AND Status = 'Staged' AND ExpiresAt > @UtcNow AND UploadedBy = @CurrentUserId;
     ```
   * Background Cleanup Worker chỉ xóa các Blob có `Status == 'Staged'` và `ExpiresAt < UtcNow - 1 hour` (ân hạn 1 giờ để triệt tiêu TOCTOU race condition giữa worker và command claim).
7. **Ngoại lệ Scoped Media Type trong OpenAPI:** Đề xuất mở ngoại lệ có phạm vi trong OpenAPI Contract Validator và Document Transformer cho 2 route:
   * `POST /api/contract-document-uploads`: chấp nhận `multipart/form-data`
   * `GET /api/output-contracts/{id}/attachments/{attachmentId}/content`: trả về `application/octet-stream`
   Mọi phản hồi lỗi 4xx/5xx của 2 endpoint này vẫn bắt buộc là `application/problem+json`.

### 5.5. Thông báo FE-02 & Phân tách An toàn (Đã nghiệm thu)

Tái dùng `GET /api/notifications` và `POST /api/notifications/{id}/open` của UC-086. Không thêm API thông báo song song.

| Sự kiện nghiệp vụ commit | Người nhận | Typed target an toàn |
| --- | --- | --- |
| Publish supply request | Owner tài khoản hoạt động của mọi orchard Active, distinct user | OrchardSupplyRequest, safe Published projection |
| Allocation tạo/thay đổi | Owner hiện tại của orchard đích | ContractAllocation, owner-only safe projection |
| Delivery recorded | Các CooperativeRepresentative đang hoạt động, distinct user | DeliveryLot, projection HTX |
| QC recorded | Owner orchard giao | DeliveryLot, owner-only QC projection |
| Supplement requested | Owner orchard đích | SupplementaryRequest, target có sẵn nhưng kiểm lại quyền |

- **Phân tách chiến lược thông báo tránh nghẽn Transaction:**
  * *Sự kiện 1-1 (QC inspected, Allocation changed, Supplement requested):* Stage bản ghi `Notification` trong cùng transaction nghiệp vụ để đảm bảo tính nhất quán tức thời.
  * *Sự kiện 1-to-many Fan-out (PublishSupplyRequest tại UC-024):* Không lưu hàng ngàn bản ghi Notification đồng bộ trong transaction chính. Giao dịch chính chỉ lưu trạng thái `Published` và một bản ghi sự kiện Outbox/Job nhỏ để bảo đảm API phản hồi $< 2$ giây theo đúng NFR; Background Worker chuyên biệt sẽ đọc sự kiện và batch insert thông báo cho các vườn sau commit.
- **Xây dựng Safe DTOs riêng biệt trong RecordDetailQueries:**
  * `SafeOrchardSupplyRequestDetailDto`: Loại bỏ hoàn toàn `BuyerName`, `AgreedUnitPrice`, tổng giá trị hợp đồng và liên kết chứng từ thương mại.
  * `SafeContractAllocationDetailDto`: Chỉ hiển thị sản lượng phân bổ và cam kết của chính vườn đó.
  * `SafeDeliveryLotDetailDto`: Chỉ hiển thị thông tin kỹ thuật lô, sản lượng giao, kết quả QC và lý do loại (nếu có).
  * Cưỡng chế phân quyền Fail-Closed (CONSTITUTION Điều 1): Nếu chủ vườn không sở hữu bản ghi đích hoặc tài nguyên không ở trạng thái hợp lệ, trả về `null` để Api map thành HTTP 404 ProblemDetails.

### 5.6. API contract đề xuất (Đã chuẩn hóa)

Tất cả routes dưới đây CHƯA công bố. GUID path phải kiểm parent-child, actor không từ body. JSON camelCase, enum string, DateOnly yyyy-MM-dd, timestamps ISO8601 UTC, quantity JSON number, token base64. operationId sinh theo Controller_Action khi code.

| UC | Method / route đề xuất | Request chính | Success |
| --- | --- | --- | --- |
| 023 | POST /api/output-contracts | contractCode,buyerName,signingDate,expiryDate,notes?,items[],commercialUploadIds[] | 201 ContractDetail + Location |
| 023/032 | GET /api/output-contracts; GET /api/output-contracts/{id} | paging/filter; id | 200 page/detail HTX |
| 024 | POST /api/output-contracts/{id}/supply-requests | requestCode,notes?,items[] | 201 SupplyRequestDetail + Location |
| 024 | PUT /api/supply-requests/{id} | rowVersion,notes?,items[]; chỉ Draft | 200 detail/token |
| 024 | POST /api/supply-requests/{id}/publish | rowVersion | 200 status/token |
| 024/025 | GET /api/supply-requests; GET /api/supply-requests/{id} | paging/status, actor scope | 200 safe page/detail |
| 025 | POST /api/orchards/{orchardId}/output-commitments | items[{supplyRequestItemId,quantity,notes?}] | 201 CommitmentBatchResultDto + Location collection |
| 025 | GET /api/orchards/{orchardId}/output-commitments/{id} | id | 200 OutputCommitmentDetailDto |
| 025 | GET /api/orchards/{orchardId}/output-commitments | supplyRequestItemId?,paging | 200 PaginatedList<OutputCommitmentSummaryDto> |
| 025 | PUT /api/orchards/{orchardId}/output-commitments/{id} | quantity,notes?,reason?,rowVersion | 200 token |
| 025 | POST /api/orchards/{orchardId}/output-commitments/{id}/withdraw | reason?,rowVersion | 200 token/withdrawn |
| 026 | GET /api/output-contracts/{id}/commitments | itemId?,orchardId?,paging | 200 PaginatedList<OrchardCommitmentDetailDto> |
| 026 | GET /api/output-contracts/{id}/commitments/summary | itemId? | 200 ContractCommitmentSummaryDto |
| 027 | POST /api/output-contracts/{id}/allocations/preview | pairs[{supplyRequestItemId,memberOrchardId,quantity}] | 200 warning codes/snapshotToken |
| 027 | PUT /api/output-contracts/{id}/allocations | pairs[],snapshotToken,rowVersion,confirmBelowTarget,confirmAboveCommitment,reason? | 200 AllocationBatchResultDto |
| 028 | POST /api/orchards/{orchardId}/delivery-lots | lotCode,supplyRequestItemId,deliveryDate,deliveredQuantity,cropSeasonId,zoneId,harvestRecordId?,supplementaryRequestId?,deliveryInformation | 201 DeliveryLotDetail + Location |
| 028/029/032 | GET /api/delivery-lots; GET /api/delivery-lots/{id} | status,itemId?,orchardId?,paging; scope | 200 safe page/detail |
| 029 | POST /api/delivery-lots/{id}/inspect | rowVersion,acceptedQuantity,rejectedQuantity,qualityResult,grade?,rejectionReason? | 200 inspected detail/token |
| 030 | POST /api/output-contracts/{id}/items/{itemId}/supplementary-requests | recipients[{memberOrchardId,additionalQuantity}],deliveryDeadline,responseInformation,notes? | 201 SupplementaryBatchResultDto + Location |
| 030 | GET /api/supplementary-requests; GET /api/supplementary-requests/{id} | actor scope,paging | 200 safe page/detail |
| 031 | POST /api/output-contracts/{id}/complete | rowVersion,handoverDate,buyerDeliveries[{contractItemId,quantity}],finalAttachmentIds[],primaryFinalAttachmentId | 200 completion detail/token |
| 032 | GET /api/output-contracts/{id}/fulfillment | itemId?,orchardId?,paging | 200 PaginatedList<ContractFulfillmentContributionDto> |
| 032 | GET /api/output-contracts/{id}/fulfillment/summary | itemId? | 200 ContractFulfillmentSummaryDto |
| 025/027/032 | GET /api/orchards/{orchardId}/supply-contributions | itemId?,paging | 200 PaginatedList<OrchardSupplyContributionDto> |
| Blob | POST /api/contract-document-uploads | multipart: file,purpose,targetContractId? | 201 UploadReceipt + Location receipt |
| Blob | GET /api/contract-document-uploads/{uploadId} | actor owns temporary receipt | 200 receipt |
| Blob | GET /api/output-contracts/{id}/attachments | paging; HTX only | 200 PaginatedList<AttachmentMetadataDto> |
| Blob | GET /api/output-contracts/{id}/attachments/{attachmentId}/content | authorized target/purpose | 200 application/octet-stream |

- ContractItem request: fruitTypeId,varietyId?,qualityCriteria,grade?,requiredQuantity,agreedUnitPrice,unitId,deliveryDeadline; SupplyRequestItem: contractItemId,quantityNeeded,qualityCriteria,responseDeadline,deliveryDeadline. Server sinh child IDs, ngày publish/commit/allocation/request và audit timestamps; không tin ngày client để bypass deadline.
- Chuẩn hóa Envelope phân trang: Mọi endpoint phân trang tuân thủ tuyệt đối cấu trúc duy nhất toàn hệ thống `PaginatedList<T>` `{ items: [], metadata: { pageNumber, pageSize, totalCount, totalPages, hasPreviousPage, hasNextPage } }`. Các chỉ số thống kê tổng hợp (summary metrics) được phân tách thành endpoint riêng biệt (`.../commitments/summary` và `.../fulfillment/summary`).
- DTO phản hồi hàng loạt có cấu trúc: Các thao tác batch (`POST commitments`, `PUT allocations`, `POST supplementary-requests`) trả về DTO chuyên biệt có cấu trúc (`CommitmentBatchResultDto`, `AllocationBatchResultDto`, `SupplementaryBatchResultDto`) chứa danh sách ID và token `rowVersion` base64 mới để phục vụ các bước mutation kế tiếp.
| Blob | GET /api/output-contracts/{id}/attachments/{attachmentId}/content | authorized target/purpose | 200 binary |

- ContractItem request: fruitTypeId,varietyId?,qualityCriteria,grade?,requiredQuantity,agreedUnitPrice,unitId,deliveryDeadline; SupplyRequestItem: contractItemId,quantityNeeded,qualityCriteria,responseDeadline,deliveryDeadline. Server sinh child IDs, ngày publish/commit/allocation/request và audit timestamps; không tin ngày client để bypass deadline.
- Parent collection Location được dùng cho batch create; mọi single resource Location trỏ GET đã có trong bảng. Allocation PUT là update tập pair nên 200, không 204.
- Page chuẩn: items + metadata {pageNumber,pageSize,totalCount,totalPages,hasPreviousPage,hasNextPage}. Endpoint summary+detail đề xuất thêm summary bên cạnh page envelope, không thay items/metadata; shape cụ thể cần contract review trước code.
- Detail DTO gồm IDs, trạng thái, ngày nghiệp vụ, technical item values, totals và rowVersion khi có concurrency. HTX DTO riêng chứa buyer/price; owner DTO không chứa các field đó cả khi null.
- Completion buyerDeliveries phải chứa đúng mỗi contract item một lần, không thiếu/trùng/foreign. Quantity zero phải gửi tường minh, không default do thiếu field.
- Upload multipart và binary download xung đột bảng JSON-only của rule hiện hành: cần quyền mở ngoại lệ có phạm vi/đồng bộ rule trước implementation; không sửa transformer toàn cục làm lệch endpoint cũ.
- Mọi lỗi kể cả multipart/413/415/authorization/Azure-before-stream dùng application/problem+json + errorCode + traceId. 429 nếu cấu hình policy, Retry-After phải expose qua CORS; file headers client cần đọc cũng phải expose.

## 6. Trạng thái và bất biến

- OutputContract: Open ->Completed; cấm reopen/Terminated/partial buyer handover.
- OrchardSupplyRequest: Draft ->Published; cấm rollback Published ->Draft.
- DeliveryLot: Delivered ->Inspected; cấm sửa QC/reinspect.
- SupplementaryRequest giữ Open duy nhất; reservation progress là giá trị tính, không tự thêm status.
- Withdrawal là delta soft-delete đề xuất riêng, không đổi commitment positive invariant hoặc xóa lịch sử.
- Không còn lô pending QC lúc completion, không có delivery commit sau completion, không có notification/audit thành công cho mutation rollback.

## 7. Tiêu chí nghiệm thu và truy vết

Mỗi dòng là một test case dự kiến, chưa đánh dấu đạt. Mã AC dùng cho implementation plan/test mapping.

| ID | Nguồn | Test case |
| --- | --- | --- |
| A01 | UC023,GBR25 | Tạo Open với hai item cùng variety khác grade/deadline thành công |
| A02 | UC023 | Items rỗng bị 400 và không lưu contract |
| A03 | UC023 | Expiry trước signing bị 400 |
| A04 | UC023 | Item deadline hôm qua VN bị 400 khi tạo mới |
| A05 | UC023,GBR24 | Có file: Blob failure không commit contract; không file: tạo hợp lệ |
| A06 | UC024 | Publish hợp lệ tạo Published và ngày VN server |
| A07 | UC024 | Response trước hôm nay hoặc sau delivery bị 400 |
| A08 | UC024 | Publish lặp/stale không sinh notifications trùng |
| A09 | UC025,GBR28 | Commitment không tạo/thay allocation |
| A10 | Quyết định deadline | 23:59:59 VN ngày deadline cho sửa; 00:00 ngày sau từ chối |
| A11 | UC025,GBR13 | Withdraw giữ record/history, loại khỏi total |
| A12 | UC025 | Re-submit sau withdraw theo phương án được duyệt không tạo hai active pair |
| A13 | UC026 | Không cam kết trả zero/empty và GET không ghi dữ liệu |
| A14 | UC026,GBR27 | Join nhiều lots/allocations không nhân tổng commitments |
| A15 | UC027 | Allocation dưới target chưa confirm không mutation |
| A16 | UC027 | Above-commitment confirm đúng snapshot cho lưu, commitment không đổi |
| A17 | UC027 | Commitment đổi sau preview làm snapshot stale, không ghi allocations |
| A18 | UC028,GBR30 | Nhiều lot theo một allocation được lưu riêng |
| A19 | UC028,GBR108 | Season/zone không khớp hoặc foreign orchard bị từ chối không leak |
| A20 | UC028 | Harvest optional; có harvest phải đúng season/zone |
| A21 | UC028 | Không allocation và không supplement hợp lệ thì không tạo lot |
| A22 | UC029,GBR29 | QC accepted+rejected=delivered ghi đủ actor/time, accepted-only progress |
| A23 | UC029 | InvalidStatusForInspection HTTP400, dữ liệu QC cũ nguyên vẹn |
| A24 | UC029 | QualityResult trống HTTP400, Grade không thay required result |
| A25 | UC029 | Scale/range/mass sai HTTP400, lot còn Delivered |
| A26 | UC029,GBR110 | Reject toàn bộ cần reason, contribution0, harvest yield không giảm |
| A27 | UC030 | Required không đổi khi tạo supplementary |
| A28 | Quyết định cap | R100,A60,Q40 pending => available0; không tạo thêm |
| A29 | Q1 sau duyệt | QC accepted30/rejected10 của Q40 cho đúng available theo phương án chốt |
| A30 | UC030 | Hai batch cùng shortage đồng thời không cùng vượt cap |
| A31 | UC030 | Sai một recipient làm rollback cả batch và notifications |
| A32 | UC031,GBR32 | Một item thiếu accepted thì không complete dù item khác surplus |
| A33 | UC031 | Đủ accepted nhưng còn pending lot thì không complete |
| A34 | Quyết định chứng từ | Thiếu/foreign/wrong-kind final attachment không complete |
| A35 | UC031,GBR33 | Complete hợp lệ lưu single handover, mỗi item đúng một buyer quantity |
| A36 | UC031 | Không tự chặn handoverDate trước signingDate |
| A37 | DEP concurrency | Delivery vs Complete: không có lot commit sau Completed |
| A38 | DEP concurrency | Hai QC đồng thời chỉ một mutation/history/notification |
| A39 | UC032 | Totals theo unit/item, remaining/overdue đúng ngày VN |
| A40 | GBR26 | Owner list/detail/error/notification/download không lộ buyer/price/commercial files |
| A41 | UC086 | Business API thực -> recipient notification -> open safe target, không dùng seeded-only proof |
| A42 | UC086 | Foreign notification404; target mất quyền Unavailable theo contract cũ |
| A43 | Audit | Fault khi lưu history/notification rollback business; kiểm bằng scope DB mới |
| A44 | Blob | File đúng exact limit được nhận, limit+1 bị413 ProblemDetails |
| A45 | Blob | Mismatch extension/content, dangerous filename, malformed OOXML bị từ chối |
| A46 | Blob | Azure success/SQL failure được reconciliation, không xóa file đã claim |
| A47 | Blob concurrency | Cleanup và claim cạnh tranh chỉ một bên thắng, linked object không mất |
| A48 | Blob E2E | Azure thật upload/download bytes đúng và authorization đúng trên test resources được cấp |
| A49 | Audit IP | Rows FE02 qua retention/restore purge; không leak IP trong DTO/snapshots |
| A50 | Contract | OpenAPI typed JSON/multipart/binary/errors khớp runtime; UC086 cũ không breaking ngầm |

Unit tests kiểm invariant/validator/mapping; integration SQL/HTTP nhiều request/scope mới kiểm persistence, ownership và concurrency với barrier xác định. Fake storage không chứng minh Azure E2E; notification seed không chứng minh producer. Concurrency test phải có fault/deadlock/rollback assertions và không dựa sleep để ép lịch.

## 8. Ngoài phạm vi

- Không frontend, Buyer portal, thanh toán, phân phối lợi nhuận, partial buyer deliveries, reopen/cancel workflows.
- Không producer notifications ngoài FE-02, email/SMS/push, outbox dùng chung hoặc generic idempotency framework nếu chưa được duyệt riêng.
- Không public Blob, arbitrary external URL imports, credential provisioning hoặc đọc/ghi secrets.
- Không sửa SPEC/ADR đã APPROVED, CONSTITUTION/rules, committed migrations hoặc mở rộng quyền G6 sang FE-02.
- Không coi file content validation là malware scan; nếu môi trường yêu cầu scan trước download phải bổ sung gate thiết kế và acceptance riêng.
- Không claim toàn hệ thống đã audit compliant do chỉ bổ sung FE-02.

## 9. Tổng hợp Kết quả Giải quyết Câu hỏi & Quyết định Kiến trúc (Q1–Q7)

Toàn bộ 7 nhóm câu hỏi đã được giải quyết qua kết quả AI Review đa chiều và Lead Architect synthesis:

- [x] **Q1 — Reservation Semantics & Chống Capacity Deadlock:** Đã giải quyết tại §5.2. Công thức chuẩn hóa $O_s = \max(Q_s - A_s - J_s, 0)$ khi request còn trong hạn và chưa giao đủ. Khi quá hạn hoặc đã giao đủ lượt, $O_s = 0$. QC reject không tự động tái cấp quyền giao cho request cũ, giải phóng hạn ngạch ngay lập tức vào $B$. Không thêm enum status mới cho Domain.
- [x] **Q2 — Withdrawal Soft-Delete qua Filtered Index & Backfill:** Đã giải quyết tại §5.1. Thay thế unique index hiện tại bằng Filtered Unique Index `[DeletedAt] IS NULL` (`UX_OutputCommitments_ActivePair`). Khi nộp lại dùng `POST` tạo bản ghi mới bình thường. Dữ liệu cũ backfill giá trị `N'N/A - Migrated Baseline'`.
- [x] **Q3 — Concurrency & Locking Protocol (sp_getapplock):** Đã giải quyết tại §5.3. Sử dụng SQL Server Application Lock độc quyền với resource `OutputContract:{id}` (timeout 5s) trên 5 use case mutation trọng yếu. Khóa đầu tiên -> Re-check `OutputContract.Status == Open` -> Xử lý con -> Commit. Triệt tiêu hoàn toàn race condition tạo lô mồ côi (UC-028 vs UC-031) và sai lệch kiểm định lô cuối (UC-029 vs UC-031).
- [x] **Q4 — Azure Blob Staging Ledger, Security & OpenAPI Exception:** Đã giải quyết tại §5.4. Tách bảng `StagedUploads` khỏi Domain `Attachment`. Kiểm tra Magic Number (%PDF-, JPEG, PNG, DOCX/XLSX PK), Bounded OOXML decompression (50MB, 100:1), CountingStreamWrapper ngắt tại byte 10,000,001 (413). Đề xuất ngoại lệ Scoped Media Type cho upload (multipart) và download (octet-stream).
- [x] **Q5 — ClientIp Audit & An toàn Vận hành ADR-022:** Đã giải quyết tại §4 và §5. Tái sử dụng `ChangeHistory.ClientIp` theo CONSTITUTION Điều 2; trích xuất duy nhất từ `IClientIpProvider`. Tuyệt đối không serialize ClientIp vào JSON snapshots (`OldValues`/`NewValues`). Điều chỉnh cấu hình retention worker để tránh nguy cơ StopApplication.
- [x] **Q6 — Notification Safe DTOs & Phân tán Tải UC-024:** Đã giải quyết tại §5.5 và §5.6. Mở rộng `RecordTypeWhitelist` cho 3 target mới với Safe DTOs loại bỏ trường thương mại và kiểm tra quyền fail-closed 404. Tách biệt thông báo 1-1 (stage trong transaction) và thông báo 1-to-many fan-out của UC-024 (phát tán bất đồng bộ qua outbox/background worker để API < 2s).
- [x] **Q7 — NFR & Tiêu chuẩn Vận hành:** Đã tích hợp các biện pháp kiểm soát tải: ngắt kết nối stream tải tệp sớm, application lock timeout 5s map sang 409, phân tách summary khỏi paged lists bảo toàn chuẩn `PaginatedList<T>`.

## Trước khi chuyển sang APPROVED

- [x] Review kỹ thuật độc lập với tác giả qua quy trình AI Review đa chiều toàn diện (Lead Architect + 4 Dimensional Reviewers).
- [x] Mọi discrepancy với nguồn/SPEC nền có quyết định và giải pháp ghi rõ (đã xử lý cả 25 phát hiện cốt lõi).
- [x] Đã hoàn thiện toàn bộ câu hỏi kỹ thuật ở §9.
- [ ] Reviewer / Người dùng xác nhận duyệt SPEC (`Status: APPROVED`).
- [ ] Sau khi SPEC APPROVED, khởi tạo Execution Plan triển khai chi tiết từng file và chờ duyệt trước khi viết mã nguồn.
