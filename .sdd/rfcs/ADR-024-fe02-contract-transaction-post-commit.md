# ADR-024: FE-02 contract-scoped transaction và post-commit side effects

| | |
| --- | --- |
| Trạng thái | Đã chốt thiết kế bởi người dùng; chưa nghiệm thu implementation |
| Ngày | 2026-11-15 |
| Nguồn duyệt | D07/D11 duyệt “duyệt các phương án đề xuất” 2026-11-14; G0/Execution Plan duyệt “duyệt quyết định cho cả 2 bước” 2026-11-15; plan `../plans/2026-11-14-fe02-contract-fulfillment-implementation.md` |
| Liên quan | Bổ sung ADR014/021, không thay nội dung cũ; SPEC API FE02 amendment v0.3 |
| Cơ chế kiểm tra dự kiến | [Quy tắc tài liệu] Typed failures, SQL lock/multi-request concurrency, save/outer-commit faults, existing implicit-save/auth/publication regression; chưa claim tích hợp/đạt |

## Bối cảnh

RowVersion riêng không bảo vệ mọi invariant cross-row: cap supplement, delivery/QC/complete và allocation snapshot. Memory lock không serialize nhiều app instances. SaveChanges thành công trong explicit transaction chưa chứng minh outer commit; dispatch tại SavedChanges có thể quá sớm.

## Quyết định

- Application khai marker và transaction abstraction; Infrastructure implement parameterized transaction-owned exclusive SQL sp_getapplock resource `OutputContract:{id:D}`, canonical lower-case GUID, timeout5000ms. Không để Application/Domain biết EF/SQL client.
- Tất cả FE02 mutations thuộc contract tham gia: supply draft/update/publish, commitments submit/revise/withdraw, allocation, delivery, QC, supplementary, complete và related document claims. Creation contract dùng atomic save/unique code riêng. Child-only resolve parent candidate tối thiểu không tracking trước transaction; begin→contract lock→reload/reauthorize→Open/deadline/token→handler→UoW save→outer commit. Không giữ child lock trước parent applock, không multi-contract commitment batch.
- >=0 success; -1 timeout hoặc -3 deadlock rollback thành typed Common.ConcurrencyConflict; -2 cancellation; -999/unknown negative/unexpected SQL exception không map409. ct canceled được ưu tiên. Failure factory đúng Result/Result<T>. Handler/repository không SaveChanges, không automatic business retry.
- Domain events và collected success logs chỉ chạy sau outer commit được xác nhận. Save/commit/rollback failure clear pending effects, không double dispatch hoặc rò lần save sau. Non-FE02 implicit saves giữ dispatch sau successful implicit commit. Explicit transaction integration phải có một owner flush/discard, không ambient bool làm bypass tùy handler.
- Commit-ack failure có thể outcome unknown: không báo SQL chắc chắn rollback; không tự retry toàn usecase. Post-commit effect failure không được mô tả business rollback. Business durable notification intent theo ADR026, không phụ thuộc transient MediatR publish để bảo đảm delivery.
- Scope/auth/contract guard trước stale token; QC stale409 trước Inspected400. Allocation preview consistent snapshot chứa cả absent pair/relevant active commitments, apply recompute dưới khóa; omitted pairs giữ nguyên, no-op không history/notification.

## Hệ quả

Thêm explicit transaction adapter/pipeline và shared dispatch/log deferral phức tạp hơn khóa theo row. Phải kiểm writer hiện hữu ngoài FE02 và bảo toàn auth/G6/publication semantics; contract applock không tự bảo vệ owner/season writers ngoài protocol. Timeout5s không chứng minh API2s; contention/NFR phải đo. Transaction giữ đến save/commit, không giữ qua Azure network. Không generic outbox hoặc thay ADR014 failure semantics.

## Rủi ro còn mở

Fault tests phải phân biệt exception trước DB commit với mất acknowledgement sau commit. Không thể suy rollback chỉ từ HTTP500 hoặc fake commit exception. Production concurrency/load, writer coordination ngoài scope và post-commit delivery reliability chưa được chứng minh bằng tài liệu.
