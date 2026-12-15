# CONSTITUTION.md — Luật dự án

> Ratified: [DATE] | Nhóm: Hoàng Huy Hoàng, Nguyễn Vũ Minh Trí, Võ Quốc Anh, Trần Quang Việt, Nguyễn Đại Dương | Version: 1.2
>
> **File này GIỐNG HỆT NHAU ở cả repo backend và frontend.**
> Sửa đổi cần cả nhóm đồng ý và phải sửa đồng thời ở cả 2 repo.
>
> Đây là luật *không đổi theo sprint*. Chi tiết kỹ thuật từng repo nằm ở `AGENTS.md`.
>
> Sửa đổi 1.1 (2026-09-29): Điều 3 — format phân trang theo shape backend đang trả (`items` + `metadata`).
> Sửa đổi 1.2 (2026-10-18): Điều 1 — đồng bộ thuật toán băm mật khẩu với SPEC Auth/Account đã duyệt (CLEAN-05).

## ĐIỀU 1 — BẢO MẬT (không thương lượng)

- Mật khẩu: hash bằng thuật toán chuyên dụng; HQSCare dùng PBKDF2-HMAC-SHA512 (định dạng ASP.NET Core Identity V3), tối thiểu 210 000 vòng theo SPEC Auth/Account đã duyệt. Thay thuật toán hoặc hạ work factor phải được duyệt trước. **KHÔNG BAO GIỜ** lưu plaintext, MD5, SHA1.
- Secret, connection string, API key: chỉ nằm ở User Secrets / biến môi trường. **Không bao giờ** trong file commit vào git.
- Truy vấn DB: qua ORM hoặc parameterized query. **Zero tolerance** với nối chuỗi SQL.
- Mọi endpoint thay đổi dữ liệu (POST/PUT/PATCH/DELETE) phải xác thực. Endpoint public phải comment rõ `// PUBLIC ENDPOINT` kèm lý do.
- **Danh tính người đang thao tác chỉ lấy từ JWT đã được xác thực qua `ICurrentUser`, không tin request để xác định danh tính đó.** Request có thể mang ID đối tượng đích/người nhận khi nghiệp vụ cho phép, nhưng phải kiểm tra quyền riêng đối với đối tượng đó. Không dùng ID đích làm danh tính người thao tác; đổi tên property không thay thế kiểm tra quyền.
- **Xác thực không đủ — phải kiểm tra quyền sở hữu.** Truy vấn tài nguyên riêng phải so chủ sở hữu với người dùng hiện tại, và trả 404 (không phải 403) khi không khớp.
- Mọi input từ client đều validate trước khi xử lý.
- CORS: whitelist domain cụ thể. Không `*` ở môi trường staging/production.
- Không log dữ liệu nhạy cảm: mật khẩu, token, thông tin thanh toán, CCCD.

## ĐIỀU 2 — DỮ LIỆU

- Business entity dùng soft delete (`DeletedAt`). Hard delete chỉ cho log và dữ liệu tạm.
- **Ngoại lệ reset môi trường local:** Được xóa toàn bộ database SQL Server cục bộ và dựng lại từ các migration đã có để chuẩn bị test/demo khi chủ môi trường xác nhận database chỉ chứa dữ liệu thử hoặc giả lập và yêu cầu reset. Trước khi xóa, người thực hiện phải đối chiếu đúng máy chủ, instance và tên database với kết nối thực tế của ứng dụng, ghi nhận phạm vi mất dữ liệu và lựa chọn sao lưu hoặc không sao lưu của chủ môi trường. Ghi lại đích, thời điểm, người thực hiện và kết quả ở ngoài database bị xóa; không ghi secret. Không áp dụng cho staging, production, bản sao chứa dữ liệu thật hoặc database dùng chung chưa được các bên sử dụng đồng ý. Ngoại lệ chỉ dành cho việc dựng lại môi trường, không cho phép thêm chức năng hard delete vào ứng dụng, sửa migration đã commit hay xóa dữ liệu của dịch vụ khác.
- Mọi thao tác CREATE/UPDATE/DELETE ghi audit: ai, làm gì, lúc nào, từ IP nào.
- Migration đã commit là bất biến. Sai thì tạo migration mới.

## ĐIỀU 3 — HỢP ĐỒNG API GIỮA 2 REPO

- `openapi.json` do backend sinh là **nguồn sự thật duy nhất**. Frontend không viết type API bằng tay.
- Đổi shape response = breaking change: ghi `API-CHANGELOG.md` + regenerate `openapi.json` + báo repo còn lại.
- Format lỗi thống nhất: ProblemDetails (RFC 9457).
- Format phân trang thống nhất:
  `{ items, metadata: { pageNumber, pageSize, totalCount, totalPages, hasPreviousPage, hasNextPage } }`.

## ĐIỀU 4 — GIT

- `main` được bảo vệ: không push trực tiếp.
- Nhánh: `feat/` `fix/` `spec/` `chore/`
- Commit: Conventional Commits — `feat(orders): thêm endpoint huỷ đơn`
- PR cần tối thiểu 1 approval. Không tự duyệt PR của mình.

## ĐIỀU 5 — CHẤT LƯỢNG

- Coverage tối thiểu 80% cho business logic mới.
- Không merge khi test hiện có đang đỏ.
- Build 0 warning. Warning bị coi như error.
- Không còn `TODO` / `FIXME` trong code được merge.

## ĐIỀU 6 — LÀM VIỆC VỚI AI AGENT

- Đọc `AGENTS.md` trước mỗi session.
- **Duyệt kế hoạch trước, duyệt code sau.** Agent phải trình plan trước khi sửa nhiều file.
- **Không approve code mà bạn không giải thích được cho thành viên khác.** Đây là điều kiện tiên quyết khi bảo vệ đồ án — hội đồng sẽ hỏi "tại sao chỗ này làm vậy".
- Cứ 3–5 task do agent làm: dừng lại một buổi refactor do người dẫn dắt.
- Agent nói "xong" không phải là xong. Xong = test xanh + checklist PR đủ dấu.
- Mọi quyết định kiến trúc mới: cập nhật `CLAUDE.md` **trong cùng commit với code**. Quyết định chỉ nằm trong chat là quyết định sẽ bị quên.

## ĐIỀU 7 — QUY TRÌNH

- Feature thuộc nhóm CORE (auth, phân quyền, thanh toán, dữ liệu tiền bạc): **phải có SPEC.md được duyệt trước khi code**. Template ở `.sdd/specs/_template.md`.
- Feature thường (CRUD, UI, báo cáo): yêu cầu đủ rõ + Definition of Done + test phù hợp là đủ, không bắt buộc SPEC.
- Scaffold kỹ thuật: kế hoạch và quyết định cấu hình được duyệt; không cần feature SPEC, không tự triển khai nghiệp vụ CORE.
- Feature đã có SPEC: yêu cầu ngoài phạm vi SPEC phải hỏi trước, không tự mở rộng.
- Thay đổi kiến trúc: viết ADR mới hoặc ADR thay thế quyết định cũ, giữ nguyên lịch sử.
- Hotfix khẩn: được merge với 1 approval, nhưng phải có post-mortem sau đó.
