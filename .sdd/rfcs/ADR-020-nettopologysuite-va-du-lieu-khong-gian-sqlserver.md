# ADR-020: Tích hợp NetTopologySuite và sử dụng SQL Server Geometry (SRID 4326) cho Dữ liệu Không gian

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt (Phương án A — Người dùng duyệt 2026-10-20) |
| Ngày | 2026-10-20 |
| Liên quan | [ADR-001](ADR-001-ef-core-chi-o-infrastructure.md) · [ADR-002](ADR-002-pin-thu-vien-license-thuong-mai.md) · `.rules/sqlserver.md` |
| Cơ chế kiểm tra dự kiến | [Quy tắc tài liệu] Kiểm tra cấu hình Spatial Provider, BannedApiAnalyzers và integration test spatial |

## Bối cảnh

Hệ thống HQSCare yêu cầu quản lý không gian trực quan bản đồ vườn: Ranh giới Vườn thành viên (Polygon), Phân vùng canh tác (Polygon), Luống cây (LineString) và Vị trí gốc cây (Point) (GBR-34, GBR-35, GBR-36). Cần hỗ trợ vẽ bản đồ, kiểm tra tính hợp lệ hình học (vùng nằm trọn trong vườn, luống nằm trong vùng) và tối ưu hóa truy vấn không gian cho hàng chục nghìn cây trồng.

Đã cân nhắc hai phương án kiến trúc:
- *Phương án A (Tích hợp NTS vào Domain):* Aggregate Root / Entity sử dụng trực tiếp kiểu hình học NetTopologySuite (`Polygon`, `LineString`, `Point`) làm thuộc tính hoặc Value Object. Ưu điểm: Ánh xạ 1-1 tự nhiên với EF Core SQL Server Spatial, hỗ trợ trực tiếp biểu thức LINQ spatial (`x.Boundary.Contains(point)`). Nhược điểm: Domain có package bên ngoài đầu tiên (`NetTopologySuite`).
- *Phương án B (Value Object thuần túy trong Domain, chuyển đổi ở Infrastructure):* Domain tự định nghĩa các Value Object thuần C# (ví dụ: `GeoPolygon`, `GeoPoint`, `Coordinate(double X, double Y)`). Infrastructure dùng Value Converter để chuyển đổi sang NTS/geometry. Ưu điểm: Bảo toàn Domain zero-dependency. Nhược điểm: Tăng độ phức tạp mapping, hạn chế khả năng EF Core dịch các hàm không gian LINQ phức tạp sang SQL Server.

Đồng thời, cần giải quyết tương thích quản lý tập trung gói (CPM):
- `Directory.Packages.props` bật `<CentralPackageTransitivePinningEnabled>true</CentralPackageTransitivePinningEnabled>` và sử dụng EF Core 10.0.12.
- `Microsoft.EntityFrameworkCore.SqlServer.NetTopologySuite` 10.0.12 yêu cầu `NetTopologySuite >= 2.6.0` và kéo theo `NetTopologySuite.IO.SqlServerBytes >= 2.1.0`. Ghim 2.5.0 gây lỗi hạ cấp phiên bản (`NU1007`/`NU1008`).

## Quyết định

1. **Lựa chọn Phương án A:**
   - Chấp nhận `NetTopologySuite` là package bên ngoài duy nhất hiện tại của `HQSCare.Domain` vì đây là chuẩn công nghiệp OGC/GIS của .NET, được Microsoft bảo trợ chính thức và tích hợp trực tiếp với EF Core.
   - Các Entity/Aggregate trong Domain sử dụng các kiểu `Polygon`, `LineString`, `Point` từ namespace `NetTopologySuite.Geometries`.
2. **Khai báo Package CPM:**
   - `NetTopologySuite` phiên bản `2.6.0` *(cần kiểm khi restore)* tại `src/Domain`, `src/Application`.
   - `Microsoft.EntityFrameworkCore.SqlServer.NetTopologySuite` phiên bản `10.0.12` tại `src/Infrastructure`.
   - `NetTopologySuite.IO.SqlServerBytes` phiên bản `2.1.0` *(cần kiểm khi restore)* khai báo trong CPM nếu yêu cầu ghim transitive pin.
3. **Kiểu dữ liệu và Hệ quy chiếu:**
   - Sử dụng kiểu dữ liệu hình học phẳng SQL Server **`geometry`**.
   - Hệ tọa độ chuẩn: **SRID 4326** (WGS 84 GPS chuẩn toàn cầu).
   - Thứ tự tọa độ quy ước: **`X = Longitude (Kinh độ)`**, **`Y = Latitude (Vĩ độ)`** theo chuẩn OGC / GIS.
4. **Cấu hình Infrastructure & Spatial Index:**
   - Infrastructure cấu hình spatial provider: `options.UseSqlServer(connectionString, x => x.UseNetTopologySuite());`.
   - Đánh Spatial Index trên SQL Server cho các cột hình học đa giác: `MemberOrchards.BoundaryPolygon`, `Zones.ZonePolygon`.

## Hệ quả

- **Tích cực:** Tối ưu hóa hiệu năng truy vấn không gian trực tiếp bằng chỉ mục không gian của SQL Server, hỗ trợ trực quan hóa bản đồ GIS cho Web/Mobile.
- **Tiêu cực:** Domain xuất hiện dependency bên ngoài đầu tiên (`NetTopologySuite`). ArchitectureTests cần ghi nhận exception hợp lệ cho dependency này (chỉ cho phép NetTopologySuite, cấm tuyệt đối EF Core).

## ⚠️ Rủi ro còn mở

- **Giới hạn Đơn vị Đo lường của SRID 4326 trên kiểu `geometry`:**
  - Các hàm tính toán khoảng cách (`STDistance`) và diện tích (`STArea`) trên kiểu `geometry` với tọa độ độ (degree) sẽ trả về kết quả theo **đơn vị độ (degrees)** hoặc **độ vuông (square degrees)**, KHÔNG phải mét hay mét vuông.
  - Khi cần tính khoảng cách hoặc diện tích thực tế ra mét vuông ngoài đồng ruộng, Application layer phải áp dụng công thức trắc địa Geodesic / Haversine hoặc quy đổi theo vĩ độ địa phương, không dùng trực tiếp kết quả số học thô của `STArea`/`STDistance`.
