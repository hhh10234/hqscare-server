# SPEC — Owner CareTask Execution, Verification & Private Photos (UC-057/058, Issue #50)

> Version: 1.0.0 | Owner: Backend Navigator | Ngày: 2026-11-22
> Status: APPROVED — Navigator chốt contract ngày 2026-11-22 theo quyền người dùng giao; snapshot trước approval tại evidence117 và Duyệt mới nhất của plan. Chỉ mở lát report-plan/case authoring, không mở code/runtime.
> Phạm vi: hợp đồng API và thiết kế kỹ thuật; không chứng nhận implementation/runtime/deployment/DONE.

## 1. Bối cảnh & Mục tiêu

Bổ sung API OrchardOwner Start/Complete (UC-057), Rework/Verify (UC-058), upload ảnh riêng tư và đọc/projection chứng từ cho Issue #50. Kế thừa `../feat-care-task/SPEC.md` v1.2.2 (Domain/Persistence) và đường đọc hiện hữu ở `../feat-care-task-management-api/SPEC.md`; không sửa lịch sử hoặc mở toàn bộ Worker Portal.

Thiết kế do writer đề xuất, Navigator review các vòng và nhận tại review09/gates-review05 trong hồ sơ Navigator. Bản này hợp nhất nội dung đã nhận thành nguồn contract trong repo; các proposal local là nguồn truy vết, không phải normative dependency ngoài repo. Khi khác với proposal/draft cũ, bản SPEC này chi phối API của Issue #50. Các câu BLOCKED/Pending Approval trong hồ sơ cũ là lịch sử; quyền triển khai hiện hành chỉ theo Duyệt mới nhất của plan, không suy từ Status SPEC.

Plan điều phối: `C:/Users/hhhtt/Downloads/hqscare-navigator/.sdd/plans/2026-11-19-uc057-058-owner-execution-verification.md`. Nơi tác nghiệp SPEC: worktree writer `D:/HQSCare_Server_UC049`; chưa commit/push hoặc đưa vào develop. Không đồng bộ bằng cách tự checkout/pull hay chép đè SPEC khác.

## 2. Actor & Quyền

- **SEC-01:** THE hệ thống SHALL yêu cầu JWT hợp lệ và role `OrchardOwner` cho cả sáu endpoints; actor chỉ lấy từ `ICurrentUser`, không nhận owner/user override từ client.
- **SEC-02:** WHERE thiếu/invalid token, SHALL trả401; WHERE thiếu role, SHALL trả403; WHERE task thiếu hoặc orchard thiếu/không thuộc caller, SHALL trả404 `CareTask.NotFound`, không lộ dữ liệu foreign.
- **SEC-03:** THE hệ thống SHALL kiểm ownership bền trước mở stream riêng tư hoặc đột biến; lookup orchard nếu navigation chưa load, không giả navigation tồn tại. Không cấp quyền Admin/Worker thay Owner trong SPEC này.
- **SEC-04:** WHERE Complete tham chiếu ảnh thiếu, sai binding/owner/type, blob mất hoặc đã bị cleanup claim, SHALL trả400 `CareTask.PhotoAttachment.InvalidAttachment` đồng nhất; không phân biệt nguyên nhân để dò ID.

## 3. Yêu cầu chức năng (EARS)

### 3.1 Hợp đồng chung và bốn action

**API-01:** THE hệ thống SHALL cung cấp đúng sáu routes (GUID route parameters):

| Method / Route | Request | Success |
| --- | --- | --- |
| POST `/api/care-tasks/{id}/start` | StartCareTaskRequestDto | 200 CareTaskActionResponseDto |
| POST `/api/care-tasks/{id}/complete` | CompleteCareTaskRequestDto | 200 CareTaskActionResponseDto |
| POST `/api/care-tasks/{id}/rework` | RequestCareTaskReworkRequestDto | 200 CareTaskActionResponseDto |
| POST `/api/care-tasks/{id}/verify` | VerifyCareTaskRequestDto | 200 CareTaskActionResponseDto |
| POST `/api/care-tasks/{id}/photos` | multipart streaming, đúng một file `file`; optional Idempotency-Key tối đa64 ký tự | 201 AttachmentDto + Location private GET; replay verified200 |
| GET `/api/care-tasks/{id}/photos/{photoId}` | Accept image/* hoặc */* | 200 private binary stream |

Bốn action dùng application/json; upload là ngoại lệ request multipart/form-data có boundary; private GET trả image/jpeg, image/png hoặc image/webp. Upload success JSON. Mọi lỗi dùng application/problem+json RFC9457 theo pipeline repo. Không public finalize endpoint.

**API-02:** THE hệ thống SHALL validate rowVersion Base64 đúng8bytes; tracked-load CareTask có Resources.InventoryItem, kiểm owner, so `SequenceEqual` trước mutation, đặt EF OriginalValue để bắt commit race, trả token mới sau UoW commit. Handler không SaveChanges; rollback giữ task/kho/ảnh/audit nguyên tử. Thời gian từ TimeProvider, lưu UTC; ngày nghiệp vụ UTC+7.

**ACT-01:** WHEN Start hợp lệ ở Scheduled, SHALL gọi `CareTask.Start(now)` chuyển InProgress, ghi StartedAt; giữ khóa sửa execution details theo Domain hiện hữu.

**ACT-02:** WHEN Complete hợp lệ ở InProgress, SHALL yêu cầu1..10 photo GUID hợp lệ, notes optional tối đa500; gọi `ReportCompletion(now, ids, notes, actingWorkerId:null)`, lưu Current, chuyển Completed, tắt invitation. Request không có laborCost. Từng ảnh phải qua PHOTO-05 và CAS ở DATA-04 trong cùng task UoW.

**ACT-03:** WHEN Rework hợp lệ ở Completed có Current, SHALL yêu cầu reason trim không rỗng/tối đa500, gọi `RequestRework(actor, owner, reason, now)`, đưa Current cùng ReworkedAt/Reason/By vào History, Current=null, chuyển InProgress (không ReworkPending). Response completedAt lấy CurrentCompletion?.CompletedAt nên null sau Rework, không xóa timestamp lịch sử entity.

**ACT-04:** WHEN Verify hợp lệ ở Completed có Current, SHALL gọi `Verify(actor,owner,now,resourceInputs,actualVerifiedDate,totalLaborCost)`; giữ Current/History, ghi VerifiedAt/By, chuyển Verified. Exactly một input/resource đã lập kế hoạch, không duplicate/foreign. Task không resource nhận null/rỗng, không nhận phần tử thừa. Validate toàn bộ trước mutation.

**ACT-05:** THE hệ thống SHALL yêu cầu actual material>=0 với precision18,4; tool returned/damaged/lost đầy đủ, không âm, số nguyên và tổng=planned; money optional>=0 precision18,2. ActualVerifiedDate DateOnly? không tương lai theo ngày VN. Domain tự consume/release/move tool đúng một lần, chỉ reservation task này; handler không posting lần2. Cho phép material actual>planned và tồn âm theo ADR019. NextExpectedDate trên CareTask bằng (actualVerifiedDate hoặc ngày VN của verifiedAt)+CycleIntervalDays khi cycle>0; theo quy tắc OD-1 (GBR-52 ratified 2026-11-25), khi `task.ExpectedCareId != null && task.ExpectedCare?.CareAction?.Recurrence == CareActionRecurrence.Recurring && task.NextExpectedDate.HasValue`, `VerifyCareTaskCommandHandler` cập nhật `ExpectedCare.ExpectedDate = task.NextExpectedDate.Value` trong cùng SQL transaction Verify (khi `CareActionRecurrence.OneTime` thì giữ nguyên `ExpectedCare.ExpectedDate`).

### 3.2 Ảnh, streaming và projection

**PHOTO-01:** THE hệ thống SHALL phân tích multipart ở Api qua DisableFormValueModelBinding và MultipartReader, không IFormFile buffering trước admission. Envelope12MiB; file1KiB..10MiB; HeadersLengthLimit16384, HeadersCountLimit16, BodyLengthLimit10MiB; loop budget3sections và chỉ một file section name=file, section thừa/sai từ chối. Boundary không phải magic bytes ảnh.

**PHOTO-02:** THE hệ thống SHALL loop-read prefix tối đa16bytes từ section.Body nonseekable, yêu cầu ít nhất12bytes, kiểm JPEG FF D8 FF / PNG signature / RIFF+WEBP. Chỉ giữ prefix trước admission; không tin X-File-Size. Sau lease hoặc ReplayPending, replay đủ prefix trước buffer/hash; spool RAM threshold1MiB/file ceiling10MiB, count/hash SHA256 toàn bytes. Api sở hữu protocol/replay adapter; Application nhận clean file stream + metadata qua abstraction, không phụ thuộc MVC/WebUtilities.

**PHOTO-03:** THE hệ thống SHALL validate cả Identify và Load trong decoder ngoài API bằng ImageSharp3.2.0; dimension mỗi chiều<=4096. MaxFrames=1 chỉ giới hạn decode, không chứng minh static. JPEG static; GIF reject; WebP kiểm animation flag và FrameMetadataCollection, reject animation. PNG bounded scanner tối đa10MiB/1000chunks tới IDAT: acTL trước IDAT=Animated; tới IDAT không acTL=StaticProven; short read/bounds/overflow/EOF/IEND trước IDAT/hết budget=InvalidOrUnproven và fail-closed. Không dùng FrameMetadataCount/AnimationCount giả. Static probe không thay full pixel Load; rewind offset0 trước decode và storage, lưu đúng bytes đã validate.

**PHOTO-04:** THE hệ thống SHALL dùng key server-generated task-scoped, immutable create-only và có identity attempt/lease; không lấy client filename làm path và không overwrite/reuse key cũ. Attachment.FileUrl lưu storage key, không URL public; DTO DownloadUrl suy từ private GET route. Chỉ metadata filename dùng hiển thị với framework header encoding, không nội suy header thô. Production Azure private Blob; dev/test LocalFileStorage ngoài webroot. Không public SAS bypass ownership.

**PHOTO-05:** THE hệ thống SHALL kiểm Attachment đúng EntityType="CareTask", EntityId=taskId, FileType.Photo(1), DocumentKind.CompletionPhoto(4), ActorType.User(1); Complete còn UploadedBy=currentUser và physical Exists. Exists/magic không phải decode-integrity proof; integrity được thiết lập lúc upload, key write-once. Ảnh ID trong History không được submit lại (ReusedHistoricPhoto); không tuyên bố chặn cùng bytes với ID mới. Duplicate submitted IDs không thể thỏa CAS rowcount=submitted count.

**PHOTO-06:** THE hệ thống SHALL owner-scope private GET trong Application Query Handler, kiểm binding/type/actor trước OpenRead; controller chỉ Send/map/FileStreamResult, ASP.NET dispose stream. Security headers `X-Content-Type-Options: nosniff`, `Cache-Control: private, no-transform, max-age=86400`, Content-Disposition inline qua framework. Audit structured cho GET thật tới server, không tuyên bố log lượt xem từ cache. Task detail qua ICareTaskQueries trả DTO, chỉ join IDs trong Current/History với đầy đủ binding; không đưa staging vào báo cáo. Không dùng write repository để đọc DTO, không lộ storage key.

### 3.3 Lỗi & edge cases (normative)

| ID | WHERE điều kiện | THE hệ thống SHALL trả / hành vi |
| --- | --- | --- |
| ERR-01 | rowVersion thiếu/sai Base64/khác8bytes | 400 CareTask.RowVersion.Required / CareTask.RowVersion.InvalidFormat |
| ERR-02 | token stale hoặc EF concurrent commit | 409 Common.ConcurrencyConflict; không partial mutation |
| ERR-03 | sai state hoặc thiếu Current cần thiết | 409 CareTask.InvalidStatusTransition |
| ERR-04 | ảnh null/rỗng/Guid.Empty hoặc >10 | 400 CareTask.PhotoAttachmentIds.Required / ExceedsLimit |
| ERR-05 | notes>500 | 400 CareTask.CompletionNotes.MaxLength |
| ERR-06 | reason blank/>500 | 400 CareTask.ReworkReason.Required / MaxLength |
| ERR-07 | resource shape/precision/quantity invalid | 400 CareTask.ResourceVerifications.ItemInvalid hoặc Domain CareTask.InvalidResourceQuantity theo nơi phát sinh |
| ERR-08 | resource foreign orchard / tool sum mismatch | 400 CareTask.CrossOrchardTarget / CareTask.ToolQuantityMismatch |
| ERR-09 | actual date tương lai / money invalid | 400 CareTask.ActualVerifiedDate.FutureDate / CareTask.TotalLaborCost.Invalid |
| ERR-10 | prefix/signature/file size invalid | 400 CareTask.PhotoAttachment.InvalidBinaryFormat |
| ERR-11 | dimension quá trần | 400 CareTask.PhotoAttachment.DimensionsExceeded |
| ERR-12 | animation / PNG không chứng minh static | 400 CareTask.PhotoAttachment.AnimatedImagesNotAllowed / InvalidImageEnvelope |
| ERR-13 | pixel decode hỏng hoặc timeout | 400 CareTask.PhotoAttachment.DecodeFailed / DecodeTimeout |
| ERR-14 | multipart section sai/thừa | 400 CareTask.PhotoAttachment.UnexpectedMultipartSection |
| ERR-15 | envelope>12MiB | 413 ProblemDetails theo ingress pipeline |
| ERR-16 | staging admission vượt15slots/150MiB | 400 CareTask.PhotoAttachment.StagingQuotaExceeded trước spool |
| ERR-17 | ảnh binding/physical/claim/CAS invalid | 400 CareTask.PhotoAttachment.InvalidAttachment đồng nhất |
| ERR-18 | ID thuộc completion History | 400 CareTask.PhotoAttachment.ReusedHistoricPhoto |
| ERR-19 | idempotency đang chạy / lease fenced | 409 CareTask.PhotoAttachment.UploadInProgress / LeaseFencedOut |
| ERR-20 | lease cũ expired | 410 CareTask.PhotoAttachment.LeaseExpired; không tự refund ambiguous liability |
| ERR-21 | committed/referenced replay hash khác | 422 CareTask.PhotoAttachment.IdempotencyKeyPayloadMismatch |
| ERR-22 | daily admission>2GiB UTC | 429 Storage.DailyIngestionCeilingExceeded; rollback admission |
| ERR-23 | logical allocated+outstanding+worstcase vượt MaxVolumeBytes | 507 Storage.CapacityUnknownOrExceeded (canonical API code; alias VolumeCeilingExceeded trong proposal cũ không dùng) |
| ERR-24 | physical metric missing/stale>2h/đạt threshold | 503 Storage.CapacityUnknownOrExceeded; fail-closed |
| ERR-25 | ingress / decoder queue đầy | 503 Storage.IngressBusy / Storage.DecoderBusy |
| ERR-26 | storage network/service lỗi | 503 Storage.BlobUnavailable; Complete không coi service lỗi là blob missing |
| ERR-27 | sp_getapplock=-1 / -2 | rollback, 503 Storage.LockTimeout / Storage.LockCancelled |
| ERR-28 | sp_getapplock=-3 / âm khác | rollback, 409 Common.ConcurrencyConflict / 500 ProblemDetails + structured log |
| ERR-29 | Acquire commit unknown, DB unavailable | 503 Storage.DatabaseUnavailable + Retry-After:5; giữ attempt identity/no compensation |
| ERR-30 | Finalize commit unknown sau blob, DB unavailable | 503 Storage.CommitAmbiguous; không delete/refund |
| ERR-31 | GET ảnh thiếu/sai binding/task foreign | 404, không trả file hoặc metadata foreign |
| ERR-32 | không xác nhận decoder đã exit | quarantine slot, giữ permit, không over-respawn |
| ERR-33 | writer termination ambiguous | giữ Outstanding và staging vô thời hạn; không purge/refund kể cả admin |
| ERR-34 | restore thiếu ảnh tham chiếu hoặc không có backup đồng bộ | giữ API closed, maintenance disabled; không nhận recovery thành công |

Các nhánh401/403/404 chung áp dụng SEC-02. Validation fallback Domain CompletionReportRequired vẫn giữ; không đổi Domain code thành application validation code. Không lộ SQL/path/stack/secret trong ProblemDetails.

## 4. Yêu cầu phi chức năng

- **NFR-01:** THE hệ thống SHALL giới hạn ingress10active+5queue/node, temp spool<=100MiB/process; decoder<=5active+10queue. Queue reject theo ERR-25, không unbounded wait.
- **NFR-02:** THE hệ thống SHALL chỉ hỗ trợ worker Windows x64 trong lát đã thiết kế. Job Object mỗi worker JobMemoryLimit512MiB, JOB_OBJECT_LIMIT_JOB_MEMORY và KILL_ON_JOB_CLOSE; single process không child. IPC input<=10MiB/response<=4096bytes JSON success,width,height,mimeType,errorCode. Soft1.5s; hard2s do supervisor độc lập; lỗi/timeout/crash -> terminate, wait exit tối đa500ms; chỉ release permit sau exit verified+close handle, nếu không quarantine. using/pooling không hardcap hoặc instant-release promise; không tuyên bố an toàn vô điều kiện.
- **NFR-03:** THE hệ thống SHALL ghi ChangeHistory ActorType.User/client IP qua provider trong cùng UoW cho action fields (status/start/completion/verification/resources); không log raw image, token hoặc connection string. Domain inventory posting không lặp. Read audit khác mutation audit.
- **NFR-04:** THE hệ thống SHALL build/publish API kèm toàn worker payload (exe,dll,deps,runtimeconfig,ImageSharp dependencies) trong workers/decoder; API csproj là build dependency owner, ProjectReference ReferenceOutputAssembly=false. Default discovery AppContext.BaseDirectory/workers/decoder/HQSCare.DecoderWorker.exe. Real-worker integration tests copy payload vào test TargetDir; unit decoder in-process, infra supervisor dùng mock/dummy exe theo plan. Không chỉ copy exe vào Infrastructure output.
- **NFR-05:** THE hệ thống SHALL bảo toàn LICENSE/NOTICE ImageSharp3.2.0; phạm vi sử dụng đồ án chưa bàn giao doanh nghiệp do người dùng xác nhận, không tự khẳng định student exemption/Apache entitlement. Distribution/commercial handover phải đánh giá license riêng. Không đổi license repo để lách.
- Không đặt p95 Verify500ms hoặc upload10s thành AC: chúng chưa được chốt như cam kết. Numeric constraints bắt buộc là các trần/deadline đã nêu; load/deployment measurements cần quyền riêng.

## 5. Dữ liệu & giao dịch

### 5.1 DTO (JSON camelCase, enum strings, DateOnly yyyy-MM-dd)

```csharp
StartCareTaskRequestDto(string RowVersion)
CompleteCareTaskRequestDto(IReadOnlyList<Guid> PhotoAttachmentIds, string? CompletionNotes, string RowVersion)
RequestCareTaskReworkRequestDto(string ReworkReason, string RowVersion)
ResourceVerificationItemDto(Guid InventoryItemId, decimal? ActualQuantityUsed, decimal? ReturnedQuantity, decimal? DamagedQuantity, decimal? LostQuantity)
VerifyCareTaskRequestDto(IReadOnlyList<ResourceVerificationItemDto>? ResourceVerifications, DateOnly? ActualVerifiedDate, decimal? TotalLaborCost, string RowVersion)
CareTaskActionResponseDto(Guid Id, string Status, DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt, DateTimeOffset? VerifiedAt, DateOnly? NextExpectedDate, string RowVersion)
AttachmentDto(Guid Id, Guid TaskId, string FileName, long FileSize, string ContentType, int Width, int Height, DateTimeOffset UploadedAt)
```

TaskCompletionDto: completedAt, completedByWorkerId?, completedByWorkerName?, notes?, photos[]. TaskPhotoDto: id,fileName,contentType,fileSize,uploadedAt,downloadUrl (private route). Current/history mapped by payload IDs per record; returned action completedAt=CurrentCompletion?.CompletedAt.

Attachment giữ schema/factory thật: EntityType,EntityId,FileType,DocumentKind,FileUrl(storage key),FileName,ContentType,FileSize,UploadedBy,ActorType,UploadedAt. Không thêm trường giả UploadedByUserId/AttachmentKind/MemberOrchardId. Upload width/height response cần lưu metadata trong reservation/read model, không giả đã có cột Attachment.

### 5.2 Ledger, CAS và recovery

- **DATA-01:** THE hệ thống SHALL persist reservation Id,TaskId,CurrentUserOwnerId,IdempotencyKey?<=64,PayloadHash SHA256,Status,ChargeState,AttachmentId?,StorageKey,ReservedBytes,FileSize,AttemptKey,LeaseToken,ReservedAt,ExpiresAt(TTL30min),PurgeClaimedAt?,PurgeClaimToken?,PurgeCompletedAt?,ReferencedAt?,RequiresManualReconciliation. Unique(TaskId,AttemptKey); filtered unique(TaskId,CurrentUserOwnerId,IdempotencyKey) khi key nonnull. StorageVolumeAccounting singleton: TotalAllocatedBytes,OutstandingWriterLiabilityBytes,MaxVolumeBytes,RowVersion,LastObservedMetricTimestamp?,LastTelemetryPolledAt?,LastPhysicalBytesObserved?. DailyStorageIngestionLedger(DateUtc PK,IngestedBytes,MaxDailyIngestionBytes).
- **DATA-02:** THE hệ thống SHALL serialize quota changes bằng transaction-owned sp_getapplock timeout5000ms, thứ tự Global_StorageVolume_Accounting trước CareTask_PhotoUpload_{taskId} khi cần cả hai; kiểm return codes. Acquire lease/finalize dùng dedicated DbContext factory độc lập, không leak tracked entities vào MediatR UoW. SQL/EF parameterized; không SQL concat. Không giữ SQL transaction khi delete blob qua network; SQL rollback không rollback blob.
- **DATA-03:** THE hệ thống SHALL sinh AttemptKey trước Acquire commit; dưới Global→Task lock check staging count+1<=15 và sum(ReservedBytes)+10MiB<=150MiB cho mọi Status NOT IN(Referenced,Purged), logical allocated+outstanding+10MiB<=MaxVolumeBytes và daily UTC+10MiB<=2GiB. Acquire cộng Outstanding10MiB và daily10MiB nguyên tử; không tin kích thước client. Daily charge không refund do cancel/cleanup/reconcile. Replay không tạo lease mới/cộng admission lại; phải spool/hash bounded trước200, mismatch422, không decode/write storage lại.
- **DATA-04:** THE hệ thống SHALL dùng chuyển đổi nguyên tử dưới lock và CAS sau:

| Operation | Guard | Charge/counters |
| --- | --- | --- |
| Reconcile uploaded bytes | Id,Status=0,ChargeState=0,LeaseToken match; đọc old ReservedBytes bền | Outstanding -= old-actual, ReservedBytes=actual, hash/size persist,Status=1; lặp không trừ2lần |
| Finalize | Id,Status IN(0,1),ChargeState=0,LeaseToken match,ExpiresAt>now,PurgeClaimedAt IS NULL; blob đã upload+validate thành công | Outstanding -= ReservedBytes,Allocated += ReservedBytes,Status=2,Charge=1 và Attachment.Create trong cùng SQL transaction |
| Complete | TaskId,AttachmentId IN submitted,Status=2,ChargeState=1,PurgeClaimedAt IS NULL; binding/photo checks | Status=3,ReferencedAt=now,counters unchanged; affected rows phải bằng submitted count, không bằng rollback toàn action |
| Pre-finalize purge | Expired/Cancelled,Charge=0,claim token match,ConfirmedTerminated,physical delete success | Status=5,Charge=2; Outstanding-=ReservedBytes exactly once |
| Post-finalize orphan purge | Expired từ Committed unreferenced,Charge=1,claim token match,physical delete success | Status=5,Charge=2; Allocated-=ReservedBytes exactly once |

- **DATA-05:** THE hệ thống SHALL cleanup chỉ unreferenced sau TTL+quarantine24h; claim dưới Task lock, Complete và cleanup loại trừ nhau. Claim token takeover sau1h cho Expired/Cancelled; delete outside SQL transaction; refund CAS chỉ khi affected1, đúng counter cũ, giữ history. Referenced Current/History NoDelete kể cả task cancelled. Không hoàn quota khi mới claim hoặc chỉ nhìn thấy404.
- **DATA-06:** WHERE writer chưa hoàn thành bị cancel/expire, SHALL coi Local/Azure termination là TerminationAmbiguous nếu không có physical ACK; giữ Outstanding+staging,RequiresManualReconciliation=true, không purge/refund hoặc admin bypass. SAS expiry/lease expiry/blob lease/If-None-Match/ETag/snapshot404/quiesce admission không chứng minh in-flight writers dừng hoặc không recreate key. Indefinite logical liability không thay physical storage budget.
- **DATA-07:** WHERE Acquire commit unknown, SHALL fresh-context ResolveUploadAttempt dưới Task lock với same AttemptKey: found reuse; absent dưới serialization+unique chứng minh riêng Acquire không commit và chỉ retry same attempt/503; DB unavailable theo ERR-29. WHERE Finalize unknown sau blob, SHALL fresh-context resolve: Committed+AttachmentId→201; Uploaded→CAS finalize lại; DB unavailable theo ERR-30. Không sinh identity mới/compensate/refund/delete; absence không chứng minh toàn upload/liability không tồn tại.

### 5.3 Production capacity & restore contract

- **OPS-01:** THE hệ thống SHALL dùng Azure private Standard GPv2; soft-delete15ngày,versioning enabled,change-feed15ngày,PITR14ngày; SQL PITR14ngày. Account/region/LRS-vs-GRS/cost/physical threshold/backup provisioning/restore drill là gate deployment, không phải câu hỏi business còn mở hoặc bằng chứng đã cấu hình.
- **OPS-02:** THE hệ thống SHALL gate admission bằng observed physical datapoint, không poll time: null/stale>2h/bytes>=MaxPhysicalThreshold→503 fail-closed. Dùng ARM ArmClient.GetMonitorMetricsAsync(scope,ArmResourceGetMonitorMetricsOptions,ct), AsyncPageable<MonitorMetric>; Metricnames=UsedCapacity,Metricnamespace=Microsoft.Storage/storageAccounts,Aggregation=Average,Timespan; đọc Timeseries.Data.TimeStamp và Average. DefaultAzureCredential/Monitoring Reader scope StorageAccount. Pins thiết kế Blobs12.23.0,Monitor1.3.1,ResourceManager1.13.0,Identity1.17.2; chưa quyền install/restore/audit/compile. Min dependency constraints không là resolved graph/vulnerability evidence.
- **OPS-03:** WHEN restore SQL tạiT, SHALL quiesce API writes và disable maintenance, restore SQL/blob vềT, dry-run đối chiếu100% referenced IDs Current/History với physical blobs trước reopen. Thiếu ảnh giữ closed; ngoài14ngày chỉ dùng backup đồng bộ phù hợp nếu có; không có giữ closed. Quiesce không phải termination ACK và không tự cho phép bỏ liability. Đây là thiết kế runbook, không quyền chạy cloud/restore hiện tại.

## 6. Trạng thái & bất biến

```text
Scheduled --Start--> InProgress --Complete--> Completed --Verify--> Verified
                          ^                    |
                          +------Rework---------+
Reservation: Reserved(0) -> Uploaded(1) -> Committed(2) -> Referenced(3)
                       Expired(4)/Cancelled(6) -> Purged(5), chỉ khi đủ safety guards
Charge: Outstanding(0) -> Allocated(1) -> Refunded(2)
        Outstanding(0) -> Refunded(2), chỉ khi physical termination+delete proven
```

THE hệ thống SHALL cấm action ngoài state list; giữ invariants Domain cancellation hiện hữu, không thêm cancellation endpoint. Current/History chứng từ bất biến; không inventory posting hai lần; không double charge/refund; unknown outcomes giữ liability; không staging projection; không xóa Referenced; no public read bypass. Không thêm state ReworkPending/Overdue vào Domain.

## 7. Tiêu chí nghiệm thu (chưa tick; không phải hiện trạng đã đạt)

- [ ] AC-01 / SEC-01..04: JWT401,wrong-role403,task foreign/missing404 và uniform invalid attachment400 đúng từng nhánh, không lộ ảnh foreign.
- [ ] AC-02 / API-02,ACT-01: Start Scheduled→InProgress, StartedAt, khóa details và token sau commit; stale/race409 không partial write.
- [ ] AC-03 / ACT-02,PHOTO-05,DATA-04: Complete1..10ảnh binding hợp lệ, physical exists, CAS và audit cùng transaction; Current lưu notes/IDs, invitation off, no laborCost.
- [ ] AC-04 / ACT-03: Rework đúng reason/history/Current=null,InProgress,completedAt response null; ảnh history bảo toàn và ID không reuse.
- [ ] AC-05 / ACT-04..05: Verify exactly1/resource, tool conservation, material actual/negative-stock policy, money/date scale, kho/reservation chỉ post1lần và NextExpectedDate trên task UTC+7.
- [ ] AC-06 / PHOTO-01..03: admission trước spool,prefix shortread/replay/hash nguyên vẹn; reject invalid/corrupt/oversize/animated và bounded PNG unproven, full decode ngoài API.
- [ ] AC-07 / PHOTO-04..06: immutable task key/private GET/headers/dispose, đúng Current/History projection, không staging/public storage key.
- [ ] AC-08 / NFR-01..04: limiter/worker bounds,termination quarantine,API build+publish full payload/discovery và test output mapping đúng design.
- [ ] AC-09 / DATA-01..04: unique attempts/idempotency,Global→Task lock return codes,atomic admission/reconcile/finalize/replay/Complete CAS đúng ledger.
- [ ] AC-10 / DATA-05..07: cleanup race/crash takeover/exactonce đúng counter,ambiguous no-refund,Acquire/Finalize unknown recovery đúng nhánh.
- [ ] AC-11 / OPS-01..03: telemetry timestamp/failclosed,NoDelete/restore integrity gates được kiểm chứng trong môi trường và quyền riêng trước deployment; không claim đã deploy.
- [ ] AC-12: Report5.0–5.5 truy vết requirement/AC đúng cấp,Pending trước thực thi; NUnit trước code mới; execution/defect/retest có evidence từng ca, không suite-pass suy case-pass. OpenAPI/API-CHANGELOG đồng bộ trong lát publication được cấp; System FE/UAT không được thay bởi NUnit.

## 8. Ngoài phạm vi & quyền triển khai

- Không sửa Domain/Persistence SPEC cũ, ADR/rules/CONSTITUTION hoặc quy trình dùng để mở quyền. Không Worker Portal/Findings/Treatment/UC074 labor-cost endpoint; không antivirus/EXIF analysis,duplicate-content detection hoặc retention5năm tự gán GBR.
- Không Linux/cgroup implementation trong lát Windows hiện hành; future child-process worker cần containment-wide exit proof riêng trước release permit.
- Không cloud/account provisioning/backup/restore execution hoặc secrets/config thật. MaxLogical/MaxPhysical values phải cấu hình và duyệt trước deployment; ví dụ10GiB không phải ngưỡng production đã chốt. Logical budget không hứa hard upper bound cho Azure retained physical bytes.
- ImageSharp3.2.0 đã được cấp quyền/nhận ở lượt trước, không cài lại. Azure SDK pins chỉ thiết kế, thêm package cần lát approval riêng; không tự restore/audit để đủ claim.
- SPEC APPROVED chỉ chốt contract. Lát tiếp theo được duyệt riêng trong plan là report-plan/case authoring chưa chạy; chưa source/NUnit authoring/build/test/SQL/runtime/Gitwrite. Agent dừng REVIEW; Navigator quyết định acceptance. Không tick AC từ tài liệu đầy đủ.

## 9. Câu hỏi chưa giải quyết

Không còn câu hỏi business/contract chặn report-plan/case authoring. Deployment prerequisites và quyền thực thi còn ở §8/plan, không được coi đã giải quyết hoặc tự mở quyền.

## Truy vết review và approval

- Thiết kế gốc: writer hiện hữu Issue50; Navigator đã review trực tiếp các delta và nhận local design tại review09 và package-gates-review05 ngày2026-11-22; claim dependency graph đã đính chính và nhận qua evidence110/final112.
- Hợp nhất SPEC: Navigator theo yêu cầu người dùng “Chốt SPEC thật và duyệt lát triển khai tiếp đi”. Không tự mở nguồn nghiệp vụ mới. Chuẩn hóa precedence các chi tiết API cuối: FileUrl=storage key,cache86400,no-transform,507 code theo API draft; không dùng cache3600/FileUrl route/error alias từ proposal lịch sử. Writer thiết kế và Navigator review là hai vai trò khác nhau; đây không phải tự review implementation.
- Approval chỉ có hiệu lực sau snapshot và Duyệt mới nhất trong plan. Commit chưa được cấp quyền, không tạo commit chỉ để hoàn thiện checklist mẫu.
