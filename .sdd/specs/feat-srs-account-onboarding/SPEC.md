# SPEC — Tài khoản quản lý và đăng ký vườn theo SRS

> Version: 1.0.3 | Ngày: 2026-10-27
> Status: **APPROVED — người dùng duyệt delta SMTP/link v1.0.3 qua chat ngày 2026-10-27; v1.0.2 đã duyệt ngày 2026-10-26**
> Nguồn nghiệp vụ: `Report-3_Software Requirement Specification.docx.md`, UC-005–UC-010, UC-059, GBR-01–05, GBR-08–13. Base code hiện tại chỉ là prototype kỹ thuật; logic SRS là chuẩn.
> Phạm vi được người dùng chọn: **UC-005–UC-009 đầy đủ cùng UC-010 tối thiểu**; SRS là chuẩn khi khác spec auth v0.9 hoặc scaffold mới.


## Delta được duyệt — email đã xác minh, UC-007/008/009 (2026-11-25)

[DELTA-UC007-009-VERIFIED-EMAIL-SMTP.md](DELTA-UC007-009-VERIFIED-EMAIL-SMTP.md) v1.0.0 được người dùng duyệt ngày 2026-11-25 ("Duyệt đề xuất", "Cho phép ghi SPEC"). Delta quay UC-007 (HTX đổi email phải qua xác minh), UC-008 (lý do bắt buộc cả hai chiều) và UC-009 (reset-access gửi link SMTP, bỏ mật khẩu tạm) về §3.3–§3.5 bên dưới, và thêm trạng thái email đã xác minh. Delta ưu tiên hơn hợp đồng đang ghi ở `API-CHANGELOG.md` cho các điểm đó. Phê duyệt thiết kế, không phải nghiệm thu implementation.

## Delta flow được người dùng duyệt — 2026-11-24

Người dùng yêu cầu “bắt đầu sửa theo flow mới” và cho phép “sửa SPEC và ghi bằng chứng” trong chat ngày 2026-11-24. Delta này thay thế các mô tả mâu thuẫn về thứ tự UC-006/UC-010 bên dưới; các yêu cầu khác giữ nguyên. Đây là phê duyệt thiết kế, không phải nghiệm thu implementation.

- HTX tạo tài khoản `OrchardOwner` trước, không gửi ID vườn. Tài khoản Active, chưa có vườn, giữ yêu cầu đổi mật khẩu ban đầu. Response tạo tài khoản có `orchardId: null`.
- HTX lấy danh sách chủ bằng `GET /api/orchard-owners?availableOnly=true`; bộ lọc tại SQL chỉ lấy tài khoản Active, chưa xóa và chưa gắn bất kỳ vườn nào (kể cả vườn Inactive). Khóa đăng nhập tạm Redis không thay đổi quan hệ sở hữu.
- Khi tạo vườn, request bắt buộc `targetOwnerId` của tài khoản có sẵn. ID này là người nhận liên kết, không phải actor. Actor/audit vẫn chỉ lấy từ JWT. Tạo vườn Active và liên kết chủ trong cùng lần commit với audit.
- Target không tồn tại/đã xóa/không phải OrchardOwner → 404 `User.NotFound`; target Inactive → 409 `MemberOrchard.OwnerInactive`; target đã có vườn → 409 `MemberOrchard.OwnerAlreadyAssigned`. Thiếu/rỗng target → 400 `MemberOrchard.TargetOwnerId.Required`. Unique index SQL hiện hữu bảo vệ một chủ–một vườn khi tạo đồng thời; xung đột tại commit dùng 409 `Common.UniqueConstraintViolation` theo UoW hiện có.
- Giữ liên kết của dữ liệu cũ; không tự gán lại, không thêm API đổi chủ hoặc migration. `GET /api/member-orchards/available` giữ tương thích nhưng không dùng trong flow tạo tài khoản mới.
- Kiểm chứng: tạo tài khoản khi chưa có vườn; tạo vườn chọn tài khoản đó; filter và pagination; lỗi target thiếu/sai role/xóa/Inactive/đã gắn; caller anonymous/sai role; audit đúng actor; hai request tranh cùng target chỉ một thành công và không audit/vườn mồ côi; uniqueness tài khoản; login/đổi mật khẩu không suy giảm.

## Delta được duyệt — UC-005 cơ bản (2026-11-02)

[DELTA-UC005-BASIC-PROFILE.md](DELTA-UC005-BASIC-PROFILE.md) v1.0.0 đã được người dùng duyệt qua chat ngày 2026-11-02. Delta ưu tiên hơn các đoạn mâu thuẫn tại §1, §3.3, §4–7 **chỉ cho đợt nghiệm thu UC-005 cơ bản và thời điểm bỏ gate trong `/api/account/change-password`**:

- Hồ sơ chỉ sửa tên/phone; địa chỉ lấy từ vườn và chỉ đọc; đổi email có xác minh hoãn task riêng.
- Giữ schema/migration/base entity hiện có trong đợt này; cờ bắt đổi mật khẩu ở Redis.
- Phone pre-check tại Application, chấp nhận giới hạn race liên-user; không tuyên bố unique SQL cho phạm vi này.
- Giữ yêu cầu kiểm chứng concurrency, atomic audit, lỗi trước/sau commit, full regression và coverage theo delta.

Nội dung v1.0.3 bên dưới được giữ nguyên làm lịch sử và yêu cầu cho các phạm vi còn lại. **Không thay đổi hoặc nghiệm thu UC-006–010, không hủy yêu cầu email verification/migration của UC khác.** Phê duyệt delta không phải nghiệm thu code hay cho phép commit/push/PR.

## 1. Mục tiêu và ranh giới

Đại diện hợp tác xã có thể đăng ký vườn, tạo tài khoản chủ vườn gắn với vườn đó, cập nhật và quản lý trạng thái tài khoản. Chủ vườn và đại diện quản lý được hồ sơ cá nhân. Các thao tác này dùng lại Clean Architecture/CQRS, SQL Server, Redis, JWT và quy ước API của repo. Tài khoản chủ vườn vừa tạo phải đổi mật khẩu tạm trước khi dùng chức năng nghiệp vụ.

Đợt này bao gồm đổi email có xác minh của UC-005/007 và đặt lại truy cập UC-009. Nhóm cung cấp SMTP, gửi link một lần trực tiếp đến chủ vườn; không tạo đường tắt tiết lộ mã, link hoặc mật khẩu cho đại diện. Chỉ gọi các UC hoàn tất sau khi kênh SMTP hoạt động và các tiêu chí nghiệm thu tương ứng qua kiểm chứng.

Đây là thay đổi hợp đồng API có chủ ý. Spec này là chuẩn cho UC-005–010 khi logic tài khoản trong `.sdd/specs/feat-auth-account/SPEC.md` v0.9 hoặc code scaffold còn khác SRS. Cơ chế kỹ thuật bảo mật phiên, hash, JWT, Redis, rate limit, lỗi và cấu hình chỉ được giữ nếu không trái SRS. Quan hệ giữa hai spec được ghi ở đầu spec Auth v0.9.

## 2. Quyết định thiết kế

### 2.1 Cách tiếp cận đã chọn

Tận dụng cấu trúc Clean Architecture, `MemberOrchards`, `ChangeHistories` và phần bảo mật phù hợp SRS của scaffold; bổ sung các trường và hành vi còn thiếu. Không dựng hệ auth hoặc bảng vườn song song. Migration mới phục vụ schema SRS trên database mới, theo §6; không thiết kế lớp tương thích nghiệp vụ cho dữ liệu thử nghiệm.

### 2.2 Actor và quyền

| Actor | Được làm trong đợt này |
| --- | --- |
| `CooperativeRepresentative` | Đăng ký/xem vườn và vườn Active chưa gắn chủ; tạo, xem, cập nhật, đổi trạng thái, mở khóa và gửi link đặt lại cho `OrchardOwner`; xem/sửa hồ sơ của chính mình. |
| `OrchardOwner` | Xem/sửa hồ sơ của chính mình, xác minh contact email và đổi mật khẩu tạm/qua link; không tạo vườn hoặc quản lý tài khoản người khác. |
| `Worker` | Là actor thứ ba của SRS, nhưng không tham gia UC-005–010. Theo UC-059 và GBR-05, Worker vào tác vụ qua lời mời/QR và phiên tạm chỉ giới hạn trong tác vụ; không có tài khoản quản lý dài hạn trong bảng `Users`. |

Actor thao tác và nhật ký lấy từ JWT qua `ICurrentUser`; route ID chỉ là đối tượng đích. Chỉ `CooperativeRepresentative` được gọi thao tác quản trị. Không cho đại diện dùng quyền chủ vườn để xem/sửa dữ liệu vận hành nội bộ. Username, role và orchard liên kết là thuộc tính cố định sau khi tạo.

SRS §4.1 và GBR-02 nêu ba actor người dùng trên. Bảng quyền §4.4 còn dùng nhãn `Owner`/`Manager` và có dòng không khớp UC-006. Trong phạm vi này, quyền cụ thể lấy theo mô tả UC-005–010 và GBR-03–05; không suy ra `Owner` là đại diện hoặc tạo thêm role `Manager` từ bảng quyền cũ.

## 3. Luồng nghiệp vụ

### 3.1 UC-010 tối thiểu: đăng ký vườn

- Đại diện nhập `OrchardName`, `DeclaredAreaHa`, `PhysicalAddress`, ít nhất một `PrimaryFruitVariety` theo tên, `AffiliationDate` và `Description` tùy chọn. Diện tích phải lớn hơn 0; tên duy nhất theo khóa V1 toàn HTX; trên schema Drop, bỏ `OrchardCode`; UC-010 không cấp/đọc mã nội bộ, API không đổi.
- Vườn mới ở trạng thái `Active`, chưa có chủ, chưa có zone/plant/crop season. Cung cấp danh sách vườn Active chưa có chủ để chọn khi tạo tài khoản, cùng danh sách/chi tiết cơ bản để xác nhận bản ghi được tạo.
- Dù scaffold đã có model danh mục `Varieties`, UC-013 chưa có luồng nghiệp vụ hoàn chỉnh; tên giống chính khai báo khi đăng ký vườn được lưu thành các bản ghi con duy nhất trong từng vườn, không bắt người dùng phải chọn một mã catalog. Mapping sang danh mục về sau cần bước riêng và không âm thầm thay đổi dữ liệu lịch sử.
- Không triển khai UC-011/012 hay thao tác đổi chủ vườn trong đợt này.

### 3.2 UC-006: tạo tài khoản chủ vườn

- Đại diện gửi `Username`, `FullName`, `Email`, `PhoneNumber`, mật khẩu tạm và `MemberOrchardId` của vườn Active chưa gắn chủ; cả sáu trường đều bắt buộc trong UC-006. Email và số điện thoại có quy tắc duy nhất trên các tài khoản chưa xóa; username duy nhất. Email chuẩn hóa trim/lowercase; username chuẩn hóa trim và so khớp không phân biệt hoa/thường; số điện thoại bỏ khoảng trắng biên. Số điện thoại của chủ vườn không được rỗng sau khi tạo hoặc cập nhật; đại diện có thể chưa có số điện thoại.
- Username không chứa `@`. Đây là ràng buộc đầu vào để một chuỗi đăng nhập không thể đồng thời là username của tài khoản A và email của tài khoản B; email được kiểm đúng định dạng trước khi lưu. Test phải xác nhận không có lookup mơ hồ.
- Mật khẩu tạm do đại diện nhập theo đúng UC-006; kiểm chính sách mật khẩu hiện có, chỉ lưu hash, không trả mật khẩu trong response hoặc log. Tài khoản mới `Active`, role `OrchardOwner`, gắn cố định với đúng một vườn, `MustChangePassword = true`.
- Contact email do đại diện nhập bắt đầu ở trạng thái **chưa xác minh**; gửi challenge SMTP để chính chủ xác minh trước khi dùng làm địa chỉ khôi phục. Migration không tự đánh dấu email của tài khoản cũ là đã xác minh. Thư xác minh gửi lỗi không được báo xác minh thành công.
- Ràng buộc một vườn–một chủ được bảo vệ cả ở nghiệp vụ và unique index trong SQL Server, kể cả hai request tạo đồng thời. Tài khoản vô hiệu hóa vẫn giữ liên kết; không tái gán vườn.
- Đăng nhập nhận trường JSON `identifier` là `Username` **hoặc** `Email` theo SRS; response có `mustChangePassword`. Sau lần sai liên tiếp thứ năm, tài khoản bị khóa 30 phút; hai cách nhập cùng một tài khoản chia sẻ một bộ đếm/khóa. Đăng nhập thành công làm đứt chuỗi sai; khóa tự hết hạn sau 30 phút. Tài khoản vừa tạo chỉ được xem hồ sơ của mình, đổi mật khẩu, làm mới token và đăng xuất; các chức năng nghiệp vụ khác bị chặn đến khi đổi mật khẩu. Mật khẩu mới phải khác mật khẩu hiện tại, kể cả khi đổi mật khẩu tạm; yêu cầu không hợp lệ không được xóa cờ `MustChangePassword`. Đổi mật khẩu đúng xóa cờ, thu hồi các phiên cũ theo cơ chế repo; đăng nhập lại để lấy token thường.

### 3.3 UC-005 và UC-007: thông tin cá nhân/liên hệ

- `GET /api/account/me` trả username, role, email, full name, phone, contact address, `mustChangePassword` và thông tin vườn liên kết nếu là chủ vườn. Username, role và orchard là chỉ đọc.
- `PUT /api/account/me` cho sửa full name, phone, contact address của chính mình. Số điện thoại của chủ vườn là bắt buộc và phải duy nhất cả khi sửa hồ sơ; số điện thoại của đại diện có thể để trống nhưng nếu có vẫn phải duy nhất. Đổi email là luồng riêng: cung cấp mật khẩu hiện tại, gửi challenge một lần/TTL ngắn đến địa chỉ mới và chỉ cập nhật email khi chính chủ xác minh. Request hồ sơ cố gửi `Email`, `Username`, `Role` hoặc `MemberOrchardId` không được âm thầm áp dụng.
- Đại diện có thể xem danh sách/chi tiết chủ vườn và sửa full name, phone của một chủ vườn; phone vẫn bắt buộc và phải duy nhất. Đổi contact email của chủ là luồng riêng: đại diện khởi tạo cho đúng target `Active`, chủ xác minh tại email mới trước khi cập nhật. Username và orchard bất biến. Tài khoản `Inactive` phải được kích hoạt qua UC-008 trước khi phát hoặc dùng challenge.
- Challenge chỉ giữ hash trong Redis với TTL, rate limit và consume nguyên tử. Email chưa xác minh không trở thành recovery contact; email cũ vẫn có hiệu lực đến khi email mới xác minh thành công. Khi thay đổi thành công, kiểm unique bằng SQL index, dùng `rowVersion` để chống ghi đè, audit before/after, vô hiệu challenge cũ và thông báo tới contact cũ nếu kênh còn dùng được. Contact email thuộc dữ liệu nhạy cảm của SQL audit; không đưa vào JWT hoặc application log.
- Các DTO đọc trả `rowVersion` và mọi request cập nhật hồ sơ/trạng thái gửi lại `rowVersion` đã đọc; Infrastructure dùng giá trị gốc để phát hiện thay đổi kể từ lúc client đọc. Dữ liệu hồ sơ và lịch sử vườn không bị ghi đè ngoài các trường được phép.

### 3.4 UC-008: kích hoạt/vô hiệu hóa

- Đại diện chuyển `Active ↔ Inactive` cho chủ vườn, bắt buộc lý do không rỗng. Trạng thái lặp lại không tạo sự kiện mới và trả lỗi nghiệp vụ. Không áp dụng lên chính đại diện hoặc tài khoản không phải chủ vườn.
- Vô hiệu hóa thu hồi phiên theo cơ chế Redis hiện có **trước khi** ghi SQL để token không còn dùng được ngay; nếu ghi SQL lỗi, phiên có thể vẫn bị thu hồi vì an toàn. Tài khoản Inactive không đăng nhập hoặc refresh được. Kích hoạt lại không tự mở khóa Redis hay thay mật khẩu.
- Ghi bản ghi hoạt động bền vững gồm actor, target, hành động, thời điểm UTC và lý do. Không xóa tài khoản hoặc vườn khi đổi trạng thái.

### 3.5 UC-009: mở khóa và đặt lại truy cập

- Đại diện có thể mở khóa Redis cho tài khoản chủ vườn đang `Active` bị khóa tạm, với lý do bắt buộc. Mở khóa xóa bộ đếm sai và thời hạn khóa theo khóa chuẩn của tài khoản, ghi nhật ký, không đổi password hash hoặc cờ `MustChangePassword`.
- Tài khoản Inactive phải được kích hoạt qua UC-008 trước. Tài khoản chưa khóa trả lỗi nghiệp vụ, không tạo sự kiện giả. Chủ vườn phải biết mật khẩu hiện tại để đăng nhập sau khi mở khóa.
- Đại diện có thể khởi tạo `reset-access` cho chủ `Active` với lý do bắt buộc. Chỉ gửi link một lần qua SMTP tới contact email **đã xác minh** của chủ; response cho đại diện không có link, token, mã, mật khẩu hoặc contact nhạy cảm. Không đặt lại tài khoản đại diện bằng route chủ vườn. Nếu SMTP lỗi, hủy challenge và không báo thành công.
- Link mang token ngẫu nhiên đủ entropy; Redis chỉ lưu hash với TTL và rate limit, consume nguyên tử. Token không vào SQL audit, Serilog, JWT hay response cho đại diện. Chỉ sau khi gửi thành công mới xóa bộ đếm/lockout, giữ trạng thái `Active`, bật `MustChangePassword`, thu hồi phiên cũ và ghi audit. Nếu chủ còn biết mật khẩu cũ, họ chỉ vào được endpoint giới hạn để đổi mật khẩu; nghiệp vụ bình thường bị chặn.
- Chủ dùng link để đặt mật khẩu mới khác cũ. Sau khi thành công, lưu hash mới, xóa lockout còn tồn tại, thu hồi phiên, xóa `MustChangePassword` và ghi audit không chứa credential. Việc đặt mật khẩu qua link chính là bước SRS bắt buộc thay mật khẩu sau khôi phục, không ép đổi lần thứ hai. Link sai/hết hạn/đã dùng trả lỗi an toàn; tài khoản `Inactive` phải qua UC-008 trước.
- Danh sách/chi tiết tài khoản chủ vườn hiển thị trạng thái hiệu lực `Active`, `Inactive` hoặc `Locked` bằng cách kết hợp trạng thái SQL và khóa tạm Redis; không ghi `Locked` thành trạng thái SQL. Khi khóa hết TTL, trạng thái hiệu lực trở lại `Active` nếu tài khoản vẫn Active. Mở khóa và reset-access là hai thao tác riêng, cùng thuộc UC-009.

## 4. Kiến trúc, dữ liệu và API

- `Domain`: mở rộng `MemberOrchard`, `User`, `ChangeHistory` đã có; bổ sung bản ghi tên giống chính và invariant SRS. Repository đường ghi trả entity. `Application`: command/query, validator, DTO và interface truy vấn đọc; actor từ `ICurrentUser`. `Infrastructure`: EF Core, migration SQL Server, query, Redis login attempts/revocation và nhật ký. `Api`: controller chỉ chuyển request thành command/query và map `Result`.
- `Users`: giữ `Username varchar(50)` của scaffold và thêm `ContactAddress nvarchar(500)` nullable, `MustChangePassword bit`, trạng thái xác minh email; giữ `Email nvarchar(256)`, `PasswordHash`, `Role`, `IsActive`, `RowVersion`. Bảng `Users` chỉ lưu hai loại tài khoản quản lý `CooperativeRepresentative` và `OrchardOwner`; actor `Worker` sẽ dùng phiên tạm gắn với Care Task khi triển khai UC-056/059–062. Không thêm `Users.MemberOrchardId`: `MemberOrchards.OwnerId` là nguồn liên kết duy nhất, có FK và unique index; truy vấn ngược lấy vườn của chủ. Chủ vườn chưa gắn vườn là dữ liệu không hợp lệ cho luồng SRS.
- `MemberOrchards`: sau Drop không còn `OrchardCode` hoặc index mã; giữ `NormalizedNameKey` V1 unique toàn HTX, `OrchardName nvarchar(150)`, `Address nvarchar(250)`, `ApproximateArea decimal(18,4)` nullable đơn vị m², `Status Active/Inactive`, `OwnerId` và `RowVersion`; thêm `AffiliationDate date` và `Description nvarchar(1000)` nullable. API UC-010 dùng tên trường SRS `PhysicalAddress` ánh xạ vào `Address`, nhận/trả `DeclaredAreaHa` và chuyển đổi chính xác `ha × 10.000 = m²` ở biên ứng dụng. Diện tích dương là bắt buộc cho bản ghi được đăng ký qua UC-010 dù cột nền cho phép null để giữ tương thích scaffold. `MemberOrchardPrimaryVarieties`: orchard ID + tên giống `nvarchar(100)` đã chuẩn hóa, duy nhất trong một vườn. Độ dài đầu vào được chặn theo cột hiện có; không tạo cột diện tích hoặc FK owner thứ hai.
- `ChangeHistories` hiện có là lưu trữ vật lý của Activity Log SRS, chỉ thêm bản ghi. Mở rộng event/action và correlation ID bằng migration mới; giữ actor ID, target type/ID, UTC timestamp, reason và previous/new values cho trường nghiệp vụ đã thay đổi. Thay đổi trạng thái lưu rõ `Active`/`Inactive` trước và sau; thay đổi hồ sơ lưu tên, số điện thoại, địa chỉ trước và sau để đáp ứng §3.2–3.3 SRS. Các giá trị liên hệ này là dữ liệu nhạy cảm chỉ nằm trong SQL audit, không đưa vào JWT, response, Serilog hoặc thông báo lỗi; không lưu mật khẩu, hash, token hay mã khôi phục ở previous/new values. Login, logout và đổi mật khẩu đều tạo event nhật ký, nhưng credential event không lưu giá trị mật khẩu. Thay đổi SQL và event thành công được lưu cùng transaction. Với thao tác Redis, ghi intent bền vững trước, rồi **thêm** outcome event liên kết correlation ID sau; không cập nhật/xóa event cũ. Nếu ghi outcome lỗi, intent còn để đối soát. Log bảo mật Serilog vẫn dùng cho sự kiện bảo mật.
- Endpoint hiện có `/api/account/me`, `/api/account/change-password`, `/api/auth/login`, `/api/auth/logout`, `/api/auth/refresh-token` được điều chỉnh tối thiểu theo schema/quyền mới. Thêm `/api/member-orchards` (POST/GET), `/api/member-orchards/available` (GET), `/api/member-orchards/{id}` (GET); thêm `/api/orchard-owners` (POST/GET), `/api/orchard-owners/{id}` (GET/PUT), `/api/orchard-owners/{id}/status` (PUT), `/api/orchard-owners/{id}/unlock` (POST) và `/api/orchard-owners/{id}/reset-access` (POST). Thêm endpoint khởi tạo/xác minh contact email và redemption link; API contract cụ thể phải có validator, ProblemDetails và OpenAPI trước nghiệm thu. ID route là target, không là actor; redemption token tự xác định target, không tin target ID từ body.
- Các endpoint quản trị prototype `/api/users` (list/detail/status/delete) được thay bằng `/api/orchard-owners`; endpoint public `/api/auth/register` bị loại khỏi hợp đồng. Không giữ tương thích nghiệp vụ cho các client prototype. `API-CHANGELOG.md` đánh dấu **BREAKING**, OpenAPI sinh lại. Success: tạo mới 201 + `Location`, còn lại 200. Mọi lỗi qua ProblemDetails, khai báo trong OpenAPI; dữ liệu không hợp lệ 400, thiếu auth 401, sai role 403, target không tồn tại 404, trùng/race hoặc trạng thái xung đột 409.
- Gửi email qua SMTP của nhóm, cấu hình host/port/TLS/sender/credential trong User Secrets hoặc biến môi trường; không có giá trị secret dự phòng trong code. Base URL frontend nhận link là cấu hình riêng, phải là HTTPS ngoài local. Có thể dùng Mailpit cho demo local, nhưng nghiệm thu thư tới hộp thư thật cần SMTP thật. Không thêm NuGet khi chưa được người dùng duyệt riêng. SQL, Redis và SMTP không có transaction phân tán: ghi intent/outcome audit cùng correlation ID, kiểm tra trường hợp gửi thư lỗi và cập nhật SQL/Redis lỗi; không tuyên bố khôi phục hoàn tất khi bước bắt buộc còn lỗi.

## 5. Lỗi, đồng thời và bảo mật

- Kiểm tra duy nhất ở validator/handler để trả lỗi rõ, và bằng unique indexes để chịu race. Vi phạm index được map thành lỗi xung đột; không bắt mọi lỗi SQL làm lỗi nghiệp vụ.
- Lookup đăng nhập bằng username/email vẫn trả thông báo chung cho tài khoản không tồn tại, mật khẩu sai và tài khoản không hoạt động theo quy tắc bảo mật hiện có. Redis hỏng thì từ chối thao tác bảo mật, không fallback memory. Khóa tự hết hạn bằng TTL; không cần job mới chỉ để xóa key đã hết TTL.
- Không đưa email, số điện thoại, địa chỉ hoặc mật khẩu vào JWT. Refresh/access token của người bị vô hiệu hóa phải bị chặn ngay. Chủ vườn không thể dùng request sửa hồ sơ để đổi role, username hoặc vườn; đại diện không thể chuyển vườn giữa hai chủ. Mật khẩu tạm đi vào API qua HTTPS/TLS; không lưu/log/echo plaintext. Token email/reset chỉ lưu hash trong Redis, không log; Redis hỏng thì từ chối thao tác, không fallback memory.
- Cờ bắt đổi mật khẩu phải được kiểm ở phía server cho các request được bảo vệ, không chỉ dựa vào FE. Nếu client giữ token cũ sau đổi mật khẩu, token đó vẫn bị thu hồi như cơ chế hiện có.

## 6. Migration và dữ liệu prototype

- Tạo migration **mới chỉ thêm schema cần thiết**, không sửa migration đã commit. Schema đích được tạo bằng toàn bộ chuỗi migration trên một database mới/trống. Trạng thái xác minh email của bản ghi cũ mặc định false, không tự nâng thành verified. Nếu migration mới dự kiến sinh `DROP COLUMN` hoặc `ALTER COLUMN` đổi kiểu, dừng theo `.rules/sqlserver.md` để người dùng duyệt riêng trước khi tạo. Riêng bước Drop Issue #48 dùng gói tường minh, không qua startup/migration auth; không đổi Users, liên kết owner hay dữ liệu prototype. Duyệt SPEC không phải quyền chạy DDL. Việc mở rộng check constraint của `ChangeHistories.Action` để ghi auth/email/reset event không cho phép sửa/xóa lịch sử cũ.
- Dữ liệu `Admin`/`Customer` của prototype không được tự chuyển vai trò hay gán vườn vì không có ánh xạ nghiệp vụ theo SRS. Migration auth evolution đã commit trong scaffold có bước đổi role/backfill username; **không sửa migration đó**. Preflight ở `ApplicationDbContextInitialiser` phải chạy **trước `MigrateAsync`** và từ chối DB chưa nâng cấp mà `Users` hoặc `RefreshTokens` có dữ liệu, để bước chuyển đổi cũ không chạy trên dữ liệu prototype. Với DB đã qua chuyển đổi, kiểm tra invariant SRS và dừng khi còn chủ vườn không gắn vườn hoặc dữ liệu không thể phân loại an toàn; không tự rollback, chuyển vai trò, xóa hay reset dữ liệu. Database mới/trống không cần backfill.
- Seed đại diện đầu tiên dùng cấu hình `SeedCooperativeRepresentative:Username`, `Email`, `Password`, `FullName` từ nguồn cấu hình bí mật/môi trường; chỉ tạo role `CooperativeRepresentative`, không tạo `Admin`. Thiếu cấu hình seed thì không tạo tài khoản mẫu và báo rõ lúc khởi động; không hardcode credential. Cấu hình `SeedAdmin` prototype không còn quyết định nghiệp vụ.
- SQL Server là nguồn sự thật cho liên kết một vườn–một chủ; Redis chỉ giữ trạng thái khóa và thu hồi. Tách lệnh tạo vườn và tạo chủ, nên vườn đã tạo vẫn tồn tại nếu tạo chủ thất bại.

## 7. Tiêu chí nghiệm thu

- [ ] Chỉ đại diện có token hợp lệ đăng ký/xem vườn Active chưa gắn chủ và tạo/chỉnh trạng thái/mở khóa chủ vườn; chủ vườn nhận 403 ở các chức năng đó.
- [ ] Không tạo tài khoản quản lý `Worker` trong `Users`; các API UC-005–010 không cấp quyền bằng phiên tạm của Worker.
- [ ] B6 UC-010/006: theo luồng chủ trước ở delta 24/11, đăng ký bằng tên và `targetOwnerId`; danh sách/chi tiết và lựa chọn vườn dùng ID/tên, không mã; giữ diện tích dương và ownership. Trên schema Drop phải đăng ký/đọc được khi không còn `OrchardCode`, vẫn giữ owner FK, rowVersion, audit và lỗi trùng tên.
- [ ] Hai request cùng gán một vườn chỉ một request thành công; vườn Inactive hoặc đã gán bị từ chối; account mới có role chủ vườn, liên kết cố định và cờ đổi mật khẩu.
- [ ] Đăng nhập bằng username hoặc email dùng chung khóa 5 lần sai/30 phút; khi cần đổi mật khẩu, chỉ các endpoint được phép hoạt động; đổi thành công thu hồi token cũ và bỏ cờ.
- [ ] Username không chứa `@`; đăng nhập đúng xóa chuỗi sai; mật khẩu mới trùng mật khẩu hiện tại bị từ chối và không bỏ cờ lần đầu. Login thành công, logout và đổi mật khẩu được ghi trong ActivityLog mà không ghi giá trị mật khẩu.
- [ ] Chủ vườn và đại diện xem/sửa đúng hồ sơ của mình; không sửa được username, role, orchard hoặc email chưa xác minh; đại diện chỉ sửa trường được phép của chủ vườn.
- [ ] Owner luôn có số điện thoại hợp lệ và duy nhất sau mọi cập nhật; DTO list/detail phân biệt trạng thái Locked với Inactive; update dùng `rowVersion` client đã đọc.
- [ ] Chuyển trạng thái thiếu lý do bị từ chối; vô hiệu hóa chặn login, refresh và access token đang sống ngay; kích hoạt không tự mở khóa Redis.
- [ ] Mở khóa chỉ áp dụng cho chủ vườn Active đang khóa, xóa đúng bộ đếm; không đổi hash, không cung cấp mật khẩu và ghi actor/lý do/thời điểm.
- [ ] Email chủ từ UC-006 được chính chủ xác minh trước khi dùng để reset-access; email cũ chưa xác minh không được migration tự nâng. Đổi email ở UC-005/007 chỉ thành công khi địa chỉ mới xác minh; contact cũ còn hiệu lực trong thời gian chờ; unique/race và rowVersion được kiểm.
- [ ] Đại diện khởi tạo reset-access cho chủ Active bằng lý do, SMTP gửi link một lần tới email verified của chủ và response không lộ link. Sau gửi thành công, lockout được xóa, phiên thu hồi, `MustChangePassword` bật; chủ đặt mật khẩu mới khác cũ qua link thì cờ tắt. Link hết hạn/đã dùng/sai, gửi lỗi và tài khoản Inactive được xử lý an toàn; audit không chứa credential.
- [ ] ActivityLog bền vững và chỉ thêm cho các thao tác thành công, giữ trước/sau với thay đổi trạng thái và hồ sơ; không có credential/token; dữ liệu liên hệ trong audit không được đưa ra API hoặc log ứng dụng. Dữ liệu lịch sử không bị xóa.
- [ ] Migration mới chạy từ database trống qua toàn bộ lịch sử migration để ra schema SRS; nếu phát hiện dữ liệu prototype trên database mục tiêu thì dừng trước khi sửa schema và không tự xóa. Seed chỉ tạo đại diện SRS khi đủ cấu hình.
- [ ] Test Domain/Application/API/Architecture theo NUnit, build 0 warning, OpenAPI và API changelog khớp API; mọi lệnh build/test đi qua `run-evidence.ps1` và plan đạt `Insert-Excerpts.ps1 -Check`.

## 8. Ngoài phạm vi và phụ thuộc

- UC-003 quên mật khẩu tự phục hồi vẫn ngoài phạm vi; abstraction SMTP/Redis có thể dùng lại nhưng không gọi UC-003 hoàn tất. Không gửi mã, link hoặc credential qua response cho đại diện hoặc application log.
- UC-011–013, dữ liệu vùng/cây/mùa vụ, xử lý hợp đồng/chiến dịch, lời mời và phiên tạm cho `Worker` (UC-056/059–062), cổng frontend: ngoài nhóm được chọn. Điều này không loại `Worker` khỏi mô hình actor của toàn hệ thống.
- Chuyển đổi dữ liệu tài khoản prototype cũ: không có ánh xạ đáng tin cậy từ `Customer` sang vườn; muốn dùng một database đã có dữ liệu phải lên phương án chuyển đổi riêng. Không tự reset hoặc xóa database.
- Không thêm NuGet mới, không sửa migration cũ, không đổi quy tắc JWT/Redis không liên quan, không push.
- Chỉ nghiệm thu chức năng của đợt backend này; NFR thời gian đáp ứng, tải đồng thời, sao lưu/khôi phục của SRS cần phép đo và quy trình vận hành riêng, chưa được chứng minh bằng test chức năng.

## 9. Quan hệ với spec cũ và trạng thái duyệt

Người dùng đã duyệt v1.0.1 ngày 2026-10-20, delta scaffold v1.0.2 ngày 2026-10-26 và delta SMTP/link v1.0.3 ngày 2026-10-27 qua chat. Plan hiện hành cho phạm vi đầy đủ là `.sdd/plans/2026-10-27-full-srs-uc005-010.md`; plan scaffold ngày 2026-10-26 ghi giai đoạn trước. Spec Auth v0.9 chỉ còn hiệu lực cho các cơ chế kỹ thuật không mâu thuẫn với SRS và tài liệu này.
