# SPEC — Phân cấp Không gian Vườn & Số hóa Cây trồng (Orchard Spatial Hierarchy & Plant Digitization)

> Version: 1.7.0 | Owner: Writer hồ sơ được chỉ định | Ngày: 2026-11-02 (§14 — UC-043 View Plant Details and History)  
> Status: **APPROVED** — Đã được Navigator phê duyệt tại Duyệt Navigator ngày 2026-10-22 (`BE-domain-batch2-topology-acceptance-2026-10-22.md`) cho phạm vi Domain & Persistence Batch 2, cập nhật delta kỹ thuật Issue 24 ngày 2026-10-23 (`BE-domain-batch2-issue24-proposal-acceptance-2026-10-23.md`); chưa commit do chính sách cấm Git trong phiên.

## Lịch sử sửa đổi

| Phiên bản | Ngày | Người sửa / Vai trò | Căn cứ duyệt & Nội dung thay đổi |
| --- | --- | --- | --- |
| 1.7.0 | 2026-11-02 | Người phụ trách UC-039–043 (duong0701) | Người phụ trách duyệt plan `2026-11-02-uc43-view-plant-details-history` và các quyết định thiết kế ngày 2026-11-02: triển khai UC-043 View Plant Details and History (chỉ đọc) ở tầng Application/API. Bổ sung **Mục 14** (EARS, hợp đồng `GET /api/plants/{id}` và `GET /api/plants/positions/{positionId}/history`, nguồn lịch sử trạng thái, phạm vi lịch sử liên kết, giới hạn mỗi danh sách, tiêu chí nghiệm thu và test, độ lệch so với thiết kế); cập nhật ghi chú đầu Mục 8; đánh dấu các mục còn mở đã đóng ở §10.8, §11.9, §12.7, §13.8. Không sửa Domain/Persistence đã duyệt, không migration, không thêm NuGet, không mã lỗi mới. |
| 1.6.0 | 2026-10-31 | Người phụ trách UC-039–043 (duong0701) | Người phụ trách duyệt plan `2026-10-31-uc42-search-locate-orchard-objects` và các quyết định thiết kế ngày 2026-10-31: triển khai UC-042 Search and Locate Orchard Objects (chỉ đọc) ở tầng Application/API. Bổ sung **Mục 13** (EARS, hợp đồng `GET /api/orchardmap/search`, cách khớp từ khoá không phân biệt dấu bằng collation ép trong truy vấn, tiêu chí áp dụng theo loại, giới hạn mỗi loại, tiêu chí nghiệm thu và test, độ lệch so với thiết kế); cập nhật ghi chú đầu Mục 8. Không sửa Domain/Persistence đã duyệt, không migration, không thêm NuGet. |
| 1.5.0 | 2026-10-31 | Người phụ trách UC-039–043 (duong0701) | Review lần 2 của PR #13; người phụ trách chốt hướng sửa ngày 2026-10-30 (plan `2026-10-30-uc40-fix-review-p2`): UC-039 và UC-040 xác nhận task đang mở bằng **phiên bản** của toàn bộ tập task (`confirmedOpenTasksVersion`, SHA-256 tính trong SQL) thay cho danh sách id tối đa 500 phần tử (cây có hơn 500 task không xác nhận được); 409 `Plant.OpenTasksNotConfirmed` thêm `openTaskCount`, `openTasksVersion`; mã `Plant.ConfirmedOpenTaskIds.TooLong` → `Plant.ConfirmedOpenTasksVersion.TooLong`. `reason` của UC-040 không còn `required` trong OpenAPI; `currentPlantId` vẫn `required` (FE luôn gửi). Sửa §10.3, §10.4, §10.5, §10.6, §10.8, §11.3, §11.4, §11.5, §11.7. Không sửa Domain/Persistence đã duyệt, không migration. |
| 1.4.0 | 2026-10-30 | Người phụ trách UC-039–043 (duong0701) | Người phụ trách duyệt plan `2026-10-30-uc41-explore-orchard-map` và các quyết định thiết kế ngày 2026-10-30: triển khai UC-041 Explore Orchard Map (chỉ đọc) ở tầng Application/API. Bổ sung **Mục 12** (EARS, hợp đồng `GET /api/orchardmap`, cách trả hình học GeoJSON không thêm package, định nghĩa chỉ báo vận hành, giới hạn mỗi lớp, tiêu chí nghiệm thu và test, độ lệch so với thiết kế); cập nhật ghi chú đầu Mục 8. Không sửa Domain/Persistence đã duyệt, không migration, không thêm NuGet. |
| 1.3.0 | 2026-10-30 | Người phụ trách UC-039–043 (duong0701) | Review của tech lead cho PR #13; người phụ trách duyệt ngày 2026-10-30 (plan `2026-10-30-uc40-fix-stale-replacement`): UC-040 nhận `currentPlantId` (cây `Active` người dùng đã thấy), lệch thì từ chối 409 `Plant.CurrentPlantChanged`; UC-039 và UC-040 xác nhận task đang mở theo danh sách id (`confirmedOpenTaskIds`) thay cho cờ `confirmOpenTasks`. Sửa §10.3, §10.4, §10.5, §10.6, §10.8, §11.3, §11.4, §11.5, §11.7, §11.9. Không sửa Domain/Persistence đã duyệt, không migration. |
| 1.2.0 | 2026-10-30 | Người phụ trách UC-039–043 (duong0701) | Quyết định của người phụ trách 2026-10-29 (plan `2026-10-29-uc40-record-plant-replacement`): triển khai UC-040 Record Plant Replacement ở tầng Application/API, dùng nguyên `Plant.ReplacePlant` đã duyệt (TC-08, TC-09). Bổ sung **Mục 11** (EARS, hợp đồng API, `ChangeHistory`, tiêu chí nghiệm thu và test, độ lệch so với thiết kế); đóng mục còn mở về thứ tự lịch sử cây theo vị trí ở **§10.8** (sắp theo 4 khoá, khoá cuối `RowVersion` — §11.6); cập nhật ghi chú đầu Mục 8. Không sửa Domain/Persistence đã duyệt, không migration. |
| 1.1.0 | 2026-10-29 | Người phụ trách UC-039–043 (duong0701) | Quyết định của người phụ trách 2026-10-29 (plan `2026-10-29-uc39-change-plant-status`): triển khai UC-039 Change Plant Status ở tầng Application/API trước, cập nhật SPEC sau. Bổ sung **Mục 10** (yêu cầu EARS, hợp đồng API, ghi `ChangeHistory`, tiêu chí nghiệm thu và test tương ứng, độ lệch so với thiết kế Report-3/drawio). Thêm ghi chú đầu Mục 8 về ngoại lệ UC-039. Không sửa nội dung Domain & Persistence đã duyệt ở 1.0.0/1.0.1. |
| 1.0.1 | 2026-10-23 | Writer hồ sơ được chỉ định | Duyệt Navigator 2026-10-23 (`BE-domain-batch2-issue24-proposal-acceptance-2026-10-23.md`): Điều chỉnh ràng buộc vật lý `ReplacesPlantId` từ `ON DELETE SET NULL` sang `ON DELETE NO ACTION` (tránh lỗi SQL Server 1785 do engine không hỗ trợ `SET NULL` trên self-referencing FK); cơ chế giải phóng liên kết `ReplacesPlantId` tự động qua EF Core `ClientSetNull` khi các dependents được nạp trong ChangeTracker; không bảo đảm xóa vật lý qua raw SQL khi có dependents tham chiếu; giữ nguyên bất biến lịch sử thay cây (không xóa cây cũ) và không mở thêm use case mới ở tầng Application. |
| 1.0.0 | 2026-10-22 | Writer hồ sơ được chỉ định | Duyệt Navigator 2026-10-22 (`BE-domain-batch2-topology-acceptance-2026-10-22.md`): Phê duyệt toàn bộ nội dung SPEC spatial cho phạm vi Domain & Persistence Batch 2 (kế thừa W1–W4, P1–P4, quyết định Q1–Q4 và nghiệm thu F1). Mở triển khai Batch 2 có giới hạn thực thi; chưa commit do chính sách cấm Git. |
| 0.1 | 2026-10-22 | Writer hồ sơ được chỉ định | Dự thảo ban đầu (DRAFT): Chuyển đổi nội dung đề xuất Mục 15.10 v0.2 sang cấu trúc SPEC chuẩn; đã xử lý W1–W4, P1–P4. Ngày 2026-10-22: Đồng bộ toàn bộ quyết định kỹ thuật của Navigator tại Duyệt `BE-domain-batch2-decisions-2026-10-22.md` và sửa hẹp ranh giới topology F1 theo Duyệt `BE-domain-batch2-record-decisions-review-2026-10-22.md`: (1) Chốt Bounding Box `(xmin = 102.0, ymin = 8.0, xmax = 110.0, ymax = 24.0)` cho 2 spatial index đa giác `Zones.ZonePolygon` và `MemberOrchards.Boundary` (căn cứ bounds WGS84 công khai từ EPSG:4756 và phép làm tròn bảo thủ ra ngoài của Navigator; giữ SRID 4326 / X=Longitude / Y=Latitude; bỏ nhãn placeholder); (2) Duyệt 2 factory methods (`Create` và `CreateHistorical`) của `Plant` đáp ứng 3 ràng buộc ngày độc lập và bộ 4 trạng thái schema; `Ended` giữ nguyên là nhãn terminal schema; (3) Chốt `Plant` là Aggregate Root độc lập có Repository riêng; (4) Chốt ranh giới Batch 2 theo F1: Giữ nguyên toàn bộ các quy tắc tiền kiểm / logic hình học và các AC hiện hành (Zone trong Boundary, Row trong Zone, Position trong Zone, không overlap); CHECK constraints + `RowVersion` bảo vệ mức hàng cục bộ; chỉ hoãn điều phối giao dịch đồng thời liên hàng (concurrency orchestration chống phantom overlap) sang Mục 8 Ngoài phạm vi cho tầng Application mà không tiền định cơ chế khóa cụ thể; đóng các câu hỏi Q1–Q4 cho phạm vi Batch 2. |

---

## 1. Bối cảnh & Mục tiêu

- Thiết lập phân hệ không gian phân cấp (Spatial Hierarchy) và số hóa cây trồng cho Vườn thành viên HQSCare, cho phép Chủ vườn (`OrchardOwner`) quản lý vùng canh tác (`Zones`), luống cây (`PlantingRows`), vị trí gốc cây cố định (`PlantPositions`) và vòng đời sinh học của từng cây trồng cụ thể (`Plants`) (tuân thủ `GBR-04`, `GBR-13`, `GBR-34`, `GBR-35`, `GBR-36`, `GBR-37`, `GBR-38`, `GBR-39`, `GBR-40`, `UC-033`, `UC-034`, `UC-035`, `UC-036`, `UC-037`, `UC-038`, `UC-039`, `UC-040`).
- Kế thừa nền tảng đã nghiệm thu tại Đợt 1: Thực thể Vườn thành viên (`MemberOrchards` đã có `Boundary` đa giác SRID 4326) và Giống cây (`Varieties` thuộc `FruitTypes`).
- Cung cấp mô hình dữ liệu vật lý và các ràng buộc toàn vẹn chuẩn xác làm cơ sở kỹ thuật cho các đợt tiếp theo: Kế hoạch mùa vụ (`CropSeasons` theo Zone + Variety tại Đợt 4), Công việc chăm sóc & Giám sát bất thường (`CareTasks`, `Findings` định vị theo Zone, Row, Plant tại Đợt 5) và Năng suất thu hoạch (`HarvestRecords` theo Zone tại Đợt 6).

---

## 2. Actor & Quyền

| Actor | Quyền hạn được phép trong nghiệp vụ |
| --- | --- |
| **Chủ vườn (`OrchardOwner`)** | - Quản lý cấu hình phân vùng (`Zones`), luống cây (`PlantingRows`), vị trí gốc cây (`PlantPositions`) và số hóa cây trồng (`Plants`) của chính vườn mình sở hữu (`MemberOrchard.OwnerId == currentUser.Id`).<br>- Thao tác thay đổi trạng thái cây trồng (`UC-039`) và ghi nhận thay thế cây trồng (`UC-040`). |
| **Đại diện Hợp tác xã (`CooperativeRepresentative`)** | - Xem cấu hình không gian và số lượng/hiện trạng cây trồng của các Vườn thành viên (Read-only).<br>- **Giới hạn nghiêm ngặt:** KHÔNG được can thiệp chỉnh sửa cấu hình phân vùng, luống cây hay cây trồng của vườn thành viên (`GBR-03`, `GBR-04`). |

**Actor KHÔNG thuộc phạm vi:**
- Người dùng chưa đăng nhập (Anonymous): Không được xem hay chỉnh sửa bất kỳ dữ liệu nào.
- Lao động thời vụ (`TemporaryWorker`): Thao tác theo nhiệm vụ chăm sóc/thu hoạch (Đợt 5), không quản lý cấu hình không gian hay danh mục cây trồng.
- **Ranh giới thực thi:** Tại phạm vi Đợt 2 (Domain & Persistence), quyền hạn actor được phân định ở ranh giới nghiệp vụ; việc phân quyền qua API Controllers/JWT claims được hoãn (deferred) cho feature SPEC độc lập tiếp theo.

---

## 3. Yêu cầu chức năng (EARS)

### Luôn đúng (Ubiquitous)
- THE hệ thống SHALL quản lý mô hình không gian phân cấp nghiêm ngặt theo 4 cấp: `MemberOrchard → Boundary → Zone → PlantingRow → PlantPosition` (`GBR-34`), không hỗ trợ vị trí tự do ngoài luống (`GBR-35`).
- THE hệ thống SHALL lưu trữ dữ liệu không gian đa giác vùng (`Zones.ZonePolygon`), đường luống (`PlantingRows.RowLineGeometry`) và toạ độ gốc cây (`PlantPositions.Coordinates`) dưới kiểu dữ liệu SQL Server `geometry` chuẩn SRID 4326 (WGS 84), quy ước toạ độ X = Longitude, Y = Latitude (theo ADR-020).
- THE hệ thống SHALL ràng buộc mỗi vị trí gốc cây (`PlantPositions`) là một điểm vật lý ổn định ngoài thực địa, giữ nguyên định danh khi cây bị thay thế hoặc kết thúc (`GBR-36`).
- THE hệ thống SHALL ràng buộc tại mỗi vị trí gốc cây tối đa chỉ có 1 cây ở trạng thái `Active` thông qua Filtered Unique Index `UQ_Plants_ActivePlant_Per_Position` trên `Plants(PlantPositionId) WHERE LifecycleStatus = 'Active'` (`GBR-37`).
- THE hệ thống SHALL lưu trữ trạng thái sinh học của cây trồng (`Plants.LifecycleStatus`) chỉ phản ánh sự tồn tại của cây (`Active`, `Dead`, `Removed`, `Ended` per `GBR-40`, `conceptual:350`), không lưu bệnh tật hay chăm sóc trên cây; bảo toàn lịch sử cây cũ khi thay thế (`ReplacesPlantId`, `GBR-13`, `GBR-38`).
- THE hệ thống SHALL sử dụng `RowVersion` làm concurrency token trên cả 4 bảng: `Zones`, `PlantingRows`, `PlantPositions`, `Plants`.

### Theo sự kiện (Event-driven)
- WHEN tạo mới một Phân vùng (`Zone`), THE hệ thống SHALL kiểm tra `ZonePolygon` là đa giác hợp lệ (`IsValid`, `!IsEmpty`, SRID 4326), nằm trọn vẹn trong ranh giới vườn `MemberOrchard.Boundary` (`UC-034 step 4`), không đè lấn lên các Zone khác trong cùng vườn, và có `ZoneCode` duy nhất trong vườn (`UQ_Zones_MemberOrchard_ZoneCode`).
- WHEN cập nhật đa giác của một Phân vùng (`ZonePolygon`), THE hệ thống SHALL kiểm tra đa giác sửa đổi nằm trong ranh giới vườn, không đè lấn Zone khác, VÀ bắt buộc phải tiếp tục chứa trọn vẹn toàn bộ các Luống cây hiện hữu (`PlantingRows`) thuộc Zone đó (`UC-034 alt flow 1.1`, `GBR-35`).
- WHEN tạo mới hoặc sửa đổi một Luống cây (`PlantingRow`), THE hệ thống SHALL kiểm tra `RowLineGeometry` là `LineString` hợp lệ (SRID 4326, tối thiểu 2 điểm), nằm trọn vẹn trong đa giác của Zone (`UC-035 step 4`, `GBR-35`), và có `RowCode` duy nhất trong Zone (`UQ_PlantingRows_Zone_RowCode`).
- WHEN cập nhật đường luống (`RowLineGeometry`), THE hệ thống SHALL bảo toàn quan hệ thuộc luống (`Row membership`) cho các `PlantPositions` hiện hữu (`UC-035 alt flow 1.1`, `GBR-39`).
- WHEN tạo mới hoặc hiệu chỉnh toạ độ vị trí gốc cây (`PlantPosition.Coordinates`), THE hệ thống SHALL kiểm tra toạ độ vị trí nằm trong đa giác của Zone chứa luống (`UC-036:464`), `PositionCode` là số nguyên dương duy nhất trong luống (`UQ_PlantPositions_Row_PositionCode`), và giữ nguyên định danh vị trí (`GBR-36`, `GBR-39`).
- WHEN đăng ký hoặc khởi tạo bản ghi cây trồng (`UC-037`, `conceptual:348`), THE hệ thống SHALL hỗ trợ khởi tạo kỹ thuật thông qua factory `Plant.Create` (mặc định `Active`, `StatusEffectiveDate = PlantingDate`) hoặc `Plant.CreateHistorical` (tiếp nhận `initialStatus` bất kỳ trong bộ 4 trạng thái schema kèm `StatusEffectiveDate` tường minh per Duyệt Navigator 2026-10-22), bảo đảm đủ 3 ràng buộc ngày độc lập: `PlantingDate <= today`, `PlantingDate <= StatusEffectiveDate`, và `StatusEffectiveDate <= today`; bắt buộc có `StatusReason` nếu `initialStatus` khác `Active`.
- WHEN ghi nhận kết thúc cây trồng (`UC-039`), THE hệ thống SHALL yêu cầu cây đang ở trạng thái `Active`, chuyển sang trạng thái kết thúc (`Dead`, `Removed` hoặc `Ended` - các trạng thái terminal per `conceptual:350`; `Ended` là nhãn terminal theo schema, diễn giải nghiệp vụ chi tiết và nhãn UI được hoãn ra Mục 8 Ngoài phạm vi per Duyệt Navigator 2026-10-22), cập nhật `StatusEffectiveDate >= PlantingDate` và `<= today`, bắt buộc có `StatusReason` hợp lệ, giải phóng vị trí gốc cây cho cây mới (`GBR-37`).
- WHEN ghi nhận thay thế cây trồng (`Record Plant Replacement` `UC-040`, `GBR-38`):
  - Phân nhánh cây cũ đang Active (`UC-040 Normal Flow`, `UC-039`): THE hệ thống SHALL kết thúc cây cũ sang `Removed`/`Ended` (bắt buộc có `StatusEffectiveDate` và `StatusReason`), bảo toàn bản ghi cây cũ; tạo cây mới tại cùng vị trí, liên kết `ReplacesPlantId = oldPlant.Id`, có `PlantingDate >= oldPlant.StatusEffectiveDate` và `<= today`.
  - Phân nhánh cây cũ đã ở trạng thái terminal từ trước (`Dead`/`Removed`/`Ended` per `UC-040 alt flow 1.1`): THE hệ thống SHALL KHÔNG kết thúc lại cây cũ, giữ nguyên trạng thái/ngày/lý do lịch sử của cây cũ; chỉ tạo cây mới tại cùng vị trí, liên kết `ReplacesPlantId = oldPlant.Id`, có `PlantingDate >= oldPlant.StatusEffectiveDate` của cây cũ và `<= today`.

### Theo trạng thái (State-driven)
- WHILE cây đang ở trạng thái terminal (`Dead`, `Removed`, `Ended`), THE hệ thống SHALL ngăn chặn mọi hành vi thay đổi trạng thái, cập nhật ngày kết thúc hoặc lý do kết thúc của bản ghi cây này (`conceptual:350`, `GBR-13`, `GBR-38`).
- WHILE một Luống cây (`PlantingRow`) đã có vị trí gắn cây (`PlantPositions` có cây trồng), THE hệ thống SHALL ngăn chặn hành vi sinh lại (regenerate) toàn bộ vị trí của luống (`UC-036 alt flow 4.2`, `GBR-36`).

### Xử lý lỗi & edge case (Unwanted)
- WHERE đa giác vùng nằm ngoài ranh giới vườn hoặc đè lấn Zone khác trong cùng vườn, THE hệ thống SHALL từ chối lưu dữ liệu (`UC-034 alt flow 4`).
- WHERE đa giác vùng cập nhật làm rơi bất kỳ Luống cây hiện hữu (`PlantingRows`) ra ngoài vùng, THE hệ thống SHALL từ chối lưu dữ liệu (`UC-034 alt flow 1.1, step 4.4`, `GBR-35`).
- WHERE có yêu cầu xóa Phân vùng (`Zone`) nhưng Zone vẫn còn Luống cây hoặc có bất kỳ lịch sử liên kết nào, THE hệ thống SHALL từ chối yêu cầu xóa ở tầng nghiệp vụ (`GBR-13`, `UC-034 alt flow 1.2`).
- WHERE đường luống nằm ngoài đa giác Zone hoặc có dưới 2 điểm, THE hệ thống SHALL từ chối lưu dữ liệu (`UC-035 step 4`).
- WHERE có yêu cầu xóa Luống cây (`PlantingRow`) nhưng Luống vẫn còn Vị trí cây (`PlantPositions`) hoặc có lịch sử, THE hệ thống SHALL từ chối yêu cầu xóa ở tầng nghiệp vụ (`GBR-13`, `GBR-35`, `UC-035 alt flow 1.2`).
- WHERE toạ độ gốc cây (`PlantPositions.Coordinates`) nằm ngoài đa giác Zone chứa luống, THE hệ thống SHALL từ chối lưu dữ liệu (`UC-036 alt flow 4.3`).
- WHERE `PositionCode` nhỏ hơn hoặc bằng 0, THE hệ thống SHALL từ chối thao tác (chặn bởi Domain invariant và SQL Server CHECK `CK_PlantPositions_PositionCode_Positive`).
- WHERE `PlantingDate` trong tương lai, hoặc `StatusEffectiveDate < PlantingDate`, hoặc `StatusEffectiveDate` trong tương lai, THE hệ thống SHALL từ chối thao tác (`UC-037 alt 4.2`, `UC-039 alt 4.2`).
- WHERE kết thúc cây trồng nhưng thiếu `StatusReason`, THE hệ thống SHALL từ chối thao tác (`UC-039 step 4.1`, `GBR-13`).
- WHERE cố gắng tạo hoặc kích hoạt bản ghi cây `Active` thứ hai tại cùng một vị trí gốc cây, THE hệ thống SHALL bị chặn đứng bởi Filtered Unique Index `UQ_Plants_ActivePlant_Per_Position` ở mức cơ sở dữ liệu (`GBR-37`).
- *(Lưu ý: Việc định nghĩa mã lỗi chi tiết và ánh xạ HTTP ProblemDetails được hoãn (deferred) cho Feature SPEC độc lập tầng Application/API; không tự tiện phát sinh mã lỗi hay mã HTTP mới khi chưa có use case API)*.

---

## 4. Yêu cầu phi chức năng

- **Thời gian phản hồi & Hiệu năng:** Chưa chốt KPI cụ thể cho phạm vi Domain/persistence này (chưa có mô hình tải/dataset chuẩn/môi trường đo được duyệt); không tự đặt ngưỡng thời gian phản hồi cho các thao tác xác thực hình học.
- **Toàn vẹn đồng thời (Concurrency):** Sử dụng `RowVersion` (`rowversion` / `byte[]`) trên cả 4 bảng (`Zones`, `PlantingRows`, `PlantPositions`, `Plants`) để kiểm soát đồng thời lạc quan (Optimistic Concurrency) mức hàng đơn lẻ. Các kiểm tra logic/hình học liên hàng (tiền kiểm đa giác, quan hệ chứa) được thực thi trong Batch 2 qua logic nghiệp vụ và các AC hiện hành; việc bảo đảm đồng thời (orchestration giao dịch chống phantom overlap liên hàng/liên bảng) được hoãn (deferred) cho tầng Application theo ranh giới đã chốt tại Mục 8 và Mục 9.
- **Hệ quy chiếu & Độ chính xác không gian (ADR-020):** Kiểu dữ liệu `geometry` SQL Server với SRID 4326. Không dùng trực tiếp các hàm `STArea()` / `STDistance()` làm số đo mét / mét vuông do SRID 4326 trên kiểu geometry trả về đơn vị độ (ADR-020).
- **Audit & Bảo toàn lịch sử:** Ghi nhận chủ động biến động dữ liệu thay cây và kết thúc cây trong cùng database transaction của Unit of Work (`GBR-13`, `GBR-38`, ADR-021). Không dùng cờ xoá mềm `IsDeleted` (GBR-11, Quyết định 5).

---

## 5. Dữ liệu

### Bảng `Zones`
- `Id`: `uniqueidentifier`, PK, NOT NULL
- `MemberOrchardId`: `uniqueidentifier`, FK trỏ `MemberOrchards(Id)`, NOT NULL, `ON DELETE RESTRICT`
- `ZoneCode`: `varchar(50)`, NOT NULL
- `ZoneName`: `nvarchar(100)`, NOT NULL
- `ZonePolygon`: `geometry` (Polygon SRID 4326), NOT NULL
- `RowVersion`: `rowversion`, NOT NULL
- Ràng buộc & Chỉ mục:
  - `UQ_Zones_MemberOrchard_ZoneCode` on `(MemberOrchardId, ZoneCode)`
  - FK Index: `IX_Zones_MemberOrchardId` on `(MemberOrchardId)`
  - Spatial Index: `SI_Zones_ZonePolygon` trên `ZonePolygon` (ADR-020:35–37; cấu hình `BOUNDING_BOX = (xmin = 102.0, ymin = 8.0, xmax = 110.0, ymax = 24.0)` đã được Navigator duyệt kỹ thuật theo Duyệt 2026-10-22)

### Bảng `PlantingRows`
- `Id`: `uniqueidentifier`, PK, NOT NULL
- `ZoneId`: `uniqueidentifier`, FK trỏ `Zones(Id)`, NOT NULL, `ON DELETE CASCADE`
- `RowCode`: `varchar(50)`, NOT NULL
- `RowName`: `nvarchar(100)`, NOT NULL
- `RowLineGeometry`: `geometry` (LineString SRID 4326), NOT NULL
- `RowVersion`: `rowversion`, NOT NULL
- Ràng buộc & Chỉ mục:
  - `UQ_PlantingRows_Zone_RowCode` on `(ZoneId, RowCode)`
  - FK Index: `IX_PlantingRows_ZoneId` on `(ZoneId)`
  - Spatial Index cho `RowLineGeometry`: Hoãn lại (deferred) theo ADR-020:35–37 và Duyệt Navigator 2026-10-22 (ghi nhận tại Mục 8 Ngoài phạm vi)

### Bảng `PlantPositions`
- `Id`: `uniqueidentifier`, PK, NOT NULL
- `PlantingRowId`: `uniqueidentifier`, FK trỏ `PlantingRows(Id)`, NOT NULL, `ON DELETE CASCADE`
- `PositionCode`: `int`, NOT NULL
- `Coordinates`: `geometry` (Point SRID 4326), NOT NULL
- `RowVersion`: `rowversion`, NOT NULL
- Ràng buộc & Chỉ mục:
  - `UQ_PlantPositions_Row_PositionCode` on `(PlantingRowId, PositionCode)`
  - CHECK: `CK_PlantPositions_PositionCode_Positive` (`PositionCode > 0`)
  - FK Index: `IX_PlantPositions_PlantingRowId` on `(PlantingRowId)`
  - Spatial Index cho `Coordinates`: Hoãn lại (deferred) theo ADR-020:35–37 và Duyệt Navigator 2026-10-22 (ghi nhận tại Mục 8 Ngoài phạm vi)

### Bảng `Plants`
- `Id`: `uniqueidentifier`, PK, NOT NULL
- `PlantPositionId`: `uniqueidentifier`, FK trỏ `PlantPositions(Id)`, NOT NULL, `ON DELETE RESTRICT`
- `VarietyId`: `uniqueidentifier`, FK trỏ `Varieties(Id)`, NOT NULL, `ON DELETE RESTRICT`
- `PlantingDate`: `date`, NOT NULL
- `LifecycleStatus`: `varchar(20)`, NOT NULL, default `'Active'`
- `StatusEffectiveDate`: `date`, NOT NULL
- `StatusReason`: `nvarchar(500)`, NULL
- `Notes`: `nvarchar(500)`, NULL
- `ReplacesPlantId`: `uniqueidentifier`, NULL, FK trỏ `Plants(Id)`, `ON DELETE NO ACTION` (vật lý database); giải phóng liên kết tự động qua EF Core `ClientSetNull` khi các dependents được theo dõi (tracked) trong ChangeTracker; không bảo đảm xóa vật lý qua raw SQL khi có dependents tham chiếu
- `RowVersion`: `rowversion`, NOT NULL
- Ràng buộc & Chỉ mục:
  - Filtered Unique Index: `UQ_Plants_ActivePlant_Per_Position` on `(PlantPositionId) WHERE LifecycleStatus = 'Active'`
  - CHECK: `CK_Plants_LifecycleStatus` (`LifecycleStatus IN ('Active', 'Dead', 'Removed', 'Ended')`)
  - FK Indexes: `IX_Plants_PlantPositionId`, `IX_Plants_VarietyId`, `IX_Plants_ReplacesPlantId`

---

## 6. Sơ đồ trạng thái

```text
       [Active] ─────── Chết / Dead (UC-039) ───────────────► [Dead] (Terminal)
           │
           ├─────────── Chặt bỏ, nhổ bỏ / Removed (UC-039) ─► [Removed] (Terminal)
           │
           └─────────── Chuyển Ended (UC-039) ──────────────► [Ended] (Terminal)
```

**Chuyển trạng thái HỢP LỆ:**
- Khởi tạo → Khởi tạo kỹ thuật thông qua factory `Plant.Create` (mặc định `Active`, ngày hiệu lực bằng ngày trồng) hoặc `Plant.CreateHistorical` (tiếp nhận `initialStatus` bất kỳ trong bộ 4 trạng thái kèm ngày hiệu lực tường minh per Duyệt Navigator 2026-10-22).
- `Active` → `Dead`: Khi cây chết (chuyển sang trạng thái terminal `Dead` theo `UC-039`).
- `Active` → `Removed`: Khi cây bị chặt bỏ, đào bỏ (chuyển sang trạng thái terminal `Removed` theo `UC-039`).
- `Active` → `Ended`: Chuyển sang trạng thái terminal `Ended` theo `UC-039` (bắt buộc có `StatusReason`; `Ended` là nhãn terminal theo schema, diễn giải nghiệp vụ chi tiết và nhãn UI được hoãn ra Mục 8 Ngoài phạm vi theo Duyệt Navigator 2026-10-22).

**Chuyển trạng thái CẤM:**
- `Dead` / `Removed` / `Ended` → `Active` (Trạng thái kết thúc là bất biến - terminal per `conceptual:350`).
- Thay đổi trạng thái giữa các trạng thái terminal (ví dụ `Dead` → `Removed` hoặc `Ended` → `Removed` là CẤM).
- Kết thúc lại bản ghi cây đã ở trạng thái terminal trong quy trình thay thế cây (`UC-040 alt flow 1.1`).

**Quy trình Thay thế Cây Trồng (`Record Plant Replacement` `UC-040`, `GBR-38`):**
- **Nhánh 1 — Cây cũ đang `Active` (`UC-040 Normal Flow`, `UC-039`):**
  - Cây cũ chuyển trạng thái từ `Active` sang trạng thái kết thúc (`Removed` hoặc `Ended` - terminal per `conceptual:350`), cập nhật `StatusEffectiveDate`, `StatusReason` bắt buộc; toàn bộ bản ghi cây cũ được bảo toàn lịch sử, không bị ghi đè (`GBR-13`).
  - Cây mới được tạo tại cùng `PlantPositionId`, liên kết `ReplacesPlantId = oldPlant.Id`, có `PlantingDate >= oldPlant.StatusEffectiveDate` và `<= today`, khởi tạo `LifecycleStatus = 'Active'`.
- **Nhánh 2 — Cây cũ ĐÃ ở trạng thái terminal từ trước (`Dead`, `Removed`, `Ended` per `UC-040 alt flow 1.1`, `uc-specifications.md:510–512`):**
  - Vị trí `PlantPosition` hiện tại không có cây Active.
  - **TUYỆT ĐỐI KHÔNG kết thúc lại cây cũ, không đổi trạng thái đã terminal của cây cũ, không ghi đè và không cập nhật lại `StatusEffectiveDate` hay `StatusReason` lịch sử của cây cũ.**
  - Cây mới được tạo tại vị trí `PlantPositionId` này, liên kết `ReplacesPlantId = oldPlant.Id`, có `PlantingDate >= oldPlant.StatusEffectiveDate` (ngày kết thúc của cây cũ) và `<= today`, khởi tạo `LifecycleStatus = 'Active'`.

**Bất biến (luôn đúng ở mọi trạng thái):**
1. Tại mỗi `PlantPositionId`, tại mọi thời điểm tối đa chỉ có 1 bản ghi cây ở trạng thái `Active` (`GBR-37`).
2. Khi thay cây, bản ghi cây cũ luôn được bảo toàn lịch sử nguyên vẹn, không bị xóa hay ghi đè (`GBR-13`, `GBR-38`).

---

## 7. Tiêu chí nghiệm thu (Phạm vi Domain & Persistence Đợt 2)

- [ ] TC-01: Entity `Zone` xác thực `ZonePolygon` là NTS `Polygon` hợp lệ, SRID 4326. `ZoneCode` chuẩn hóa in hoa, duy nhất trong vườn.
- [ ] TC-02: Cập nhật `ZonePolygon` từ chối nếu đa giác mới không chứa toàn bộ `PlantingRows` hiện hữu của Zone (`UC-034 alt 1.1`, `GBR-35`).
- [ ] TC-03: Xóa `Zone` bị từ chối ở tầng nghiệp vụ khi Zone còn `PlantingRows` hoặc có bất kỳ lịch sử liên kết nào (`GBR-13`, `UC-034 alt 1.2`).
- [ ] TC-04: Entity `PlantingRow` xác thực `RowLineGeometry` là `LineString` hợp lệ, SRID 4326, tối thiểu 2 điểm. `RowCode` chuẩn hóa in hoa, duy nhất trong Zone.
- [ ] TC-05: Cập nhật `RowLineGeometry` bảo toàn `Row membership` cho các `PlantPositions` hiện hữu (`UC-035 alt 1.1`, `GBR-39`). Xóa Row bị từ chối ở tầng nghiệp vụ khi còn `PlantPositions` (`GBR-13`, `GBR-35`).
- [ ] TC-06: Entity `PlantPosition` xác thực `PositionCode` kiểu int dương (`PositionCode > 0`), toạ độ `Coordinates` là Point SRID 4326. Định danh vị trí ổn định khi cây bị thay thế (`GBR-36`).
- [ ] TC-07: Entity `Plant` xác thực `PlantingDate <= today`, `StatusEffectiveDate >= PlantingDate` và `<= today`. Khởi tạo mặc định `LifecycleStatus = 'Active'`.
- [ ] TC-08: Thay cây khi cây cũ Active: Chuyển cây cũ sang `Removed`/`Ended`, cập nhật `StatusEffectiveDate` và `StatusReason`, giữ nguyên bản ghi; tạo cây mới liên kết `ReplacesPlantId = oldPlant.Id`, có `PlantingDate >= oldPlant.StatusEffectiveDate` và `<= today` (`UC-040`, `GBR-38`).
- [ ] TC-09: Thay cây khi cây cũ đã terminal (`Dead`/`Removed`/`Ended`): Không kết thúc lại cây cũ, giữ nguyên trạng thái/ngày/lý do cũ; chỉ tạo cây mới liên kết `ReplacesPlantId = oldPlant.Id`, có `PlantingDate >= oldPlant.StatusEffectiveDate` của cây cũ (`UC-040 alt flow 1.1`).
- [ ] TC-10: Filtered Unique Index `UQ_Plants_ActivePlant_Per_Position` trên SQL Server cho phép nhiều bản ghi cây kết thúc (`Dead`/`Removed`/`Ended`) tại cùng một vị trí, nhưng chặn đứng ngay lập tức nếu chèn bản ghi cây thứ hai ở trạng thái `Active` (`GBR-37`).
- [ ] TC-11: Cấu hình ánh xạ EF Core 4 bảng khớp schema 4.5; Composite Unique Constraints trên `(MemberOrchardId, ZoneCode)`, `(ZoneId, RowCode)`, `(PlantingRowId, PositionCode)` hoạt động chính xác.
- [ ] TC-12: Khóa ngoại CASCADE vật lý từ Zone sang Row và Position; RESTRICT vật lý từ MemberOrchard sang Zone, Variety sang Plant, PlantPosition sang Plant; NO ACTION vật lý trên self-referencing FK `ReplacesPlantId` hoạt động chính xác trên SQL Server (bảo toàn tính toàn vẹn khi có cây tham chiếu; giải phóng liên kết tự động qua EF Core `ClientSetNull` khi các dependents được theo dõi trong ChangeTracker).
- [ ] TC-13: Spatial Index cho `Zones.ZonePolygon` theo ADR-020 được thiết lập qua migration tường minh kèm cấu hình Bounding Box `(xmin = 102.0, ymin = 8.0, xmax = 110.0, ymax = 24.0)` đã được Navigator duyệt kỹ thuật.

---

## 8. Ngoài phạm vi (Out of Scope)

> **Cập nhật 2026-10-29 (v1.1.0):** các mục dưới đây là ranh giới của Batch 2 và giữ nguyên. Riêng **UC-039 Change Plant
> Status** đã được triển khai ở tầng Application/API (Command, Handler, Controller, `openapi.json`, `API-CHANGELOG.md`) — xem
> **Mục 10**. **Cập nhật 2026-10-30 (v1.2.0):** **UC-040 Record Plant Replacement** cũng đã triển khai ở tầng Application/API —
> xem **Mục 11**. **Cập nhật 2026-10-30 (v1.4.0):** **UC-041 Explore Orchard Map** đã triển khai ở tầng Application/API (truy vấn
> bản đồ GeoJSON, chỉ đọc) — xem **Mục 12**; gạch đầu dòng "KHÔNG xây dựng truy vấn GeoJSON bản đồ" dưới đây không còn áp dụng cho
> UC-041. **Cập nhật 2026-10-31 (v1.6.0):** **UC-042 Search and Locate Orchard Objects** đã triển khai ở tầng Application/API (tìm kiếm
> chỉ đọc, kết quả kèm GeoJSON) — xem **Mục 13**. **Cập nhật 2026-11-02 (v1.7.0):** **UC-043 View Plant Details and History** đã triển khai
> ở tầng Application/API (chi tiết và lịch sử cây, chỉ đọc) — xem **Mục 14**. UC-033–038 và UC-044 vẫn ngoài phạm vi cho tới khi có mục bổ
> sung tương ứng.

- KHÔNG tạo REST API Controllers, Endpoints hay Route HTTP cho phân hệ không gian vườn trong Đợt 2 — Lý do: Đợt 2 chỉ tập trung phạm vi cốt lõi Domain Model & Persistence (theo Mục 5.2 kế hoạch tổng thể); các API sẽ được xây dựng theo Feature SPEC độc lập tiếp theo.
- KHÔNG khai báo Command / Query MediatR, DTOs hay AutoMapper cho `UC-033` đến `UC-044` trong Đợt 2 — Lý do: Hoãn (deferred) cho tầng Application của các đợt phát triển tính năng use case.
- KHÔNG thay đổi hợp đồng API hiện hành, không cập nhật `openapi.json` hay `API-CHANGELOG.md` — Lý do: Đợt 2 chưa mở public contract mới.
- KHÔNG hiện thực thuật toán nội suy toạ độ cây tự động dọc theo đường luống (`UC-036 step 4`) — Lý do: Tách thuật toán trắc địa/hình học ra khỏi phạm vi schema/persistence, chuyển sang tầng Application service khi use case `UC-036` được triển khai.
- KHÔNG xây dựng truy vấn GeoJSON bản đồ, tổng hợp không gian (`UC-041–UC-044`) hay tích hợp Frontend Map UI — Lý do: Thuộc phân hệ giao diện người dùng và báo cáo bản đồ ở đợt sau.
- KHÔNG sửa đổi mã nguồn Đợt 1 (`src/Domain/Entities/MemberOrchard.cs`) để kiểm tra `MemberOrchard.Boundary` chứa mọi Zone (`UC-033:428`) — Lý do: Đợt 1 đã nghiệm thu, nghĩa vụ kiểm tra Boundary mới chứa mọi Zone được hoãn (deferred) để thực hiện tại Application layer khi use case `UC-033` được triển khai.
- KHÔNG tự ý thay đổi cấu hình khóa ngoại vật lý (FK) hay đổi cơ chế cascading đã được phê duyệt tại mô hình 4.5.
- KHÔNG xây dựng cơ chế giao dịch đồng thời liên hàng/liên bảng (concurrency orchestration chống race condition / phantom overlap) cho kiểm tra topology trong Đợt 2 (hoãn từ Q3 per Duyệt Navigator 2026-10-22) — Lý do: Batch 2 giữ nguyên toàn bộ các quy tắc tiền kiểm / logic hình học (Zone nằm trong ranh giới vườn, Row nằm trong Zone, Position nằm trong Zone, các Zone không đè lấn nhau theo các AC hiện hành) và bảo vệ xung đột cập nhật cùng hàng qua `RowVersion` + CHECK constraints đơn hàng. Nghĩa vụ điều phối giao dịch (orchestration) bảo đảm đồng thời chống xung đột chèn đè chéo liên hàng (phantom overlap giữa các giao dịch độc lập) được hoãn (deferred) cho tầng Application khi triển khai CQRS Command Handlers; không tiền định một cơ chế khóa cụ thể (như khóa theo MemberOrchardId hay Serializable) khi chưa được duyệt/kiểm chứng.
- KHÔNG định nghĩa diễn giải nghiệp vụ chi tiết, nhãn UI, phân loại lý do kết thúc hay xây dựng wizard/import UI cho trạng thái `Ended` trong Đợt 2 (hoãn từ Q2 per Duyệt Navigator 2026-10-22) — Lý do: Batch 2 lưu giữ nhãn terminal schema `Ended` (bắt buộc có `StatusReason`) và cung cấp 2 factory methods kỹ thuật (`Plant.Create` và `Plant.CreateHistorical`); việc phân loại chi tiết nguyên nhân, diễn giải nghiệp vụ sâu hay wizard giao diện thuộc phạm vi use case ở tầng Application và sẽ được xem xét nếu có yêu cầu trong các feature tương ứng.
- KHÔNG đánh spatial index cho `PlantingRows.RowLineGeometry` và `PlantPositions.Coordinates` trong Đợt 2 (hoãn từ Q4 per Duyệt Navigator 2026-10-22) — Lý do: Tuân thủ nghiêm ngặt phạm vi phê duyệt của ADR-020:35–37, chỉ thiết lập 2 spatial index trên đa giác (`Zones.ZonePolygon` và `MemberOrchards.Boundary`). Việc đánh index bổ sung cho LineString và Point sẽ được đánh giá lại khi có dữ liệu thật, mô hình tải và benchmark thực tế.
- KHÔNG xây dựng CQRS Handlers hay API Controllers cho Thực thể `Plant` trong Đợt 2 (hoãn từ Q1 per Duyệt Navigator 2026-10-22) — Lý do: Batch 2 định vị `Plant` là Aggregate Root độc lập có `IPlantRepository` riêng để phục vụ schema, mapping và migration; toàn bộ use case logic và endpoint quản lý cây trồng được hoãn sang các Feature SPEC độc lập tiếp theo.

---

## 9. Câu hỏi chưa giải quyết (Open Questions — Đã chốt cho phạm vi Batch 2)

> ℹ️ **Hiện trạng xem xét & Quyết định kỹ thuật (Duyệt Navigator 2026-10-22):**  
> Căn cứ chỉ đạo ưu tiên hoàn tất Batch 2 của Người dùng ("Hiện tại cứ cho làm hết batch 2 đi") và quyết định kỹ thuật tại Duyệt Navigator ngày 2026-10-22 (`BE-domain-batch2-decisions-2026-10-22.md`), toàn bộ 4 nhóm câu hỏi (Q1–Q4) dưới đây **ĐÃ ĐƯỢC CHỐT CHO PHẠM VI BATCH 2** (Domain Model & Persistence scaffold). Toàn bộ các nghĩa vụ, nghiệp vụ chi tiết hay cơ chế đồng thời vượt ngoài phạm vi scaffold đã được chuyển giao vào Mục 8 Ngoài phạm vi (Out of Scope). Tài liệu SPEC giữ trạng thái `DRAFT` (version `0.1`) chờ Navigator review bản ghi live trước khi cấp quyền triển khai chính thức.

- [x] **Q1: Ranh giới Aggregate Root của Thực thể `Plant` (ĐÃ CHỐT CHO PHẠM VI BATCH 2):**
  - *Quyết định kỹ thuật (Duyệt Navigator 2026-10-22):*
    - Định vị `Plant` là một **Aggregate Root độc lập** (`BaseEntity<Guid>`) có `IPlantRepository` riêng để quản lý invariants vòng đời và thay thế cây độc lập với cụm `Zone`. `PlantPosition` chỉ đóng vai trò tọa độ cố định gắn với Luống.
    - Không nhận triệt tiêu mọi concurrency conflict; thao tác thay thế cây (`ReplacePlant`) giữa 2 bản ghi cây cũ và cây mới bắt buộc phải bảo đảm tính nguyên tử giao dịch (transactional atomicity) trong cùng một Unit of Work.
    - Toàn bộ CQRS Command/Query Handlers và API Controllers của `Plant` được hoãn ra Mục 8 Ngoài phạm vi (Out of Scope).
  - *Căn cứ:* Clean Architecture (ADR-001, ADR-001b, ADR-014), `conceptual:346–351`, `GBR-36`, `GBR-40`, Duyệt Navigator 2026-10-22.

- [x] **Q2: Khởi tạo Kỹ thuật 2 Factory, Invariant Ngày và Nhãn Terminal `Ended` của `Plant` (ĐÃ CHỐT CHO PHẠM VI BATCH 2):**
  - *Quyết định kỹ thuật (Duyệt Navigator 2026-10-22):*
    - **Hai factory methods nội bộ Domain Entity `Plant`:** Duyệt 2 factory methods kỹ thuật như lựa chọn tổ chức API nội bộ Domain (không mở use case/API mới):
      1. `Plant.Create(...)`: Mặc định `LifecycleStatus = Active`, `StatusEffectiveDate = PlantingDate`, bảo đảm `PlantingDate <= today`.
      2. `Plant.CreateHistorical(...)`: Tiếp nhận `initialStatus` bất kỳ trong bộ 4 trạng thái schema (`Active`, `Dead`, `Removed`, `Ended`), cho phép `StatusEffectiveDate` tường minh khác ngày trồng; bắt buộc có `StatusReason` nếu `initialStatus != Active`.
    - **Ràng buộc ngày độc lập:** Cả hai factory methods bắt buộc tuân thủ 3 ràng buộc ngày độc lập: `PlantingDate <= today`, `PlantingDate <= StatusEffectiveDate`, và `StatusEffectiveDate <= today`. Trạng thái ngoài bộ 4 bị từ chối.
    - **Nhãn Terminal `Ended`:** Giữ nguyên enum 4 trạng thái theo schema 4.5 (`Active`, `Dead`, `Removed`, `Ended`); `Ended` là nhãn terminal theo schema, chuyển sang `Ended` bắt buộc có `StatusReason`. Không đồng nhất `Ended` với "ngưng theo dõi", không tự diễn giải nguyên nhân tự nhiên, không cho phép chuyển từ terminal sang Active hoặc giữa các terminal.
    - Diễn giải nghiệp vụ chi tiết, nhãn UI và phân loại lý do `Ended` được chuyển giao ra Mục 8 Ngoài phạm vi (Out of Scope).
  - *Căn cứ:* Mô hình vật lý 4.5:396, `conceptual:348`, `conceptual:350`, `uc-specifications.md:473–476,498–500,510–512`, Duyệt Navigator 2026-10-22.

- [x] **Q3: Cơ chế Bảo đảm Toàn vẹn Concurrency cho Topology Liên hàng / Liên bảng (ĐÃ CHỐT CHO PHẠM VI BATCH 2):**
  - *Quyết định kỹ thuật (Duyệt Navigator 2026-10-22):*
    - **Ranh giới bảo vệ Batch 2:** Giữ nguyên các quy tắc tiền kiểm / logic hình học và các tiêu chí nghiệm thu hiện có của Batch 2 (`Zone` nằm trong `MemberOrchard.Boundary`, `PlantingRow` nằm trong `ZonePolygon`, `PlantPosition` nằm trong `ZonePolygon`, các `Zone` không đè lấn nhau theo TC-01, TC-02, TC-04, TC-05, TC-06). CHECK constraints SQL Server đơn hàng bảo đảm tính hợp lệ hình học cục bộ (`STIsValid() == 1`, `STSrid == 4326`, `PositionCode > 0`). Cột `RowVersion` (Timestamp) cấu hình trên toàn bộ các bảng không gian (`MemberOrchards`, `Zones`, `PlantingRows`, `PlantPositions`) để kiểm soát xung đột cập nhật cạnh tranh trên cùng một bản ghi (lost update prevention).
    - **Giới hạn bảo vệ của RowVersion:** Xác nhận rõ `RowVersion` KHÔNG bảo vệ được race condition giữa hai transaction chèn chéo liên hàng (phantom overlap: 2 transaction cùng đọc tập Zone cũ, cùng thấy không overlap, rồi cùng commit chèn 2 Zone có Id khác nhau đè lấn nhau; `RowVersion` không xung đột vì là 2 hàng độc lập).
    - **Nghĩa vụ hoãn lại (Deferred):** Đóng câu hỏi cho **phạm vi Batch 2**. Chỉ hoãn việc điều phối giao dịch bảo đảm đồng thời liên hàng/liên bảng (concurrency orchestration chống phantom overlap) vào Mục 8 Ngoài phạm vi (Out of Scope) cho tầng Application khi triển khai CQRS Command Handlers; không đưa các quy tắc tiền kiểm hình học ra ngoài phạm vi Batch 2, và không tiền định một cơ chế khóa cụ thể (như khóa theo MemberOrchardId hay Serializable) khi chưa được duyệt/kiểm chứng.
  - *Căn cứ:* ADR-020, `sqlserver.md`, `GBR-34`, `GBR-35`, `GBR-39`, `UC-033–036`, Duyệt Navigator 2026-10-22.

- [x] **Q4: Phạm vi Spatial Index Bổ sung và Cấu hình Bounding Box SQL Server (ĐÃ CHỐT CHO PHẠM VI BATCH 2):**
  - *Quyết định kỹ thuật (Duyệt Navigator 2026-10-22):*
    - **Phạm vi Spatial Index:** Tuân thủ nghiêm ngặt ADR-020:35–37, chỉ tạo 2 Spatial Indexes trên đa giác:
      1. `SI_Zones_ZonePolygon` trên `Zones(ZonePolygon)`.
      2. (Nếu migration Đợt 1 chưa tạo) `SI_MemberOrchards_Boundary` trên `MemberOrchards(Boundary)` (sử dụng tên cột live `Boundary` trong codebase).
      - Hoãn lại (deferred) spatial index cho `PlantingRows.RowLineGeometry` và `PlantPositions.Coordinates` vào Mục 8 Ngoài phạm vi.
    - **Cấu hình Bounding Box đã duyệt:** `BOUNDING_BOX = (xmin = 102.0, ymin = 8.0, xmax = 110.0, ymax = 24.0)` theo quy ước ứng dụng `X = Longitude, Y = Latitude`.
    - **Căn cứ số liệu & Suy luận kỹ thuật (ghi tách biệt rõ ràng):**
      - *Nguồn công khai:* Trang chuẩn EPSG https://epsg.io/4756 (VN-2000, area of use: "Vietnam - onshore") công bố WGS84 bounds: **west=102.14, south=8.33, east=109.53, north=23.4**. Đây là bounding rectangle phạm vi sử dụng CRS trên đất liền, không phải khảo sát ranh giới lãnh thổ chi tiết hay phạm vi HTX.
      - *Phép làm tròn kỹ thuật của Navigator:* Navigator chọn làm tròn bảo thủ ra ngoài từng cận tới độ nguyên: `floor(102.14) = 102`, `floor(8.33) = 8`, `ceil(109.53) = 110`, `ceil(23.4) = 24`. Đây là quyết định kỹ thuật của Navigator cho cấu hình index bảo thủ giai đoạn scaffold, không phải 4 số do EPSG hay người dùng chỉ định cho HQSCare.
      - *Bối cảnh địa bàn tham chiếu:* Dựa trên thông tin nền dự án (Hoa Quả Sơn – Nhà vườn Hữu Luật, TDP Bồng Xẻ, phường Chũ, Bắc Ninh, vùng Lục Ngạn cũ / HTX Thanh Hải), việc sử dụng vùng tham chiếu rộng hơn địa bàn Chũ giúp ứng dụng có cấu hình index bao quát mà không phải tự suy đoán box hẹp từ địa chỉ một nhà vườn khi chưa có polygons thực tế.
      - *Không chuyển hệ tọa độ:* Dữ liệu HQSCare vẫn lưu trữ theo kiểu `geometry` **SRID 4326**, `X = Longitude, Y = Latitude` theo ADR-020. Không gán SRID 4756 hay thêm chuyển đổi VN-2000.
      - *Bản chất Bounding Box & Cơ chế Cell 0:* Bounding Box là không gian hữu hạn phân mảnh lưới của spatial index (`GEOMETRY_GRID`), **KHÔNG phải là CHECK constraint hay validation nghiệp vụ** cấm dữ liệu ngoài box. Dữ liệu ngoài box được SQL Server đưa vào root cell (cell 0), có độ phân giải và khả năng lọc thô hơn; optimizer tự quyết định sử dụng index theo cost. Không nhận box bao phủ toàn lãnh thổ/biển đảo hay ranh giới HTX; không cam kết hiệu năng khi chưa có benchmark.
    - **Cú pháp DDL migration chính thức:**
      ```sql
      CREATE SPATIAL INDEX [SI_Zones_ZonePolygon] ON [Zones]([ZonePolygon])
      USING GEOMETRY_GRID
      WITH (
          BOUNDING_BOX = (xmin = 102.0, ymin = 8.0, xmax = 110.0, ymax = 24.0),
          GRIDS = (LEVEL_1 = MEDIUM, LEVEL_2 = MEDIUM, LEVEL_3 = MEDIUM, LEVEL_4 = MEDIUM),
          CELLS_PER_OBJECT = 16
      );
      ```
      Cú pháp Rollback (Down):
      ```sql
      DROP INDEX [SI_Zones_ZonePolygon] ON [Zones];
      ```
  - *Căn cứ:* ADR-020:35–37, Microsoft Learn Spatial Indexes Overview, EPSG:4756 WGS84 bounds, Duyệt Navigator 2026-10-22.

---

## 10. Bổ sung tầng Application/API — UC-039 Change Plant Status (v1.1.0, 2026-10-29)

> Trạng thái mục này: **đã triển khai và kiểm chứng** trên branch `feat/uc39-change-plant-status` (plan
> `.sdd/plans/2026-10-29-uc39-change-plant-status.md`). Quyết định nghiệp vụ do người phụ trách UC-039–043 chốt ngày
> 2026-10-29; chờ reviewer của nhóm xác nhận khi review PR.

### 10.1 Bối cảnh & lý do bổ sung

- UC-039 (Report-3 mục II.1.39; sequence diagram "Sq - Change Plant Status") là use case đầu tiên mở API cho phân hệ cây trồng.
  Batch 2 (Mục 1–9) đã có Domain (`Plant.EndPlant`) và Persistence; mục này mô tả phần Application/API được thêm.
- Người phụ trách quyết định làm UC-039 trước rồi cập nhật SPEC, vì UC-040 (thay cây) và UC-043 (chi tiết cây) dùng lại phần
  lớn hạ tầng của UC-039 (kiểm tra chủ sở hữu, ghi `ChangeHistory`, "hôm nay" theo giờ VN).

### 10.2 Actor & quyền

- Chỉ **Chủ vườn (`OrchardOwner`)**. Đại diện HTX (`CooperativeRepresentative`) nhận 403.
- Chủ sở hữu xác định qua chuỗi không gian `Plant → PlantPosition → PlantingRow → Zone → MemberOrchard.OwnerId`
  (`GBR-04`, `GBR-34`); `Plant` không có cột vườn. Cây của vườn khác **hoặc** không tồn tại đều trả 404 (`.rules/auth.md`).

### 10.3 Yêu cầu chức năng (EARS)

- WHEN Chủ vườn gửi yêu cầu đổi trạng thái một cây `Active` của vườn mình với `newStatus` ∈ {`Dead`, `Removed`},
  `effectiveDate` và `reason`, THE hệ thống SHALL chuyển cây sang trạng thái đó qua `Plant.EndPlant`, lưu `StatusEffectiveDate`,
  `StatusReason`, giải phóng vị trí cho cây mới (`GBR-37`), và ghi **một** bản ghi `ChangeHistory` trong **cùng transaction**
  (`EntityType = "Plant"`, `Action = "StatusChange"`, `ChangedFields = "LifecycleStatus,StatusEffectiveDate,StatusReason"`,
  `OldValues`/`NewValues` là JSON `{ lifecycleStatus, statusEffectiveDate }`, `Reason`, `ChangedBy` = người gọi lấy từ JWT,
  `ActorType = User`, `ChangedAt` = UTC) (`GBR-13`, ADR-021).
- WHERE cây còn task chăm sóc/khắc phục **đang mở** nhắm thẳng vào cây (`TargetPlantId` hoặc `TargetPlants`; trạng thái
  `Scheduled`, `InProgress`, `Completed` chưa `Verified`) mà `confirmedOpenTasksVersion` của request (thiếu/`null` cũng tính)
  **khác phiên bản hiện tại** của tập task đó, THE hệ thống SHALL từ chối với 409 `Plant.OpenTasksNotConfirmed` và không đổi cây
  (UC-039 alt 4.1). 409 kèm `openTasks` (tối đa 100 task đầu tiên, sắp theo `executionDate` rồi `id`), `openTaskCount` (tổng số
  task đang mở) và `openTasksVersion`. Task cấp Row/Zone không tính. (Sửa đổi 1.5.0; bản 1.3.0 dùng danh sách id
  `confirmedOpenTaskIds` tối đa 500 phần tử nên cây có hơn 500 task không bao giờ xác nhận xong.)
- Phiên bản = SHA-256 của danh sách id **mọi** task đang mở của cây, sắp tăng dần, nối bằng dấu phẩy, tính trong SQL
  (`HASHBYTES` + `STRING_AGG` trên `varchar(max)`), trả 64 ký tự hex HOA; cây không còn task đang mở → phiên bản `null`. Đích của
  `CareTask` chỉ gán lúc tạo và task `Verified`/`Cancelled` không mở lại, nên tập task đang mở chỉ đổi khi tạo hoặc đóng task — task
  tạo (hoặc đóng) sau lúc cảnh báo làm phiên bản đổi và phải được xác nhận lại.
- WHEN `confirmedOpenTasksVersion` trùng phiên bản hiện tại (so khớp chính xác), hoặc cây không còn task đang mở, THE hệ thống SHALL
  đổi trạng thái cây và **giữ nguyên** các task.
- WHERE `confirmedOpenTasksVersion` dài hơn 64 ký tự, THE hệ thống SHALL từ chối với 400 `Plant.ConfirmedOpenTasksVersion.TooLong`.
- WHERE vườn sở hữu cây ở trạng thái `Inactive`, THE hệ thống SHALL từ chối với 409 `MemberOrchard.OrchardInactive`.
- WHERE cây đã ở trạng thái kết thúc (`Dead`/`Removed`/`Ended`), THE hệ thống SHALL từ chối với 409
  `Plant.CannotChangeTerminalPlant` (không tra task).
- WHERE `effectiveDate` trước `PlantingDate`, hoặc sau "hôm nay" tính theo giờ Việt Nam (`Asia/Ho_Chi_Minh`, ADR-010), THE hệ
  thống SHALL từ chối với 400 `Plant.StatusEffectiveDateBeforePlantingDate` / `Plant.StatusEffectiveDateInFuture` (kiểm ở Domain).
- WHERE thiếu `newStatus`/`effectiveDate`/`reason`, `reason` > 500 ký tự, hoặc `newStatus` ∉ {`Dead`, `Removed`}, THE hệ thống
  SHALL từ chối với 400 và mã validation 3 đoạn (ADR-016).

### 10.4 Hợp đồng API

- `POST /api/plants/{id}/status-changes` — operationId `Plants_ChangeStatus`; body
  `{ newStatus, effectiveDate (yyyy-MM-dd), reason, confirmedOpenTasksVersion? (string | null, ≤ 64 ký tự) }`; thành công **200**
  body rỗng. (Trước 1.3.0 là cờ `confirmOpenTasks`; 1.3.0 là `confirmedOpenTaskIds` — đều đã bỏ.)
- Mã lỗi: 400 (`Plant.Id.Required`, `Plant.NewStatus.Required`, `Plant.NewStatus.InvalidValue`, `Plant.EffectiveDate.Required`,
  `Plant.Reason.Required`, `Plant.Reason.TooLong`, `Plant.ConfirmedOpenTasksVersion.TooLong`, `Plant.StatusEffectiveDateBeforePlantingDate`,
  `Plant.StatusEffectiveDateInFuture`), 401, 403, 404 `Plant.NotFound`, 409 (`Plant.CannotChangeTerminalPlant`,
  `Plant.OpenTasksNotConfirmed`, `MemberOrchard.OrchardInactive`, `Common.ConcurrencyConflict`), 415.
- Extension của 409 `Plant.OpenTasksNotConfirmed`: `openTasks` (`{ id, taskType, targetScope, status, executionDate }`),
  `openTaskCount` (số nguyên), `openTasksVersion` (chuỗi) — mô tả chi tiết trong `API-CHANGELOG.md` (2026-10-29, 2026-10-31); không
  thêm vào schema `ProblemDetails` dùng chung.

### 10.5 Thành phần đã thêm

| Tầng | Thành phần |
| --- | --- |
| Domain | `PlantErrors.OpenTasksNotConfirmed`, `MemberOrchardErrors.OrchardInactive`; `IChangeHistoryRepository`; `IMemberOrchardRepository.GetByPlantIdAsync` |
| Application | `ChangePlantStatusCommand` + `Validator` + `Handler`; `PlantValidationCodes` (6 mã); `IPlantQueries.GetOpenTasksTargetingPlantAsync` + `PlantOpenTaskDto` (1.5.0: thay bằng `GetOpenTasksSnapshotAsync(plantId)` trả `PlantOpenTasksSnapshotDto(OpenTaskCount, Version, Tasks)` — phiên bản tính trong SQL, tối đa 100 task; hằng `OpenTaskConfirmation.VersionLength = 64` và mã `Plant.ConfirmedOpenTasksVersion.TooLong`; bản 1.3.0 `GetUnconfirmedOpenTasksTargetingPlantAsync` + tối đa 500 id đã bỏ); `OpenTasksNotConfirmedError` (1.5.0: thêm `OpenTaskCount`, `OpenTasksVersion`); `VietnamTime.GetVietnamToday` (hằng múi giờ dùng chung) |
| Infrastructure | `ChangeHistoryRepository`; `MemberOrchardRepository.GetByPlantIdAsync`; `PlantRepository` implement thêm `IPlantQueries`; đăng ký DI |
| Api | `PlantsController.ChangeStatusAsync`, `ChangePlantStatusRequest`; `ResultExtensions` thêm extension `openTasks` (1.5.0: thêm `openTaskCount`, `openTasksVersion`); mapping lỗi trong `OpenApiErrorMappingRegistry` |

Không có migration mới (bảng `ChangeHistories` và cột của `Plants` đã có từ trước).

### 10.6 Tiêu chí nghiệm thu UC-039 và test

| # | Tiêu chí | Test |
| --- | --- | --- |
| TC-39-01 | Chủ vườn đổi cây sang `Dead`: 200, DB lưu trạng thái/ngày/lý do và đúng 1 `ChangeHistory` | `ChangeStatus_WhenOwnerMarksPlantDead_Returns200AndPersistsStatusAndHistory` (integration); `Handle_WhenNoOpenTasks_EndsPlantAsDeadAndRecordsChangeHistory` (unit) |
| TC-39-02 | Sau khi kết thúc, tạo được cây `Active` mới tại cùng vị trí (`GBR-37`) | `ChangeStatus_AfterPlantEnded_AllowsNewActivePlantAtSamePosition` |
| TC-39-03 | Cây của vườn khác / không tồn tại → 404 | `ChangeStatus_WhenPlantBelongsToAnotherOwner_Returns404`, `ChangeStatus_WhenPlantDoesNotExist_Returns404`; unit tương ứng; kiểm thử đột biến bỏ điều kiện chủ sở hữu → test đỏ |
| TC-39-04 | Không token → 401; role khác → 403 | `ChangeStatus_WithoutToken_Returns401`, `ChangeStatus_WhenCallerIsCooperativeRepresentative_Returns403`; kiểm thử đột biến nới role → test đỏ |
| TC-39-05 | Cây đã kết thúc → 409; vườn Inactive → 409 | `ChangeStatus_WhenPlantAlreadyEnded_Returns409CannotChangeTerminalPlant`, `ChangeStatus_WhenOrchardInactive_Returns409OrchardInactive` |
| TC-39-06 | Task đang mở chưa xác nhận → 409 kèm `openTasks`, `openTaskCount`, `openTasksVersion`; gửi lại đúng `openTasksVersion` → 200, task giữ nguyên | `ChangeStatus_WhenOpenTaskAndNotConfirmed_Returns409WithOpenTasks`, `ChangeStatus_WhenOpenTaskAndConfirmed_Returns200AndKeepsTask`; `Handle_WhenConfirmedVersionMatches_EndsPlant`, `Handle_WhenVersionSentButNoOpenTasks_EndsPlant` (unit); `PlantOpenTasksSnapshotIntegrationTests` (7 test, gồm 501 task và task `SpecificPlants`) |
| TC-39-07 | Ngày hiệu lực trước ngày trồng / sau hôm nay giờ VN → 400 (kể cả biên UTC/UTC+7) | `ChangeStatus_WhenEffectiveDateBeforePlantingDate_Returns400`, `ChangeStatus_WhenEffectiveDateInFuture_Returns400`, `Handle_WhenEffectiveDateIsVietnamTodayButUtcYesterday_Succeeds`, `VietnamTimeTests` |
| TC-39-08 | Thiếu/sai trường → 400 mã 3 đoạn; `Ended`/`Active` bị từ chối | `ChangePlantStatusCommandValidatorTests` (13 ca + 3 ca `confirmedOpenTasksVersion` ở 1.5.0), `ChangeStatus_WhenReasonMissing_Returns400ReasonRequired`, `ChangeStatus_WhenNewStatusEnded_Returns400InvalidValue` |
| TC-39-09 | Task tạo sau lúc cảnh báo → phiên bản đổi → 409 với `openTaskCount`/`openTasksVersion` mới, cây không đổi; gửi phiên bản mới → 200 (1.5.0) | `ChangeStatus_WhenTaskCreatedAfterWarning_Returns409WithNewVersion` (integration, các request riêng); `Handle_WhenTaskCreatedAfterWarning_ReturnsOpenTasksNotConfirmedWithNewVersion` (unit) |
| TC-39-10 | Cây có 501 task đang mở: 409 với `openTaskCount` = 501 và 100 phần tử `openTasks`; gửi `openTasksVersion` → 200, 501 task giữ nguyên (1.5.0) | `ChangeStatus_WhenMoreThan500OpenTasks_ConfirmsWithVersionAndReturns200` |

### 10.7 Độ lệch so với thiết kế (Report-3, drawio "fixed") — đã chốt 2026-10-29

1. **Trạng thái cây:** class diagram có `PlantStatus {Active, Dead, RemovedEnded}`; code/DB giữ 4 giá trị (Mục 5, không
   migration). API UC-039 chỉ nhận `Dead`/`Removed`; "Removed/Ended" trên giao diện gửi `Removed`. Diagram sẽ cập nhật theo code.
2. **Tên gọi:** diagram `ChangeStatus`/`StatusDate`/`PlantErrors.PlantingBeforeEnd` → code `EndPlant`/`StatusEffectiveDate`/
   `ReplacementPlantingDateBeforeOldPlantEffectiveDate`; query task đặt ở `IPlantQueries` (không phải `ICareTaskQueries`) để
   không đụng feature CareTask của thành viên khác. Diagram sẽ cập nhật theo code.
3. **Mã HTTP:** sequence diagram trả 409 cho "ngày trước ngày trồng"; code trả 400 (lỗi Validation của Domain).
4. **Bổ sung so với thiết kế:** kiểm tra chủ sở hữu + 404, chặn vườn Inactive, ghi `ChangeHistory`, danh sách `openTasks` trong
   409 (`CareTask` không có trường tiêu đề → trả `taskType`/`targetScope`/`status`/`executionDate`).

### 10.8 Còn mở / việc tiếp theo

- `rowVersion` chưa nhận từ client ở UC-039 (chưa API nào trả `rowVersion` của cây). **Sửa đổi 1.3.0:** bỏ nhận định "rủi ro ghi đè
  thấp". Thao tác trên một cây đã đổi bị chặn nhờ id cây trên route + 409 `Plant.CannotChangeTerminalPlant`, và ở UC-040 nhờ
  `currentPlantId` (§11.3) — **chỉ vì** `Plant` hiện chỉ đổi trạng thái một lần (`Active` → kết thúc, cây đã kết thúc không bị sửa
  nữa). Hai lần lưu đúng cùng lúc vẫn bị `RowVersion` phía server chặn (409 `Common.ConcurrencyConflict`).
  **Điều kiện cần giữ:** khi thêm bất kỳ thao tác nào sửa cây `Active` mà không kết thúc nó (vd. sửa giống/ghi chú ở UC-043), id cây
  không còn đủ để biết người dùng đang xem phiên bản nào → phải trả `rowVersion` trong DTO và nhận lại ở request (`.rules/api-contract.md`).
- Xác nhận task đang mở gắn với **phiên bản** của tập task người dùng đã xem (`confirmedOpenTasksVersion`, sửa đổi 1.5.0 — §10.3; bản 1.3.0 dùng danh sách id).
- ~~Cho UC-040/043: `PlantRepository.GetHistoryByPositionIdAsync` chỉ sắp theo `StatusEffectiveDate` — trùng ngày khi thay cây
  nên thứ tự không xác định; cần tiêu chí sắp xếp ổn định.~~ **Đã đóng ở v1.2.0** — xem §11.6.
- Lịch sử thu hoạch theo từng cây (UC-043) chưa liên kết được: `HarvestRecord` chỉ gắn Zone + mùa vụ.
- **Cập nhật 1.7.0 (§14):** DTO chi tiết cây đã trả `rowVersion`; việc nhận lại ở request UC-039/040 làm cùng UC-038 (§14.8). Thu hoạch
  theo cây vẫn không có — UC-043 trả `harvestHistoryAvailable = false`.

## 11. Bổ sung tầng Application/API — UC-040 Record Plant Replacement (v1.2.0, 2026-10-30)

> Trạng thái mục này: **đã triển khai và kiểm chứng** trên branch `feat/uc40-record-plant-replacement` (tách từ
> `feat/uc39-change-plant-status`; plan `.sdd/plans/2026-10-29-uc40-record-plant-replacement.md`). Quyết định nghiệp vụ do người
> phụ trách UC-039–043 chốt ngày 2026-10-29; chờ reviewer của nhóm xác nhận khi review PR.

### 11.1 Bối cảnh & lý do bổ sung

- UC-040 (Report-3 mục II.1.40; sequence diagram "Sq - Record Plant Replacement") cho Chủ vườn thay cây tại một vị trí: kết
  thúc cây cũ (nếu còn `Active`) mà không ghi đè bản ghi, và đăng ký cây mới là cây `Active` duy nhất của vị trí, liên kết với
  cây cũ (`GBR-13`, `GBR-36`, `GBR-37`, `GBR-38`).
- Nghiệp vụ Domain đã có và đã duyệt ở Batch 2: `Plant.ReplacePlant` với hai nhánh (Mục 3 "WHEN ghi nhận thay thế cây trồng",
  Mục 6, TC-08, TC-09). Mục này chỉ thêm tầng Application/API, dùng lại hạ tầng của UC-039 (Mục 10).

### 11.2 Actor & quyền

- Chỉ **Chủ vườn (`OrchardOwner`)**; role khác nhận 403.
- Chủ sở hữu xác định qua chuỗi `PlantPosition → PlantingRow → Zone → MemberOrchard.OwnerId` (`GBR-04`, `GBR-34`). Vị trí của
  vườn khác **hoặc** không tồn tại đều trả 404 `PlantPosition.NotFound` (`.rules/auth.md`).

### 11.3 Yêu cầu chức năng (EARS)

- WHEN Chủ vườn gửi yêu cầu thay cây tại một vị trí của vườn mình với `currentPlantId`, `varietyId`, `plantingDate` và (khi cần)
  `reason`, THE hệ thống SHALL lấy **cây gần nhất** của vị trí (§11.6), kiểm `currentPlantId` (gạch đầu dòng dưới) và gọi
  `Plant.ReplacePlant` với trạng thái kết thúc `Removed`:
  - Cây gần nhất đang `Active` (UC-040 Normal Flow): cây cũ chuyển `Removed`, `StatusEffectiveDate` = `plantingDate` của cây mới,
    `StatusReason` = `reason`; tạo cây mới `Active` tại cùng vị trí, `ReplacesPlantId` = cây cũ.
  - Cây gần nhất đã kết thúc (UC-040 alt 1.1): giữ nguyên trạng thái/ngày/lý do của cây cũ; chỉ tạo cây mới liên kết với cây đó;
    `reason` trong request bị bỏ qua.
- WHEN thay cây thành công, THE hệ thống SHALL ghi trong **cùng transaction** (ADR-021): một `ChangeHistory` cho cây mới
  (`EntityType = "Plant"`, `Action = "Create"`, `ChangedFields = "ReplacesPlantId,VarietyId,PlantingDate"`, `OldValues = null`,
  `NewValues` là JSON `{ replacesPlantId, varietyId, plantingDate }`, `Reason` = lý do khi cây cũ vừa được kết thúc, ngược lại
  null), và nếu cây cũ vừa được kết thúc thì thêm một `ChangeHistory` `StatusChange` cho cây cũ cùng dạng UC-039 (§10.3).
  `ChangedBy` = người gọi lấy từ JWT, `ActorType = User`, `ChangedAt` = UTC.
- WHERE vị trí chưa từng có cây, THE hệ thống SHALL từ chối với 409 `Plant.NoPlantToReplace` (cây đầu tiên đăng ký qua UC-037).
- WHERE `currentPlantId` (id cây `Active` người dùng đã thấy ở vị trí; FE luôn gửi trường này, `null` khi người dùng thấy vị trí
  không còn cây `Active`; server coi trường thiếu là `null`) khác cây `Active` hiện tại của vị trí — có giá trị khi vị trí không
  còn cây `Active`, hoặc `null` khi vị trí còn cây `Active` — THE hệ thống SHALL từ chối với 409 `Plant.CurrentPlantChanged` và
  không thay đổi gì (không kết thúc cây nào, không tạo cây, không ghi `ChangeHistory`, không tra task). Kiểm sau
  `Plant.NoPlantToReplace`. Id gửi lên không được tra trong DB, nên id không tồn tại hoặc thuộc vị trí/vườn khác cũng nhận mã này
  (không lộ sự tồn tại). (Sửa đổi 1.3.0.)

  | Vị trí hiện có | `currentPlantId` | Kết quả |
  | --- | --- | --- |
  | chưa từng có cây | bất kỳ | 409 `Plant.NoPlantToReplace` |
  | cây `Active` X | `X` | luồng chính (kiểm task của X, kết thúc X, tạo cây mới) |
  | cây `Active` X | khác X hoặc `null` | 409 `Plant.CurrentPlantChanged` |
  | chỉ cây đã kết thúc | `null` | alt 1.1 (liên kết cây kết thúc gần nhất; `reason` bị bỏ qua) |
  | chỉ cây đã kết thúc | có giá trị | 409 `Plant.CurrentPlantChanged` |
- WHERE `varietyId` không tồn tại, THE hệ thống SHALL từ chối với 404 `Variety.NotFound`; WHERE giống đã ngưng (`Inactive`), THE
  hệ thống SHALL từ chối với 409 `Variety.Inactive`.
- WHERE cây cũ đang `Active` còn task đang mở nhắm thẳng vào nó (định nghĩa như §10.3) mà `confirmedOpenTasksVersion` khác phiên bản
  hiện tại của tập task đó, THE hệ thống SHALL từ chối với 409 `Plant.OpenTasksNotConfirmed` kèm `openTasks`, `openTaskCount`,
  `openTasksVersion` và không thay đổi gì; khi phiên bản trùng, các task giữ nguyên. Cùng quy tắc phiên bản như §10.3 (sửa đổi
  1.5.0). Cây cũ đã kết thúc thì không tra task.
- WHERE vườn sở hữu vị trí ở trạng thái `Inactive`, THE hệ thống SHALL từ chối với 409 `MemberOrchard.OrchardInactive`.
- WHERE cây cũ đang `Active` mà thiếu `reason`, THE hệ thống SHALL từ chối với 400 `Plant.StatusReasonRequired`.
- WHERE `plantingDate` sau "hôm nay" theo giờ Việt Nam (ADR-010), THE hệ thống SHALL từ chối với 400 `Plant.PlantingDateInFuture`;
  WHERE `plantingDate` trước ngày trồng của cây cũ đang `Active`, hoặc trước ngày kết thúc của cây cũ đã kết thúc, THE hệ thống
  SHALL từ chối với 400 `Plant.StatusEffectiveDateBeforePlantingDate` / `Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate`
  (kiểm ở Domain).
- WHERE thiếu `varietyId`/`plantingDate`, `positionId` rỗng, `reason` > 500 ký tự hoặc `confirmedOpenTasksVersion` > 64 ký tự, THE
  hệ thống SHALL từ chối với 400 và mã validation 3 đoạn (ADR-016).
- **Sửa đổi 1.3.0 — tách hai trường hợp đồng thời** (bản 1.2.0 khẳng định "chỉ chấp nhận một" là sai với yêu cầu gửi lại từ một tab
  cũ: `RowVersion` không chặn được vì request đọc phiên bản mới nhất):
  - WHERE yêu cầu dựa trên dữ liệu đã cũ (tab khác đã thay cây, đã kết thúc cây qua UC-039, hoặc đã trồng cây vào vị trí trống), THE
    hệ thống SHALL từ chối với 409 `Plant.CurrentPlantChanged` theo bảng ở trên.
  - WHERE hai yêu cầu cùng `currentPlantId` lưu đúng cùng lúc, THE hệ thống SHALL chỉ chấp nhận một: bên lưu sau nhận 409
    `Common.ConcurrencyConflict` (cây cũ `Active`, theo `RowVersion`) hoặc `Common.UniqueConstraintViolation` (vị trí không còn cây
    `Active`, chặn bởi `UQ_Plants_ActivePlant_Per_Position`).

### 11.4 Hợp đồng API

- `POST /api/plants/positions/{positionId}/replacements` — operationId `Plants_Replace`; body
  `{ currentPlantId (uuid | null), varietyId, plantingDate (yyyy-MM-dd), reason?, confirmedOpenTasksVersion? (string | null) }`;
  thành công **201**, body `{ id }` (id cây mới), header `Location: /api/plants/{id}` (endpoint GET chi tiết cây sẽ có ở UC-043).
  `required` trong OpenAPI: `currentPlantId`, `varietyId`, `plantingDate` — `reason` tuỳ chọn vì chỉ bắt buộc khi cây cũ còn
  `Active` (kiểm ở Domain, 400 `Plant.StatusReasonRequired`); `currentPlantId` bắt buộc có mặt (FE luôn gửi, có thể `null`).
  (Trước 1.3.0: không có `currentPlantId`, xác nhận task bằng cờ `confirmOpenTasks`; 1.3.0: `confirmedOpenTaskIds` — đã bỏ ở 1.5.0.)
- Mã lỗi: 400 (`Plant.PlantPositionId.Required`, `Plant.VarietyId.Required`, `Plant.PlantingDate.Required`, `Plant.Reason.TooLong`,
  `Plant.ConfirmedOpenTasksVersion.TooLong`, `Plant.PlantingDateInFuture`, `Plant.StatusReasonRequired`,
  `Plant.StatusEffectiveDateBeforePlantingDate`, `Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate`), 401, 403, 404
  (`PlantPosition.NotFound`, `Variety.NotFound`), 409 (`Plant.NoPlantToReplace`, `Plant.CurrentPlantChanged`, `Variety.Inactive`,
  `Plant.OpenTasksNotConfirmed`, `MemberOrchard.OrchardInactive`, `Common.ConcurrencyConflict`, `Common.UniqueConstraintViolation`),
  415. Chi tiết trong `API-CHANGELOG.md` (hai entry 2026-10-30 và entry 2026-10-31).

### 11.5 Thành phần đã thêm

| Tầng | Thành phần |
| --- | --- |
| Domain | `PlantErrors.NoPlantToReplace`, `VarietyErrors.Inactive`, `PlantErrors.CurrentPlantChanged` (1.3.0); `IMemberOrchardRepository.GetByPlantPositionIdAsync`; `IPlantRepository.GetLatestByPositionIdAsync` |
| Application | `ReplacePlantCommand` (1.3.0: `CurrentPlantId`; 1.5.0: `ConfirmedOpenTasksVersion` thay `ConfirmedOpenTaskIds`) + `Validator` + `Handler`; `ReplacePlantResponseDto`; `PlantValidationCodes` (+3 mã; 1.3.0: +`ConfirmedOpenTaskIdsTooLong`, 1.5.0 đổi thành `ConfirmedOpenTasksVersionTooLong`); `IPlantQueries.GetVarietyStatusAsync`; `PlantChangeHistory` (hằng action, danh sách trường, JSON dùng chung cho UC-039 và UC-040) |
| Infrastructure | `MemberOrchardRepository.GetByPlantPositionIdAsync`; `PlantRepository`: `GetLatestByPositionIdAsync`, `GetVarietyStatusAsync`, thứ tự lịch sử mới (§11.6) |
| Api | `PlantsController.ReplaceAsync`, `ReplacePlantRequest` (1.5.0: `Reason` mặc định `null` nên không `required` trong OpenAPI); mapping lỗi trong `OpenApiErrorMappingRegistry` |

Không có migration mới.

### 11.6 Thứ tự lịch sử cây theo vị trí (đóng §10.8)

- `GetHistoryByPositionIdAsync` (mới nhất trước) và `GetLatestByPositionIdAsync` (phần tử đầu) sắp theo, trong SQL:
  (1) cây `Active` trước, (2) `StatusEffectiveDate` giảm dần, (3) `PlantingDate` giảm dần, (4) `RowVersion` giảm dần.
- Lý do: thay cây đặt ngày kết thúc cây cũ = ngày trồng cây mới nên các khoá ngày trùng nhau. `rowversion` tăng ở mỗi lần thêm/sửa
  trong cả database và không trùng; cây đã kết thúc không bao giờ bị sửa nữa (Mục 3, State-driven), nên `RowVersion` của nó đánh
  dấu thời điểm kết thúc. Thứ tự vì vậy xác định, đúng trình tự kể cả chuỗi nhiều cây cùng trồng và kết thúc trong một ngày.
  Không sửa entity, không migration.
- **Điều kiện cần giữ:** nếu sau này cho phép sửa cây đã kết thúc, hoặc sửa tay dữ liệu bằng SQL, khoá (4) phản ánh lần sửa cuối
  thay vì lúc kết thúc — khi đó phải xem lại tiêu chí này.
- Phương án đã loại: sắp theo liên kết `ReplacesPlantId` + `Id` (sai với chuỗi ≥ 4 cây cùng ngày), sắp trong bộ nhớ (vi phạm
  `.rules/cqrs.md`), lấy giờ từ `ChangeHistories` (cây seed/UC-037 không có dòng lịch sử), CTE đệ quy SQL thô.

### 11.7 Tiêu chí nghiệm thu UC-040 và test

| # | Tiêu chí | Test |
| --- | --- | --- |
| TC-40-01 | Vị trí có cây `Active`: 201 + `Location`; cây cũ `Removed`/ngày/lý do; cây mới `Active` liên kết; 2 `ChangeHistory` (`StatusChange` cây cũ, `Create` cây mới) | `Replace_WhenActivePlant_Returns201EndsOldPlantAndLinksNewPlant` (integration); `Handle_WhenOldPlantIsActive_EndsOldPlantLinksNewPlantAndRecordsTwoHistories` (unit) |
| TC-40-02 | Cây cũ đã kết thúc: cây cũ giữ nguyên, chỉ 1 `ChangeHistory` `Create` | `Replace_WhenOldPlantAlreadyEnded_Returns201AndKeepsOldPlantUnchanged`; `Handle_WhenOldPlantAlreadyEnded_AddsNewPlantWithoutChangingOldPlant` |
| TC-40-03 | Vị trí của vườn khác / không tồn tại → 404 | `Replace_WhenPositionBelongsToAnotherOwner_Returns404`, `Replace_WhenPositionDoesNotExist_Returns404`; unit tương ứng; kiểm thử đột biến bỏ điều kiện chủ sở hữu → test đỏ |
| TC-40-04 | Không token → 401; role khác → 403 | `Replace_WithoutToken_Returns401`, `Replace_WhenCallerIsCooperativeRepresentative_Returns403` |
| TC-40-05 | Vị trí chưa có cây → 409; vườn Inactive → 409 | `Replace_WhenPositionHasNoPlant_Returns409NoPlantToReplace`, `Replace_WhenOrchardInactive_Returns409OrchardInactive` |
| TC-40-06 | Giống không tồn tại → 404; giống đã ngưng → 409 | `Replace_WhenVarietyDoesNotExist_Returns404VarietyNotFound`, `Replace_WhenVarietyRetired_Returns409VarietyInactive` |
| TC-40-07 | Task đang mở chưa xác nhận → 409 kèm `openTasks`, `openTaskCount`, `openTasksVersion`; gửi lại đúng `openTasksVersion` → 201, task giữ nguyên | `Replace_WhenOpenTaskAndNotConfirmed_Returns409WithOpenTasks`, `Replace_WhenOpenTaskAndConfirmed_Returns201`; `Handle_WhenOpenTasksExistAndConfirmed_ReplacesPlant`, `Handle_WhenVersionOfAnotherPlantIsSent_ReturnsOpenTasksNotConfirmed` (unit) |
| TC-40-08 | Lỗi ngày/lý do của Domain → 400 (kể cả biên UTC/UTC+7) | `Replace_WhenReasonMissingForActivePlant_Returns400StatusReasonRequired`, `Replace_WhenPlantingDateBeforeOldPlantEndDate_Returns400`, `Replace_WhenPlantingDateInFuture_Returns400PlantingDateInFuture`; `Handle_WhenPlantingDateIsVietnamTodayButUtcYesterday_Succeeds` và các ca unit ngày khác |
| TC-40-09 | Thiếu/sai trường → 400 mã 3 đoạn | `ReplacePlantCommandValidatorTests` (9 ca), `Replace_WhenVarietyIdMissing_Returns400VarietyIdRequired` |
| TC-40-10 | Thứ tự lịch sử theo vị trí xác định, cây mới trước khi trùng ngày (§11.6) | `PlantPositionHistoryIntegrationTests` (8 test, gồm chuỗi 3 và 4 cây cùng ngày) |
| TC-40-11 | Yêu cầu dựa trên dữ liệu cũ (`currentPlantId` lệch) → 409 `Plant.CurrentPlantChanged`, không thay đổi gì (1.3.0) | Integration hai tab, các request riêng: `Replace_WhenOtherTabAlreadyReplacedPlant_Returns409AndChangesNothing`, `Replace_WhenOtherTabEndedPlantViaStatusChange_Returns409AndKeepsOtherTabsReason`, `Replace_WhenPositionLookedEmptyButOtherTabPlanted_Returns409`, `Replace_WhenCurrentPlantIdOmittedForActivePlant_Returns409CurrentPlantChanged`; unit `Handle_WhenActivePlantWasReplacedSinceRequest_…`, `Handle_WhenCurrentPlantIdDiffersFromActivePlant_…`, `Handle_WhenCurrentPlantIdIsNullButPositionHasActivePlant_…`, `Handle_WhenCurrentPlantIdSetButPositionHasOnlyEndedPlants_…`, `Handle_WhenPositionHasNoPlantAndCurrentPlantIdSet_ReturnsNoPlantToReplace`; kiểm thử đột biến bỏ điều kiện so `currentPlantId` → 4 test đỏ |
| TC-40-12 | Task tạo sau lúc cảnh báo → phiên bản đổi → 409 với `openTaskCount`/`openTasksVersion` mới, không thay đổi gì; gửi phiên bản mới → 201 (1.5.0) | `Replace_WhenTaskCreatedAfterWarning_Returns409WithNewVersion` (integration); `Handle_WhenTaskCreatedAfterWarning_ReturnsOpenTasksNotConfirmedWithNewVersion` (unit) |
| TC-40-13 | Cây cũ có 501 task đang mở: 409 với `openTaskCount` = 501; gửi `openTasksVersion` → 201, 501 task giữ nguyên (1.5.0) | `Replace_WhenMoreThan500OpenTasks_ConfirmsWithVersionAndReturns201` |
| TC-40-14 | Hợp đồng: `ReplacePlantRequest.required` đúng `currentPlantId`, `varietyId`, `plantingDate`; body không có key `reason` khi cây cũ đã kết thúc → 201 (1.5.0) | `PlantRequestSchemas_DeclareRequiredFieldsAndConfirmedOpenTasksVersion` (`OpenApiDiskArtifactTests`), `Replace_WhenReasonKeyOmittedAndOldPlantAlreadyEnded_Returns201` |

### 11.8 Độ lệch so với thiết kế (Report-3, drawio "fixed") — đã chốt 2026-10-29

1. **Tên theo code:** diagram `ChangeStatus(RemovedEnded, …)` + `CreateReplacement` → dùng nguyên `Plant.ReplacePlant`; trạng thái
   kết thúc của cây cũ luôn `Removed` (giao diện "Removed/Ended", như §10.7). Body dùng `reason` (như UC-039) thay cho `endReason`;
   không nhận `notes`. `GetLatestByPositionAsync(orchardId, positionId)` → `GetLatestByPositionIdAsync(positionId)` (chủ sở hữu kiểm
   riêng). Diagram sẽ cập nhật theo code.
2. **Mã HTTP:** diagram trả 409 `PlantingBeforeEnd` cho "ngày trồng mới trước ngày kết thúc cây cũ"; code trả 400
   (`ReplacementPlantingDateBeforeOldPlantEffectiveDate` hoặc `StatusEffectiveDateBeforePlantingDate`). "Ngày trồng trong tương lai"
   kiểm ở Domain (400 `PlantingDateInFuture`) thay vì validator, vì cần "hôm nay" theo giờ VN.
3. **Bổ sung so với thiết kế:** kiểm tra chủ sở hữu + 404, chặn vườn Inactive, 409 cho vị trí chưa từng có cây, kiểm giống tồn
   tại/đang hoạt động (không kiểm thì id sai thành lỗi khoá ngoại 500), luồng xác nhận task đang mở của cây cũ (dùng lại UC-039 để
   UC-040 không thành đường vòng bỏ qua xác nhận), ghi `ChangeHistory`.
4. **`ChangeHistory` của cây mới dùng `Action = "Create"`** (không phải `"Replacement"`): CHECK `CK_ChangeHistories_Action` chỉ
   cho `Create`/`Update`/`Delete`/`StatusChange`; liên kết cây cũ nằm ở `NewValues.replacesPlantId`. Không đổi schema.

### 11.9 Còn mở / việc tiếp theo

- `rowVersion` chưa nhận từ client; `currentPlantId` thay thế trong khi cây chỉ đổi trạng thái một lần — xem điều kiện cần giữ ở §10.8
  (sửa đổi 1.3.0; bản 1.2.0 coi đây là rủi ro thấp — sai với tình huống hai tab).
- Header `Location` trỏ `/api/plants/{id}`; endpoint GET tương ứng chưa có cho tới UC-043. **Đã đóng ở 1.7.0** — `Plants_GetById` (§14.4).

---

## 12. Bổ sung tầng Application/API — UC-041 Explore Orchard Map (v1.4.0, 2026-10-30)

> Trạng thái mục này: **đã triển khai và kiểm chứng** trên branch `feat/uc40-record-plant-replacement` (từ 2026-10-30 UC-041 làm
> trên nhánh này; plan `.sdd/plans/2026-10-30-uc41-explore-orchard-map.md`). Quyết định thiết kế do người phụ trách UC-039–043 chốt
> ngày 2026-10-30; chờ reviewer của nhóm xác nhận khi review PR.

### 12.1 Bối cảnh & lý do bổ sung

- UC-041 (Report-3 mục II.1.41, màn hình 5.1.1; sequence diagram "Sq - Explore Orchard Map") cho Chủ vườn xem vườn của mình trên bản
  đồ cùng chỉ báo vận hành để biết chỗ cần chú ý (`GBR-04`, `GBR-34`, `GBR-60`, `GBR-69`, `GBR-75`).
- Đây là endpoint **GET đầu tiên** của phân hệ không gian; nó chốt hai thứ UC-042 (tìm và định vị) và UC-044 (tổng hợp) sẽ dùng lại:
  cách lấy vườn theo chủ hiện tại và cách trả hình học ra JSON. Không ghi dữ liệu nào.

### 12.2 Actor & quyền

- Chỉ **Chủ vườn (`OrchardOwner`)**; role khác (kể cả `CooperativeRepresentative`) nhận 403. Quyền xem (read-only) của HTX ở Mục 2
  cần UC/thiết kế riêng (chọn vườn nào, `GBR-03`) — chưa làm.
- Vườn **luôn suy ra từ người gọi**: `MemberOrchard.OwnerId == currentUser.Id` (`OwnerId` là unique có lọc → tối đa một vườn). Request
  không có tham số chọn vườn, nên không thể xem vườn người khác. Người gọi chưa được gán vườn → 404 `MemberOrchard.NotFoundForOwner`.
- Vườn `Inactive` vẫn xem được (chỉ chặn thay đổi dữ liệu — Mục 10); DTO trả `status`.

### 12.3 Yêu cầu chức năng (EARS)

- WHEN Chủ vườn yêu cầu bản đồ, THE hệ thống SHALL trả thông tin vườn và các lớp được chọn — `Boundary` (ranh giới), `Zones`, `Rows`,
  `Positions` — theo phân cấp `GBR-34`; không chọn lớp nào = cả 4 lớp; lớp không chọn trả `boundary = null` hoặc danh sách rỗng.
- WHERE request có vùng quan tâm (khung chữ nhật `minLongitude`, `minLatitude`, `maxLongitude`, `maxLatitude`), THE hệ thống SHALL chỉ
  trả Zone/Luống/Vị trí có hình học **giao** với khung (`STIntersects`, SRID 4326); ranh giới luôn trả nguyên.
- THE hệ thống SHALL trả mỗi Vị trí kèm `currentPlant` = cây `Active` của vị trí (id, giống, tên giống, trạng thái, ngày trồng), hoặc
  `null` khi vị trí không có cây `Active`.
- THE hệ thống SHALL trả trên mỗi Zone/Luống/Vị trí hai chỉ báo, tính trong SQL tại thời điểm truy vấn (không lưu trạng thái riêng —
  `GBR-69`):
  - `careAttentionCount` = số CareTask `Scheduled`/`InProgress` có `ExecutionDate` ≤ hôm nay theo giờ Việt Nam (đến hạn hoặc quá hạn,
    `GBR-60`; ADR-010) nhắm thẳng vào đối tượng: Zone qua `TargetScope = Zone`, Luống qua `TargetScope = Row`, Vị trí qua cây `Active`
    của nó (`TargetScope = Plant` hoặc `SpecificPlants`).
  - `unresolvedFindingCount` = số Finding chưa `Resolved` (`OpenMonitoring`, `UnderTreatment`) nhắm thẳng vào đối tượng (`AffectedScope`
    Zone/Row/Plant tương ứng; Vị trí qua cây `Active`). Finding chuyển `Resolved` thì mất khỏi chỉ báo, lịch sử giữ nguyên (`GBR-75`).
  - Chỉ báo **không cộng dồn** lên cấp cha. Task/Finding nhắm cây đã kết thúc không hiện trên vị trí.
- THE hệ thống SHALL giới hạn mỗi lớp (Zone 500, Luống 2 000, Vị trí 5 000) với thứ tự ổn định; WHERE số đối tượng vượt giới hạn, THE
  hệ thống SHALL trả đúng giới hạn và ghi lớp đó vào `truncatedLayers` (`.rules/cqrs.md` — danh sách có cận trên cố định; không phân
  trang vì bản đồ cần cả lớp một lần).
- WHERE vườn chưa có ranh giới (UC-041 alt "No spatial data"), THE hệ thống SHALL trả 200 với `hasBoundary = false`, `boundary = null`
  và các danh sách rỗng, không truy vấn các lớp (chưa có ranh giới thì chưa thể có Zone).
- WHERE người gọi chưa được gán vườn, THE hệ thống SHALL từ chối với 404 `MemberOrchard.NotFoundForOwner`.
- WHERE tên lớp không hợp lệ hoặc tham số số sai kiểu, THE hệ thống SHALL từ chối với 400 `Common.InvalidInputType` (model binding);
  WHERE giá trị lớp ngoài enum, chỉ có một phần vùng quan tâm, toạ độ ngoài khoảng (kinh độ `[-180, 180]`, vĩ độ `[-90, 90]`) hoặc
  max ≤ min, THE hệ thống SHALL từ chối với 400 và mã validation 3 đoạn `OrchardMap.{Field}.{Rule}` (ADR-016).

### 12.4 Hợp đồng API

- `GET /api/orchardmap` — operationId `OrchardMap_GetMap`; tham số query `layers` (lặp lại), `minLongitude`, `minLatitude`,
  `maxLongitude`, `maxLatitude`; thành công **200** `OrchardMapDto` `{ orchardId, orchardCode, orchardName, status, hasBoundary, boundary,
  zones[], rows[], positions[], truncatedLayers[] }`.
- **Hình học = đối tượng GeoJSON geometry** (RFC 7946) `{ type: "Polygon" | "LineString" | "Point", coordinates }`, điểm `[kinh độ, vĩ độ]`
  (ADR-020: X = kinh độ, Y = vĩ độ). Dựng tay trong `GeoJsonGeometryMapper` (Application) — **không thêm NuGet**. Đổi hình học sang
  GeoJSON chạy sau khi đọc từ DB (SQL không sinh được GeoJSON); lọc, sắp xếp, giới hạn và đếm chỉ báo đều trong SQL.
- Mã lỗi: 400 (`Common.ValidationFailed` + `Common.InvalidInputType`; `OrchardMap.Layers.InvalidValue`, `OrchardMap.MinLongitude.Required`,
  `OrchardMap.MinLatitude.Required`, `OrchardMap.MaxLongitude.Required`, `OrchardMap.MaxLatitude.Required`,
  `OrchardMap.MinLongitude.OutOfRange`, `OrchardMap.MinLatitude.OutOfRange`, `OrchardMap.MaxLongitude.OutOfRange`,
  `OrchardMap.MaxLatitude.OutOfRange`), 401, 403, 404 (`MemberOrchard.NotFoundForOwner`). Chi tiết shape trong `API-CHANGELOG.md`
  (entry 2026-10-30 UC-041).

### 12.5 Thành phần đã thêm

| Tầng | Thành phần |
| --- | --- |
| Domain | `MemberOrchardErrors.NotFoundForOwner` |
| Application | `Features/OrchardMap/`: `IOrchardMapQueries` (`GetOrchardByOwnerIdAsync`, `GetMapLayersAsync`), `GetOrchardMapQuery` + `Validator` + `Handler`, `GeoJsonGeometryMapper`, `OrchardMapLayer`, `MapBoundingBox`, DTO (`OrchardMapDto`, `MapZoneDto`, `MapRowDto`, `MapPositionDto`, `MapPlantDto`, `OrchardMapHeaderDto`, `OrchardMapLayersDto`, `GeoJsonPolygonDto`, `GeoJsonLineStringDto`, `GeoJsonPointDto`); `OrchardMapValidationCodes` (9 mã) |
| Infrastructure | `ZoneRepository` implement thêm `IOrchardMapQueries` (đường đọc ADR-001b, như class diagram), đăng ký DI dùng chung một instance |
| Api | `OrchardMapController.GetMapAsync`, `GetOrchardMapRequest`; mapping lỗi trong `OpenApiErrorMappingRegistry` |

Không có migration, không cache (ADR-012: chỉ báo phụ thuộc "hôm nay" và đổi theo task), không sửa code CareTask/Finding (chỉ đọc bảng).

### 12.6 Tiêu chí nghiệm thu UC-041 và test

| # | Tiêu chí | Test |
| --- | --- | --- |
| TC-41-01 | Đường thành công: 200, đủ 4 lớp, GeoJSON `[kinh độ, vĩ độ]`, `currentPlant` | `GetMap_WhenOwnerHasSpatialData_Returns200WithAllLayersAndGeoJson` (integration); `GeoJsonGeometryMapperTests` (6 unit) |
| TC-41-02 | Chỉ thấy vườn của mình; chưa có vườn → 404 | `GetMap_DoesNotReturnAnotherOwnersObjects`, `GetMap_WhenOwnerHasNoOrchard_Returns404NotFoundForOwner`; `GetOrchardByOwnerIdAsync_WhenOrchardBelongsToAnotherOwner_ReturnsNull`, `GetMapLayersAsync_WithAllLayers_ReturnsZonesRowsAndPositionsOfOrchardOnly`; `Handle_UsesCurrentUserIdToFindOrchard`, `Handle_WhenCallerHasNoOrchard_ReturnsNotFoundForOwner`; kiểm thử đột biến bỏ lọc theo chủ (truy vấn → 2 test đỏ; handler → 8 test đỏ) |
| TC-41-03 | Không token → 401; role khác → 403 | `GetMap_WithoutToken_Returns401`, `GetMap_WhenCallerIsCooperativeRepresentative_Returns403` |
| TC-41-04 | Lọc lớp; lớp không chọn → `null`/rỗng; lớp trùng chỉ truy vấn một lần | `GetMap_WithLayersFilter_ReturnsOnlyRequestedLayers`, `GetMapLayersAsync_WithOnlyZonesLayer_ReturnsEmptyRowsAndPositions`; `Handle_WhenLayersEmpty_QueriesAllFourLayers`, `Handle_WhenLayersRepeated_QueriesEachLayerOnce`, `Handle_WhenBoundaryLayerNotRequested_ReturnsNullBoundaryButHasBoundaryTrue` |
| TC-41-05 | Vùng quan tâm lọc bằng giao hình học | `GetMap_WithArea_ReturnsOnlyObjectsInArea`, `GetMapLayersAsync_WithArea_ExcludesObjectsOutsideArea`; `Handle_WhenAreaProvided_PassesBoundingBox`, `Handle_WhenAreaAbsent_PassesNullBoundingBox` |
| TC-41-06 | Chỉ báo care attention: đến hạn/quá hạn/đang làm tính; tương lai/hoàn thành/huỷ không tính; không cộng dồn; Vị trí qua cây Active (gồm `SpecificPlants`) | `OrchardMapIndicatorsIntegrationTests` (`Zone_WhenTaskDueToday_…`, `Zone_WhenTaskOverdue_…`, `Zone_WhenTaskInFuture_…`, `Zone_WhenTaskInProgress_…`, `Zone_WhenTaskCompleted_…`, `Zone_WhenTaskCancelled_…`, `Row_WhenRowLevelTaskDue_CountsOnRowOnly`, `Position_WhenPlantLevelTaskDue_…`, `Position_WhenSpecificPlantsTaskDue_…`, `Position_WhenTaskTargetsEndedPlant_DoesNotCount`); `GetMap_WhenDueTaskAndOpenFinding_ReturnsIndicators`, `GetMap_WhenTaskNotYetDue_CountsOnlyUnresolvedFinding`; `Handle_PassesVietnamToday` |
| TC-41-07 | Chỉ báo Finding: chưa xử lý tính (cả `UnderTreatment`); `Resolved` không tính; không cộng dồn | `Zone_WhenFindingUnresolved_CountsUnresolvedFinding`, `Zone_WhenFindingResolved_DoesNotCount`, `Row_WhenRowFindingUnresolved_CountsOnRowOnly`, `Position_WhenPlantFindingUnresolved_CountsOnPosition` |
| TC-41-08 | `currentPlant` = cây Active hoặc `null` | `GetMapLayersAsync_WhenPositionHasActivePlant_ReturnsCurrentPlantWithVarietyName`, `GetMapLayersAsync_WhenPositionPlantEnded_ReturnsNullCurrentPlant` |
| TC-41-09 | Giới hạn lớp + `truncatedLayers` | `GetMapLayersAsync_WhenZonesExceedLimit_ReturnsLimitAndMarksZonesTruncated` (501 Zone); `Handle_ReturnsLayersAndTruncatedLayersFromQueries` |
| TC-41-10 | Chưa có ranh giới → 200 "No spatial data" | `GetMap_WhenBoundaryNotConfigured_Returns200WithNoSpatialData`, `GetOrchardByOwnerIdAsync_WhenBoundaryNotConfigured_ReturnsNullBoundary`, `Handle_WhenBoundaryMissing_ReturnsNoSpatialDataWithoutQueryingLayers` |
| TC-41-11 | Tham số sai → 400 | `GetMap_WithUnknownLayerName_Returns400InvalidInputType`, `GetMap_WithIncompleteArea_Returns400Required`; `GetOrchardMapQueryValidatorTests` (13 unit) |

### 12.7 Độ lệch so với thiết kế (Report-3, drawio "fixed") — đã chốt 2026-10-30

1. **Đường đọc và tên:** sequence gọi `ZoneRepository.GetMapAsync(orchardId, layers, area)`; code giữ `ZoneRepository` nhưng qua interface
   đọc `IOrchardMapQueries` (có sẵn trong class diagram) và tách thành `GetOrchardByOwnerIdAsync(ownerId)` +
   `GetMapLayersAsync(orchardId, layers, area, today)` để handler kiểm "vườn của người gọi", xử lý "No spatial data" và truyền "hôm nay"
   giờ VN. Route theo tên controller của diagram: `/api/orchardmap`.
2. **Bổ sung so với thiết kế:** lấy vườn theo chủ hiện tại + 404 khi chưa có vườn; định nghĩa cụ thể cho "care attention" và Finding
   chưa xử lý (§12.3); giới hạn mỗi lớp + `truncatedLayers`; validation vùng quan tâm.
3. **"No spatial data" trả 200** (cờ `hasBoundary`) thay vì lỗi: vườn mới chưa cấu hình là trạng thái bình thường; cùng cách UC-044 "trả
   số 0 và thông báo".
4. **Không làm `GetMapObjectQuery` (alt 3.1 "Inspect a map object")**: thông tin Zone/Luống/Vị trí/cây hiện tại và số chỉ báo đã có trong
   payload bản đồ; "related records such as plant details" là UC-043 (`GET /api/plants/{id}`); danh sách Finding/task theo Zone thuộc các
   màn hình FE-04 của thành viên khác. Diagram sẽ cập nhật theo code. **Cập nhật 1.7.0:** chi tiết cây qua `Plants_GetById`, vị trí không
   còn cây `Active` qua `Plants_GetPositionHistory` (§14).

### 12.8 Còn mở / việc tiếp theo

- Spatial index cho `PlantPositions.Coordinates` và `PlantingRows.RowLineGeometry` vẫn hoãn (Mục 8); lọc vùng trên hai lớp này chưa dùng
  index — chấp nhận ở quy mô hiện tại, xem lại khi có dữ liệu thật.
- Quyền xem bản đồ của Đại diện HTX (Mục 2) chưa có UC.
- Giới hạn Vị trí (5 000) được kiểm gián tiếp qua giới hạn Zone (cùng cơ chế `Take(max + 1)`).

---

## 13. Bổ sung tầng Application/API — UC-042 Search and Locate Orchard Objects (v1.6.0, 2026-10-31)

> Trạng thái mục này: **đã triển khai và kiểm chứng** trên branch `feat/uc40-record-plant-replacement` (plan
> `.sdd/plans/2026-10-31-uc42-search-locate-orchard-objects.md`). Quyết định thiết kế do người phụ trách UC-039–043 chốt ngày 2026-10-31;
> chờ reviewer của nhóm xác nhận khi review PR.

### 13.1 Bối cảnh & lý do bổ sung

- UC-042 (Report-3 mục 1.42, màn hình 5.1.1 — Search Keyword, Search Criteria, Search Results; sequence diagram "Sq - Search and Locate Orchard
  Objects") cho Chủ vườn tìm Zone, Luống, Vị trí cây và Cây theo từ khoá hoặc tiêu chí (Zone, Luống, giống, trạng thái vòng đời — `GBR-40`)
  trong vườn của mình (`GBR-04`), chọn một kết quả để định vị và tô sáng trên bản đồ. Không ghi dữ liệu nào.
- Dùng lại nền của UC-041 (§12): lấy vườn theo chủ hiện tại (`GetOrchardByOwnerIdAsync`), hình học GeoJSON tự dựng (`GeoJsonGeometryMapper`,
  các `GeoJson*Dto`), `MapPlantDto`, cơ chế giới hạn `Take(max + 1)`. Payload bản đồ không thay được tìm kiếm vì bị giới hạn theo lớp, lọc theo
  vùng và không chứa cây đã kết thúc.

### 13.2 Actor & quyền

- Chỉ **Chủ vườn (`OrchardOwner`)**; role khác nhận 403. Vườn **luôn suy ra từ người gọi** như §12.2; người gọi chưa được gán vườn → 404
  `MemberOrchard.NotFoundForOwner`. Vườn `Inactive` vẫn tìm được.
- `zoneId`, `rowId`, `varietyId` chỉ là **bộ lọc trong vườn của người gọi**: id của vườn khác hoặc không tồn tại không khớp gì (200, danh sách
  rỗng) — không lộ sự tồn tại dữ liệu của vườn khác.

### 13.3 Yêu cầu chức năng (EARS)

- WHEN Chủ vườn tìm đối tượng, THE hệ thống SHALL trả các Zone, Luống, Vị trí và Cây khớp tiêu chí trong vườn của người gọi, nhóm theo loại,
  mỗi kết quả kèm hình học GeoJSON để định vị (Zone → `Polygon`, Luống → `LineString`, Vị trí và Cây → `Point` của vị trí) và mã/tên cấp cha.
- THE hệ thống SHALL khớp từ khoá với **chữ của chính đối tượng**: Zone theo mã/tên, Luống theo mã/tên, Vị trí theo số vị trí (chỉ khi từ khoá
  là số nguyên), Cây theo mã/tên giống; không phân biệt hoa thường; tên **không phân biệt dấu** (kể cả "đ"/"d"); ký tự `%`, `_`, `[` là ký tự
  thường. Lọc, sắp xếp và giới hạn đều trong SQL.
- WHERE một tiêu chí đã cho không áp dụng cho một loại đối tượng, THE hệ thống SHALL trả loại đó rỗng: `rowId` không áp dụng cho Zone;
  `varietyId`, `lifecycleStatuses` chỉ áp dụng cho Cây; từ khoá không phải số không áp dụng cho Vị trí.
- THE hệ thống SHALL trả cả cây đã kết thúc (`Dead`/`Removed`/`Ended`) trừ khi `lifecycleStatuses` lọc; cây đã kết thúc định vị tại điểm của vị
  trí cũ (`GBR-36`).
- THE hệ thống SHALL giới hạn mỗi loại 200 kết quả, thứ tự ổn định theo mã (Zone → Luống → số vị trí; cây `Active` trước, rồi ngày trồng mới
  nhất, rồi id); WHERE vượt giới hạn, THE hệ thống SHALL trả đúng giới hạn và ghi loại đó vào `truncatedTypes`.
- WHERE không có kết quả (UC-042 alt "No matching object"), THE hệ thống SHALL trả 200 với các danh sách rỗng (không phải 404).
- WHERE vườn chưa có ranh giới, THE hệ thống SHALL trả 200 với `hasBoundary = false` và danh sách rỗng, không truy vấn.
- WHERE request không có tiêu chí nào (`searchTerm` rỗng sau trim và không có `zoneId`/`rowId`/`varietyId`/`lifecycleStatuses`), THE hệ thống
  SHALL từ chối với 400 `OrchardMap.SearchTerm.Required` (`objectTypes` không tính là tiêu chí). WHERE `searchTerm` > 100 ký tự → 400
  `Common.SearchTerm.TooLong`; giá trị số ngoài enum → 400 `OrchardMap.LifecycleStatuses.InvalidValue` / `OrchardMap.ObjectTypes.InvalidValue`;
  tên enum hoặc uuid sai dạng → 400 `Common.InvalidInputType` (model binding).

### 13.4 Hợp đồng API

- `GET /api/orchardmap/search` — operationId `OrchardMap_Search`; tham số query `searchTerm`, `zoneId`, `rowId`, `varietyId`,
  `lifecycleStatuses` (lặp lại; `Active` | `Dead` | `Removed` | `Ended`), `objectTypes` (lặp lại; `Zone` | `Row` | `Position` | `Plant`; bỏ
  trống = cả 4); thành công **200** `MapSearchResultDto` `{ hasBoundary, zones[], rows[], positions[], plants[], truncatedTypes[] }`.
- Mã lỗi: 400 (`Common.ValidationFailed` + `Common.InvalidInputType`; `OrchardMap.SearchTerm.Required`, `Common.SearchTerm.TooLong`,
  `OrchardMap.LifecycleStatuses.InvalidValue`, `OrchardMap.ObjectTypes.InvalidValue`), 401, 403, 404 (`MemberOrchard.NotFoundForOwner`).
  Chi tiết shape trong `API-CHANGELOG.md` (entry 2026-10-31 UC-042).

### 13.5 Thành phần đã thêm

| Tầng | Thành phần |
| --- | --- |
| Application | `Features/OrchardMap/`: `IOrchardMapQueries.SearchAsync`, `OrchardObjectType`, `OrchardSearchCriteria`, `SearchOrchardObjectsQuery` + `Validator` + `Handler`, DTO (`MapSearchResultDto`, `MapSearchItemsDto`, `MapSearchZoneDto`, `MapSearchRowDto`, `MapSearchPositionDto`, `MapSearchPlantDto`); `OrchardMapValidationCodes` +3 mã; dùng lại `CommonValidationCodes.SearchTermTooLong` |
| Infrastructure | `ZoneRepository.SearchAsync` (mỗi loại một truy vấn; khớp tên bằng `EF.Functions.Collate(…, "Latin1_General_100_CI_AI")`, mã bằng từ khoá in hoa) |
| Api | `OrchardMapController.SearchAsync`, `SearchOrchardObjectsRequest`; mapping lỗi trong `OpenApiErrorMappingRegistry` |

Không có migration, không cache (ADR-012), không index mới: `LIKE '%…%'` không dùng index nhưng mọi truy vấn luôn giới hạn trong một vườn và
tối đa 201 dòng mỗi loại.

**Vì sao ép collation trong truy vấn:** model không có `UseCollation`, collation mặc định khác nhau giữa máy dev (`Vietnamese_CI_AS`) và CI
(`SQL_Latin1_General_CP1_CI_AS`). `Vietnamese_CI_AI` **không** dùng được: nó coi ư, ơ, đ là chữ riêng (chỉ bỏ dấu thanh) nên "buoi" không khớp
"Bưởi" — đã kiểm trên SQL Server (plan, evidence `04-sql-collation-check.txt`). `Latin1_General_100_CI_AI` bỏ cả dấu thanh lẫn dấu mũ/móc và
khớp "duong" với "Đường". Collation chỉ dùng để so khớp, không dùng để sắp xếp.

### 13.6 Tiêu chí nghiệm thu UC-042 và test

| # | Tiêu chí | Test |
| --- | --- | --- |
| TC-42-01 | Đường thành công: 200, nhóm theo loại, GeoJSON `[kinh độ, vĩ độ]`, mã cấp cha | `Search_ByVarietyId_Returns200WithPlantsAndPointLocation`, `Search_BySearchTerm_ReturnsMatchingZoneAndRowWithGeometry` (integration); `SearchAsync_ReturnsGeometryAsLongitudeLatitude`; `Handle_ReturnsItemsAndTruncatedTypesFromQueries` |
| TC-42-02 | Chỉ vườn của người gọi; id vườn khác → rỗng; chưa có vườn → 404 | `Search_DoesNotReturnAnotherOwnersObjects`, `Search_WhenOwnerHasNoOrchard_Returns404NotFoundForOwner`; `SearchAsync_DoesNotReturnAnotherOrchardsObjects`, `SearchAsync_ByZoneIdOfAnotherOrchard_ReturnsEmpty`; `Handle_UsesCurrentUserIdToFindOrchard`, `Handle_SearchesInCallersOrchard`, `Handle_WhenCallerHasNoOrchard_ReturnsNotFoundForOwner`; kiểm thử đột biến bỏ lọc vườn ở từng truy vấn Zone/Row/Position/Plant → test đỏ cả 4 lần; handler dùng sai id → 7 test đỏ |
| TC-42-03 | Không token → 401; role khác → 403 | `Search_WithoutToken_Returns401`, `Search_WhenCallerIsCooperativeRepresentative_Returns403` |
| TC-42-04 | Khớp chữ của chính đối tượng; hoa thường; số vị trí; `%`/`_` là ký tự thường | `SearchAsync_BySearchTerm_MatchesZoneAndRowCodesCaseInsensitively`, `SearchAsync_BySearchTerm_MatchesOnlyTheObjectsOwnText`, `SearchAsync_ByNumericSearchTerm_MatchesPositionCode`, `SearchAsync_ByNonNumericSearchTerm_ReturnsNoPositions`, `SearchAsync_BySearchTermWithLikeWildcard_TreatsWildcardLiterally`; `Handle_TrimsAndNormalizesSearchTermToFormC`, `Handle_WhenSearchTermIsWhitespace_PassesNullSearchTerm` |
| TC-42-05 | Không phân biệt dấu tiếng Việt | `SearchAsync_BySearchTermWithoutDiacritics_MatchesVarietyNameWithDiacritics`, `SearchAsync_BySearchTermWithDiacritics_MatchesVarietyName`, `Search_BySearchTermWithoutDiacritics_FindsVarietyWithDiacritics`; đột biến bỏ `Collate` → test đỏ |
| TC-42-06 | Tiêu chí theo loại; lọc loại | `SearchAsync_ByZoneId_ReturnsZoneWithItsRowsPositionsAndPlants`, `SearchAsync_ByRowId_ReturnsRowPositionsAndPlantsButNoZones`, `SearchAsync_ByVarietyAndLifecycleStatus_ReturnsOnlyMatchingPlants`, `SearchAsync_WithObjectTypesFilter_ReturnsOnlyRequestedTypes`; `Handle_WhenObjectTypesEmpty_SearchesAllFourTypes`, `Handle_WhenObjectTypesRepeated_PassesDistinctTypes` |
| TC-42-07 | Cây đã kết thúc tìm được, định vị tại vị trí cũ; `lifecycleStatuses` lặp lại | `SearchAsync_ByLifecycleStatus_ReturnsEndedPlantAtItsPosition`, `Search_WithRepeatedLifecycleStatuses_ReturnsPlantsOfEitherStatus`; `Handle_WhenLifecycleStatusesRepeated_PassesDistinctStatuses` |
| TC-42-08 | Giới hạn 200 + `truncatedTypes`; thứ tự ổn định | `SearchAsync_WhenPlantsExceedLimit_ReturnsLimitAndMarksPlantsTruncated` (201 cây), `SearchAsync_ReturnsPositionsInStableCodeOrder` |
| TC-42-09 | Không có kết quả → 200 rỗng; chưa có ranh giới → `hasBoundary = false` | `Search_WhenNothingMatches_Returns200WithEmptyGroups`, `Search_WhenBoundaryNotConfigured_Returns200WithHasBoundaryFalse`; `Handle_WhenBoundaryMissing_ReturnsHasBoundaryFalseWithoutSearching` |
| TC-42-10 | Tham số sai → 400 | `Search_WithoutCriteria_Returns400SearchTermRequired`, `Search_WithUnknownLifecycleStatusName_Returns400InvalidInputType`, `Search_WithTooLongSearchTerm_Returns400SearchTermTooLong`; `SearchOrchardObjectsQueryValidatorTests` (11 unit) |

### 13.7 Độ lệch so với thiết kế (Report-3, drawio "fixed", Report-5.1 UTC001–UTC023) — đã chốt 2026-10-31

1. **Kết quả nhóm theo loại** thay cho danh sách phẳng `IReadOnlyList<MapSearchResultDto>` của class diagram: mỗi nhóm có kiểu hình học riêng
   rõ ràng trong OpenAPI; danh sách phẳng có phân trang cần UNION 4 bảng với cột hình học khác kiểu. Tên `MapSearchResultDto` giữ cho object
   gốc; đường đọc theo diagram (`IOrchardMapQueries.SearchAsync(orchardId, criteria)` trong `ZoneRepository`).
2. **Từ khoá chỉ khớp chữ của chính đối tượng** — lệch Report-5.1 UTC001 ("R01" trả cả vị trí và cây của R01); dùng `rowId` để xem đối tượng
   trong một luống.
3. **Không có endpoint định vị** (`LocateObjectOnMapAsync`, UTC016–UTC023): drawio định vị phía FE (`locateAndHighlight`); kết quả đã mang
   hình học, FE tự tính khung zoom.
4. **id của vườn khác → 200 rỗng**, không `Forbidden` (UTC015, UTC022) — tránh lộ sự tồn tại dữ liệu (`.rules/auth.md`).
5. **Vườn chưa có ranh giới → 200 `hasBoundary = false`**, không lỗi (UTC014) — cùng cách §12.7 mục 3.
6. **Tên tham số `searchTerm`** (SRS: "Search Keyword") để dùng lại `Common.SearchTerm.TooLong` như các endpoint tìm kiếm khác.
7. **Bổ sung so với thiết kế:** bắt buộc ít nhất một tiêu chí (khớp UTC013), giới hạn mỗi loại + `truncatedTypes`, tiêu chí áp dụng theo loại,
   `objectTypes`, `lifecycleStatuses` nhận nhiều giá trị (cả 4 giá trị DB).

### 13.8 Còn mở / việc tiếp theo

- UC-044 (alt 4.1 "Locate a summary item") gọi lại endpoint này với zone/row/variety/status; tiêu chí "vị trí trống" và "loại trái cây" do
  UC-044 thêm (➕ ADDED) khi triển khai.
- UC-043: kết quả Cây chỉ mang `plantId`; chi tiết cây qua `GET /api/plants/{id}` (chưa có). **Đã có ở 1.7.0** (§14).
- Diagram (class + "Sq - Search and Locate Orchard Objects") sẽ cập nhật theo code.

---

## 14. Bổ sung tầng Application/API — UC-043 View Plant Details and History (v1.7.0, 2026-11-02)

> Trạng thái mục này: **đã triển khai và kiểm chứng** trên branch `feat/uc40-record-plant-replacement` (plan
> `.sdd/plans/2026-11-02-uc43-view-plant-details-history.md`). Quyết định thiết kế do người phụ trách UC-039–043 chốt ngày 2026-11-02;
> chờ reviewer của nhóm xác nhận khi review PR.

### 14.1 Bối cảnh & lý do bổ sung

- UC-043 (Report-3 mục 1.43, màn hình 5.1.2 "Plant Registration & Plant Details"; sequence diagram "Sq - View Plant Details and History") cho
  Chủ vườn xem thông tin hiện tại của một cây (vị trí, Luống, Zone, giống, ngày trồng, trạng thái vòng đời), lịch sử trạng thái, lịch sử thay
  cây tại vị trí (`GBR-36`, `GBR-38`) và lịch sử chăm sóc/kiểm tra/khắc phục/thu hoạch liên kết từ các module khác (`GBR-13`). Không ghi dữ
  liệu nào.
- Đóng các việc treo: `Location` của UC-040 (§11.9), "inspect a map object" UC-041 hoãn sang đây (§12.7 mục 4), kết quả Cây của UC-042 (§13.8),
  và DTO cây trả `rowVersion` (§10.8).

### 14.2 Actor & quyền

- Chỉ **Chủ vườn (`OrchardOwner`)**; role khác (kể cả `CooperativeRepresentative`) nhận 403.
- Chủ sở hữu kiểm **trong truy vấn**: `Plant → PlantPosition → PlantingRow → Zone → MemberOrchard.OwnerId == currentUser.Id` (`GBR-04`).
  Cây/vị trí của vườn khác, không tồn tại, hoặc người gọi chưa được gán vườn → 404 `Plant.NotFound` / `PlantPosition.NotFound`
  (`.rules/auth.md`). Vườn `Inactive` vẫn xem được.

### 14.3 Yêu cầu chức năng (EARS)

- WHEN Chủ vườn yêu cầu chi tiết một cây của vườn mình, THE hệ thống SHALL trả thông tin hiện tại (vị trí, Luống, Zone kèm toạ độ GeoJSON
  `Point` `[kinh độ, vĩ độ]`, giống, ngày trồng, trạng thái, `isEnded`, ngày/lý do trạng thái, ghi chú, `replacesPlantId`, `rowVersion`), lịch sử
  trạng thái, lịch sử thay cây của vị trí và lịch sử liên kết, trong một phản hồi.
- THE hệ thống SHALL dựng lịch sử trạng thái từ chính bản ghi `Plant`: `Active` tại `PlantingDate`, và trạng thái kết thúc tại
  `StatusEffectiveDate` kèm `StatusReason` nếu cây đã kết thúc; mới nhất trước. Lý do: cây chỉ đổi trạng thái tối đa một lần (Mục 3,
  State-driven); cây seed/tạo bằng `Plant.Create` không có dòng `ChangeHistory` lúc tạo, nên `ChangeHistory` không làm nguồn được.
- THE hệ thống SHALL trả lịch sử thay cây của vị trí theo thứ tự §11.6 (cây `Active` trước, `StatusEffectiveDate`, `PlantingDate`,
  `RowVersion` giảm dần), mỗi cây kèm `replacesPlantId`.
- THE hệ thống SHALL trả lịch sử liên kết **chỉ gồm bản ghi nhắm thẳng vào cây**, mọi trạng thái, mới nhất trước:
  | Danh sách | Nguồn | Khoá nối tới cây | Thứ tự |
  | --- | --- | --- | --- |
  | `careTasks` | `CareTasks` `TaskType = RoutineCare` | `TargetPlantId` hoặc `CareTaskPlants.PlantId` | `ExecutionDate`, `Id` giảm dần |
  | `correctiveTasks` | `CareTasks` `TaskType = Corrective` (kèm `findingId`) | như trên | như trên |
  | `inspections` | `InspectionResults` | `TargetPlantId` | `InspectionDate`, `Id` giảm dần |
  | `findings` | `Findings` | `AffectedPlantId` | `RecordedDate`, `Id` giảm dần |
  Bản ghi cấp Row/Zone và bản ghi của cây trước ở cùng vị trí không thuộc lịch sử của cây (cùng định nghĩa "đích" với §10.3 và §12.3).
- WHERE một danh sách lịch sử (vị trí hoặc liên kết) có hơn 50 phần tử, THE hệ thống SHALL trả 50 phần tử mới nhất và tổng số (`*Count`, tính
  trong SQL). Không phân trang (`.rules/cqrs.md` — danh sách có cận trên cố định).
- THE hệ thống SHALL trả `harvestHistoryAvailable = false`: `HarvestRecord` chỉ gắn Zone + mùa vụ, không quy được cho một cây.
- WHERE cây đã kết thúc (UC-043 alt 2.1), THE hệ thống SHALL trả 200 với `isEnded = true` và trạng thái/ngày/lý do kết thúc; mọi lịch sử vẫn
  trả. WHERE chưa có lịch sử liên kết (alt 4), THE hệ thống SHALL trả 200 với danh sách rỗng và `*Count = 0`.
- WHEN Chủ vườn yêu cầu lịch sử của một vị trí của vườn mình, THE hệ thống SHALL trả vị trí và danh sách cây theo §11.6 (giới hạn 50 + tổng);
  vị trí chưa từng có cây → 200 danh sách rỗng. Dùng khi vị trí không còn cây `Active` (bản đồ trả `currentPlant = null`).
- WHERE id là `Guid.Empty`, THE hệ thống SHALL từ chối với 400 `Plant.Id.Required` / `Plant.PlantPositionId.Required` (ADR-016).

### 14.4 Hợp đồng API

- `GET /api/plants/{id}` — operationId `Plants_GetById`; thành công **200** `PlantDetailDto` `{ id, rowVersion, location, varietyId,
  varietyCode, varietyName, plantingDate, lifecycleStatus, isEnded, statusEffectiveDate, statusReason, notes, replacesPlantId, statusHistory[],
  positionHistory[], positionHistoryCount, linkedHistory }`; `linkedHistory` = `{ careTasks[], careTaskCount, correctiveTasks[],
  correctiveTaskCount, inspections[], inspectionCount, findings[], findingCount, harvestHistoryAvailable }`.
- `GET /api/plants/positions/{positionId}/history` — operationId `Plants_GetPositionHistory`; thành công **200** `PlantPositionHistoryDto`
  `{ location, plants[], plantCount }`.
- Mã lỗi: 400 (`Common.ValidationFailed` + `Plant.Id.Required` / `Plant.PlantPositionId.Required`), 401, 403, 404 (`Plant.NotFound` /
  `PlantPosition.NotFound`). **Không có mã lỗi mới.** Chi tiết shape trong `API-CHANGELOG.md` (entry 2026-11-02 UC-043).
- `rowVersion` chỉ trả ra; chưa request nào nhận lại (§14.8).

### 14.5 Thành phần đã thêm

| Tầng | Thành phần |
| --- | --- |
| Application | `Features/Plants/`: `IPlantQueries.GetDetailAsync(ownerId, plantId)`, `GetPositionHistoryAsync(ownerId, positionId)`; `PlantStatusHistory.Build`; `GetPlantDetailQuery` + `Validator` + `Handler`, `GetPlantPositionHistoryQuery` + `Validator` + `Handler`; DTO (`PlantDetailDto`, `PlantPositionHistoryDto`, `PlantLocationDto`, `PlantStatusHistoryItemDto`, `PlantPositionHistoryItemDto`, `PlantLinkedHistoryDto`, `PlantTaskHistoryItemDto`, `PlantInspectionHistoryItemDto`, `PlantFindingHistoryItemDto`); dùng lại `GeoJsonPointDto`, `PlantValidationCodes.IdRequired`/`PlantPositionIdRequired` |
| Infrastructure | `PlantRepository`: hai truy vấn trên (lọc chủ sở hữu trong SQL, `Take(50)` + `CountAsync` mỗi danh sách); tách `TasksTargeting` dùng chung điều kiện đích với `OpenTasksTargeting` của UC-039/040 (không đổi hành vi) |
| Api | `PlantsController.GetByIdAsync`, `GetPositionHistoryAsync`; mapping lỗi trong `OpenApiErrorMappingRegistry` |

Không có migration, không cache (ADR-012: lịch sử đổi theo task/finding của module khác), không index mới (index FK `CareTasks.TargetPlantId`,
`CareTaskPlants.PlantId`, `InspectionResults.TargetPlantId`, `Findings.AffectedPlantId` đã có), không sửa code CareTask/Finding/InspectionResult/
HarvestRecord (chỉ đọc bảng). Chi tiết cây chạy 11 truy vấn tuần tự theo khoá có index, mỗi truy vấn giới hạn — chấp nhận ở quy mô hiện tại.

### 14.6 Tiêu chí nghiệm thu UC-043 và test

| # | Tiêu chí | Test |
| --- | --- | --- |
| TC-43-01 | Chi tiết cây của mình: 200, thông tin hiện tại, toạ độ `[kinh độ, vĩ độ]`, `rowVersion` 8 byte | `GetById_WhenOwnerViewsActivePlant_Returns200WithCurrentInfo` (E2E); `GetDetailAsync_WhenPlantOwnedByCaller_ReturnsCurrentInfoAndLocation` (truy vấn) |
| TC-43-02 | Cây/vị trí của owner khác hoặc không tồn tại → 404 | `GetById_WhenPlantBelongsToAnotherOwner_Returns404PlantNotFound`, `GetById_WhenPlantDoesNotExist_Returns404PlantNotFound`, `GetPositionHistory_WhenPositionBelongsToAnotherOwner_Returns404PositionNotFound`; `GetDetailAsync_WhenPlantBelongsToAnotherOwner_ReturnsNull`, `GetDetailAsync_WhenPlantDoesNotExist_ReturnsNull`, `GetPositionHistoryAsync_WhenPositionBelongsToAnotherOwner_ReturnsNull`; handler `Handle_WhenPlantNotVisibleToCaller_ReturnsPlantNotFound`, `Handle_UsesCurrentUserIdAsOwner` (×2); kiểm thử đột biến bỏ lọc chủ sở hữu (truy vấn chi tiết, truy vấn vị trí, E2E) và handler truyền sai id → test đỏ |
| TC-43-03 | Không token → 401; role khác → 403 | `GetById_WithoutToken_Returns401`, `GetById_WhenCallerIsCooperativeRepresentative_Returns403`, `GetPositionHistory_WithoutToken_Returns401`, `GetPositionHistory_WhenCallerIsCooperativeRepresentative_Returns403` |
| TC-43-04 | Cây đã kết thúc vẫn xem được, kèm trạng thái/ngày/lý do kết thúc và 2 mục lịch sử trạng thái (alt 2.1) | `GetById_AfterStatusChange_Returns200WithEndStatusAndStatusHistory`; `GetDetailAsync_WhenPlantEnded_ReturnsEndStatusAndTwoStatusHistoryItems`; `PlantStatusHistoryTests` (6) |
| TC-43-05 | Lịch sử thay cây theo §11.6, `Location` của UC-040 mở được | `GetById_FollowingReplaceLocationHeader_Returns200WithPositionHistory`; `GetDetailAsync_ReturnsPositionHistoryInReplacementOrder` (chuỗi 3 cây cùng ngày) |
| TC-43-06 | Lịch sử liên kết chỉ bản ghi nhắm thẳng vào cây (gồm `SpecificPlants`), tách task khắc phục, không lấy của cây trước | `GetById_WhenLinkedRecordsExist_Returns200WithTasksInspectionsAndFindings`; `GetDetailAsync_ReturnsCareTasksTargetingPlantDirectlyOrAsSpecificPlant`, `GetDetailAsync_ReturnsCorrectiveTasksSeparatelyWithFindingId`, `GetDetailAsync_ReturnsInspectionsAndFindingsOfThePlantOnly`, `GetDetailAsync_DoesNotReturnLinkedHistoryOfPreviousPlantAtSamePosition`; đột biến bỏ nhánh `CareTaskPlants` → test đỏ |
| TC-43-07 | Chưa có lịch sử → 200 rỗng, `harvestHistoryAvailable = false` (alt 4) | `GetById_WhenNoLinkedHistory_Returns200WithEmptyListsAndHarvestUnavailable`; `GetDetailAsync_WhenNoLinkedHistory_ReturnsEmptyListsZeroCountsAndHarvestUnavailable` |
| TC-43-08 | Giới hạn 50 + tổng; thứ tự ổn định | `GetDetailAsync_WhenCorrectiveTasksExceedLimit_ReturnsNewest50AndTotalCount` (51 task), `GetDetailAsync_OrdersLinkedHistoryNewestFirstWithIdTieBreak` |
| TC-43-09 | Vườn `Inactive` vẫn xem được | `GetById_WhenOrchardInactive_Returns200`; `GetDetailAsync_WhenOrchardInactive_ReturnsDetail` |
| TC-43-10 | Lịch sử theo vị trí: chỉ còn cây đã kết thúc; chưa từng có cây | `GetPositionHistory_WhenAllPlantsEnded_Returns200WithEndedPlants`, `GetPositionHistory_WhenPositionNeverHadPlant_Returns200WithEmptyList`; `GetPositionHistoryAsync_WhenPositionOwnedByCaller_ReturnsLocationAndEndedPlants`, `GetPositionHistoryAsync_WhenPositionNeverHadPlant_ReturnsEmptyList` |
| TC-43-11 | id rỗng → 400 mã 3 đoạn | `GetById_WithEmptyGuid_Returns400IdRequired`; `GetPlantDetailQueryValidatorTests`, `GetPlantPositionHistoryQueryValidatorTests` (4 unit) |
| TC-43-12 | Hợp đồng OpenAPI: 2 operation, mã lỗi khai đủ | `OpenApiErrorMappingIntegrityTests`, `OpenApiContractIntegrationTests`, `OpenApiDiskArtifactTests` (26 operation) |

### 14.7 Độ lệch so với thiết kế (Report-3, drawio "fixed", Report-5.1 UTC001–UTC017) — đã chốt 2026-11-02

1. **Tên và đường đọc:** drawio `PlantsController.GetAsync` → `GetByIdAsync` (`Plants_GetById`, theo `.rules/api-contract.md`);
   `IPlantQueries.GetDetailAsync(orchardId, plantId)` → `GetDetailAsync(ownerId, plantId)`: lọc chủ sở hữu trong cùng truy vấn, không lấy vườn
   trước (bớt một truy vấn, không kéo đa giác ranh giới).
2. **Gộp hàm:** Report-5.1 tách 4 hàm (`GetPlantDetailAsync`, `GetPlantStatusHistoryAsync`, `GetPositionReplacementHistoryAsync`,
   `GetPlantOperationalHistoryAsync`) → một endpoint chi tiết (gồm lịch sử trạng thái, lịch sử vị trí của cây, lịch sử liên kết) + một endpoint
   lịch sử theo vị trí.
3. **Mã lỗi:** UTC003/008/012/017 `NotFoundException`, UTC004 `ForbiddenException` + MSG-14 → 404 `Plant.NotFound` / `PlantPosition.NotFound`
   qua `Result` (không exception, không 403 — `.rules/auth.md`); UTC005 `ArgumentException` → 400 `Plant.Id.Required`.
4. **Thứ tự:** UTC006, UTC009 sắp cũ trước → code mới nhất trước (thống nhất với §11.6); FE đảo nếu cần.
5. **Thu hoạch:** UTC013 `harvests = 2` → không trả thu hoạch theo cây, `harvestHistoryAvailable = false` (quyết định người phụ trách
   2026-11-02). UTC016 MSG-12 là việc của FE (backend trả danh sách rỗng).
6. **Lịch sử trạng thái** dựng từ bản ghi cây, không từ `ChangeHistory` (§14.3); `ChangeHistory` vẫn là bảng audit, không hiển thị ở UC này.
7. **Bổ sung so với thiết kế:** kiểm chủ sở hữu + 404, danh sách `findings` riêng, giới hạn 50 + tổng, `rowVersion`, toạ độ GeoJSON để định vị
   trên bản đồ, endpoint lịch sử theo vị trí (quyết định người phụ trách 2026-11-02). Diagram sẽ cập nhật theo code.

### 14.8 Còn mở / việc tiếp theo

- **`rowVersion` cho UC-039/040:** DTO đã trả, request chưa nhận. Khi làm UC-038 Update Plant Information (thao tác đầu tiên sửa cây `Active`
  mà không kết thúc nó — điều kiện §10.8 hết đúng), thêm `rowVersion` tuỳ chọn vào `Plants_ChangeStatus`, `Plants_Replace` (➕ ADDED; `null` =
  bỏ qua kiểm) cùng lúc với UC-038.
- **Thu hoạch theo cây:** cần quyết định nghiệp vụ/schema của module thu hoạch (FE-06) — ngoài phạm vi UC-043.
- **Lịch sử đầy đủ có lọc/phân trang** theo cây thuộc các màn hình FE-04/FE-06 của thành viên khác; UC-043 chỉ hiện 50 mục mới nhất + tổng.
- **Phối hợp:** truy vấn đọc trực tiếp bảng `CareTasks`/`CareTaskPlants`/`InspectionResults`/`Findings`; đổi schema/enum ở đó phải chạy lại
  `PlantDetailQueriesIntegrationTests`.
- Diagram (class + "Sq - View Plant Details and History") sẽ cập nhật theo code. Quyền xem của Đại diện HTX vẫn chưa có UC (như §12.8).

---

## Trước khi chuyển sang APPROVED

- [x] Đã chạy AI review: Đã review qua các đợt W1–W4, P1–P4, quyết định Q1–Q4 và F1 bởi Navigator (2026-10-22).
- [x] Mọi issue AI tìm ra đã được xử lý hoặc ghi vào Out of Scope (xử lý W1–W4, P1–P4, F1 và chuyển nghĩa vụ deferred vào Mục 8).
- [x] Không còn từ mơ hồ: "nhanh", "hợp lý", "thân thiện", "phù hợp"
- [x] Không còn Câu hỏi chưa giải quyết (Q1–Q4 đã đóng cho phạm vi Batch 2 per Duyệt Navigator 2026-10-22).
- [x] Có người review ngoài tác giả (Navigator review độc lập: `BE-domain-batch2-topology-acceptance-2026-10-22.md`).
- [x] Đổi Status → APPROVED, tăng version lên 1.0.0 (chưa commit do chính sách cấm Git trong phiên).
