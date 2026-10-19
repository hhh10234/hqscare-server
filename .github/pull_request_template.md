## Thay đổi gì

<!-- 1–3 câu. Link tới issue / SPEC.md nếu có. -->

Spec liên quan: `.sdd/specs/feat-___/SPEC.md` — hoặc _không có (feature thường)_

---

## Checklist — code do AI tạo

### Kiến trúc & CQRS
- [ ] `dotnet test` pass, **gồm cả `ArchitectureTests`**
- [ ] Domain/Application không `using Microsoft.EntityFrameworkCore` (ADR-001)
- [ ] Repository trả entity, Queries trả DTO — không lẫn lộn (ADR-001b)
- [ ] Danh sách có thể tăng không giới hạn có pagination/giới hạn phù hợp và cận page size;
  GetById/Exists/Count không bắt buộc pagination; không lọc/phân trang sau materialize
- [ ] `ProjectTo<T>()` gọi trước `ToListAsync()`, không `Map()` sau khi materialize
- [ ] Không map DTO → Entity (dùng factory method / method nghiệp vụ) — ADR-006
- [ ] Test `AssertConfigurationIsValid()` xanh
- [ ] Đã xem log SQL: không `SELECT *`, có `OFFSET/FETCH` khi phân trang
- [ ] Controller không chứa business logic, dùng `ToActionResult()` dùng chung
- [ ] Handler là `internal sealed`, không gọi `IMediator` sang handler khác
- [ ] Command/Query mới có validator đi kèm
- [ ] Lỗi nghiệp vụ trả `Result.Failure`, không `throw`; không đọc `.Value` chưa kiểm tra
- [ ] Mã lỗi mới nằm ở catalog đúng layer sinh ra nó (ADR-017), mã nghiệp vụ theo `{Aggregate}.{TenLoi}`
- [ ] Mọi rule validator có `.WithErrorCode(...)` từ `{Aggregate}ValidationCodes`, mã `{Aggregate}.{Field}.{Rule}` (ADR-016)
- [ ] Mã lỗi đổi/xoá đã ghi `API-CHANGELOG.md` (💥 BREAKING)

### Code
- [ ] `dotnet build` — 0 warning
- [ ] Không có `.Result` / `.Wait()` / `async void`
- [ ] Mọi method async public nhận và truyền `CancellationToken`
- [ ] Query đọc có `AsNoTracking()` + projection, không load entity rồi map tay
- [ ] Không dùng `DateTime.Now` / `DateTime.UtcNow` (dùng `TimeProvider`)
- [ ] Không còn `TODO` / `Console.WriteLine`
- [ ] **Mọi chuỗi trong code là tiếng Anh** (message lỗi, validation, log, exception) — ADR-015

### SQL Server
- [ ] Cột tiền có `.HasPrecision(18, 2)`
- [ ] Không có `.IsUnicode(false)` trên cột chứa tiếng Việt
- [ ] FK mới có index
- [ ] Không sửa/xoá migration đã commit

### Bảo mật
- [ ] **Actor và actor audit chỉ từ JWT qua `ICurrentUser`**; target/recipient ID từ request
  có use case rõ, kiểm tra quyền riêng và test không mạo danh actor (ADR-014)
- [ ] **Truy vấn tài nguyên riêng đã kiểm tra quyền sở hữu**, trả 404 khi không khớp
- [ ] Không có secret / connection string / khoá ký JWT trong file commit
- [ ] Endpoint mutating có `[Authorize]` (hoặc `[AllowAnonymous]` + comment lý do)
- [ ] Không `Validate*` nào bị đặt `false` trong `TokenValidationParameters`
- [ ] Input được validate trước khi xử lý
- [ ] Không log dữ liệu nhạy cảm; payload JWT không chứa dữ liệu nhạy cảm

### Hợp đồng API (bỏ qua nếu PR không đụng tới API)
- [ ] Mã thành công đúng quy ước: tạo mới 201 + `Location`, còn lại 200 — không 204, không trả message thành công (`.rules/api-contract.md`)
- [ ] Mọi nhánh lỗi trả ProblemDetails (RFC 9457); lỗi validation (400) đủ `errors` và `validationErrors` (ADR-003)
- [ ] `GlobalExceptionHandler` ở Api bắt 500 tập trung, không bắt exception EF Core (ADR-001)
- [ ] `openapi.json` đã regenerate và commit
- [ ] `API-CHANGELOG.md` đã có entry
- [ ] Đã báo người phụ trách repo FE nếu có 💥 BREAKING
- [ ] (Yêu cầu nghiệm thu CI khi scaffold: BE CI drift, compatibility baseline, FE sync/build/test)

### Đối chiếu Spec (chỉ khi có SPEC.md)
- [ ] Mỗi điều khoản SHALL trong spec đều có code tương ứng
- [ ] Mỗi mục "Out of Scope" đều **không** xuất hiện trong code
- [ ] Mỗi Acceptance Criteria có ít nhất 1 test

---

## Tự kiểm

- [ ] **Tôi giải thích được mọi dòng trong PR này cho thành viên khác** _(Điều 6, CONSTITUTION.md)_
- [ ] Có quyết định kiến trúc mới → đã thêm ADR vào `.sdd/rfcs/` và một dòng vào bảng chỉ mục trong `CLAUDE.md` trong PR này
