# ADR-014: Tách actor khỏi target, giới hạn Result theo ranh giới và kiểm tra kết quả lưu

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt theo quyết định người dùng và Shadow Plan đã duyệt |
| Ngày | 2026-09-22 |
| Liên quan | Thay thế [ADR-007](ADR-007-result-pattern.md), [ADR-008](ADR-008-dinh-danh-tu-jwt.md); bổ sung [ADR-009](ADR-009-unit-of-work-behaviour.md); giữ [ADR-001](ADR-001-ef-core-chi-o-infrastructure.md) |
| Cơ chế kiểm tra dự kiến | `[Đã chạy đạt]` failure factory: `ResultFailureFactoryTests` (2026-09-23) · `[Quy tắc tài liệu]` contract actor/target — chưa có ArchitectureTest · domain event chỉ phát sau commit thành công (mục 3): `[Đã chạy đạt]` `DomainEventDispatchIntegrationTests` (4 test: lưu thành công; xung đột concurrency; lần lưu thành công sau lỗi concurrency và sau lỗi do interceptor ném, cùng scope; người duyệt chạy lại và mutation 2026-09-30) |

## Bối cảnh

Rà tài liệu trước scaffold HQSCare phát hiện ví dụ handler tự lưu, handler dùng EF để gán
rowVersion và handler bắt lỗi unique dù UoW mới là nơi commit. Các ví dụ này không thể
đồng thời tuân thủ ADR-001 và ADR-009.

Lệnh cấm Result<Entity> trước đây cũng bao trùm nhầm factory Domain. Lệnh cấm ID người dùng
trong request chưa phân biệt người đang thao tác (actor) và đối tượng bị thao tác/người nhận
(target). Blacklist tên property không đủ chứng minh quyền truy cập.

## Quyết định

### 1. Giữ Result/Error nội bộ, làm rõ ranh giới

Kế thừa ADR-007: tự viết Result, Result<T> và Error trong Domain/Common; không thêm thư viện
Result. Error có Code, Description tiếng Anh, Type; mã lỗi tập trung trong catalog Domain.
> ⛔ Câu "mã lỗi tập trung trong catalog Domain" đã được [ADR-017](ADR-017-vi-tri-ma-loi-theo-layer-sinh-ra.md)
> thay thế: mã nằm ở layer sinh ra nó. Result/Error vẫn ở Domain/Common.
Lỗi nghiệp vụ dự kiến được dùng Result; lỗi bất thường và invariant nội bộ bị phá vỡ dùng
exception. Không đọc Value khi chưa kiểm tra thành công.

| Vị trí | Result<Entity> |
| --- | --- |
| Factory/nghiệp vụ nội bộ Domain | Được phép để bảo vệ invariant |
| Kết quả Command/Query ở Application | Không dùng; trả Result, ID hoặc DTO theo use case |
| Response API | Không trả entity Domain |

API map lỗi tập trung qua ToActionResult sang ProblemDetails; Error.Type quyết định status,
Error.Code là hợp đồng dịch thuật với FE. Đổi/xóa mã là breaking change. ValidationBehaviour
trả failure, không throw ValidationException cho dữ liệu sai dự kiến được.
Hợp đồng validation ở API tuân thủ [ADR-003](ADR-003-problem-details.md): giữ `errors` dạng dictionary
cho RFC/ASP.NET, bổ sung extension `validationErrors` dạng mảng `{ field, code, message }`,
tên field camelCase, message tiếng Anh (ADR-015), và bao quát cả lỗi malformed JSON / model binding.

### 2. Actor chỉ từ JWT; target phải được cấp quyền riêng

Actor identity chỉ lấy từ JWT đã xác thực qua ICurrentUser, interface ở Application và
implementation ở Infrastructure. Không lấy actor từ body/query/route, kể cả client đổi tên
property thành TargetUserId. Audit cũng lấy actor từ ICurrentUser.

Request được mang TargetUserId, RecipientId hoặc ID tài nguyên đích khi use case cho phép.
Handler kiểm tra quyền riêng đối với target; ID đích không trở thành actor. Admin thao tác
thay người khác vẫn phải được bảo vệ bằng role/policy tương ứng. Nghiệp vụ chọn người nhận
không mặc định là quyền Admin; quyền cụ thể cần yêu cầu/spec được duyệt.

Giữ kiểm tra quyền sở hữu tài nguyên riêng và 404 khi không có quyền xem sự tồn tại. Dữ liệu
cache lọc theo actor phải có actor ID trong cache key. Reflection test chỉ hỗ trợ phát hiện
contract đáng ngờ; cần test phân quyền chứng minh target không thay thế actor.

### 3. Handler không lưu; UoW kiểm tra kết quả lưu trước khi trả response

Giữ ADR-009: chỉ UnitOfWorkBehaviour gọi IUnitOfWork.SaveChangesAsync khi command trả thành công.
Handler và repository không tự SaveChanges. Query không commit. Một use case nhiều lần lưu
vẫn phải dừng và hỏi, không tự mở transaction.

IUnitOfWork ở Application trả Task<Result> với CancellationToken. Infrastructure triển khai
bằng adapter riêng bọc ApplicationDbContext: EF DbContext.SaveChangesAsync vẫn có chữ ký
Task<int>, không đổi override thành Task<Result>. Adapter gọi EF, phân loại kết quả lưu rồi
trả abstraction trung lập EF. Đây là phần bổ sung/thay cách implement trực tiếp bằng DbContext
trong ví dụ ADR-009; nguyên tắc commit không đổi.

| Handler | Lưu | Kết quả pipeline |
| --- | --- | --- |
| Failure | Không gọi | Giữ failure handler |
| Success | Success | Giữ response handler, gồm ID/DTO nếu có |
| Success | Conflict đã nhận diện | Failure cùng kiểu response, API map 409 |
| Success | Lỗi hạ tầng bất ngờ | Exception đi lên xử lý tập trung, không báo duplicate |
| Bất kỳ | Cancellation | Không biến thành conflict hoặc success |

Infrastructure nhận diện DbUpdateConcurrencyException và unique violation SQL Server đã biết
bằng loại/mã lỗi cùng ngữ cảnh constraint/index. Chỉ mapping đã nhận diện mới thành Error.Conflict
trong catalog, ví dụ Common.ConcurrencyConflict. Không coi mọi DbUpdateException hoặc mọi
constraint violation là duplicate; timeout, mất kết nối và constraint không nhận diện vẫn là
exception.

Phân định trách nhiệm rõ ràng:
- **Infrastructure**: Biết DbUpdateConcurrencyException, mã lỗi SQL Server và chi tiết constraint.
  Adapter IUnitOfWork bắt lỗi, chuyển thành Result thất bại trung lập EF.
- **Application**: Chỉ biết IUnitOfWork, IResultFailureFactory<TResponse> và các Error/Result trung lập.
  UnitOfWorkBehaviour dùng failure factory tạo TResponse failure tương ứng.
- **Api**: Chỉ biết Result/Error và ToActionResult() để sinh ProblemDetails 409. **CẤM GlobalExceptionHandler
  ở Api tham chiếu hay catch DbUpdateConcurrencyException** (vi phạm ADR-001).
- Lỗi hạ tầng bất ngờ vẫn văng lên GlobalExceptionHandler -> log kèm TraceId -> HTTP 500 che giấu
  chi tiết nội bộ. Không biến tất cả lỗi lưu thành 409.

Domain event/invalidation chỉ chạy sau commit thành công. Xung đột không commit thì không phát
sự kiện như thể lưu thành công. Nếu xử lý sau commit lỗi, không được mô tả sai là DB đã rollback;
bảo đảm retry/delivery cho sự kiện nằm ngoài quyết định này, không tự thêm outbox trong scaffold.

### 4. Failure factory phải giữ đúng kiểu response

Chỉ where TResponse : Result không cho phép tạo tùy ý TResponse. Application khai báo
IResultFailureFactory<TResponse> với Create(Error) trả TResponse, có implementation có kiểu
cho Result và Result<T>. ValidationBehaviour và UnitOfWorkBehaviour dùng chung abstraction này.

Factory cho Result gọi Result.Failure(error); factory cho Result<T> gọi Result.Failure<T>(error).
Không ép Result thành Result<T>, không dynamic, không reflection tạo failure. Đăng ký DI phải
resolve đúng closed response type; không giả định một factory dành cho Result tự dùng được
cho Result<Guid>. Kiểm tra đăng ký và cả hai loại response bằng test khi scaffold.

### 5. rowVersion là dữ liệu phiên bản, không phải actor identity

Request cập nhật gửi rowVersion đọc được trước đó; Application chuyển qua abstraction ghi.
Chỉ Infrastructure gán EF OriginalValue trước khi lưu. API trả rowVersion trong response,
validate dữ liệu đầu vào và map conflict thành 409. Handler không gọi context.Entry.
Không được đọc version mới nhất rồi dùng thay version gốc mà client gửi.

## Hệ quả

- Tăng thêm adapter UoW và failure factories nhưng giữ EF hoàn toàn trong Infrastructure.
- Handler success chưa phải request success; code không trả HTTP thành công trước khi lưu xong.
- Factory Domain vẫn trả Result<Entity> an toàn, nhưng entity không lọt qua biên Application/API.
- ID target hợp lệ không bị blacklist máy móc; đổi tên ID cũng không tự trao quyền.
- Rules và adapter Cursor phải đồng bộ; ADR-007/008 giữ nội dung cũ làm lịch sử, không là hướng dẫn hiện hành.

## ⚠️ Rủi ro còn mở

> **Bối cảnh trước scaffold:** danh sách dưới ghi nhận rủi ro tại thời điểm lập ADR, không phải khẳng định repo hiện hành chưa có code/test. Kết quả kiểm chứng đã có xem dòng “Cơ chế kiểm tra dự kiến” đầu ADR và [chỉ mục ADR trong CLAUDE.md](../../CLAUDE.md); không suy các kết quả đó bao phủ mọi rủi ro dưới đây.

- Repo chưa có code/test: các bảo đảm trên chưa được kiểm chứng bằng build hoặc SQL Server thật.
- Khi scaffold cần test Result và Result<Guid> cho handler failure, save success, known conflict,
  unexpected exception, cancellation; test concurrency và unique bằng SQL Server thật.
- Cần test actor A không thể mượn target B để đổi danh tính audit hoặc vượt quyền.
- Cách truyền nhiều mã validation theo field vẫn chờ quyết định riêng của ADR-013; failure factory
  không tự giải quyết shape dữ liệu validation đó.
  → Đã chốt ở [ADR-016](ADR-016-ma-loi-validation-theo-field.md) (2026-09-24).
