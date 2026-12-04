# SPEC — Danh mục Dùng chung & Quản lý Vườn Thành viên (Master Data & Member Orchards)

> Version: 1.3 | Owner: Hoàng Huy Hoàng | Ngày: 2026-11-27 (Issue #48 — API loại quả và giống theo tên; §3, §7, §8)
> Delta 1.3: người dùng duyệt cập nhật đặc tả; Navigator ghi duyệt thiết kế, chưa nghiệm thu triển khai.
> Status: **APPROVED** — Bản v1.0 được người dùng phê duyệt 2026-10-20 (theo Phụ lục 15.2 kế hoạch T-20261020-domain-model-persistence); Delta v1.1 được Navigator phê duyệt ngày 2026-10-21 theo Mục 15.8 kế hoạch T-20261020-domain-model-persistence.


## Delta flow được người dùng duyệt — 2026-11-24

Người dùng yêu cầu “bắt đầu sửa theo flow mới” và cho phép “sửa SPEC và ghi bằng chứng” trong chat ngày 2026-11-24. Delta này thay thế các mô tả mâu thuẫn về thứ tự UC-006/UC-010 bên dưới; các yêu cầu khác giữ nguyên. Đây là phê duyệt thiết kế, không phải nghiệm thu implementation.

- HTX tạo tài khoản `OrchardOwner` trước, không gửi ID vườn. Tài khoản Active, chưa có vườn, giữ yêu cầu đổi mật khẩu ban đầu. Response tạo tài khoản có `orchardId: null`.
- HTX lấy danh sách chủ bằng `GET /api/orchard-owners?availableOnly=true`; bộ lọc tại SQL chỉ lấy tài khoản Active, chưa xóa và chưa gắn bất kỳ vườn nào (kể cả vườn Inactive). Khóa đăng nhập tạm Redis không thay đổi quan hệ sở hữu.
- Khi tạo vườn, request bắt buộc `targetOwnerId` của tài khoản có sẵn. ID này là người nhận liên kết, không phải actor. Actor/audit vẫn chỉ lấy từ JWT. Tạo vườn Active và liên kết chủ trong cùng lần commit với audit.
- Target không tồn tại/đã xóa/không phải OrchardOwner → 404 `User.NotFound`; target Inactive → 409 `MemberOrchard.OwnerInactive`; target đã có vườn → 409 `MemberOrchard.OwnerAlreadyAssigned`. Thiếu/rỗng target → 400 `MemberOrchard.TargetOwnerId.Required`. Unique index SQL hiện hữu bảo vệ một chủ–một vườn khi tạo đồng thời; xung đột tại commit dùng 409 `Common.UniqueConstraintViolation` theo UoW hiện có.
- Giữ liên kết của dữ liệu cũ; không tự gán lại, không thêm API đổi chủ hoặc migration. `GET /api/member-orchards/available` giữ tương thích nhưng không dùng trong flow tạo tài khoản mới.
- Kiểm chứng: tạo tài khoản khi chưa có vườn; tạo vườn chọn tài khoản đó; filter và pagination; lỗi target thiếu/sai role/xóa/Inactive/đã gắn; caller anonymous/sai role; audit đúng actor; hai request tranh cùng target chỉ một thành công và không audit/vườn mồ côi; uniqueness tài khoản; login/đổi mật khẩu không suy giảm.

## Lịch sử sửa đổi

| Phiên bản | Ngày | Người sửa / Vai trò | Căn cứ duyệt & Nội dung thay đổi |
| --- | --- | --- | --- |
| 1.0 | 2026-10-20 | Hoàng Huy Hoàng | Phê duyệt ban đầu: Người dùng duyệt theo Phụ lục 15.2 kế hoạch T-20261020-domain-model-persistence. |
| 1.1 | 2026-10-21 | Writer hồ sơ được chỉ định | Navigator duyệt ngày 2026-10-21 theo Mục 15.8 kế hoạch T-20261020-domain-model-persistence: Áp dụng 4 delta M2 (chuẩn hoá schema InputProducts theo 4.2 và trạng thái Active/Inactive, chuẩn hoá Notifications, tách biệt ranh giới khi đăng ký vườn UC-010 và mã lỗi geometry/SRID per UC-033, cập nhật ApproximateArea decimal(18,4) NULL đơn vị m² giữ nguyên). |
| 1.2 | 2026-11-05 | Người phụ trách UC-067 (duong0701) | Người phụ trách duyệt plan `2026-11-05-uc067-shared-input-product-catalog` và quyết định thiết kế ngày 2026-11-05: triển khai UC-067 Manage Shared Input Product Catalog ở tầng Application/API. Bổ sung **Mục 9** (EARS, hợp đồng 6 endpoint `/api/input-products`, quy tắc trùng, xoá khi chưa dùng, tiêu chí nghiệm thu và test, độ lệch so với thiết kế); cập nhật ghi chú đầu Mục 8. Không sửa Domain/Persistence đã duyệt, không migration, không thêm NuGet. |

---

## 1. Bối cảnh & Mục tiêu

Cung cấp nền tảng quản lý danh mục nông nghiệp chuẩn hóa cấp Hợp tác xã (HTX) và quản lý mạng lưới Vườn thành viên độc lập, thiết lập cơ sở dữ liệu và ranh giới không gian cho toàn bộ các phân hệ vận hành, mùa vụ, kho vật tư và tiêu thụ của nền tảng HQSCare (tuân thủ GBR-01, GBR-02, GBR-03, GBR-04, GBR-11, GBR-12, GBR-34, UC-006, UC-008, UC-009, UC-010, UC-011, UC-012, UC-013, UC-067).

*(Lưu ý chuẩn hóa: GBR-10 là quy tắc quên mật khẩu, không phải mã vườn; mã vườn duy nhất toàn HTX được quy định tại UC-010. UC-014 là Tạo chiến dịch gom mua vật tư, thuộc Đợt 8 FE-01 Input Coordination, không thuộc Đợt 1)*.

---

## 2. Actor & Quyền

| Actor | Quyền hạn được phép |
| --- | --- |
| **Đại diện Hợp tác xã (`CooperativeRepresentative`)** | - Toàn quyền Thêm/Sửa/Đóng các danh mục dùng chung cấp HTX: Loại quả (`FruitTypes`), Giống cây (`Varieties`), Đơn vị tính (`Units`), Danh mục Sản phẩm Vật tư chuẩn HTX (`InputProducts` per `UC-067`).<br>- Đăng ký Vườn thành viên mới (`UC-010`).<br>- Cập nhật thông tin hành chính/pháp lý của Vườn thành viên (`UC-011`).<br>- Tạo tài khoản Chủ vườn và liên kết với Vườn thành viên (`UC-006`).<br>- **Giới hạn nghiêm ngặt:** KHÔNG được chỉnh sửa ranh giới không gian (Boundary Polygon) hay dữ liệu vận hành nội bộ của vườn (`UC-011` bước 4 mục 3, `UC-033`, `GBR-03`). |
| **Chủ vườn (`OrchardOwner`)** | - Xem danh mục dùng chung cấp HTX (Read-only).<br>- Toàn quyền sở hữu, cập nhật dữ liệu vận hành, cây trồng và ranh giới không gian đa giác của chính vườn mình sở hữu (`MemberOrchard.OwnerId == currentUser.Id`). |
| **Lao động thời vụ (`TemporaryWorker`)** | Tác nghiệp theo từng công việc thông qua mã QR / Invitation Token; không có tài khoản quản lý hệ thống. |

**Actor KHÔNG thuộc phạm vi:**
- Người dùng chưa đăng nhập (Anonymous) không được xem hay chỉnh sửa bất kỳ dữ liệu nào của phân hệ.
- Đại diện HTX không được can thiệp vào kho nội bộ hay ranh giới thửa đất của Vườn thành viên.

---

## 3. Yêu cầu chức năng (EARS)

### Luôn đúng (Ubiquitous)
- THE hệ thống SHALL quản lý các danh mục nông nghiệp dùng chung cấp HTX bao gồm: `FruitType`, `Variety`, `Unit`, và `InputProduct`.
- THE hệ thống SHALL quản lý danh mục `InputProducts` đại diện cho các sản phẩm vật tư tiêu hao chuẩn hóa cấp HTX (phân bón, thuốc BVTV per UC-067); dụng cụ lao động (Tool) phải được quản lý riêng tại kho vườn (`InventoryItems` per UC-068, GBR-82).
- THE hệ thống SHALL quản lý Vườn thành viên (`MemberOrchards`) theo máy trạng thái `Active` / `Inactive` (GBR-11, Quyết định 5); không áp dụng bộ lọc xoá mềm `IsDeleted`.
- THE hệ thống SHALL lưu trữ ranh giới không gian Vườn thành viên (`BoundaryPolygon`) dưới kiểu dữ liệu hình học đa giác chuẩn GIS (SQL Server `geometry`, SRID 4326 theo ADR-020).
- THE hệ thống SHALL ràng buộc `OwnerId` trên `MemberOrchards` là khoá ngoại (FK) nullable trỏ tới `Users(Id)` kèm Filtered Unique Index `WHERE [OwnerId] IS NOT NULL`, đảm bảo mỗi Chủ vườn chỉ sở hữu tối đa 1 vườn (GBR-12).
- THE hệ thống SHALL quản lý Tệp đính kèm (`Attachments`) và Thông báo (`Notifications`) thông qua các bảng quan hệ tường minh, có khoá ngoại chặt chẽ.
- THE hệ thống SHALL ghi nhận chủ động Lịch sử Biến động Dữ liệu (`ChangeHistories`) trong cùng database transaction của Unit of Work đối với các biến động trạng thái vườn và danh mục (ADR-021).

### 3.1. API danh mục theo tên — FruitType/Variety, Issue #48 (thiết kế APPROVED)

- Đại diện HTX tạo theo tên qua `POST /api/fruit-types/by-name` và `POST /api/varieties/by-name`. Không yêu cầu mã; tạo giống phải gửi `fruitTypeId` hợp lệ. Thành công trả 201, ID và Location. Khi sửa tên, xác định bản ghi bằng ID và kiểm `rowVersion`; không cần mã, giữ ID và liên kết; trên schema Drop không đọc/ghi mã kỹ thuật. Giữ validation tên/mô tả, quyền (§2), concurrency và audit cùng giao dịch. Cả POST gốc và by-name, PUT và DTO đọc đều không nhận/trả mã nghiệp vụ; áp dụng trực tiếp, không tạo /v2. Trường JSON thừa không được bind hoặc chi phối giá trị lưu.
- `GET /api/fruit-types/name-options` và `GET /api/varieties/name-options` phục vụ HTX và chủ vườn: tìm theo tên, phân trang và sắp theo tên rồi ID; khi chọn giống theo `fruitTypeId` chỉ trả giống thuộc đúng loại. Trả ID/tên và thông tin cần cho chọn/sửa (gồm rowVersion cho sửa), không trả mã trên cả danh sách gốc, chi tiết và name-options. Mã khớp nhưng tên không khớp không được tính là kết quả. Luồng spatial/map nhận ID theo SPEC `feat-orchard-spatial`, không dùng tên làm khóa.
- Tên sau chuẩn hóa NFC, chữ thường invariant, trim và gộp khoảng trắng, giữ dấu: không trùng toàn danh mục loại quả hoặc trong cùng loại đối với giống. Không tái dùng tên inactive/đã xóa mềm; khi đổi tên loại trừ chính ID. Hai loại khác nhau có thể có giống cùng tên. Lỗi validation 400, trùng tên 409; không lưu bản ghi hay audit khi thất bại. Trước Drop, cột/index mã chỉ phục vụ tương thích nội bộ. Sau Drop không còn năm cột mã hay allocator; `NormalizedNameKey` V1 và index tương ứng vẫn chống trùng; ở schema đích Issue #48, DB SHALL bảo vệ khóa tên chuẩn hóa khi tạo/đổi tên đồng thời: vườn toàn HTX, khu theo vườn, luống theo khu, loại quả toàn danh mục và giống theo loại quả. Cùng khóa và cùng phạm vi chỉ một giao dịch được commit; bên thua trả 409 đúng đối tượng, không ghi bản ghi hay audit thừa. Giữ phân biệt dấu, ranh giới từ và tên hiển thị. Tên của hàng inactive/soft-deleted còn lưu vẫn được giữ; đổi tên loại trừ chính ID. Không dùng mã khác hay owner khác để vượt quy tắc trong cùng phạm vi. Kiểm trên SQL Server cách ly; không coi precheck ứng dụng là bằng chứng uniqueness tại DB.

- Khi tạo hoặc đổi một trong năm tên trên qua route cũ hoặc mới, nếu chuỗi đã qua model binding nhưng chứa U+FFFE, API SHALL trả 400 ProblemDetails theo trường tên với mã `<Aggregate>.<NameField>.InvalidUnicode`, thay vì 409 hoặc lỗi persistence. Quy tắc nằm ở bước validation tên hiện có; không đổi thứ tự xác thực, phân quyền, kiểm ownership/parent hay rowVersion của route, không tra DB để phân loại ký tự. JSON/escape bị binder từ chối vẫn dùng lỗi binding hiện hành. Không cấm mọi noncharacter hoặc ký tự U+FFFD hợp lệ; không tự thay ký tự trong tên. Không ghi dữ liệu nghiệp vụ hoặc audit khi từ chối.

### Theo sự kiện (Event-driven)
- WHEN Đại diện HTX đăng ký Vườn mới (UC-010), THE hệ thống SHALL nhận tên và ID chủ đích theo UC-010, không cấp hoặc tra `OrchardCode` trên schema Drop (chỉ baseline còn cấp mã SQL); không nhận hoặc trả mã, gán trạng thái khởi tạo `Active`, chỉ tiếp nhận thông tin hành chính cơ sở và khởi tạo ranh giới không gian `Boundary` mang giá trị `NULL`; không tiếp nhận dữ liệu không gian ranh giới tại bước đăng ký này (GBR-03).
- WHEN Đại diện HTX cập nhật thông tin vườn (UC-011), THE hệ thống SHALL chỉ cho phép cập nhật thông tin hành chính (Tên, Địa chỉ, Liên hệ), từ chối mọi yêu cầu thay đổi đa giác ranh giới không gian (`BoundaryPolygon`).
- WHEN Đại diện HTX tạo tài khoản Chủ vườn cho Vườn thành viên (UC-006), THE hệ thống SHALL kiểm tra vườn hiện chưa có chủ (`OwnerId IS NULL`), tạo `User` mới với vai trò `OrchardOwner`, và cập nhật nguyên tử `MemberOrchards.OwnerId = newUser.Id`.
- WHEN Chủ vườn cập nhật toạ độ ranh giới thửa đất (UC-033), THE hệ thống SHALL kiểm tra đa giác hình học NetTopologySuite `Polygon` có SRID = 4326 (WGS 84), toạ độ `(Longitude, Latitude)` và tính hợp lệ hình học (`polygon.IsValid == true`).

### Theo trạng thái (State-driven)
- WHILE Vườn ở trạng thái `Inactive`, THE hệ thống SHALL tạm dừng các giao dịch điều phối vật tư và hợp đồng xuất khẩu liên quan tới vườn đó.
- WHILE Sản phẩm vật tư ở trạng thái `Inactive`, THE hệ thống SHALL ngăn chặn việc đưa vật tư này vào các kế hoạch mùa vụ hoặc chiến dịch thu mua mới.

### Xử lý lỗi & edge case (Unwanted)
- WHERE tên vườn trùng khóa V1 trong HTX, trả 409 `MemberOrchard.NameAlreadyExists`; không đưa mã đã lưu vào lỗi.
- WHERE Vườn thành viên đã có Chủ vườn mà có yêu cầu gán thêm, THE hệ thống SHALL trả về HTTP 409 Conflict với mã lỗi `Orchard.AlreadyHasOwner` (GBR-12).
- WHERE Đại diện HTX gửi yêu cầu thay đổi ranh giới không gian của Vườn, THE hệ thống SHALL trả về HTTP 403 Forbidden với mã lỗi `Orchard.BoundaryModificationForbidden`.
- WHERE Đa giác ranh giới không gian rỗng, không khép kín hoặc tự cắt (invalid geometry), THE hệ thống SHALL trả về lỗi với mã `MemberOrchard.InvalidBoundaryGeometry`.
- WHERE Toạ độ ranh giới không gian sử dụng sai hệ quy chiếu toạ độ (khác SRID 4326), THE hệ thống SHALL trả về lỗi với mã `MemberOrchard.InvalidBoundarySrid`.
- WHERE trùng tên giống trong loại quả, trả 409 `Variety.NameAlreadyExists`; trùng tên loại quả trả `FruitType.NameAlreadyExists`. Lỗi tên đơn vị `Unit.NameAlreadyExists` giữ nguyên.

---

## 4. Yêu cầu phi chức năng

- **Bảo toàn dữ liệu & Concurrency:** Sử dụng `RowVersion` (`rowversion` / `byte[]`) trên `MemberOrchards`, `InputProducts`, `FruitTypes`, `Varieties`, `Units` để phát hiện xung đột ghi đè đồng thời (Optimistic Concurrency).
- **Độ chính xác số học (ADR-019):**
  - Đơn giá, giá bán: `decimal(18,2)`.
  - Hệ số quy đổi đơn vị, nồng độ hoạt chất: `decimal(18,4)`.
  - Diện tích vườn (`ApproximateArea`): `decimal(18,4)`, `NULL` (đơn vị mét vuông $m^2$ theo `conceptual:108` và mô hình vật lý 4.2).
- **Không gian & GIS (ADR-020):**
  - Cột `BoundaryPolygon` kiểu SQL Server `geometry` với SRID 4326.
  - Kiểm tra quan hệ chứa/giao cắt (`STContains`, `STIntersects`) phía cơ sở dữ liệu.

---

## 5. Mô hình Dữ liệu & Bảng Persistence

### 5.1. Bảng `FruitTypes` (Loại quả)
- `Id` (Guid, PK)
- `Name` (nvarchar(100), NOT NULL); trên Enforce/Drop, `IX_FruitTypes_Name` không unique. Unique toàn danh mục áp trên `NormalizedNameKey` V1 (varbinary(1683), NOT NULL). Sau Drop không có `FruitTypes.Code` hoặc `IX_FruitTypes_Code`.
- `Description` (nvarchar(500), NULL)
- `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`, `RowVersion`

### 5.2. Bảng `Varieties` (Giống cây)
- `Id` (Guid, PK)
- `FruitTypeId` (Guid, FK -> FruitTypes(Id), NOT NULL, Index)
- Sau Drop: không có `Varieties.Code` hoặc `UQ_Varieties_FruitType_Code`; giữ `NormalizedNameKey` V1 NOT NULL và unique trên `(FruitTypeId, NormalizedNameKey)`.
- `Name` (nvarchar(100), NOT NULL)
- `Description` (nvarchar(500), NULL)
- `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`, `RowVersion`

### 5.3. Bảng `Units` (Đơn vị tính)
- `Id` (Guid, PK)
- `Name` (nvarchar(50), NOT NULL, Unique)
- `Symbol` (nvarchar(20), NOT NULL)
- `Description` (nvarchar(200), NULL)
- `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`, `RowVersion`

### 5.4. Bảng `InputProducts` (Sản phẩm Vật tư chuẩn HTX)
- `Id` (uniqueidentifier, PK)
- `ProductName` (nvarchar(150), NOT NULL) — Tên thương phẩm vật tư nông nghiệp (thay thế cho `Name`)
- `Category` (nvarchar(50), NOT NULL) — Nhóm phân loại vật tư (ví dụ: Phân bón, Thuốc BVTV, Giá thể...)
- `PurchasePackage` (nvarchar(100), NOT NULL) — Quy cách đóng gói mua vào (ví dụ: Bao 25kg, Chai 500ml, Can 5 lít...)
- `Brand` (nvarchar(100), NULL) — Nhãn hiệu thương mại
- `Manufacturer` (nvarchar(150), NULL) — Nhà sản xuất / Đơn vị cung ứng
- `ActiveIngredient` (nvarchar(250), NULL) — Hoạt chất chính (áp dụng cho thuốc BVTV, phân bón)
- `Status` (varchar(20), NOT NULL, default 'Active') — Trạng thái danh mục (`Active`, `Inactive`), có ràng buộc CHECK `CK_InputProducts_Status`
- `RowVersion` (rowversion, NOT NULL) — Concurrency token kiểm soát xung đột ghi đồng thời
- Ràng buộc toàn vẹn duy nhất: Composite unique index `UQ_InputProducts_Name_Manufacturer (ProductName, Manufacturer)` **không có filter** (`.HasFilter(null)`), cấm lưu 2 sản phẩm trùng `ProductName` khi `Manufacturer` là `null` (kể cả đầu vào chuỗi trắng được chuẩn hoá thành `null`), đồng thời cho phép lưu sản phẩm cùng tên nếu có `Manufacturer` khác nhau rõ ràng.

### 5.5. Bảng `MemberOrchards` (Vườn thành viên)
- `Id` (Guid, PK)
- Sau Drop: không có `MemberOrchards.OrchardCode` hoặc `IX_MemberOrchards_OrchardCode`; giữ `NormalizedNameKey` V1 NOT NULL và unique toàn HTX.
- `Name` (nvarchar(200), NOT NULL)
- `Address` (nvarchar(500), NULL)
- `Province` (nvarchar(100), NULL)
- `District` (nvarchar(100), NULL)
- `Commune` (nvarchar(100), NULL)
- `ApproximateArea` (decimal(18,4), NULL) — Diện tích ước tính (đơn vị mét vuông $m^2$ per `conceptual:108`)
- `BoundaryPolygon` (geometry, NULL) — SRID 4326
- `Status` (varchar(30), NOT NULL, default 'Active') — Machine status: Active, Inactive
- `OwnerId` (Guid, FK -> Users(Id), NULLABLE, Filtered Unique Index `WHERE [OwnerId] IS NOT NULL`)
- `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`, `RowVersion`

### 5.6. Bảng `Attachments` (Tệp đính kèm)
- `Id` (Guid, PK)
- `FileName` (nvarchar(255), NOT NULL)
- `ContentType` (varchar(100), NOT NULL)
- `FileSizeBytes` (bigint, NOT NULL)
- `StoragePath` (nvarchar(500), NOT NULL)
- `TargetEntityType` (varchar(50), NOT NULL)
- `TargetEntityId` (Guid, NOT NULL)
- `CreatedAt`, `CreatedBy` (Index on `(TargetEntityType, TargetEntityId)`)

### 5.7. Bảng `Notifications` (Thông báo)
- `Id` (uniqueidentifier, PK)
- `UserId` (uniqueidentifier, FK Users(Id), NOT NULL, `ON DELETE CASCADE`) — Người nhận thông báo
- `EventType` (varchar(50), NOT NULL) — Loại sự kiện phát sinh thông báo (Domain Event code per `conceptual:153`)
- `Content` (nvarchar(1000), NOT NULL) — Nội dung thông báo hệ thống
- `IsRead` (bit, NOT NULL, default 0) — Cờ trạng thái đã đọc
- `ReferenceRecordType` (varchar(50), NULL) — Kiểu thực thể tham chiếu, nullable (ví dụ: `CareTask`, `InspectionResult`, `InputCampaign`... per `conceptual:153`)
- `ReferenceRecordId` (uniqueidentifier, NULL) — Khóa chính của bản ghi tham chiếu phục vụ điều hướng, nullable (`conceptual:153`)
- `CreatedAt` (datetimeoffset, NOT NULL) — Thời điểm phát sinh thông báo (UTC)
- Chỉ mục hiệu năng: Index `IX_Notifications_UserId_IsRead (UserId, IsRead)` kèm `INCLUDE (CreatedAt)`

### 5.8. Bảng `ChangeHistories` (Lịch sử Biến động Nghiệp vụ per ADR-021)
- `Id` (Guid, PK)
- `EntityName` (varchar(100), NOT NULL)
- `EntityId` (Guid, NOT NULL)
- `Action` (varchar(50), NOT NULL)
- `PreviousValue` (nvarchar(max), NULL)
- `NewValue` (nvarchar(max), NULL)
- `ChangedFields` (nvarchar(500), NULL)
- `Reason` (nvarchar(500), NULL)
- `ChangedBy` (Guid, NULLABLE)
- `ActorType` (varchar(30), NOT NULL) — 'User', 'WorkerToken', 'BackgroundJob'
- `ChangedAt` (datetimeoffset, NOT NULL)
- Index on `(EntityName, EntityId, ChangedAt)`

---

## 6. Sơ đồ trạng thái

### 6.1. Vườn thành viên (`MemberOrchards`)
```text
[Active] ──Khóa/Tạm dừng──► [Inactive]
[Inactive] ──Kích hoạt lại──► [Active]
```
- Không hỗ trợ xóa mềm bằng `IsDeleted`. Chuyển trạng thái sang `Inactive` khi tạm ngừng tham gia HTX.

### 6.2. Sản phẩm vật tư (`InputProducts`)
```text
[Active] ──Ngừng lưu hành/Tạm dừng──► [Inactive]
[Inactive] ──Áp dụng lại──► [Active]
```
- Trạng thái vật tư tuân thủ 2 giá trị chuẩn hoá: `Active` và `Inactive` kèm CHECK constraint `CK_InputProducts_Status`.

---

## 7. Tiêu chí nghiệm thu

- [ ] `FruitType`: Đại diện HTX tạo không gửi mã, sửa tên theo ID/rowVersion; giữ ID, audit, ràng buộc tên toàn danh mục và cấu hình nvarchar. Token cũ không ghi đè. Trên schema Drop, tạo/đổi tên không chiếu hoặc ghi `FruitTypes.Code`. POST gốc và by-name đều không nhận hay trả `code`.
- [ ] `Variety`: tạo không gửi mã, bắt buộc loại quả hợp lệ; sửa tên giữ ID/FK và tham chiếu hiện hữu. Tên chuẩn hóa trùng trong cùng loại (kể cả tên inactive) bị từ chối; khác loại được dùng cùng tên. Trên schema Drop, không có `Varieties.Code`; ghi đồng thời vẫn do index V1 phân xử.
- [ ] `Lookup và liên kết`: tìm theo tên, phân trang theo tên/ID, không khớp chỉ vì trùng mã; chọn bằng GUID và lọc giống đúng loại. HTX ghi, chủ vườn chỉ đọc, không token bị từ chối. Kiểm cả route gốc và name-options theo cùng hợp đồng không mã; không suy từ unit test thành đã kiểm HTTP/DB.
- [ ] `Unit Invariants`: Tên đơn vị duy nhất, ký hiệu bắt buộc.
- [ ] `InputProduct Schema & Unfiltered Unique`: Quản lý vật tư với ProductName, Category, PurchasePackage, Brand, Manufacturer, ActiveIngredient, Status (Active/Inactive), RowVersion; ràng buộc `UQ_InputProducts_Name_Manufacturer` unfiltered enforce cấm trùng tên khi Manufacturer null.
- [ ] `Issue #48 — DB unique name`: kiểm khóa tên §3.1 đúng phạm vi cho cả năm bảng khi tạo/đổi tên đồng thời trên SQL Server; giữ tên inactive/soft-deleted còn lưu, khác cha hợp lệ, không để audit mồ côi. Vườn trùng tên khác chủ/khác mã vẫn trả 409 `MemberOrchard.NameAlreadyExists` ở schema đích. Giữ FK/index owner; ở đích Drop các index mã cũ không còn.
- [ ] `Issue #48 — tên không mã hóa được`: kiểm HTTP create/rename với U+FFFE dạng literal/escape trên các đường ghi có liên quan; khi tới validation tên, trả 400 đúng trường, không ghi thay đổi/audit. Giữ lỗi binding cho JSON bị từ chối, precedence của route và đối chứng U+FFFD hợp lệ. Không dùng kết quả codec làm bằng chứng HTTP.
- [ ] `UC-010`: tạo bằng tên và ID chủ đích, đọc/lọc/chọn vườn bằng tên/GUID, không trả mã ở danh sách hoặc chi tiết; trên schema Drop tạo/đọc/đổi tên không cần mã SQL, giữ audit cùng transaction.
- [ ] `MemberOrchard Owner Single Association`: OwnerId là FK tới Users với Filtered Unique Index; vườn đã có chủ từ chối gán thêm (409).
- [ ] `MemberOrchard Geometry Persistence & Area`: ApproximateArea lưu kiểu decimal(18,4) NULL đơn vị mét vuông $m^2$; BoundaryPolygon lưu và truy vấn chính xác dưới dạng `geometry` SRID 4326; từ chối khi cập nhật ranh giới sai SRID (`MemberOrchard.InvalidBoundarySrid`) hoặc hình học không hợp lệ (`MemberOrchard.InvalidBoundaryGeometry`); đăng ký vườn không nhận toạ độ ranh giới.
- [ ] `MemberOrchard Machine Status`: Trạng thái Active/Inactive hoạt động chính xác; không chứa cột `IsDeleted`.
- [ ] `ChangeHistory Explicit Recording`: Ghi nhận thay đổi chủ động trong cùng transaction với ActorType và Reason.
- [ ] `Migration Verification`: Migration đợt 1 chạy trơn tru trên database test sạch và khi nâng từ schema baseline mà không làm ảnh hưởng bảng Users/RefreshTokens.

---

## 8. Ngoài phạm vi (Out of Scope)

> **Cập nhật 2026-11-05 (v1.2):** API của **UC-067 Manage Shared Input Product Catalog** đã triển khai — xem **Mục 9**; gạch đầu dòng
> "KHÔNG xây dựng API endpoint hay Controller" dưới đây không còn áp dụng cho `InputProducts`. Các danh mục và vườn khác giữ nguyên ranh giới.

- KHÔNG triển khai use case `UC-014` (Tạo chiến dịch gom mua vật tư) trong phân hệ này (thuộc Đợt 8 FE-01).
- KHÔNG quản lý Dụng cụ làm vườn (Tool) trong `InputProducts` (dụng cụ thuộc quản lý kho vườn `InventoryItems` theo UC-068).
- Giới hạn Domain/Persistence của đợt nền không cấp API chung cho mọi danh mục. Ngoại lệ đã duyệt: InputProducts (§9), và riêng Issue #48: quản lý FruitType/Variety theo tên, chọn theo ID (§3.1 và §7). Ngoại lệ schema Issue #48 gồm khóa tên §3.1 và thiết kế gói Drop tường minh theo plan §3.4, ngoài startup. Duyệt SPEC/NUnit không cho phép tạo hoặc chạy gói DDL. Không cấp quyền triển khai migration/backfill lên DB đang dùng, xóa/đổi tên dữ liệu xung đột, đổi quyền ghi của owner hoặc mở VarietyLifecycle.
- B6 sửa trực tiếp wire của năm loại: áp dụng cả DTO lồng và lỗi trả client, không đổi dữ liệu, mã đơn vị, số vị trí, audit hoặc phiên bản API.
- KHÔNG sửa đổi thực thể `User` hay `RefreshToken` ở lượt này.

---

## 9. Bổ sung tầng Application/API — UC-067 Manage Shared Input Product Catalog (v1.2, 2026-11-05)

> Trạng thái mục này: **đã triển khai và kiểm chứng** trên branch `feat/uc067-shared-input-product-catalog` (plan
> `.sdd/plans/2026-11-05-uc067-shared-input-product-catalog.md`). Chờ reviewer của nhóm xác nhận khi review PR.

### 9.1 Actor & quyền

- **Đại diện HTX (`CooperativeRepresentative`)**: xem, tạo, sửa, ngưng dùng / áp dụng lại, xoá (theo Mục 2).
- **Chủ vườn (`OrchardOwner`)**: chỉ xem (để gắn mặt hàng kho vườn với sản phẩm dùng chung — UC-068). Gọi endpoint ghi → 403 `Auth.Forbidden`.
- Không có token → 401. Danh mục dùng chung không thuộc sở hữu riêng nên dùng 403 cho role sai (không phải 404).

### 9.2 Yêu cầu chức năng (EARS)

- WHEN Đại diện HTX tạo sản phẩm, THE hệ thống SHALL yêu cầu `productName` (≤ 150), `category` (≤ 50), `purchasePackage` (≤ 100); `brand`
  (≤ 100), `manufacturer` (≤ 150), `activeIngredient` (≤ 250) tuỳ chọn; trim mọi chữ, trường tuỳ chọn để trống thành `null`; trạng thái `Active`.
- WHERE đã có sản phẩm (kể cả `Inactive`) cùng `productName` và cùng `manufacturer` sau chuẩn hoá — hai sản phẩm cùng không có nhà sản
  xuất cũng là trùng (khớp unique index unfiltered `UQ_InputProducts_Name_Manufacturer`) — THE hệ thống SHALL từ chối với 409
  `InputProduct.NameAlreadyExists`, kể cả khi tranh chấp ghi đồng thời (adapter UoW nhận diện index).
- WHEN sửa hoặc đổi trạng thái, THE hệ thống SHALL yêu cầu `rowVersion` đã đọc; `rowVersion` cũ → 409 `Common.ConcurrencyConflict`.
- WHEN ngưng dùng (`isActive = false`), THE hệ thống SHALL giữ nguyên mọi `CampaignItems`/`InventoryItems` đang tham chiếu (GBR-13);
  ngưng dùng lại hoặc áp dụng lại khi đã `Active` → 409 `InputProduct.AlreadyInactive` / `AlreadyActive`.
- WHERE sản phẩm đang được `CampaignItems` hoặc `InventoryItems` tham chiếu, THE hệ thống SHALL từ chối xoá với 409 `InputProduct.InUse`
  (UC-067 alt 4.3 — FE gợi ý ngưng dùng), kể cả khi tham chiếu được thêm giữa lúc kiểm và lúc lưu (FK 547 của đúng hai FK đó → `InUse`).
- THE hệ thống SHALL ghi `ChangeHistory` (`Create`/`Update`/`StatusChange`/`Delete`, actor từ JWT) trong cùng transaction (ADR-021);
  ghi lịch sử lỗi → toàn bộ thao tác rollback.
- Danh sách: phân trang (`pageSize` 1–100), lọc `searchTerm` (tên, hãng, nhà sản xuất, hoạt chất), `category` (khớp chính xác), `status`;
  sắp xếp tên → nhà sản xuất → id.

### 9.3 Hợp đồng API

| Method + route | operationId | Thành công |
| --- | --- | --- |
| `GET /api/input-products` | `InputProducts_GetPaged` | 200 `PaginatedList<InputProductDto>` |
| `GET /api/input-products/{id}` | `InputProducts_GetById` | 200 `InputProductDto` |
| `POST /api/input-products` | `InputProducts_Create` | 201 `{ id }` + `Location` |
| `PUT /api/input-products/{id}` | `InputProducts_Update` | 200 |
| `PUT /api/input-products/{id}/status` | `InputProducts_UpdateStatus` | 200 |
| `DELETE /api/input-products/{id}?rowVersion=` | `InputProducts_Delete` | 200 |

Mã lỗi đầy đủ: `API-CHANGELOG.md` entry 2026-11-05 UC-067 và `x-error-catalog` trong `openapi.json`. Mã mới: `InputProduct.NameAlreadyExists`,
`InputProduct.InUse` (Domain) và 14 mã validation `InputProduct.*` (Application).

### 9.4 Tiêu chí nghiệm thu và test

| # | Tiêu chí | Test |
| --- | --- | --- |
| TC-67-01 | Tạo hợp lệ: 201, chuẩn hoá, lịch sử | `Create_WhenValid_Returns201WithLocationAndPersistsNormalizedValuesAndHistory`; `Create_WhenValid_NormalizesValuesAndRecordsActorHistory` |
| TC-67-02 | Trùng tên + nhà sản xuất (kể cả Inactive, kể cả cùng null) → 409; khác nhà sản xuất được | `Create_WhenNameAndManufacturerExistEvenIfInactive_Returns409`, `Create_WhenSameNameHasDifferentManufacturer_Returns201`, `SaveChanges_WhenConcurrentCreateHasSameNameAndManufacturer_ReturnsNameAlreadyExists` |
| TC-67-03 | Sửa, `rowVersion` cũ → 409 | `Update_WhenValid_ChangesFieldsAndRejectsStaleVersion`, `Update_WhenNameAndManufacturerBelongToAnother_Returns409AndKeepsData` |
| TC-67-04 | Ngưng dùng / áp dụng lại, giữ tham chiếu | `Status_WhenRetiredAndReactivated_TransitionsAndRejectsRepeat`, `Status_WhenRetired_KeepsExistingInventoryReference` |
| TC-67-05 | Xoá chỉ khi chưa dùng; tranh chấp → `InUse` | `Delete_WhenNotUsed_Returns200RemovesProductAndRecordsHistory`, `Delete_WhenUsedByInventoryItem_…`, `Delete_WhenUsedByCampaignItem_…`, `SaveChanges_WhenReferenceIsAddedBeforeDeleteIsSaved_ReturnsInUse` |
| TC-67-06 | Quyền: Chủ vườn chỉ đọc, anonymous 401 | `OrchardOwner_CanReadButCannotWrite`, `Anonymous_CannotReadOrWrite` |
| TC-67-07 | Danh sách lọc + phân trang | `List_FiltersBySearchCategoryAndStatusWithPagination` |
| TC-67-08 | Input sai → 400 mã 3 đoạn; không tồn tại → 404 | `InvalidInput_ReturnsStableFieldCodes`, `MissingProduct_Returns404ForDetailUpdateStatusAndDelete`, `InputProductValidatorTests` |
| TC-67-09 | Lịch sử lỗi → rollback | `Writes_WhenHistoryFails_RollBackEntity` (create/update/status/delete) |

### 9.5 Độ lệch so với thiết kế (Report-3/Report-4) — chốt 2026-11-05 ("làm theo code")

1. **Khoá trùng** là (`ProductName`, `Manufacturer`) theo unique index đã duyệt ở Mục 5.4, không phải (name, brand, package) như
   `IInputProductRepository.ExistsDuplicateAsync` trong class diagram Report-4.
2. **Ngưng dùng có chiều ngược lại** (áp dụng lại) qua `PUT …/status { isActive }` theo Mục 6.2 và entity; Report-4 chỉ có Retire.
3. **Xoá** dùng `rowVersion` trong query (như `Orchards_DeleteZone`) vì DELETE không có body.
4. **Tên method** theo code (`InputProduct.Update`/`Retire`/`Activate`), không theo sequence diagram (chỉ tham khảo, chưa bản cuối).
