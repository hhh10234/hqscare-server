# FE-02 API — Amendment v0.3

> Status: APPROVED — thiết kế D01–D13 do người dùng chọn ngày 2026-11-14; đồng bộ G0 và Execution Plan được người dùng duyệt ngày 2026-11-15: “duyệt quyết định cho cả 2 bước”.
> Phạm vi quyền: plan `../../plans/2026-11-14-fe02-contract-fulfillment-implementation.md`, G0. Agent ghi nhận quyết định, không tự nghiệm thu implementation.
> Tài liệu này cùng phần không bị thay thế của `SPEC.md` tạo SPEC v0.3. Nếu khác nhau, amendment này là nguồn hiện hành. Nội dung v0.2 tại SPEC được giữ để truy vết, không thực hiện lại những đoạn đã bị thay thế. AC A01–A50 giữ ID; không có AC nào được đánh Passed từ việc duyệt tài liệu.

## 1. Phạm vi thay thế và lịch sử

| D | Phần v0.2 bị thay thế/bổ sung | Quyết định hiện hành |
| --- | --- | --- |
| D01 | §3.4, §5.1, §6, Q2 | DeletedAt, rút giữ record và quantity; POST lại tạo ID mới; filtered unique active |
| D02 | §5.2, Q1 | Reservation giữ pending QC dù giao đủ/hết hạn; công thức mục3 dưới |
| D03 | §5.6 summary ngang page | Chỉ items/metadata; summary endpoint riêng, không hứa snapshot liên request |
| D04–D06 | §5.4, Q4/Q7 | File limit khác body limit; SQL CAS claim/cleanup; bounded content validation, không malware-scan claim |
| D07 | §5.3, Q3/Q7 | Application abstraction; mọi mutation contract; phân loại applock; events/log sau outer commit |
| D08 | §3.10, §5.1/5.6 | Complete nhận staged upload IDs/token, claim Attachment cùng transaction |
| D09 | §4/§9 Q5 | FE02 audit-IP recording scope được mở bằng ADR027; không bỏ fail-closed/retention |
| D10 | §5.5, Q6 | Fanout publish và delivery: SQL recipient snapshot/job cùng commit; worker fenced/deduped |
| D11 | §3.8/3.12 | Scoped guards, rồi stale token409 trước state Inspected400 |
| D12 | §5.1 backfill/default | Migration mới; backfill có provenance, xóa default cả model lẫn database cho insert mới |
| D13 | §8/§9 và labels nghiệm thu | Quyền G0 hẹp; exact package/Azure/NFR gate còn mở; không claim kiểm chứng runtime |

Nguồn phê duyệt và tám vector D02 giữ tại plan conflict-resolution. Không sửa Domain SPEC v1.0.0 hoặc ADR cũ; các delta Domain/Persistence FE02 trong amendment này áp dụng trong scope backend API đã duyệt. Không mở Buyer portal, partial handover, reopen, generic outbox hoặc policy hai repo.

## 2. Withdraw, đọc lịch sử và pagination

- OutputCommitment có `DeletedAt` nullable UTC, chỉ Domain Withdraw gán. Quantity vẫn dương, record/history không hard-delete. Unique `UX_OutputCommitments_ActivePair` trên `(MemberOrchardId, SupplyRequestItemId)` với `[DeletedAt] IS NULL`.
- POST lại trước hạn tạo ID mới; không reactivate ID cũ. Revise/withdraw ID đã rút sau khi scope/Open/token hợp lệ trả400 `OutputCommitment.AlreadyWithdrawn`; stale token vẫn409 `Common.ConcurrencyConflict`. Không cho phép zero quantity để rút.
- Owner GET đúng ID cũ trả200 detail gồm `deletedAt` và token, sau kiểm ownership như record active. Owner collection và HTX aggregation mặc định **active only**, không thêm includeDeleted trong scope này. Detail ID cũ + ChangeHistory giữ lịch sử; không global query filter che mất dữ liệu audit. Record foreign/missing luôn404 `OutputCommitment.NotFound`.
- Batch submit chỉ một contract; duplicate supplyRequestItemId trong payload400 validation. Không tự lấy nhiều contract locks tùy input.
- Mọi page chỉ `{items,metadata:{pageNumber,pageSize,totalCount,totalPages,hasPreviousPage,hasNextPage}}`. Summary riêng routes v0.2; hai HTTP reads có thể ở hai thời điểm khác nhau. Sort ổn định thêm Id, SQL aggregate trước paging, không join nhân totals. Default page1,size20,max100.

### UC024 Draft update item identity — scoped clarification approved 2026-11-17

User selected “Cập nhật theo item ID” and explicitly permitted this narrow amendment update. PUT `/api/supply-requests/{id}` keeps `rowVersion,notes?,items[]`; each item optionally includes `id`. Existing ID updates that same Draft item and retains its identity; no ID creates a new item. Omitted existing items remain unchanged. No deletion/removal/hard-delete is supported by this increment. IDs must belong to the target Draft request; foreign/missing IDs return scoped404. Duplicate IDs in one payload fail validation400. Published remains immutable; contract scope/Open and rowVersion precedence remain unchanged. This clarification authorizes the design only, not implementation acceptance, release, or other SPEC/ADR changes.

## 3. Supplementary reservation và quota

Từng contract item dưới contract transaction: R=required; A=sum accepted của Inspected lots đúng item, một lần/lot. Với từng supplementary s: Qs=additional; Ds=sum delivered lũy kế mọi lot gắn s kể cả Inspected; Ps=sum delivered của lot gắn s còn Delivered/pending QC.

- Us=max(Qs−Ds,0) nếu todayVN<=deadline(s), ngược lại0.
- Os=Ps+Us; B=max(R−A−sum Os,0).
- Batch quantity mới<=B; required không tăng. Giao lot gắn s chỉ khi còn hạn và Ds+newQuantity<=Qs. Reject không giảm Ds hoặc hồi quota s cũ; tạo request mới dùng B đã tái tính. Không trừ accepted thuộc s lần hai ngoài A.
- Hết hạn chỉ nhả chưa giao, không nhả pending QC. Không thêm supplementary lifecycle; không thêm ordinary delivery<=allocation cap.
- Hai batch mới không có contract rowVersion input trong route v0.2: nếu cả hai lấy khóa thành công, bên sau tái tính B và nhận400 `SupplementaryRequest.QuantityExceedsRemaining` khi vượt. Lock timeout/deadlock phân loại409 riêng, không coi mọi bên thua là business400.

Tám vector (R,A,Q,D,P,active→O,B): (100,60,40,0,0,true→40,0); (100,60,40,40,40,true→40,0); (100,60,40,40,40,false→40,0); (100,90,40,40,0,true→0,10); (100,60,40,20,20,true→40,0); (100,60,40,20,20,false→20,20); (100,70,40,20,0,true→20,10); (100,70,40,20,0,false→0,30).

## 4. Contract mutation transaction và post-commit

Áp dụng create/update/publish supply, submit/revise/withdraw commitment, allocation, delivery, QC, supplement, complete và claims gắn business mutation. Contract creation bảo vệ bằng atomic save/unique code; upload chưa có contract dùng ledger riêng.

Application khai abstraction; Infrastructure quản lý SQL transaction và parameterized transaction-owned `sp_getapplock`, resource `OutputContract:{id:D}` chuẩn invariant lower-case GUID, Exclusive, timeout5000ms. Route child-only chỉ resolve candidate parentId tối thiểu không tracking trước transaction; sau acquire phải reload/reauthorize mọi parent-child/origin liên quan. Không giữ child lock rồi chờ parent applock. Kiểm Open/deadline bằng clock mới/token sau chờ; UoW save một lần rồi outer commit. Handler/repository không SaveChanges.

| Kết quả acquire | Kết quả adapter/pipeline |
| --- | --- |
| >=0 | Tiếp tục dưới transaction |
| -1 | Rollback; typed Result failure Common.ConcurrencyConflict, HTTP409 |
| -3 | Rollback; classified deadlock Common.ConcurrencyConflict, HTTP409 |
| -2 | Cancellation; không Result409/success; rollback/dispose |
| -999 hoặc mã âm khác | Unexpected exception/global handling; rollback; không409 giả |
| ct đã canceled | Propagate cancellation ưu tiên, kể cả vừa có acquire result khác |

SQL exception không nhận diện vẫn exception, không blanket timeout/connection loss=>duplicate409. Event dispatch và success-log collector phải đợi outer commit xác nhận thành công; rollback/save failure/commit failure không phát pending success và không rò lần lưu sau. Commit acknowledgement bị mất có thể là outcome unknown: không claim SQL chắc chắn rollback; client reconcile bằng GET ID/code, không tự retry whole mutation. Lỗi post-commit không mô tả là business đã rollback.

Allocation preview snapshot nhất quán gồm relevant pairs (cả absent allocation), active commitments, quantities và state. Token server-authenticated/purpose-scoped; apply re-evaluate dưới khóa, patch chỉ explicit pairs. No-op không history/notification. Khóa FE02 không tự bảo vệ writer feature khác; kiểm writer/authorization context trong implementation, không tuyên bố race-free toàn repo.

QC sau validation và scope→contract Open thì so rowVersion trước Inspected state. Cùng token cạnh tranh: một success, một409. Token hiện tại của Inspected:400 `DeliveryLot.InvalidStatusForInspection`. QC mass/quality/reason catalog400 cũ giữ nguyên; không deduct harvest.

## 5. Upload, claim và completion contract

Routes giữ đúng bảng v0.2, nhưng complete thay attachment-input bằng:

- `rowVersion,handoverDate,buyerDeliveries[{contractItemId,quantity}],finalUploadIds[],primaryFinalUploadId,uploadRowVersions`.
- `uploadRowVersions` là object keyed theo upload GUID chuẩn, value base64 token trả từ receipt. Cả create optional `commercialUploadIds[]` và complete dùng mapping này; key set phải đúng tập upload IDs đang claim, không extra/missing. Nếu không commercial files thì mapping rỗng. Không nhận AttachmentId/URI/SAS do client tự nhận là final evidence.
- Receipt upload/GET receipt trả `id,purpose,targetContractId?,originalFileName,contentType,fileSize,expiresAt,status,rowVersion`; không blob key/URL/ETag/SAS. Id/property naming contract sẽ đi vào typed DTO/OpenAPI, không dùng object/dictionary tùy tiện ngoài mapping token có nghĩa rõ này.
- Commercial purpose chỉ HTX, upload chưa bind target khi dùng create. FinalDeliveryReceipt phải targetContractId có thật và Open, được phép HTX; claim chỉ đúng contract. Actor từ JWT. Uploads của actor khác/missing/foreign-target trả404 `Attachment.UploadNotFound`; đúng scope nhưng wrong-purpose400 `Attachment.InvalidUploadPurpose`; hết hạn400 `Attachment.UploadExpired`; token stale/status không còn claimable409 `Attachment.UploadConflict`.
- Claim CAS kiểm ID, actor, target/purpose, Staged, ExpiresAt>nowUTC, rowVersion. Tạo Attachment/link primary/business/history và transition Claimed cùng SQL transaction. TTL24h; bằng ExpiresAt là expired. Rollback giữ staged nếu transaction không commit; không detach Claimed endpoint.
- Complete ít nhất một distinct upload, primary trong tập; validate toàn bộ buyer deliveries đúng mỗi contract item một lần, 0<=quantity<=accepted, no partial mutation. HandoverDate<=todayVN, không lower bound signing. Domain final ref vẫn bắt buộc, trả `OutputContract.FinalHandoverDocumentRequired` nếu null/blank; API empty list là validation400 trước Domain, không hai expected thay nhau.
- Output response chứa actual Attachment IDs và primaryAttachmentId sau claim, không trả staged IDs như linked files.

### Lifecycle và reconciliation

Ledger SQL trước upload; random server object key không reuse/overwrite; `Uploading→Staged→Claimed` hoặc `Uploading/Staged→Deleting→Deleted`. Staged chỉ sau validate/upload thành công. Cleanup CAS Deleting **commit trước** Azure delete; claim chỉ Staged; grace1h chỉ scheduling, không proof chống race. Delete exact key/ETag; linked/Claimed tuyệt đối không delete. Late upload không được hoàn tất Staged nếu mất state; dọn đúng own attempt. Restart sweep Uploading/Deleting, reconcile inventory-owned prefixes/tags với ledger/link, không scan/delete arbitrary container. Không giữ SQL transaction qua Azure network. Xem ADR025; adapter failures không bao giờ tạo empty-file success.

## 6. File limits và media

- File<=10,000,000 byte; total request<=10,100,000 byte. Count actual file bytes và reject tại10,000,001 trước response starts; không abort transport rồi hứa đã gửi ProblemDetails.
- Multipart một file part `file`, field `purpose` required và `targetContractId` optional theo purpose; tối đa3parts, không duplicate/unknown fields. Boundary<=128 ASCII chars, headers<=8/part và tổng header bytes<=8192/part; filename input<=1024 chars, metadata field value<=128 chars. Purpose enum Commercial/FinalDeliveryReceipt, target valid GUID. Proxy/Kestrel/FormOptions alignment chỉ đúng upload route; upstream error contract cần config/test riêng.
- PDF/JPG/JPEG/PNG/DOCX/XLSX; không SVG. Extension/MIME/signature phải tương thích, DOCX/XLSX phải đúng OOXML content types/structure, không chỉ PK magic. Không macro/external relationships/identified active content; XML DTD prohibited, resolver null. Không filesystem extraction.
- OOXML actual total decompressed<=50,000,000 byte, per-entry<=20,000,000, count<=2048, ratio<=100:1; streamed counters không tin sizes trong header. Vi phạm/malformed400 `Attachment.InvalidFileContent`, unsupported format400 `Attachment.UnsupportedFileType`. Không claim malware scan hoặc chặn tuyệt đối mọi active payload PDF/Office.
- Filename sanitize cả slash styles/control/CRLF; basename cap255 chars, fallback `document` + trusted extension. Download `Content-Disposition: attachment` RFC6266/5987, `nosniff`, `Cache-Control: private, no-store, max-age=0`; không public redirect.
- Scoped media exception chỉ `POST /api/contract-document-uploads` multipart/form-data và `GET /api/output-contracts/{id}/attachments/{attachmentId}/content` application/octet-stream. Mọi lỗi trước stream ProblemDetails; các JSON endpoints cũ không đổi.

### Error precedence/API pins

Validation lỗi shape/required/range thuần chạy trước transaction; HTTP auth theo pipeline hiện hành. Sau đó scope404→contract Open409→stale token409→state/deadline/business guards. Validation field errors root `Common.ValidationFailed`, codes3đoạn; Domain vẫn tự enforce invariants và giữ codes2đoạn.

| Input/tình huống cụ thể | Expected xác định |
| --- | --- |
| Create items=[] | 400 validation field items, `OutputContract.Items.Required` |
| Create expiry<signing | 400 validation field expiryDate, `OutputContract.ExpiryDate.PrecedesSigning`; Domain direct factory vẫn `OutputContract.ExpiryDatePrecedesSigning` |
| Create item deliveryDeadline<todayVN | 400 validation field items[n].deliveryDeadline, `OutputContract.DeliveryDeadline.InPast` |
| Publish response deadline đã qua sau khi chờ | 400 `OrchardSupplyRequest.ResponseDeadlineExpired`; input relation response>delivery bị validation400 `SupplyRequestItem.ResponseDeadline.ExceedsDelivery` |
| Complete finalUploadIds=[] | 400 validation `OutputContract.FinalUploadIds.Required` |
| Download Attachment/link foreign hoặc missing | 404 `Attachment.NotFound` |
| Link hợp lệ nhưng Azure object missing trước stream | 404 `Attachment.ContentNotFound`; không200 rỗng |
| Storage dependency lỗi bất thường trước stream | Global500 `Common.UnexpectedError` (`ApiErrorCodes.UnexpectedError` đã đối chiếu source); không lộ provider text |
| Quá file/body limit | 413 `Storage.PayloadTooLarge` do HTTP pipeline catalog Api; không thêm Http status vào Domain ErrorType |
| Malformed multipart | 400 `Common.ValidationFailed` với `Common.InvalidInput` và field tương ứng; wrong/unsupported media415 `Common.UnsupportedMediaType` |

Các mã mới phải khai đúng layer theo ADR017 và kiểm catalog tests/changelog; mô tả literals tiếng Anh. Global500 code phải đối chiếu source hiện hành trước pin report nhánh đó, không coi tên đề xuất ở đây cho phép rename existing catalog.

## 7. Notifications và audit IP

Giữ bảng recipient/target v0.2 và UC086 semantics. Allocation changed/QC/supplement Notification rows cùng transaction; allocation no-op không history/notification. Publish và delivery fanout: scoped SQL job + **distinct recipient-user snapshot ledger** tại business commit, set-based INSERT SELECT. Worker batch insert Notifications và progress cùng transaction; unique(EventId,RecipientId), CAS lease với fencing; crash/retry/two-workers không mất/trùng. Recheck mất tư cách được loại, không thêm owner mới vào event cũ; open target luôn check quyền hiện tại. Delivery fanout không bị bỏ sót. Không generic outbox, mediator loop hoặc giả actor worker.

UC023–031 và staging mutations cần audit trong phạm vi ADR027. ClientIp nullable trusted IClientIpProvider, không fabricate/backfill; null khi unknown. IP không snapshots/notifications/DTO/business logs. Giữ30×24hUTC nulling/access restricted/startup purge/restore fencing/fail-closed ADR022, **không** bỏ StopApplication. Original actor metadata giữ qua worker, system actor phù hợp ActorType không giả JWT. Ops/grants/backups/proxy chưa được tự nghiệm thu.

## 8. Migration, verification và quyền còn lại

Migration mới duy nhất, filtered active pair và rowVersions, technical tables theo ADR024–026. Legacy DeliveryInformation/SupplementaryResponseInformation marker `N/A - Migrated Baseline` chỉ rows cũ, remove defaults cả EF/DB cho insert mới; upgrade seeded baseline tests, không hard-delete để xanh. Down không phá history; operational forward-fix/restore giữ retention.

A01–A50 là acceptance pending, không “đã nghiệm thu”. Report bổ sung branch theo FT trước code; Unit không thay HTTP/SQL multi-request. Domain events/nonFE02 auth/publication regression bắt buộc khi đổi shared pipeline. Azure thật A48 không thay fake. Normal/contended NFR, dataset100users/percentile cần measurement protocol;5s lock không chứng minh2sAPI. Exact Azure SDK package/Identity option và test resource provisioning chưa được duyệt trong G0. Không thay CONSTITUTION, ADR cũ, migration cũ hoặc frontend.
