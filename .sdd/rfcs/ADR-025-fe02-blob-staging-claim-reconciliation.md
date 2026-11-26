# ADR-025: FE-02 SQL staging ledger tranh quyền claim và cleanup Blob

| | |
| --- | --- |
| Trạng thái | Đã chốt thiết kế bởi người dùng; chưa nghiệm thu implementation |
| Ngày | 2026-11-15 |
| Nguồn duyệt | D04–D06/D08/D12/D13 được chọn 2026-11-14; G0/Execution Plan được duyệt 2026-11-15 “duyệt quyết định cho cả 2 bước” |
| Liên quan | ADR014/021/024; SPEC API FE02 amendment v0.3 |
| Cơ chế kiểm tra dự kiến | [Quy tắc tài liệu] SQL/Blob fault, deterministic claim-cleanup races/late upload/restart, real Azure byte round-trip; chưa tích hợp/đạt |

## Bối cảnh

SQL và Azure Blob không một transaction. Upload xong rồi SQL lỗi tạo orphan; xóa staged theo grace đơn thuần có thể xóa file vừa được claim. Thêm Attachment ngay khi upload tạo link nghiệp vụ trước khi parent mutation thành công. Blob public/SAS response tạo đường vượt authorization.

## Quyết định

- Application interfaces, Infrastructure SQL/Azure adapters; không Azure SDK dependency ở Domain/Application. Technical ledger độc lập Domain Attachment, ledger có trước upload và object key random server không reuse/overwrite.
- Lifecycle `Uploading→Staged→Claimed` hoặc `Uploading/Staged→Deleting→Deleted`. Staged chỉ sau upload/validation; TTL24hUTC, claim yêu cầu ExpiresAt>now. Receipt safe IDs/metadata/rowVersion, không storage key/URI/ETag/SAS.
- Claim conditional theo actor JWT, ID, status Staged, purpose, target, expiry, original rowVersion. Commercial create unbound→bind server-created contract một lần; final target contract required. Claim/link Attachment/business/history cùng transaction/UoW; affected count!=1 rollback all. Complete nhận finalUploadIds/primaryFinalUploadId và token mapping, trả Attachment IDs thực; không thêm attach workflow hoặc detach claimed.
- Cleanup CAS Deleting commit trước Azure delete; claim chỉ Staged. Claim thắng thì cleanup không chiếm/xóa linked object. Grace1h là scheduling, không correctness proof. Azure delete retry đúng key/ETag; missing exact object idempotently complete. Không SQL transaction giữ qua network.
- Late uploader không được chuyển Staged nếu mất state và dọn đúng attempt. Reconcile ledger Uploading/Deleting và adapter-owned Blob inventory prefix/tags; đối chiếu ledger/link trước delete, tuyệt đối không xóa Claimed/linked/arbitrary object. Crash/unknown outcomes phải retry an toàn, không hứa orphan-free từ một DELETE.
- File10,000,000 bytes khác multipart body10,100,000. Stream byte-count độc lập, reject before headers không abort rồi promise JSON. Metadata/archive bounds và error pins theo amendment. DOCX/XLSX cần OOXML validation actual bounded decompression; không chỉ magic ZIP, không malware-scan claim. Download backend rechecks role/target từng request, attachment+nosniff+private/no-store.
- Migration mới/backfill provenance, không chỉnh committed migrations hoặc giữ default cho new inserts. Scoped multipart/binary exception không thay JSON endpoints cũ.

## Hệ quả

Cần worker/reconciliation/ledger indexes và test hai hệ thống, tốn ops hơn direct upload. App phải có quyền inventory/delete phù hợp đúng owned scope nhưng không tự cấp grants. Storage unavailable không được thành empty success/linked file. Lỗi sau stream headers không gửi ProblemDetails thay body được; chỉ terminate và log safe TraceId. Catalog/network errors không chứa provider credentials hoặc signed URL.

## Rủi ro còn mở

Exact Azure SDK version và tài nguyên test/private container/configuration cần duyệt riêng, không được cấp từ ADR này. Fake adapter không chứng minh A48. Malware scanning, production grants/backup/storage retention và proxy error formatting chưa được nghiệm thu. TTL không đảm bảo purge trong downtime; reconcile scheduling cần monitoring thực.
