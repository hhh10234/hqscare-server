# SPEC — Quản lý Luống cây trong Phân khu (UC-035)

> Version: 1.0.0 | Owner: Navigator  
> Status: **APPROVED** — Phê duyệt bởi Navigator căn cứ Duyệt Sau606 (`UC-035-spec606-approval-2026-11-03.md`)  
> Issue: [#19](https://github.com/hhh10234/hqscare-server/issues/19) · Plan: `.sdd/plans/2026-10-31-planting-row-management.md`

---

## Lịch sử sửa đổi

| Phiên bản | Ngày | Người sửa / Vai trò | Căn cứ duyệt & Nội dung thay đổi |
| :--- | :--- | :--- | :--- |
| 0.1.0 | 2026-11-03 | Agent (soạn theo giao quyền Sau598) | Khởi tạo bản dự thảo local sau khi Navigator chốt Gate 1 đạt thực nghiệm hữu hạn trên 10 fixtures Run334 và Gate 2 đạt khảo sát khả thi trên 100 requests frozen cohort tại Duyệt Sau598 (`UC-035-gates598-decision-2026-11-03.md`). Kế thừa đề xuất kỹ thuật tại plan `2026-10-31-planting-row-management.md`, SPEC nền tảng `feat-orchard-spatial/SPEC.md` v1.5.0 và `feat-orchard-boundary-zones-api/SPEC.md` v1.0.1. |
| 0.1.1 | 2026-11-03 | Agent (sửa gộp theo Review Sau602) | Sửa gộp toàn diện theo chỉ đạo Review Sau602 (`UC-035-spec602-review-2026-11-03.md`): (1) Khôi phục nghiệp vụ Delete: mã lỗi 409 Conflict (`CannotDeleteWithPositions`, `CannotDeleteWithHistory`), bảo vệ lịch sử chuyên môn (`CareTasks`, `Findings`, `InspectionResults`), quy tắc ngoại lệ audit `ChangeHistory` Create/Update không tự chặn xóa; (2) Loại bỏ `RowCode` khỏi PUT request / command / handler (bất biến sau tạo); (3) Chuẩn hóa query `rowVersion` cho DELETE, phân trang và thứ tự ổn định `RowCode.ThenById` cho GET, phân định validation 400 (`Required`, `InvalidFormat`) với stale token 409, làm rõ wire shape DTO và token nạp post-commit; (4) Chuẩn hóa accuracy có điều kiện theo empirical allowance $10^{-5}\text{ m}$ và làm rõ queue 4.096 là per-position bound; (5) Khớp baseline EF Core `Cascade` (bảo vệ xóa ở guard ứng dụng, không đổi DB schema/migration), bỏ `CreatedAt`/`UpdatedAt` không tồn tại ở `PlantingRow`, chuẩn hóa wire shape ProblemDetails (`instance` là request path, `traceId` ở extension); (6) Phân định inventory hiện hữu (reuse/modify) vs tạo mới (create), ánh xạ candidate solver failure paths tới test, tách việc không DB với integration slot; (7) Làm rõ failure (budget/timebox nội bộ trả 500 ProblemDetails/rollback) khác cancellation bên ngoài (rethrow OCE, rollback). |
| 1.0.0 | 2026-11-03 | Navigator (phê duyệt) & Agent (vật hóa theo Sau606) | Vật hóa Feature SPEC v1.0.0 chính thức được Navigator phê duyệt từ bản dự thảo Sau606 và chuẩn hóa cuối theo `UC-035-spec606-approval-2026-11-03.md`: (1) Wire errors dùng `Auth.Forbidden` theo nguồn thật `ApiErrorCodes.cs:79–85`, `traceId` ở extension riêng, `title = error.Description` trong Result mapper, root validation là `Common.ValidationFailed`; (2) DELETE thành công HTTP 200 body rỗng, không token mới, chỉ POST/PUT trả token sau commit; (3) Giữ raw geometry $Q(t) = A + t(B-A)$ trên lon/lat SRID 4326, accuracy 1 cm có điều kiện trên giả định bao đóng, comparator strict $\hat{d} > 2.0\text{ m}$; (4) Candidate budgets 60k calls / 25k iters, per-position queue 4.096, depth 64, streak 10, cooperative 10s timebox; internal timeout/budget failure trả HTTP 500 `PlantingRow.DistanceCalculationFailed` và rollback nguyên tử, external cancellation rethrow OCE và rollback nguyên tử; (5) Owner-only cho cả 5 endpoints, bổ sung Out of Scope và xác nhận No Unresolved Questions; (6) Dependency GeographicLib.NET 2.3.2 được người dùng phê duyệt cho Infrastructure production; (7) Chốt estimate pha code+test là Size M / Confidence Medium. |
| 1.0.1 | 2026-11-03 | Agent (vật hóa chuẩn hóa Sau615 theo Review Sau615) | Hiệu chỉnh thân SPEC theo chỉ đạo Review Sau615 (`UC-035-implementation615-review-2026-11-03.md`): (1) Đính chính Mục 6.1: hằng số Lipschitz dùng công thức global $L_{\text{speed}} = \sqrt{(M_{\max} \Delta\phi)^2 + (a \Delta\lambda)^2}$, cận $\text{UB} = d(m_I) + \delta_{\text{allowance}}$, $\text{LB} = \max(0, d(m_I) - L_{\text{speed}} \cdot |I|/2 - \delta_{\text{allowance}})$; làm rõ tính chính xác 1 cm là có điều kiện dưới giả định bao đóng với empirical allowance $\delta_{\text{allowance}} = 10^{-5}\text{ m}$; benchmark accuracy hữu hạn không cấu thành chứng minh bao đóng toán học; các cận toàn cục duy trì trạng thái UNKNOWN trên request tổng quát; (2) Bổ sung rào chắn số học finite (`double.IsFinite`) và kiểm tra tiến triển tham số $t$ tại phép chia trung điểm ($t_m > t_a \land t_m < t_b$), dừng và trả về HTTP 500 `PlantingRow.DistanceCalculationFailed` khi chất lượng không bảo đảm; bổ sung kiểm tra cooperative cancellation trong `BuildSegments` và tại ranh giới bàn giao kết quả; (3) Đồng bộ Mục 7: bỏ quy định regex/InvalidFormat đối với `RowCode` (contract là required, trimmed/normalized, độ dài $\le 50$, unique trong Zone); đồng bộ wire error codes khớp với source Application: `PlantingRow.RowCode.TooLong`, `PlantingRow.RowName.TooLong`, `PlantingRow.RowLineGeometry.InvalidFormat`, `Common.PageNumber.OutOfRange`, `Common.PageSize.OutOfRange`. |

---

## 1. Bối cảnh, mục tiêu & Ranh giới Nghiệp vụ

### 1.1. Bối cảnh & Mục tiêu
- Hoàn thiện luồng backend Application & API cho phép Chủ vườn (`OrchardOwner`) quản lý cấu hình danh mục các Luống cây (`PlantingRows`) bên trong từng Phân vùng (`Zones`) thuộc Vườn thành viên (`MemberOrchards`) mà họ sở hữu (`UC-035`).
- Ràng buộc hình học đường luống: Mỗi luống cây được mô tả bằng một đường gấp khúc hình học (`RowLineGeometry` kiểu `LineString` SRID 4326), bắt buộc phải nằm trọn vẹn trong đa giác của phân vùng (`ZonePolygon`) chứa nó (`UC-035 step 4`, `GBR-35`).
- Nghiệp vụ bảo toàn và chỉ báo khi hiệu chỉnh luống (`UC-035 alt flow 1.1`, `GBR-39`): Khi Chủ vườn cập nhật đường hình học của luống cây, toàn bộ các vị trí gốc cây (`PlantPositions`) hiện hữu gắn với luống đó bắt buộc phải được bảo toàn 100% định danh (`PositionId`), tọa độ thực địa (`Coordinates`) và quan hệ thuộc luống (`PlantingRowId`); hệ thống không được xóa hay di dời vị trí cây, mà thực hiện tính toán khoảng cách trắc địa và trả về danh sách các vị trí đang ở xa đường luống mới theo ngưỡng cố định nghiêm ngặt $> 2.0\text{ mét}$ để hỗ trợ trực quan hóa trên bản đồ.

### 1.2. Nguồn nghiệp vụ & Tài liệu nền tảng
- Nguồn UC: `D:\BMAD\_bmad-output\planning-artifacts\prds\prd-HQSCare-2026-09-28\uc-specifications.md` dòng 442–462 (`UC-035 Manage Planting Rows`).
- Nguồn Sequence Diagram: `D:\BMAD\_bmad-output\planning-artifacts\architecture-diagrams\04-data-flow-sequence-diagrams\UC-035b.seq` dòng 39–42.
- Quy tắc kinh doanh: `D:\BMAD\HQSCare_Global_Business_Rules_v1.0.md` (`GBR-03`, `GBR-04`, `GBR-13`, `GBR-34`, `GBR-35`, `GBR-36`, `GBR-39`).
- Kiến trúc & Quy chuẩn: Clean Architecture 4 layer (`AGENTS.md`), ADR-001/001b (EF Core ở Infrastructure, tách đường đọc/ghi), ADR-003 (ProblemDetails RFC 9457), ADR-006 (AutoMapper 1 chiều), ADR-014 (Result pattern, actor từ JWT), ADR-016/017 (mã lỗi catalog theo layer), ADR-018 (Redis & bảo mật), ADR-020 (NetTopologySuite & SQL Server geometry SRID 4326), ADR-021 (ChangeHistory cùng transaction UoW).

### 1.3. Cơ sở Phê duyệt & Giới hạn
- SPEC chính thức v1.0.0 này được Navigator phê duyệt tại Duyệt Sau606 (`UC-035-spec606-approval-2026-11-03.md`).
- Kế thừa kết luận chính thức của Navigator tại Duyệt Sau598:
  + Gate 1: Đạt theo phạm vi kiểm chứng thực nghiệm hữu hạn trên 10 benchmark fixtures Run334 dưới empirical reference allowance $u_{\text{prim,empirical}} = 20.0\text{ nm}$ ($u_{\text{other,empirical}} \approx 22.225000008\text{ nm}$); formal / global bounds toán học toàn miền tiếp tục duy trì trạng thái `UNKNOWN`.
  + Gate 2: Đạt khảo sát tính khả thi trên 100 requests / 17.400 positions của frozen synthetic cohort ở trần 60k calls / 25k iters tại Run 467; việc nghiệm thu Gate 2 ở mức sản xuất được chuyển giao cho giai đoạn implementation và integration tests.
- Cơ chế giao dịch: Giữ nguyên cơ chế HTTP PUT đồng bộ (`synchronous PUT`), trả danh sách `FarPositions` trực tiếp trong DTO, so sánh ngưỡng nghiêm ngặt $> 2.0\text{ m}$, rollback nguyên tử khi tính toán thất bại hoặc timeout; không tự ý bổ sung kiến trúc bất đồng bộ (background job/queue) hay áp đặt các trần giới hạn $M/K$ ngoài hợp đồng.

---

## 2. Actor & Quyền hạn

| Actor | Quyền hạn nghiệp vụ đối với API UC-035 |
| :--- | :--- |
| **Chủ vườn (`OrchardOwner`) đã xác thực** | Có toàn quyền Đọc (`GET`), Tạo mới (`POST`), Hiệu chỉnh (`PUT`) và Xóa (`DELETE`) các Luống cây (`PlantingRows`) thuộc Phân vùng của chính Vườn thành viên mà họ sở hữu (`MemberOrchard.OwnerId == currentUser.Id`). |
| **Đại diện Hợp tác xã (`CooperativeRepresentative`)** | **Không có quyền truy cập.** Quyền đọc cấu hình không gian toàn hệ thống của HTX thuộc các use case bản đồ tổng hợp (UC-041–044); tuyệt đối không dùng endpoint quản trị của Owner để cấp quyền cho HTX. |
| **Lao động thời vụ (`TemporaryWorker`) & Role khác** | Tuyệt đối không có quyền truy cập các endpoint cấu hình luống cây này (bị từ chối HTTP 403 Forbidden với mã `Auth.Forbidden`). |
| **Người dùng chưa xác thực (Anonymous / Token không hợp lệ)** | Bị từ chối HTTP 401 Unauthorized theo authentication pipeline hiện hành (`Auth.Unauthorized`). |

### Nguyên tắc Xác thực & Phân quyền Bắt buộc
- **Actor chỉ đến từ JWT:** Hệ thống SHALL trích xuất định danh người thao tác (actor) duy nhất từ JWT đã xác thực qua `ICurrentUser.Id`. Toàn bộ các định danh trên route (`orchardId`, `zoneId`, `rowId`) thuần túy là đối tượng đích (target), tuyệt đối không dùng để xác định actor (`.rules/auth.md`, ADR-014).
- **Phân định HTTP 404 cho Quyền sở hữu (Ownership Boundary):**
  + Nếu `orchardId` không tồn tại, hoặc tồn tại nhưng thuộc sở hữu của người khác (`MemberOrchard.OwnerId != currentUser.Id`), hệ thống SHALL trả về **HTTP 404 Not Found** với mã lỗi `MemberOrchard.NotFound`. Tuyệt đối không trả HTTP 403 nhằm tránh rò rỉ sự tồn tại tài nguyên của chủ vườn khác.
  + Nếu `zoneId` không tồn tại hoặc không thuộc `orchardId` đã xác thực, hệ thống SHALL trả về **HTTP 404 Not Found** với mã lỗi `Zone.NotFound`.
  + Nếu `rowId` không tồn tại hoặc không thuộc `zoneId` đã xác thực, hệ thống SHALL trả về **HTTP 404 Not Found** với mã lỗi `PlantingRow.NotFound`.

---

## 3. Yêu cầu Chức năng (EARS)

### 3.1. Yêu cầu Luôn đúng (Ubiquitous)
- THE hệ thống SHALL quản lý mô hình không gian phân cấp nghiêm ngặt theo 4 cấp: `MemberOrchard → Boundary → Zone → PlantingRow → PlantPosition` (`GBR-34`), không hỗ trợ vị trí gốc cây tự do ngoài luống (`GBR-35`).
- THE hệ thống SHALL lưu trữ hình học đường luống `PlantingRows.RowLineGeometry` dưới kiểu dữ liệu SQL Server `geometry` chuẩn SRID 4326 (WGS 84), quy ước tọa độ $X = \text{Longitude}$ (kinh độ $[-180, 180]$), $Y = \text{Latitude}$ (vĩ độ $[-90, 90]$) theo ADR-020.
- THE hệ thống SHALL sử dụng `RowVersion` (`byte[]` / `rowversion`) làm concurrency token trên thực thể `PlantingRows`, tiếp nhận và phản hồi qua API dưới dạng chuỗi Base64 (`RowVersionHelper`).
- THE hệ thống SHALL ghi nhận chủ động biến động dữ liệu (`ChangeHistory`) trong cùng database transaction của Unit of Work khi tạo, cập nhật hoặc xóa luống cây (`GBR-13`, ADR-021).
- Trước Drop, SQL giữ mã luống theo khu. Trên schema Drop, THE hệ thống SHALL dùng `NormalizedNameKey` duy nhất trong `ZoneId`, không có `PlantingRows.RowCode` hoặc `IX_PlantingRows_ZoneId_RowCode`.

### 3.2. Yêu cầu Theo sự kiện (Event-driven)

#### 3.2.1. Đọc danh sách & Chi tiết Luống cây (`GET`)
- WHEN Chủ vườn gửi yêu cầu đọc danh sách luống theo phân vùng (`GET /api/orchards/{orchardId}/zones/{zoneId}/rows?pageNumber=1&pageSize=20`), THE hệ thống SHALL kiểm tra quyền sở hữu vườn và phân vùng, sắp xếp thứ tự ổn định theo `RowName` rồi theo `Id`, trả về danh sách phân trang `PaginatedList<PlantingRowDto>` gồm các luống cây thuộc phân vùng kèm thông tin hình học GeoJSON `LineString`, tên luống và `rowVersion` base64 hiện tại.
- WHEN Chủ vườn gửi yêu cầu đọc chi tiết một luống (`GET /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}`), THE hệ thống SHALL kiểm tra quyền sở hữu và phân cấp 3 tầng, trả về đầy đủ chi tiết luống cây hoặc HTTP 404 nếu không tìm thấy.

#### 3.2.2. Tạo mới Luống cây (`POST`)
- WHEN Chủ vườn gửi yêu cầu tạo mới luống cây (`POST /api/orchards/{orchardId}/zones/{zoneId}/rows`), THE hệ thống SHALL:
  1. Kiểm tra quyền sở hữu vườn (`MemberOrchard.OwnerId == currentUser.Id`) và sự tồn tại của phân vùng `Zone`.
  2. Nhận tên và hình học, dùng `zoneId` trên route; trên schema Drop không cấp hoặc ghi mã SQL.
  3. Trùng khóa tên V1 trong cùng khu trả HTTP 409 `PlantingRow.NameAlreadyExists`; khác khu được phép.
  4. Phân tích cú pháp GeoJSON LineString của `RowLineGeometry`, kiểm tra tính hợp lệ (`IsValid`, `!IsEmpty`, tối thiểu 2 điểm tọa độ phân biệt).
  5. Kiểm tra quan hệ chứa không gian: Đường luống `RowLineGeometry` bắt buộc phải nằm trọn vẹn trong đa giác phân vùng `Zone.ZonePolygon` (`ZonePolygon.Covers(RowLineGeometry) == true`). Nếu vi phạm, từ chối HTTP 400 Bad Request với mã `PlantingRow.NotWithinZonePolygon`.
  6. Khởi tạo thực thể `PlantingRow` qua factory method, lưu vào cơ sở dữ liệu, ghi audit `ChangeHistory` (`Action = "Create"`), commit transaction và trả về HTTP 201 Created kèm header `Location` và DTO chứa `rowVersion` base64 mới nạp sau commit.

#### 3.2.3. Hiệu chỉnh Luống cây & Chỉ báo Vị trí Xa (`PUT`)
- WHEN Chủ vườn gửi yêu cầu cập nhật luống cây (`PUT /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}`), THE hệ thống SHALL:
  1. Kiểm tra quyền sở hữu và phân cấp (`MemberOrchard → Zone → PlantingRow`).
  2. Kiểm tra xung đột đồng thời lạc quan thông qua `RowVersion`: Nếu `RowVersion` gửi lên không khớp với phiên bản hiện tại trong cơ sở dữ liệu, từ chối HTTP 409 Conflict với mã `Common.ConcurrencyConflict`.
  3. Đổi tên theo ID; không nhận/trả mã; trên schema Drop không tra mã SQL. Kiểm trùng tên theo §5.1, loại trừ chính ID.
  4. Phân tích cú pháp và kiểm tra `RowLineGeometry` mới hợp lệ và nằm trọn vẹn trong `Zone.ZonePolygon` (`ZonePolygon.Covers(RowLineGeometry)`). Nếu vi phạm, từ chối HTTP 400 Bad Request với mã `PlantingRow.NotWithinZonePolygon`.
  5. **Bảo toàn Invariant Vị trí Cây (`GBR-36`, `GBR-39`):** Nạp toàn bộ danh sách `PlantPositions` hiện hữu thuộc luống cây này (nếu có). Toàn bộ các vị trí cây giữ nguyên vẹn 100% `PositionId`, tọa độ `Coordinates` và liên kết `PlantingRowId`; hệ thống không xóa, không di dời vị trí.
  6. **Đo đạc Khoảng cách Trắc địa WGS 84 & Chỉ báo Vị trí Xa (`UC-035 alt flow 1.1`, `GBR-39`):**
     - Nếu luống chưa có vị trí cây nào ($M = 0$): Thiết lập `HasFarPositions = false` và `FarPositions = []`.
     - Nếu luống đã có $M \ge 1$ vị trí cây: Sử dụng bộ giải trắc địa `IGeodeticDistanceCalculator` để tính toán khoảng cách trắc địa cực tiểu từ từng điểm tọa độ vị trí cây tới đường luống mới $Q(t)$ dưới ngân sách ứng viên được chốt tại Mục 6.
     - Áp dụng quy tắc so sánh nghiêm ngặt cố định $2.0\text{ mét}$ trên số đo vận hành $\hat{d}$:
       $$\text{Vị trí được phân loại là XA (Far)} \iff \hat{d} > 2.0\text{ m}$$
       $$\text{Vị trí được phân loại là ĐẠT (Near/Normal)} \iff \hat{d} \le 2.0\text{ m}$$
     - Tổng hợp danh sách `FarPositions` gồm các vị trí có $\hat{d} > 2.0\text{ m}$ (mỗi phần tử gồm `PositionId`, `PositionCode`, tọa độ GeoJSON `Point` và số đo khoảng cách $\hat{d}$ tính bằng mét làm tròn 4 chữ số thập phân phục vụ hiển thị UI). Cờ `HasFarPositions = (FarPositions.Count > 0)`.
  7. Cập nhật thực thể `PlantingRow`, ghi audit `ChangeHistory` (`Action = "Update"`), commit Unit of Work và trả về HTTP 200 OK kèm payload `UpdatePlantingRowResponseDto` chứa thông tin luống, `rowVersion` mới nạp sau commit, cờ `HasFarPositions` và danh sách `FarPositions`.

#### 3.2.4. Xóa Luống cây (`DELETE`)
- WHEN Chủ vườn gửi yêu cầu xóa luống cây (`DELETE /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}?rowVersion={rowVersion}`), THE hệ thống SHALL:
  1. Kiểm tra tham số query `rowVersion`: Nếu thiếu hoặc rỗng, từ chối **HTTP 400 Bad Request** với mã `PlantingRow.RowVersion.Required`. Nếu chuỗi base64 không hợp lệ hoặc giải mã khác 8 bytes, từ chối **HTTP 400 Bad Request** với mã `PlantingRow.RowVersion.InvalidFormat` (theo pattern `DeleteZoneCommandValidator`).
  2. Kiểm tra quyền sở hữu và phân cấp (`MemberOrchard → Zone → PlantingRow`).
  3. Kiểm tra xung đột đồng thời: Nếu `rowVersion` gửi lên không khớp với phiên bản trong cơ sở dữ liệu (stale token), từ chối **HTTP 409 Conflict** với mã `Common.ConcurrencyConflict`.
  4. Kiểm tra ràng buộc bảo vệ dữ liệu (`Delete Guards` per `GBR-13`, `GBR-35`, `UC-035 alt flow 1.2`, ADR-021):
     - Kiểm tra luống có chứa vị trí gốc cây (`PlantPositions`) nào hay không: Nếu tồn tại ít nhất 1 vị trí cây gắn với luống, hệ thống SHALL từ chối xóa và trả về **HTTP 409 Conflict** với mã lỗi `PlantingRow.CannotDeleteWithPositions`.
     - Kiểm tra luống có liên kết với dữ liệu lịch sử vận hành chuyên môn: công việc chăm sóc (`CareTasks`), ghi nhận phát hiện (`Findings`), hoặc kết quả kiểm tra (`InspectionResults`): Nếu có, từ chối xóa và trả về **HTTP 409 Conflict** với mã lỗi `PlantingRow.CannotDeleteWithHistory`.
     - Quy tắc ngoại lệ Audit (`ChangeHistory` per Phương án 2 & ADR-021): Các bản ghi audit `ChangeHistory` (gồm `Action = "Create"` khi tạo mới, hoặc `Action = "Update"` khi sửa) của chính luống cây này KHÔNG tự chặn việc xóa luống.
  5. Khi thỏa mãn toàn bộ guard điều kiện (luống rỗng không có cây và không có liên kết lịch sử chuyên môn): Thực hiện xóa thực thể `PlantingRow` khỏi cơ sở dữ liệu, ghi nhận tiếp một bản ghi audit `ChangeHistory` (`Action = "Delete"`, lưu snapshot trạng thái trước khi xóa; trên schema Drop không đọc `RowCode`) trong cùng database transaction nguyên tử của Unit of Work; nếu có bất kỳ lỗi nào xảy ra thì rollback toàn bộ transaction. Trả về **HTTP 200 OK với body rỗng** (không trả token mới vì thực thể đã bị xóa).

### 3.3. Yêu cầu Theo trạng thái (State-driven)
- WHILE một luống cây đang chứa các vị trí cây (`PlantPositions.Count > 0`), THE hệ thống SHALL ngăn chặn hành vi xóa luống cây ở mức nghiệp vụ và bảo toàn liên kết của các cây trồng (`Plants`) tại các vị trí đó.
- WHILE một giao dịch cập nhật luống cây đang diễn ra, THE hệ thống SHALL bảo đảm tính nguyên tử (Atomicity): nếu việc tính toán khoảng cách gặp sự cố vượt ngân sách tài nguyên hoặc timeout, toàn bộ giao dịch cập nhật hình học luống cây bị rollback hoàn toàn, không lưu trạng thái dở dang.

### 3.4. Xử lý Lỗi & Tình huống Bất thường (Unwanted Behaviors)
- WHERE người dùng chưa xác thực hoặc JWT hết hạn $\implies$ Trả về **HTTP 401 Unauthorized** với mã `Auth.Unauthorized`.
- WHERE người dùng có role không phải `OrchardOwner` $\implies$ Trả về **HTTP 403 Forbidden** với mã `Auth.Forbidden`.
- WHERE vườn, phân vùng hoặc luống không tồn tại hoặc không thuộc quyền sở hữu $\implies$ Trả về **HTTP 404 Not Found** với mã tương ứng (`MemberOrchard.NotFound`, `Zone.NotFound`, `PlantingRow.NotFound`).
- WHERE dữ liệu gửi lên vi phạm validation cú pháp (chuỗi rỗng, tên quá dài, LineString dưới 2 điểm, tọa độ ngoài dải WGS 84, thiếu `rowVersion` hoặc `rowVersion` sai định dạng base64/8 bytes) $\implies$ Trả về **HTTP 400 Bad Request** với mã lỗi gốc `Common.ValidationFailed`, các mã chi tiết chuẩn hóa 3 đoạn FluentValidation `{Aggregate}.{Field}.{Rule}` nằm trong mảng `validationErrors` (ADR-016).
- WHERE đường luống `RowLineGeometry` không nằm trọn vẹn trong đa giác phân vùng $\implies$ Trả về **HTTP 400 Bad Request** với mã `PlantingRow.NotWithinZonePolygon`.
- WHERE xóa luống cây còn vị trí gốc cây $\implies$ Trả về **HTTP 409 Conflict** với mã `PlantingRow.CannotDeleteWithPositions`.
- WHERE xóa luống cây có liên kết lịch sử vận hành chuyên môn (`CareTasks`, `Findings`, `InspectionResults`) $\implies$ Trả về **HTTP 409 Conflict** với mã `PlantingRow.CannotDeleteWithHistory`.
- Trùng tên khi tạo/đổi trong cùng khu: 409 `PlantingRow.NameAlreadyExists`, không lộ mã đã lưu.
- WHERE `RowVersion` gửi lên không khớp với cơ sở dữ liệu (stale token) $\implies$ Trả về **HTTP 409 Conflict** với mã `Common.ConcurrencyConflict`.
- WHERE thuật toán đo khoảng cách trắc địa tiêu tốn vượt quá trần ngân sách tính toán được cấp phép (calls, iterations, streak, depth, queue) hoặc chạm timebox nội bộ 10.0s $\implies$ Handler dừng xử lý và trả về **HTTP 500 Internal Server Error** với mã lỗi có kiểm soát `PlantingRow.DistanceCalculationFailed`, rollback toàn bộ database transaction nguyên tử, không trả dữ liệu dở dang.
- WHERE request bị client ngắt kết nối từ bên ngoài (external request cancellation) $\implies$ Ném `OperationCanceledException`, rollback transaction nguyên tử qua `SpatialTransactionBehaviour`, passed to global middleware; không chuyển thành `Result.Failure`. Khi external cancellation và internal timeout cùng kích hoạt, external cancellation được ưu tiên xử lý.

---

## 4. Yêu cầu Phi chức năng

### 4.1. Toàn vẹn Đồng thời (Concurrency Control)
- Áp dụng kiểm soát đồng thời lạc quan (Optimistic Concurrency Control) trên thực thể `PlantingRows` thông qua cột `RowVersion` (`rowversion` / `byte[]`).
- Concurrency token được truyền nhận dưới dạng chuỗi Base64 (`RowVersionHelper`). Infrastructure chịu trách nhiệm gán token vào `OriginalValue` của ChangeTracker EF Core để SQL Server tự động kiểm tra `WHERE RowVersion = @originalRowVersion`.
- Các giao dịch ghi (`Create`, `Update`, `Delete`) được điều phối tuần tự hóa ở mức ứng dụng thông qua pipeline `SpatialTransactionBehaviour` kết hợp giao dịch database để loại trừ hoàn toàn hiện tượng phantom containment.

### 4.2. Hệ Quy chiếu Không gian & Ràng buộc Dữ liệu (ADR-020)
- Kiểu dữ liệu lưu trữ: SQL Server `geometry` với SRID 4326.
- Quy ước tọa độ: Trục $X = \text{Longitude}$ (kinh độ), Trục $Y = \text{Latitude}$ (vĩ độ).
- Thư viện xử lý không gian trong ứng dụng: NetTopologySuite (NTS) tương thích chuẩn OGC. Tuyệt đối không sử dụng hàm `STDistance()` của kiểu `geometry` làm khoảng cách mét thực địa (vì trả về độ góc).

### 4.3. Audit & Bảo toàn Lịch sử (ADR-021)
- Mọi thao tác thay đổi dữ liệu luống cây (`Create`, `Update`, `Delete`) bắt buộc phải ghi nhận bản ghi biến động `ChangeHistory` trong cùng database transaction của Unit of Work. Sau Drop audit mới dùng trạng thái thực không có `RowCode`; không sửa audit cũ.
- Không sử dụng cờ xóa mềm `IsDeleted` trên bảng `PlantingRows` (tuân thủ `GBR-11`). Thao tác xóa luống rỗng là xóa cứng vật lý sau khi đã kiểm tra toàn bộ các điều kiện guard, kèm bản ghi audit `Action = "Delete"`.

### 4.4. Chính sách Thực nghiệm Đo đạc Trắc địa (Empirical Geodetic Policy)
- Tuân thủ quyết định của Người dùng ngày 2026-10-31: Sử dụng **số đo khoảng cách trắc địa WGS 84 tính hữu hạn ($\hat{d}$)** làm giá trị vận hành thực tế cho nghiệp vụ.
- Quy tắc so sánh $2.0\text{ m}$ của `GBR-39` được thực thi trực tiếp trên số đo vận hành $\hat{d}$: $\hat{d} > 2.0\text{ m}$ cảnh báo, $\hat{d} \le 2.0\text{ m}$ không cảnh báo. Không áp dụng khoảng dung sai (tolerance band) hay làm tròn nới lỏng.
- Chấp nhận rủi ro chuyển giao thực nghiệm (residual transfer risk) theo chính sách thực nghiệm đã được Navigator phê duyệt tại Duyệt Sau598: Đạt mục tiêu độ chính xác $\le 0.0100\text{ m}$ ($1\text{ cm}$) trên tập benchmark 10 fixtures Run334 dưới empirical allowance $20\text{ nm}$ ($u_{\text{other,empirical}} \approx 22.225\text{ nm}$). Formal / global bounds trên toàn miền liên tục duy trì trạng thái `UNKNOWN`.

---

## 5. Dữ liệu & Hợp đồng API (API Contracts)

### 5.1. Mô hình Thực thể `PlantingRow` (Domain Entity)
- `Id`: `Guid` (PK, clustered index)
- `ZoneId`: `Guid` (FK trỏ `Zones(Id)`, NOT NULL). Ghi chú: Cấu hình EF Core hiện hành (`PlantingRowConfiguration.cs:41–49`) đang dùng `OnDelete(DeleteBehavior.Cascade)`. Bảo vệ xóa luống khi còn cây hoặc có dữ liệu lịch sử được thực thi ở mức ứng dụng qua các Delete Guards và giao dịch Unit of Work, tuyệt đối KHÔNG tự ý đổi cấu hình EF Core sang `ON DELETE RESTRICT` hay sinh migration ngoài quyền.
- `RowCode` là cột SQL nội bộ của baseline B6. Sau Drop cột và index mã không còn; giữ `NormalizedNameKey` V1 NOT NULL.
- `RowName`: `string` (`nvarchar(100)`, NOT NULL). Ở schema đích Issue #48, tất cả đường tạo/đổi tên SHALL giữ khóa tên chuẩn hóa duy nhất trong `ZoneId` (Master Data §3.1). Khác khu được trùng tên; không thay đổi quy tắc tên hiển thị, FK hay quy tắc xóa. AC: hai giao dịch ghi cùng khóa trong một khu chỉ một được commit; bên thua trả 409 `PlantingRow.NameAlreadyExists`, không lưu audit thừa.
- `RowLineGeometry`: `NetTopologySuite.Geometries.LineString` (`geometry` SRID 4326, NOT NULL)
- `RowVersion`: `byte[]` (`rowversion`, NOT NULL)
*(Ghi chú: Thực thể `PlantingRow` kế thừa `BaseEntity`, không chứa thuộc tính `CreatedAt`/`UpdatedAt`; toàn bộ việc theo dõi lịch sử biến động được ghi nhận chủ động qua `ChangeHistory` theo ADR-021).*

### 5.2. Danh sách Endpoints RESTful

| Phương thức | Đường dẫn Endpoint | Mô tả chức năng | Quyền truy cập |
| :--- | :--- | :--- | :--- |
| `GET` | `/api/orchards/{orchardId}/zones/{zoneId}/rows?pageNumber=1&pageSize=20` | Lấy danh sách luống cây phân trang theo phân vùng (sắp xếp ổn định `RowName.ThenById`) | `OrchardOwner` sở hữu vườn |
| `GET` | `/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}` | Lấy chi tiết một luống cây | `OrchardOwner` sở hữu vườn |
| `POST` | `/api/orchards/{orchardId}/zones/{zoneId}/rows` | Tạo mới một luống cây trong phân vùng | `OrchardOwner` sở hữu vườn |
| `PUT` | `/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}` | Cập nhật hình học luống & chỉ báo vị trí xa | `OrchardOwner` sở hữu vườn |
| `DELETE` | `/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}?rowVersion={rowVersion}` | Xóa một luống cây rỗng (yêu cầu query `rowVersion` base64, trả 200 body rỗng) | `OrchardOwner` sở hữu vườn |

### 5.3. Chi tiết Request & Response DTOs

*Ghi chú: Khai báo `string RowVersion { get; init; } = string.Empty;` ở các record DTO dưới đây là wire shape biểu diễn trên JSON; trong implementation thực tế của `PlantingRowDto` và `UpdatePlantingRowResponseDto`, concurrency token được trích xuất và nạp sau commit từ database transaction (`RowVersionHelper.ToBase64(row.RowVersion)` per proposal plan dòng 128–180), không phải capture trước commit.*

#### 5.3.1. DTO Cấu trúc Dữ liệu Không gian GeoJSON
```csharp
public sealed record GeoJsonLineStringDto(
    string Type, // "LineString"
    IReadOnlyList<IReadOnlyList<double>> Coordinates // [[lon1, lat1], [lon2, lat2], ...]
);

public sealed record GeoJsonPointDto(
    string Type, // "Point"
    IReadOnlyList<double> Coordinates // [lon, lat]
);
```

#### 5.3.2. DTO Tạo mới Luống cây (`POST`)
```csharp
public sealed record CreatePlantingRowRequest(
    string RowName,
    GeoJsonLineStringDto RowLineGeometry
);
```

#### 5.3.3. DTO Cập nhật Luống cây (`PUT`)
```csharp
public sealed record UpdatePlantingRowRequest(
    string RowName,
    GeoJsonLineStringDto RowLineGeometry,
    string RowVersion
);
```

#### 5.3.4. DTO Phản hồi Danh sách & Chi tiết Luống cây (`GET` / `POST`)
```csharp
public sealed record PlantingRowDto(
    Guid Id,
    Guid ZoneId,
    string RowName,
    GeoJsonLineStringDto RowLineGeometry,
    string RowVersion
);
```

#### 5.3.5. DTO Phản hồi Cập nhật Luống cây & Chỉ báo Vị trí Xa (`PUT`)
```csharp
public sealed record FarPlantPositionDto(
    Guid PositionId,
    int PositionCode,
    GeoJsonPointDto Coordinates,
    double DistanceMeters // Số đo mét làm tròn 4 chữ số thập phân
);

public sealed record UpdatePlantingRowResponseDto(
    Guid Id,
    Guid ZoneId,
    string RowName,
    GeoJsonLineStringDto RowLineGeometry,
    string RowVersion,
    bool HasFarPositions,
    IReadOnlyList<FarPlantPositionDto> FarPositions
);
```

---

## 6. Đặc tả Bộ giải Khoảng cách Trắc địa & Ngân sách Ứng viên (Geodetic Solver)

### 6.1. Mô hình Đo đạc Hình học
- Luống cây $Q(t)$ được tham số hóa tuyến tính theo tọa độ độ góc raw trên kinh độ/vĩ độ (raw segment, không biến đổi short-arc hay đường trắc địa geodesic):
  $$Q(t) = A + t(B - A), \quad t \in [0, 1]$$
  với $A = (\lambda_A, \phi_A)$, $B = (\lambda_B, \phi_B)$ là các đỉnh của từng đoạn segment; $\lambda \in [-180, 180]$ (kinh độ), $\phi \in [-90, 90]$ (vĩ độ).
- Hàm khoảng cách trắc địa $d(t) = \text{GeodesicDistance}(P, Q(t))$ được tính toán trên ellipsoid chuẩn WGS 84 ($a = 6,378,137\text{ m}$, $f = 1/298.257223563$) sử dụng thư viện `GeographicLib.NET` 2.3.2 (hàm `Geodesic.WGS84.GenInverse`).
- Bộ giải áp dụng thuật toán tối ưu hóa toàn cục Branch-and-Bound dựa trên hằng số Lipschitz toàn cục $L_{\text{speed}}$ cho từng đoạn:
  $$L_{\text{speed}} = \sqrt{(M_{\max} \Delta\phi)^2 + (a \Delta\lambda)^2}$$
  với $M_{\max} = a^2 / b$ (bán kính kinh tuyến cực đại trên ellipsoid WGS 84, $b = a(1 - f)$), $\Delta\phi = |\phi_B - \phi_A| \cdot \frac{\pi}{180}$, $\Delta\lambda = |\lambda_B - \lambda_A| \cdot \frac{\pi}{180}$.
  Các cận số học trên từng khoảng tham số $I = [t_a, t_b]$ có độ dài $|I| = t_b - t_a$ và điểm giữa $m_I = (t_a + t_b)/2$:
  $$\text{LB}(I) = \max\left(0, d(m_I) - L_{\text{speed}} \cdot \frac{|I|}{2} - \delta_{\text{allowance}}\right)$$
  $$\text{UB}(I) = d(m_I) + \delta_{\text{allowance}}$$
  với lượng bù dung sai thực nghiệm $\delta_{\text{allowance}} = 10^{-5}\text{ m}$.
- Điều kiện dừng: Thuật toán dừng khi khoảng cách gap thỏa mãn:
  $$\Delta_{\text{gap}} = \text{UB}_{\text{best}} - \min_{I \text{ active}} \text{LB}(I) \le 2\epsilon_{\text{target}} = 0.0200\text{ m}$$
  Khi đó, dưới giả định có điều kiện rằng phép bao đóng $\text{LB} \le d^* \le \text{UB}$ được thỏa mãn với lượng bù dung sai thực nghiệm $\delta_{\text{allowance}} = 10^{-5}\text{ m}$ trong miền vận hành đã được kiểm nghiệm thực nghiệm, số đo vận hành $\hat{d} = \frac{\text{LB}_{\text{global}} + \text{UB}_{\text{best}}}{2}$ bảo đảm $|\hat{d} - d^*| \le 0.0100\text{ m}$ ($1\text{ cm}$). Benchmark accuracy hữu hạn trên 10 fixtures không cấu thành một chứng minh toán học hình thức về tính bao đóng (enclosure proof). Trên các request thực tế bất kỳ ngoài 10 benchmark fixtures đã được kiểm chứng, các cận toán học hình thức/toàn cục (formal/global bounds) tiếp tục duy trì trạng thái `UNKNOWN`; việc thu hẹp khoảng cách gap không tự chứng minh sai số thực mà dựa trên chính sách thực nghiệm đã được Navigator chấp thuận tại Duyệt Sau598 và chuẩn hóa tại Sau606/Sau615.
- Rào chắn số học & Chất lượng giải nghiệm (Numerical Quality Guards per Sau606/Sau615):
  + Mọi giá trị đo đạc primitive, bán kính, cận trên, cận dưới và khoảng cách gap phải bảo đảm tính hữu hạn (`double.IsFinite`) và không âm.
  + Phép chia đôi tham số $t_m = (t_a + t_b)/2$ bắt buộc phải tiến triển thực sự: $t_m > t_a \land t_m < t_b$. Nếu độ chính xác số học floating-point bị suy biến/underflow khiến $t_m \le t_a$ hoặc $t_m \ge t_b$, hoặc bất kỳ phép tính nào sinh ra giá trị không hữu hạn, bộ giải lập tức dừng và trả về HTTP 500 ProblemDetails với mã `PlantingRow.DistanceCalculationFailed`.
  + Hủy tác vụ hợp tác (Cooperative Cancellation) được quan sát liên tục trong suốt quá trình chuẩn bị các đoạn hình học (`BuildSegments`), trong vòng lặp phân nhánh, và tại ranh giới bàn giao kết quả trước khi trả về thành công; việc hủy tác vụ từ bên ngoài (external cancellation) luôn được ưu tiên xử lý trước timeout nội bộ.

### 6.2. Cấu hình Ngân sách Ứng viên (Candidate Budgets per Sau598)
Theo quyết định phê duyệt của Navigator tại Duyệt Sau598, cấu hình ngân sách ứng viên được chốt đưa vào bản đặc tả triển khai:
1. **Trần ngân sách chia sẻ toàn request (Request-shared Budgets):**
   - Trần số lần gọi hàm trắc địa primitive (`Geodesic.WGS84.GenInverse`): **$\le 60,000$ primitive calls**.
   - Trần số vòng lặp phân chia không gian (iterations): **$\le 25,000$ iterations**.
2. **Tham số cấu hình hàng đợi & độ sâu phân chia (Per-position Bounds):**
   - Dung lượng hàng đợi ưu tiên tối đa (`PriorityQueue Capacity`): **$4,096$ phần tử** (giới hạn dung lượng hàng đợi cho từng vị trí cây, bảo vệ bộ nhớ heap, chống cấp phát mảng đột biến; không phải trần bộ nhớ toàn request).
   - Độ sâu phân chia tối đa (`MaxDepth`): **$64$ cấp nhị phân** (tương ứng độ phân giải tham số $2^{-64}$).
   - Ngưỡng phát hiện trì trệ (`No-Progress Streak Threshold`): **$10$ iterations liên tiếp** không thu hẹp $\Delta_{\text{gap}}$ vượt quá ngưỡng tiến triển.
3. **Thời hạn timebox & Hủy tác vụ (Cancellation Timebox):**
   - Thời hạn timebox tối đa cho toàn bộ request: **$10.0\text{ giây}$** (thực thi qua cooperative `CancellationTokenSource`, không hard-preemption luồng hệ thống).

### 6.3. Hợp đồng Thất bại & Cơ chế Hủy tác vụ
- **Thất bại do Vượt Ngân sách Tài nguyên hoặc Timeout Nội bộ (Resource Budget Exhaustion Contract):**
  Nếu một request hợp lệ có $M$ vị trí cây tiêu tốn vượt quá trần $60,000$ primitive calls, hoặc $25,000$ iterations, hoặc đạt streak 10 iterations không tiến triển, hoặc chạm max depth 64, hoặc đầy queue 4,096 phần tử, hoặc chạm thời hạn timebox nội bộ 10.0s của calculator:
  Handler KHÔNG trả kết quả xấp xỉ thiếu chuẩn hay kết quả dở dang; Handler lập tức dừng toàn bộ request và trả về:
  `Result.Failure(Error.Failure("PlantingRow.DistanceCalculationFailed", "Unable to compute reliable geodetic distance within allocated computational budget."))`.
  Mã lỗi `ErrorType.Failure` được ánh xạ trực tiếp sang **HTTP 500 Internal Server Error** (RFC 9457), toàn bộ database transaction bị rollback nguyên tử (`SpatialTransactionBehaviour`).
- **Xử lý Hủy tác vụ từ Bên ngoài (External Request Cancellation Handling):**
  Khi request bị client ngắt kết nối hoặc HTTP request token bị hủy từ bên ngoài:
  Hệ thống ném `OperationCanceledException` (OCE). `SpatialTransactionBehaviour` bắt exception, thực thi rollback transaction nguyên tử và ném tiếp ra middleware toàn cục xử lý HTTP 499/500 chung. Tuyệt đối không bắt `OperationCanceledException` để chuyển thành `Result.Failure`.
- **Thứ tự Ưu tiên khi Đồng thời Kích hoạt (Precedence):**
  Nếu cả hai sự kiện: hủy tác vụ từ bên ngoài (client cancellation) và cạn ngân sách/timebox nội bộ cùng kích hoạt đồng thời, việc hủy tác vụ từ bên ngoài (external cancellation) được ưu tiên xử lý (rethrow OCE và rollback), không chuyển thành mã lỗi 500 nghiệp vụ.

---

## 7. Ma trận Mã lỗi & Ánh xạ HTTP ProblemDetails (RFC 9457)

Toàn bộ các phản hồi lỗi tuân thủ nghiêm ngặt chuẩn RFC 9457 (`application/problem+json`). Cấu trúc wire shape thực tế (theo `ProblemDetailsDefaults.cs`, `ResultExtensions.cs` và ADR-003):
- Thuộc tính `type`: URL định danh lỗi (ví dụ: `https://tools.ietf.org/html/rfc9110#section-15.5.5`).
- Thuộc tính `title`: Được lấy từ `error.Description` đối với mapper Result hiện hành (`ResultExtensions.cs:66–72`), không ép tiêu đề tĩnh theo HTTP reason phrase.
- Thuộc tính `status`: HTTP status code (400, 401, 403, 404, 409, 500).
- Thuộc tính `traceId`: Được đặt trong extension riêng biệt `Extensions["traceId"]` phục vụ tra cứu log.
- Thuộc tính `errorCode`: Được đặt trong extension `Extensions["errorCode"]`.
- Thuộc tính `validationErrors`: Được đặt trong extension `Extensions["validationErrors"]` (đối với HTTP 400 validation). Mã gốc là `Common.ValidationFailed`, các mã chi tiết theo từng field `{Aggregate}.{Field}.{Rule}` nằm trong `validationErrors[].code`.

| Mã Lỗi (`errorCode`) | Layer Sinh Mã | HTTP Status | Trường hợp kích hoạt / Ngữ cảnh |
| :--- | :--- | :--- | :--- |
| `Auth.Unauthorized` | Api | 401 | Token JWT thiếu, không hợp lệ hoặc đã bị thu hồi |
| `Auth.Forbidden` | Api | 403 | Actor không có role `OrchardOwner` |
| `MemberOrchard.NotFound` | Application | 404 | Vườn không tồn tại hoặc không thuộc sở hữu của actor |
| `Zone.NotFound` | Application | 404 | Phân vùng không tồn tại hoặc không thuộc vườn |
| `PlantingRow.NotFound` | Domain | 404 | Luống cây không tồn tại hoặc không thuộc phân vùng |
| `Common.ValidationFailed` | Application | 400 | Root error code khi có ít nhất một trường dữ liệu vi phạm FluentValidation |
| `PlantingRow.RowName.Required` | Application | 400 | `RowName` rỗng hoặc chỉ chứa khoảng trắng |
| `PlantingRow.RowName.TooLong` | Application | 400 | `RowName` vượt quá 100 ký tự |
| `PlantingRow.RowLineGeometry.Required` | Application | 400 | Dữ liệu `RowLineGeometry` null hoặc thiếu |
| `PlantingRow.RowLineGeometry.InvalidFormat` | Application | 400 | Dữ liệu `RowLineGeometry` không khớp định dạng GeoJSON LineString RFC 7946, tọa độ ngoài dải hoặc ít hơn 2 điểm |
| `PlantingRow.RowVersion.Required` | Application | 400 | Thiếu `rowVersion` trong request cập nhật hoặc query xóa |
| `PlantingRow.RowVersion.InvalidFormat` | Application | 400 | Chuỗi base64 `rowVersion` không hợp lệ hoặc giải mã khác 8 bytes |
| `Common.PageNumber.OutOfRange` | Application | 400 | Tham số `pageNumber` nhỏ hơn 1 hoặc kết hợp với `pageSize` gây tràn offset |
| `Common.PageSize.OutOfRange` | Application | 400 | Tham số `pageSize` nhỏ hơn 1 hoặc lớn hơn 100 |
| `PlantingRow.InvalidGeometry` | Domain | 400 | Đối tượng LineString không hợp lệ theo chuẩn OGC |
| `PlantingRow.InvalidSrid` | Domain | 400 | Đối tượng LineString không dùng SRID 4326 |
| `PlantingRow.InsufficientPoints` | Domain | 400 | Đường LineString có ít hơn 2 điểm phân biệt |
| `PlantingRow.NotWithinZonePolygon` | Domain | 400 | Đường luống không nằm trọn vẹn trong đa giác phân vùng |
| `PlantingRow.CannotDeleteWithPositions` | Domain | 409 | Yêu cầu xóa luống khi luống vẫn còn chứa vị trí gốc cây |
| `PlantingRow.CannotDeleteWithHistory` | Domain | 409 | Yêu cầu xóa luống khi luống có liên kết lịch sử vận hành chuyên môn (CareTasks, Findings, InspectionResults) |
| `PlantingRow.NameAlreadyExists` | Domain | 409 | Tên luống trùng khóa V1 trong cùng khu khi tạo hoặc đổi tên |
| `Common.ConcurrencyConflict` | Application | 409 | Token `RowVersion` không khớp (xung đột đồng thời) |
| `PlantingRow.DistanceCalculationFailed` | Domain | 500 | Thuật toán trắc địa vượt trần ngân sách tính toán, chạm timebox nội bộ 10.0s hoặc chất lượng tính toán số học không bảo đảm |

---

## 8. Tiêu chí Nghiệm thu (Acceptance Criteria) & Kế hoạch Kiểm thử

### 8.1. Danh mục Tiêu chí Nghiệm thu (ACs)

- [x] **AC-01 (Ownership & Isolation):** Khi người dùng gửi request tới bất kỳ endpoint nào của UC-035 với `orchardId` không thuộc sở hữu của mình, hệ thống trả về HTTP 404 `MemberOrchard.NotFound`.
- [x] **AC-02 (Hierarchical Containment on Create):** Khi tạo mới luống cây với `RowLineGeometry` nằm ngoài đa giác của phân vùng, hệ thống từ chối HTTP 400 `PlantingRow.NotWithinZonePolygon`. Khi nằm trọn trong phân vùng, hệ thống tạo thành công, trả về HTTP 201 Created kèm header Location và `rowVersion` base64.
- [ ] **AC-03 (B6, thay AC mã nhập của baseline):** POST/GET/PUT và OpenAPI không có `rowCode`; mã dư không chi phối dữ liệu lưu. Trùng tên trong khu khi ghi đồng thời trả 409 theo tên, khác khu hợp lệ. Trên schema Drop, create/rename/delete giữ audit và concurrency khi cột mã không còn.
- [x] **AC-04 (Optimistic Concurrency Control):** Khi cập nhật hoặc xóa luống cây với chuỗi RowVersion thiếu hoặc sai định dạng base64/8 bytes, hệ thống từ chối HTTP 400 Bad Request (`PlantingRow.RowVersion.Required` / `PlantingRow.RowVersion.InvalidFormat`). Khi gửi RowVersion đúng định dạng nhưng không khớp với phiên bản trong cơ sở dữ liệu (stale token), hệ thống từ chối HTTP 409 Conflict `Common.ConcurrencyConflict`. Khi gửi đúng RowVersion hiện hành, hệ thống thực thi thành công: POST/PUT nạp RowVersion mới sau khi commit giao dịch vào response DTO; DELETE trả về HTTP 200 body rỗng.
- [x] **AC-05 (Position Membership Preservation - GBR-39):** Khi cập nhật hình học luống cây đã có vị trí cây, toàn bộ các `PlantPositions` hiện hữu giữ nguyên 100% `PositionId`, tọa độ `Coordinates` và quan hệ `PlantingRowId`.
- [x] **AC-06 (Strict 2.0m Far Position Classification - GBR-39):** Khi cập nhật hình học luống cây, hệ thống tính toán khoảng cách và phân loại chính xác:
  + Vị trí có khoảng cách $\hat{d} \le 2.0000\text{ m}$ không nằm trong danh sách `FarPositions`.
  + Vị trí có khoảng cách $\hat{d} > 2.0000\text{ m}$ được đưa vào danh sách `FarPositions` kèm số đo mét chính xác làm tròn 4 chữ số thập phân.
  + Nếu không có vị trí nào $> 2.0\text{ m}$, trả về `HasFarPositions = false` và `FarPositions = []`.
- [x] **AC-07 (Safe Delete Guards & Audit Exception):** Nếu luống cây còn chứa ít nhất 1 vị trí cây (`PlantPositions`), yêu cầu xóa bị từ chối HTTP 409 Conflict `PlantingRow.CannotDeleteWithPositions`. Nếu luống có liên kết lịch sử vận hành chuyên môn (`CareTasks`, `Findings`, `InspectionResults`), yêu cầu xóa bị từ chối HTTP 409 Conflict `PlantingRow.CannotDeleteWithHistory`. Các bản ghi audit `ChangeHistory` (Create/Update) của chính luống đó không tự chặn việc xóa. Nếu luống rỗng hợp lệ (kể cả đã có `ChangeHistory` Create/Update), hệ thống xóa thành công HTTP 200 OK body rỗng và ghi nhận thêm bản ghi audit `ChangeHistory` (`Action = "Delete"`) trong cùng database transaction nguyên tử.
- [x] **AC-08 (Resource Budget Exhaustion & Failure Contract):** Khi việc tính toán khoảng cách vượt quá trần ngân sách ứng viên (60.000 calls / 25.000 iters, streak 10, depth 64, queue 4.096, hoặc timebox nội bộ 10.0s), hệ thống trả về HTTP 500 ProblemDetails với mã `PlantingRow.DistanceCalculationFailed`, rollback toàn bộ transaction và không trả dữ liệu dở dang.
- [x] **AC-09 (Cancellation Handling & Precedence):** Khi request bị client ngắt kết nối (external cancellation), hệ thống ném `OperationCanceledException`, rollback transaction sạch sẽ qua `SpatialTransactionBehaviour` và chuyển tiếp cho middleware toàn cục; không chuyển thành `Result.Failure`. Nếu external cancellation và timeout nội bộ cùng xảy ra, external cancellation được ưu tiên xử lý.
- [x] **AC-10 (Audit Trail - ADR-021):** Mọi thao tác Create, Update, Delete đều ghi nhận bản ghi `ChangeHistory` tương ứng trong cùng database transaction.

- [ ] **B6 — chưa nghiệm thu:** Kiểm lại phần hợp đồng AC-02/10: 201/Location theo GUID, rowVersion sau commit, một audit của winner khi tạo/đổi tên; không coi nghiệm thu geometry trước đây là kết quả mới.

### 8.2. Chiến lược Kiểm thử (Test Strategy)
Chi tiết ánh xạ toàn bộ ACs tới các test files và kịch bản thực thi được quy định tại Mục 9.1 và kế hoạch kiểm thử của Plan `2026-10-31-planting-row-management.md` (dòng 3394–3438). Bao gồm:
1. **Unit Tests (`Domain.UnitTests` & `Application.UnitTests`):**
   - Domain Aggregate Tests: Kiểm tra invariants của `PlantingRow` (tạo mới, cập nhật, kiểm tra quan hệ chứa, kiểm tra điều kiện xóa).
   - FluentValidation Tests: Kiểm tra toàn bộ các validation rules và mã lỗi 3 đoạn ADR-016.
   - Strict Comparator Tests: Kiểm tra logic phân loại nghiêm ngặt $> 2.0\text{ m}$ độc lập với tọa độ.
   - Solver Bounded Unit Tests: Kiểm tra bộ giải Branch-and-Bound trên các kịch bản hình học đa dạng đối chiếu với các khoảng cách benchmark đã biết, kiểm tra trần tài nguyên và cancellation.
2. **Architecture Tests (`tests/HQSCare.ArchitectureTests`):**
   - Kiểm tra repository interface `IPlantingRowRepository` ở Domain, implementation ở Infrastructure.
   - Kiểm tra `Application` không tham chiếu Entity Framework Core.
   - Kiểm tra Controller kế thừa `ApiControllerBase` và trả về `ProblemDetails`.
   - Kiểm tra catalog lỗi đồng bộ số lượng và định dạng mã lỗi 2 đoạn / 3 đoạn.
3. **Integration Tests (`Api.IntegrationTests`):**
   - Yêu cầu môi trường SQL Server và Redis localhost thật trong slot an toàn đã xác minh riêng.
   - Kiểm thử toàn bộ vòng đời CRUD, kiểm tra tính toàn vẹn không gian, concurrency conflict, phân loại 2.0m trên dữ liệu SQL Server geometry thật, và audit `ChangeHistory`.

---

## 9. Kế hoạch Triển khai & Phân bổ Công việc

### 9.1. Phân loại Inventory File và Phân bổ Triển khai 4 Layer

#### Danh mục File Hiện hữu (Tái sử dụng / Hiệu chỉnh — Không tạo mới):
1. `src/Domain/Entities/PlantingRow.cs`: [Hiện hữu — Tái sử dụng/Hiệu chỉnh] Kế thừa `BaseEntity`, invariants hình học `LineString`, phương thức `UpdateDetails(string rowName)` chỉ cập nhật tên luống (không có `RowCode`), `CanDelete()` kiểm tra `_positions.Count > 0`. Không có thuộc tính `CreatedAt`/`UpdatedAt`, không sửa `BaseEntity`.
2. `src/Domain/Errors/PlantingRowErrors.cs`: [Hiện hữu — Bổ sung mã lỗi] Đã có sẵn `CannotDeleteWithPositions` (409 Conflict), `NotWithinZonePolygon`, `InvalidGeometry`, `InvalidSrid`, `InsufficientPoints`, `NotFound`. Bổ sung mã lỗi Domain còn thiếu: `CannotDeleteWithHistory` (409 Conflict), `NameAlreadyExists` (409 Conflict do trùng tên), `DistanceCalculationFailed` (500 Failure).
3. `src/Infrastructure/Persistence/Configurations/PlantingRowConfiguration.cs`: [Hiện hữu — Tái sử dụng] Đã cấu hình `OnDelete(DeleteBehavior.Cascade)` cho Zone và Positions, cột `RowVersion`. Giữ nguyên cấu hình, không sửa sang `ON DELETE RESTRICT`, không tạo migration.
4. `src/Infrastructure/DependencyInjection.cs`: [Hiện hữu — Bổ sung đăng ký] Đăng ký DI cho `IPlantingRowRepository` (Scoped) và `IGeodeticDistanceCalculator` (Singleton/Transient).
5. `src/Application/Features/Orchards/IOrchardQueries.cs`: [Hiện hữu — Mở rộng] Bổ sung các phương thức truy vấn đường đọc cho luống cây trả DTO (`GetPlantingRowsByZoneAsync`, `GetPlantingRowByIdAsync`, `HasOperationalHistoryAsync`).
6. `src/Infrastructure/Persistence/Repositories/OrchardQueries.cs`: [Hiện hữu — Bổ sung truy vấn] Triển khai truy vấn đọc luống cây trả `PaginatedList<PlantingRowDto>` và `PlantingRowDto` với SQL projection, `AsNoTracking`, sắp xếp ổn định `RowName.ThenById`.

#### Danh mục File Tạo mới:
1. `src/Domain/Repositories/IPlantingRowRepository.cs`: [Tạo mới] Interface repository đường ghi trả entity `PlantingRow`.
2. `src/Application/Features/Orchards/Common/IGeodeticDistanceCalculator.cs`: [Tạo mới] Abstraction tính khoảng cách trắc địa WGS 84.
3. `src/Application/Features/Orchards/DTOs/PlantingRowDto.cs`: [Tạo mới] DTO luống cây, concurrency token nạp post-commit.
4. `src/Application/Features/Orchards/DTOs/UpdatePlantingRowResponseDto.cs`: [Tạo mới] DTO kết quả cập nhật kèm danh sách `FarPositions`.
5. `src/Application/Features/Orchards/DTOs/FarPlantPositionDto.cs`: [Tạo mới] DTO vị trí cây ở xa đường luống mới.
6. `src/Application/Features/Orchards/Commands/CreatePlantingRow/`: [Tạo mới] `CreatePlantingRowCommand`, `CreatePlantingRowCommandHandler`, `CreatePlantingRowCommandValidator`.
7. `src/Application/Features/Orchards/Commands/UpdatePlantingRow/`: [Tạo mới] `UpdatePlantingRowCommand` (chỉ gồm `RowName`, `RowLineGeometry`, `RowVersion`), `UpdatePlantingRowCommandHandler`, `UpdatePlantingRowCommandValidator`.
8. `src/Application/Features/Orchards/Commands/DeletePlantingRow/`: [Tạo mới] `DeletePlantingRowCommand`, `DeletePlantingRowCommandHandler`, `DeletePlantingRowCommandValidator` (kiểm tra `rowVersion` rỗng / sai base64 -> 400).
9. `src/Application/Features/Orchards/Queries/GetPlantingRowsByZone/`: [Tạo mới] Query, Handler (phân trang, stable order `RowName.ThenById`).
10. `src/Application/Features/Orchards/Queries/GetPlantingRowById/`: [Tạo mới] Query, Handler.
11. `src/Infrastructure/Persistence/Repositories/PlantingRowRepository.cs`: [Tạo mới] Triển khai `IPlantingRowRepository`.
12. `src/Infrastructure/Services/GeodeticDistanceCalculator.cs`: [Tạo mới] Triển khai `IGeodeticDistanceCalculator` qua `GeographicLib.NET` 2.3.2 và candidate budgets.
13. `src/Api/Controllers/PlantingRowsController.cs`: [Tạo mới] Controller endpoints `/api/orchards/{orchardId}/zones/{zoneId}/rows`.

#### Ánh xạ Kịch bản Thất bại của Candidate Solver tới Tests:
- Primitive calls vượt 60.000 $\implies$ Unit/Integration test kiểm tra HTTP 500 `PlantingRow.DistanceCalculationFailed`, rollback nguyên tử.
- Iterations vượt 25.000 $\implies$ Unit/Integration test kiểm tra HTTP 500 `PlantingRow.DistanceCalculationFailed`, rollback nguyên tử.
- Streak không tiến triển 10 iterations $\implies$ Unit test kiểm tra HTTP 500 `PlantingRow.DistanceCalculationFailed`, rollback nguyên tử.
- Max depth 64 $\implies$ Unit test kiểm tra HTTP 500 `PlantingRow.DistanceCalculationFailed`, rollback nguyên tử.
- Queue capacity 4.096 phần tử $\implies$ Unit test kiểm tra trần hàng đợi per-position, HTTP 500, rollback nguyên tử.
- Timebox nội bộ 10.0s của calculator $\implies$ Unit test kiểm tra timeout nội bộ trả về HTTP 500 `PlantingRow.DistanceCalculationFailed`, rollback nguyên tử.
- Hủy tác vụ bên ngoài (external client cancellation) $\implies$ Test kiểm tra ném `OperationCanceledException`, rollback sạch sẽ, không chuyển thành Result.Failure.

#### Phân tách Công việc Không phụ thuộc DB với Slot Integration Tests:
- Công việc không phụ thuộc DB: Domain Unit Tests (invariants, covers, guards), FluentValidation Tests (mã lỗi 3 đoạn), Strict Comparator Tests ($> 2.0\text{m}$), Solver Unit Tests trên các kịch bản hình học benchmark, DTO serialization tests.
- Integration Tests độc lập: Yêu cầu môi trường SQL Server và Redis localhost thật trong slot an toàn đã xác minh; không coi localhost services là đã sẵn sàng mặc định.

### 9.2. Đánh giá Ước lượng (Estimates) & Căn cứ Phê duyệt
- **Tổng dự toán toàn bộ task UC-035:** Duy trì ở mức **`Size L / Confidence Medium (Provisional)`** ($4 - 5$ ngày kỹ thuật bao gồm phân tích, thiết kế, khảo sát thực nghiệm, chuẩn bị dự thảo Feature SPEC, triển khai 4 layer, kiểm thử unit/integration và hoàn thiện hồ sơ).
- **Phân kỳ triển khai code & test (Sau606):** Chốt ở mức **`Size M / Confidence Medium`** bao gồm:
  + Triển khai 4 layer theo đúng inventory đã phân định (6 files/nhóm files hiệu chỉnh hiện hữu, 13 files/nhóm files tạo mới);
  + Xây dựng toàn diện Unit tests, Architecture tests, Schema serialization tests;
  + Solver accounting, guards, cancellation, concurrency và transaction rollback;
  + Tái sinh `openapi.json`, cập nhật `API-CHANGELOG.md`;
  + Rà soát review, đối chiếu ma trận AC và kiểm chứng regression toàn bộ solution.
  *(Thời gian chờ integration slot và review tách riêng; không đưa ra cam kết mốc thời gian hoàn tất theo lịch).*

---

## 10. Giới hạn Phạm vi (Out of Scope) & Không có Câu hỏi Mở

### 10.1. Giới hạn Phạm vi (Out of Scope)
1. **Không can thiệp cây trồng & điều trị:** Không hỗ trợ tạo mới, di chuyển, xóa hay chỉnh sửa vị trí cây trồng (`PlantPositions`), cây (`Plants`) hay lịch trình điều trị (`TreatmentLogs`) trong phạm vi UC-035. Các thao tác này thuộc các use case chuyên biệt khác (`UC-036`, `UC-040`).
2. **Không xử lý bất đồng bộ:** Tuyệt đối không đưa kiến trúc background worker, queue hay deferred domain events vào tính toán luống cây; toàn bộ giao dịch PUT là đồng bộ và rollback nguyên tử khi lỗi.
3. **Schema:** UC-035 không đổi Foreign Key hoặc `OnDelete`. Ngoại lệ Issue #48 cho phép viết migration khóa tên (§5.1), kiểm nâng cấp và ràng buộc trên SQL Server test cách ly. Bước Drop §3.4 của plan Issue #48 loại riêng cột/index `RowCode`, giữ index V1 và FK; không thêm soft-delete và không chạy migration/backfill trên DB dev/FE hoặc DB đang dùng. Giới hạn migration UC-035 ở các phần trên giữ nguyên ngoài ngoại lệ này.
4. **Không hỗ trợ xóa mềm:** Không thêm cột `IsDeleted` hay logic soft-delete cho `PlantingRows`.
5. **Không cấp quyền cho role khác:** `CooperativeRepresentative` và `TemporaryWorker` không có quyền truy cập 5 endpoints của luống cây.

### 10.2. Không có Câu hỏi Thiết kế Còn mở (No Unresolved Questions)
Toàn bộ các khía cạnh về kiến trúc 4 layer, hợp đồng API RESTful, mô hình toán học trắc địa WGS 84, ràng buộc ngân sách tính toán, xử lý concurrency, và chiến lược kiểm thử đã được Navigator phê duyệt chính thức tại Duyệt Sau606 (`UC-035-spec606-approval-2026-11-03.md`). Không còn bất kỳ câu hỏi thiết kế nào chưa được giải quyết.
