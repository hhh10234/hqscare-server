# SPEC — Phân cấp Không gian Vườn & Số hóa Cây trồng (Orchard Spatial Hierarchy & Plant Digitization)

> Version: 1.10.0-uc044-approved-design | Owner: Navigator backend | Ngày: 2026-11-22
> Status: **UC044 §18 và UC042 delta §15 APPROVED DESIGN ONLY** — Giữ nguyên acceptance UC042/UC043 và lịch sử UC038; các tham số search mới và spatial summary chưa implementation/runtime acceptance. Duyệt Navigator masterplan `2026-11-17-fe03-fe04-focused-testing`, snapshot trước Duyệt tại workspace Navigator `reviews/uc044-contract-before-approval-20261122/` qua runner511. Chỉ mở đặc tả/tài liệu test theo quyền ngày2026-11-22; không source/NUnit/build/test/restore/runtime/SQL/DB options/Git/publication/FE/deployment/DONE. UC038 §17 và các gate vận hành hiện hành giữ nguyên.

## Lịch sử sửa đổi

| Phiên bản | Ngày | Người sửa / Vai trò | Căn cứ duyệt & Nội dung thay đổi |
| --- | --- | --- | --- |
| 1.10.0-uc044-approved-design | 2026-11-22 | Navigator backend | Duyệt thiết kế read-only UC044 §18 và seam isEmptyPosition/fruitType UC042 trong thân §15; đồng bộ §8. Physical occupancy khác filtered plant statistics; bounded breakdown/locate/consistent snapshot/AC. Snapshot trước Duyệt runner511 tại workspace Navigator. Chưa implementation, OpenAPI publication, DB configuration hoặc runtime acceptance; không thay acceptance lịch sử. |
| 1.9.0-uc038-integrated-design | 2026-11-07 | Navigator backend | Hợp nhất design UC038 vào §17 trên PR20 đã accepted, giữ nguyên §14/15/16 và AC lịch sử. Đồng bộ thân §10.4/10.8 và §11.4/11.9 cho bounded breaking rowVersion prerequisites; full GET17 dùng UC043, PUT10 riêng. Snapshot trước union được ghi log24; execution/nonDB theo Duyệt plan, chưa migration/SQL/runtime/UC038 acceptance. |
| 1.8.1-uc038-d1-design | 2026-11-07 | Navigator backend | Sau PR20 merge1642004 áp D1 vào thân §15.2: duy nhất full GET detail17 UC043, editor location.positionId/version; PUT snapshot10 riêng, không history reread. Khi hợp nhất giữ UC042§15/UC043§16 và chuyển UC038§17. Snapshot trước sửa tại hồ sơ Navigator uc038-before-pr20-resume-20261107; chưa nghiệm thu UC038 hoặc mở migration/SQL/runtime qua sửa SPEC. |
| 1.8.0-approved-design | 2026-11-06 | Navigator backend | Issue32: §15 UC038/read snapshot, bounded breaking client-version prerequisites UC039/activeUC040, nullable audit IP/migration refusal Down và retention startup/periodic fail-closed. Người dùng trực tiếp chốt IP30ngày/access hạn chế/restore purge-before-use; backup expiry chưa xác minh. Snapshot trướcDuyệt SHA256 4c6cda8e0e4604634ff61fb85a5e70d5f7e8b4013874914d29194da9013cdb2c. Chỉ lập planDRAFT, chưa implementation/runtime approval. |
| 1.8.3-integration-accepted | 2026-11-07 | Navigator | Nghiệm thu implementation UC042/043 trên merged tree develop986e90c: hai full runs 2536 pass/lượt, SQL bounds/counts/projection, mutation red→restore→green, changed executable coverage 731/733 lines và 112/112 branch paths; generation2 byte-equal và baseline preserved. Sửa mô tả SQL thực đo và HTTP enum binding trong thân SPEC. Git/CI/merge/publication kiểm riêng; không claim FE/deployment hoặc UC038 đạt. |
| 1.8.2-integration-design | 2026-11-06 | Navigator | Hợp nhất SPEC develop986e90c với PR20 sau snapshot/duyệt HOW; giữ nguyên thân UC037§14 và AC lịch sử, chuyển UC042→§15/UC043→§16, cập nhật references hiện hành. Giữ toàn bộ lịch sử số mục cũ. Chốt D1/D2 trong thân SPEC; chưa acceptance merged tree hoặc mở G3/G4. |
| 1.8.1-how-decisions | 2026-11-06 | Navigator | Chốt D1 giữ full GET detail UC043, UC038 dùng detail đọc/version và PUT snapshot riêng; chưa thực hiện UC038. Chốt D2 timeline suy dựng gồm historical terminal và same-day terminal trước Active, không phải audit events hoặc transactional snapshot; sửa thân §15.3/§15.8. HOW/G1/G2 chỉ theo Duyệt plan PR20, chưa acceptance. Khi merge giữ UC037 §14, chuyển UC042→§15, UC043→§16 bởi Navigator. |
| 1.8.1-approved-design | 2026-11-06 | Navigator | Duyệt thiết kế read-only UC-042 §14 / UC-043 §15 trong phạm vi người dùng giao tích hợp PR20; chỉ mở lập plan DRAFT, chưa execution/acceptance. Phân biệt claims kiểm chứng lịch sử với nghiệm thu merged tree mới; loại bỏ đề xuất nullable token bỏ qua kiểm ở §15.8 vì không đủ bảo vệ stale-after-commit khi UC038 sửa Active Plant. GET detail giữ contract UC043 trong PR20; phương án hợp nhất snapshot UC038 phải trình riêng trước triển khai tiếp. Snapshot và nguồn duyệt tại hồ sơ Navigator PR20 ngày2026-11-06. |
| 1.8.0 | 2026-11-05 | Người phụ trách UC-039–043 (duong0701) | Gộp `develop` (UC-035, UC-036) vào nhánh `feat/uc40-record-plant-replacement`: hai nhánh cùng thêm mục 13. Giữ **Mục 13 = UC-036** của `develop` (đã được Navigator duyệt thiết kế); đánh số lại mục của nhánh này: UC-042 **Mục 13 → Mục 14**, UC-043 **Mục 14 → Mục 15** (kể cả mục con và tham chiếu chéo trong §10–§12, Mục 8 và `API-CHANGELOG.md`). Các dòng lịch sử 1.6.0 và 1.7.0 giữ nguyên số mục cũ. Không đổi nội dung đặc tả nào khác. |
| 1.7.1-approved-design | 2026-11-06 | Navigator backend | Đính chính lỗi thiết kế của Navigator trong §14: tái dùng inactive errors hiện hành là HTTP409, không tạo cùng code khác status; selected cap và Active reason là field validation theo ADR016. Không giảm test/coverage/atomicity gates hoặc mở UC khác. Hồ sơ review `UC-037-source-review-r1-20261106.md`. |
| 1.7.0-approved-design | 2026-11-06 | Navigator backend | Issue #29, plan `2026-11-06-register-plants-to-positions`, review R1/R2/R3: phê duyệt §14 UC-037, selected đaRow/AllEmptyInRow, history2A, lifecycle4status, cap500 + scalar/501sentinel, versioned canonicalJSON SHA256 confirmation, atomic audit, exact Plant index mapping và test gates. Cập nhật thân §3, §8; không migration/package hoặc rewrite UC039040. |
| 1.6.0-draft | 2026-11-05 | Writer hồ sơ được chỉ định | Quyết định kỹ thuật của Navigator ngày 2026-11-05 (Duyệt Navigator plan 2026-11-05, prompt `UC-036-resume-spec-draft-2026-11-05.md`): Bổ sung **Mục 13** (EARS, hợp đồng API cho preview/generate/append/correction, thuật toán phân bổ hình học tất định, `LayoutSnapshotToken` cho optimistic concurrency, chính sách tái tạo inplace bảo toàn danh tính và history guard, tiêu chí nghiệm thu và test); cập nhật ghi chú đầu Mục 8 cho UC-036. Không sửa Domain/Persistence đã duyệt, không migration, không thêm package. |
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
- WHEN đăng ký cây qua Application/API UC-037, THE hệ thống SHALL áp dụng §14: chỉ tạo trên vị trí chưa từng có Plant; vị trí có history nhưng không Active SHALL bị từ chối whole-batch và chuyển UC-040; selected đaRow cùng owned orchard, mixed occupied chỉ ghi remaining sau confirmation snapshot hợp lệ; AllEmptyInRow xét toàn bộ noActive candidates, không bỏ qua historical positions. Factory kỹ thuật ở dòng trên không cấp phép bypass history boundary này.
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
> UC-041. **Cập nhật 2026-11-05 (v1.6.0-draft):** **UC-036 Configure Plant Positions** được đặc tả tầng Application/API dạng DRAFT tại
> **Mục 13** (đang chờ Navigator duyệt); các gạch đầu dòng liên quan tới thuật toán nội suy toạ độ và Command/Query/API của UC-036
> dưới đây được thay thế bởi Mục 13 đã phê duyệt thiết kế. **UC037 được mở Application/API theo §14** riêng cho registration, giữ history boundary và acceptance lịch sử. **UC042 Search theo §15 và UC043 Detail/History theo §16 được duyệt thiết kế tích hợp PR20 ngày2026-11-06**, thay thế riêng các lệnh hoãn read-only CQRS/API/GeoJSON tương ứng dưới đây; claims implementation lịch sử vẫn cần kiểm merged tree. UC038 và UC044 không được mở execution bởi PR20; UC033–035 và Batch2 giữ phạm vi/lịch sử hiện hành. Không suy mở toàn bộ Plant APIs. **UC038 §17** mở thiết kế correction/prerequisites version và audit-retention riêng; execution chỉ theo Duyệt plan issue32, không mở UC044 hoặc thay acceptance PR20.

> **Cập nhật 2026-11-22:** UC044 được mở **thiết kế Application/API và tài liệu test** theo §18; các lệnh hoãn summary/CQRS/DTO/API tương ứng bên dưới được thay bởi contract §18 và search seam §15.3/.4/.6/.8. Chưa mở triển khai Controllers/Handlers/OpenAPI, execution, DB options hoặc publication. Câu không mở UC sau UC038 trong lịch sử không chặn quyền đặc tả UC044 mới này; mọi giới hạn khác giữ nguyên.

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
  `{ newStatus, effectiveDate (yyyy-MM-dd), reason, rowVersion (required base64 SQL8bytes), confirmedOpenTasksVersion? (string | null, ≤ 64 ký tự) }`; thành công **200**
  body rỗng. (Trước 1.3.0 là cờ `confirmOpenTasks`; 1.3.0 là `confirmedOpenTaskIds` — đều đã bỏ.)
- Mã lỗi: 400 (`Plant.Id.Required`, `Plant.NewStatus.Required`, `Plant.NewStatus.InvalidValue`, `Plant.EffectiveDate.Required`,
  `Plant.Reason.Required`, `Plant.Reason.TooLong`, `Plant.ConfirmedOpenTasksVersion.TooLong`, `Plant.StatusEffectiveDateBeforePlantingDate`,
  `Plant.StatusEffectiveDateInFuture`, `Plant.RowVersion.Required`, `Plant.RowVersion.InvalidFormat`), 401, 403, 404 `Plant.NotFound`, 409 (`Plant.CannotChangeTerminalPlant`,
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

- **UC038 §17 prerequisite design, chưa nghiệm thu:** giả định ID/state đủ vì Plant chỉ Active→terminal hết hiệu lực khi correction Active được thêm. UC039 nhận required client rowVersion base64 SQL8bytes từ canonical GET detail UC043; sau owner/inactive/terminal guards compare trước tasks và gán OriginalValue qua repository. Missing/invalid400 Plant.RowVersion.Required/InvalidFormat; stale/save-race409 Common.ConcurrencyConflict, không fetch latest/retry. Task confirmation độc lập.
- Xác nhận task đang mở gắn với **phiên bản** của tập task người dùng đã xem (`confirmedOpenTasksVersion`, sửa đổi 1.5.0 — §10.3; bản 1.3.0 dùng danh sách id).
- ~~Cho UC-040/043: `PlantRepository.GetHistoryByPositionIdAsync` chỉ sắp theo `StatusEffectiveDate` — trùng ngày khi thay cây
  nên thứ tự không xác định; cần tiêu chí sắp xếp ổn định.~~ **Đã đóng ở v1.2.0** — xem §11.6.
- Lịch sử thu hoạch theo từng cây (UC-043) chưa liên kết được: `HarvestRecord` chỉ gắn Zone + mùa vụ.
- **Cập nhật 1.7.0 (§16):** DTO chi tiết cây đã trả `rowVersion`; việc nhận lại ở request UC-039/040 làm cùng UC-038 (§16.8). Thu hoạch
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
  `{ currentPlantId (uuid | null), varietyId, plantingDate (yyyy-MM-dd), reason?, rowVersion? (conditional §17.4), confirmedOpenTasksVersion? (string | null) }`;
  thành công **201**, body `{ id }` (id cây mới), header `Location: /api/plants/{id}` (canonical GET detail UC043 §16, editor theo §17.2).
  `required` trong OpenAPI: `currentPlantId`, `varietyId`, `plantingDate` — `reason` tuỳ chọn vì chỉ bắt buộc khi cây cũ còn
  `Active` (kiểm ở Domain, 400 `Plant.StatusReasonRequired`); currentPlantId schema required-nullable giữ publication cũ, runtime omission bind null theo behavior hiện hữu. Không JsonRequired/presence tracking; conditional rowVersion và IDguard/version precedence theo §17.4.
  (Trước 1.3.0: không có `currentPlantId`, xác nhận task bằng cờ `confirmOpenTasks`; 1.3.0: `confirmedOpenTaskIds` — đã bỏ ở 1.5.0.)
- Mã lỗi: 400 (`Plant.PlantPositionId.Required`, `Plant.VarietyId.Required`, `Plant.PlantingDate.Required`, `Plant.Reason.TooLong`,
  `Plant.ConfirmedOpenTasksVersion.TooLong`, `Plant.PlantingDateInFuture`, `Plant.StatusReasonRequired`,
  `Plant.StatusEffectiveDateBeforePlantingDate`, `Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate`,
  `Plant.RowVersion.Required`, `Plant.RowVersion.InvalidFormat`, `Plant.RowVersion.NotAllowed`), 401, 403, 404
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
  `.rules/cqrs.md`), lấy giờ từ `ChangeHistories` (không bảo đảm có dòng audit cho dữ liệu seed/lịch sử cũ; UC-037 mới theo §14 bắt buộc Create audit nhưng không đổi sort hiện hành), CTE đệ quy SQL thô.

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

- **UC038 §17.4 prerequisite design, chưa nghiệm thu:** Active replacement nhận client rowVersion theo conditional matrix; currentPlantId giữ identity guard, không thay version. Validation400 Required/InvalidFormat/NotAllowed; stale/save-race409 Common.ConcurrencyConflict. Terminal immutable path và task/reason/201{id}/Location/unique-conflict semantics giữ nguyên.
- Header `Location` trỏ `/api/plants/{id}`; endpoint GET tương ứng chưa có cho tới UC-043. **Đã đóng ở 1.7.0** — `Plants_GetById` (§16.4).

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
   còn cây `Active` qua `Plants_GetPositionHistory` (§16).

### 12.8 Còn mở / việc tiếp theo

- Spatial index cho `PlantPositions.Coordinates` và `PlantingRows.RowLineGeometry` vẫn hoãn (Mục 8); lọc vùng trên hai lớp này chưa dùng
  index — chấp nhận ở quy mô hiện tại, xem lại khi có dữ liệu thật.
- Quyền xem bản đồ của Đại diện HTX (Mục 2) chưa có UC.
- Giới hạn Vị trí (5 000) được kiểm gián tiếp qua giới hạn Zone (cùng cơ chế `Take(max + 1)`).

---

## 13. Bổ sung tầng Application/API — UC-036 Configure Plant Positions (v1.6.0-approved-design, 2026-11-05)

> Trạng thái mục này: **APPROVED thiết kế** theo Duyệt Navigator 2026-11-05 (Issue #24, task `T-20261105-plant-position-configuration`).
> Thiết kế tuân thủ các quyết định kỹ thuật có giới hạn của Navigator ngày 2026-11-05 (Duyệt Navigator plan 2026-11-05,
> snapshot trước quyết định: plan `3d5c2d7157af4c90b17aa7dfba12cfd897b7ca0ad110ce9ae17399e5e99aabc7`,
> SPEC `0cd758f1a690d0e31765b0a4a27154358f3f162d799ad18a906e6014d30a644d`).
> Chốt chính sách toàn cục: Không hỗ trợ giảm số lượng vị trí ($N < M$) ở mọi trạng thái (kể cả có hay không có lịch sử), từ chối với `409 Conflict` (`PlantPosition.ReductionNotSupported`). Không hard-delete, không soft-delete, không migration.

### 13.1 Bối cảnh & Mục tiêu

- UC-036 (Report-3 mục II.1.36, màn hình 5.1.2; tài liệu nghiệp vụ F05:47–48; sequence diagram "Sq - Configure Plant Positions")
  cho phép Chủ vườn (`OrchardOwner`) cấu hình toạ độ không gian cho các vị trí trồng cây (`PlantPosition`) trên từng luống cây (`PlantingRow`)
  thuộc phân khu (`Zone`).
- Phân hệ hỗ trợ 4 nghiệp vụ chính:
  1. **Xem trước cấu hình toạ độ (Preview Layout):** Tính toán toạ độ ứng viên tự động dọc theo đường luống (`Generate`) hoặc phần đuôi còn lại (`Append`) mà không ghi nhận thay đổi vào cơ sở dữ liệu.
  2. **Thực thi cấu hình toạ độ (Commit Layout):** Lưu trữ kết quả phân bổ sau khi người dùng đã xem và xác nhận trực quan trên bản đồ, được bảo vệ bằng token kiểm tra tính tươi mới (optimistic freshness digest).
  3. **Hiệu chỉnh thủ công (Manual Correction):** Điều chỉnh toạ độ thực tế của một vị trí trồng cây đơn lẻ trong phạm vi phân khu.
  4. **Truy vấn danh sách vị trí (List Positions):** Liệt kê các vị trí hiện có trên luống cây theo thứ tự mã vị trí tăng dần.
- Thiết kế chuẩn hoá theo mô hình 2 pha (Preview $\rightarrow$ Confirm/Commit) nhằm bảo đảm trải nghiệm bản đồ nhất quán và ngăn chặn sai lệch cấu hình ngoài ý muốn.

### 13.2 Actor, Xác thực & Phân quyền

- **Actor hợp lệ:** Duy nhất **Chủ vườn (`OrchardOwner`)** sở hữu vườn chứa luống cây.
- **Xác thực:** Bắt buộc JWT Bearer Token hợp lệ. Thiếu hoặc token không hợp lệ trả về `401 Unauthorized` theo chuẩn RFC 9457 (ADR-003, ADR-018).
- **Phân quyền vai trò:** Yêu cầu vai trò `OrchardOwner`. Các vai trò khác (kể cả `CooperativeRepresentative` hay `SystemAdmin`) bị từ chối với `403 Forbidden` (`ApiErrorCodes.Forbidden` - `"Auth.Forbidden"`, ADR-011, ADR-017, xử lý bởi `ProblemDetailsAuthorizationMiddlewareResultHandler`).
- **Cô lập dữ liệu & Chống rò rỉ tài nguyên (ADR-008, ADR-014, GBR-04, GBR-34):**
  - Danh tính người gọi được trích xuất duy nhất từ `ICurrentUser.Id`.
  - Phân cấp đối tượng được kiểm tra tuần tự từ gốc:
    1. Vườn: `MemberOrchard` thoả mãn `Id == orchardId && OwnerId == currentUser.Id`. Nếu không tìm thấy $\rightarrow$ trả về `404 Not Found` (`MemberOrchard.NotFoundForOwner`).
    2. Phân khu: `Zone` thoả mãn `Id == zoneId && MemberOrchardId == orchard.Id`. Nếu không tìm thấy $\rightarrow$ trả về `404 Not Found` (`Zone.NotFound`).
    3. Luống: `PlantingRow` thoả mãn `Id == rowId && ZoneId == zone.Id`. Nếu không tìm thấy $\rightarrow$ trả về `404 Not Found` (`PlantingRow.NotFound`).
    4. Vị trí: `PlantPosition` thoả mãn `Id == positionId && PlantingRowId == row.Id`. Nếu không tìm thấy $\rightarrow$ trả về `404 Not Found` (`PlantPosition.NotFound`).
  - **Quy tắc bảo mật tuyệt đối:** Trường hợp tài nguyên thuộc sở hữu của chủ vườn khác hoặc không tồn tại trong hệ thống, API **luôn trả về 404 Not Found**, tuyệt đối không trả về 403 Forbidden để ngăn ngừa tấn công thăm dò và liệt kê ID tài nguyên (resource enumeration).
- **Bảo vệ trạng thái vườn:** Nếu vườn ở trạng thái `Inactive`, mọi thao tác ghi/cấu hình bị từ chối với `409 Conflict` (`MemberOrchard.OrchardInactive`). Thao tác đọc (`GET`, `POST .../preview`) vẫn được phép phục vụ tra cứu/xem trước.

### 13.3 Yêu cầu chức năng theo cú pháp EARS

- **Yêu cầu phổ quát (Ubiquitous):**
  - `UBIQ-36-01`: Hệ thống PHẢI lưu trữ toạ độ vị trí cây trồng (`PlantPosition.Coordinates`) dưới dạng hình học điểm WGS84 (Point SRID 4326) gắn liền với luống cây và phân khu xác định.
  - `UBIQ-36-02`: Hệ thống PHẢI đảm bảo toạ độ của mọi vị trí cây trồng luôn nằm hoàn toàn bên trong ranh giới đa giác của phân khu sở tại (`zonePolygon.Covers(point) == true`).
  - `UBIQ-36-03`: Hệ thống PHẢI thực thi mọi thao tác thay đổi cấu hình vị trí cây trồng theo cơ chế nguyên tử (atomic transaction) và đồng bộ dưới sự điều phối của giao dịch không gian cấp vườn (`SpatialTransactionBehaviour` kết hợp `sp_getapplock` trên tài nguyên `Orchard_Spatial_{orchardId:N}`).
- **Yêu cầu theo sự kiện (Event-driven):**
  - `EVT-36-01`: KHI Chủ vườn yêu cầu xem trước bố cục (`POST .../positions/preview`), hệ thống PHẢI đọc một snapshot nhất quán (coherent read-only snapshot) của phân khu, luống và các vị trí hiện hữu, tính toán toạ độ các vị trí ứng viên theo giải thuật nội suy tuyến tính tất định, kiểm tra tính bao hàm của phân khu và trả về danh sách toạ độ kèm mã tiêu hoá tươi mới `layoutSnapshotToken` (không tạo đột biến dữ liệu, không có hạn dùng theo đồng hồ).
  - `EVT-36-02`: KHI Chủ vườn gửi yêu cầu thực thi bố cục (`POST .../positions`) kèm `layoutSnapshotToken`, hệ thống PHẢI tái kiểm tra tính tươi mới của cấu hình dưới khoá giao dịch độc quyền cấp vườn, kiểm tra ràng buộc cây trồng hiện hữu qua truy vấn cơ sở dữ liệu trực tiếp, áp dụng cập nhật tại chỗ bảo toàn mã hiện hữu và ghi nhận lịch sử biến động (`ChangeHistory`).
  - `EVT-36-03`: KHI Chủ vườn gửi yêu cầu hiệu chỉnh thủ công (`PATCH .../positions/{positionId}`), hệ thống PHẢI xác thực toạ độ mới nằm trong phân khu, kiểm tra xung đột phiên bản đồng thời (`RowVersion`), thực thi cập nhật toạ độ và ghi nhận `ChangeHistory` (hoặc xử lý No-op khi toạ độ trùng khớp tuyệt đối).
  - `EVT-36-04`: KHI Chủ vườn gửi yêu cầu truy vấn danh sách (`GET .../positions`), hệ thống PHẢI trả về toàn bộ vị trí cây trồng thuộc luống sắp xếp theo thứ tự `PositionCode` tăng dần kèm trạng thái có cây trồng liên kết (`hasPlant`).
- **Yêu cầu theo trạng thái (State-driven):**
  - `STATE-36-01`: TRONG KHI luống cây đang có bất kỳ cây trồng nào từng tồn tại (dù `Active` hay đã `Ended`), hệ thống PHẢI từ chối mọi yêu cầu thực thi chế độ tái sinh toàn bộ (`Generate`). Ngược lại, chế độ bổ sung (`Append`) ĐƯỢC PHÉP thực thi khi luống đã có cây trồng, với điều kiện toàn bộ vị trí và cây trồng hiện hữu được giữ nguyên hoàn toàn không bị dịch chuyển hay đột biến.
  - `STATE-36-02`: TRONG KHI luống cây đã có sẵn các vị trí trống và người dùng thực thi chế độ `Generate`, hệ thống PHẢI áp dụng cơ chế cập nhật tại chỗ (inplace update), bảo toàn định danh khoá chính `Id` và giữ nguyên `PositionCode` hiện tại của các bản ghi hiện hữu (kể cả khi dãy mã có khoảng trống), cấp phát mã mới tiếp nối từ $\max(\text{PositionCode}) + 1$ khi tăng số lượng.
- **Yêu cầu khi xảy ra lỗi ngoài ý muốn (Unwanted behaviour):**
  - `UNWANT-36-01`: NẾU vườn, phân khu, luống hoặc vị trí không tồn tại hoặc không thuộc quyền sở hữu của người gọi, hệ thống PHẢI trả về mã trạng thái HTTP `404 Not Found`.
  - `UNWANT-36-02`: NẾU có bất kỳ toạ độ vị trí ứng viên hoặc toạ độ hiệu chỉnh nào nằm ngoài ranh giới đa giác phân khu, hệ thống PHẢI từ chối thao tác với mã trạng thái HTTP `400 Bad Request` (`PlantPosition.NotWithinZonePolygon`).
  - `UNWANT-36-03`: NẾU mã tiêu hoá `layoutSnapshotToken` không khớp với trạng thái dữ liệu nền, hình học luống/phân khu, số lượng, chế độ, danh sách vị trí hiện hữu hoặc toạ độ ứng viên tại thời điểm lưu, hệ thống PHẢI từ chối thao tác với mã trạng thái HTTP `409 Conflict` (`PlantPosition.LayoutStale`).
  - `UNWANT-36-04`: NẾU người dùng yêu cầu bổ sung (`Append`) khi chiều dài phần đuôi luống còn lại không còn tiến khả dụng ($\Delta L \le 0$ hoặc bước tiến toạ độ đo không phân biệt được trong độ chính xác số thực), hệ thống PHẢI từ chối với mã trạng thái HTTP `409 Conflict` (`PlantPosition.RowLengthExhausted`) và hướng dẫn kéo dài luống bằng UC-035 trước khi cấu hình.
  - `UNWANT-36-05`: NẾU thao tác tái tạo (`Generate`) yêu cầu số lượng vị trí ít hơn số lượng vị trí hiện hữu trên luống ($N < M$), hệ thống PHẢI từ chối với mã trạng thái HTTP `409 Conflict` (`PlantPosition.ReductionNotSupported`).
  - `UNWANT-36-06`: NẾU số lượng vị trí yêu cầu ($N$ hoặc $K$) vượt ngưỡng giới hạn bảo vệ tài nguyên kỹ thuật hoặc tổng số vị trí trên luống vượt quá sức chứa kỹ thuật tối đa ($M + K > M_{max\_row}$), hệ thống PHẢI từ chối với mã trạng thái HTTP `400 Bad Request`.
- **Yêu cầu phức tạp / Tuỳ chọn (Complex/Optional):**
  - `CPLX-36-01`: TRONG TRƯỜNG HỢP luống cây đã có vị trí và thực hiện chế độ `Append`, hệ thống PHẢI xác định điểm neo cuối theo mã vị trí lớn nhất ($\max(\text{PositionCode})$), giải quyết trường hợp điểm neo chiếu vuông góc trùng nhiều vị trí bằng giá trị toạ độ đo lớn nhất ($\max(m)$), và phân bổ đều $K$ vị trí mới trên khoảng nửa mở $(m_{last}, L]$.

### 13.4 Hợp đồng API chi tiết

#### 13.4.1 Cấu trúc Route & Phân cấp Đường dẫn
- Tiền tố API: `/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions`
- Mọi định danh `{orchardId}`, `{zoneId}`, `{rowId}`, `{positionId}` đều là kiểu `Guid`.

#### 13.4.2 Xem trước Cấu hình Toạ độ (Preview Layout)
- **Phương thức & Tuyến:** `POST /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/preview`
- **Mục đích:** Đọc một snapshot nhất quán (coherent read-only snapshot) của phân khu, luống và các vị trí hiện hữu, tính toán toạ độ ứng viên và sinh token bảo vệ đồng thời `layoutSnapshotToken`, không thay đổi trạng thái cơ sở dữ liệu (không phát lệnh `ISpatialCommand`, không chiếm giữ khoá ứng dụng độc quyền cấp vườn).
- **Cơ chế Kỹ thuật Thực thi Snapshot Nhất quán (HOW):**
  - **Khắc phục nhận định sai về locking `READ COMMITTED`:** Theo tài liệu Microsoft Learn ([SET TRANSACTION ISOLATION LEVEL](https://learn.microsoft.com/en-us/sql/t-sql/statements/set-transaction-isolation-level-transact-sql?view=sql-server-ver17)), khi tính năng Read Committed Snapshot Isolation (RCSI) không được bật trên cơ sở dữ liệu, câu lệnh `SELECT` dưới mức cô lập mặc định `READ COMMITTED` sử dụng shared locks (khoá đọc chia sẻ) và giải phóng khoá ngay sau khi quét qua từng hàng hoặc từng trang dữ liệu (row-by-row / page-by-page release). Do đó, một câu lệnh `SELECT` đơn lẻ kết hợp `AsNoTracking()` không mặc nhiên bảo đảm được một lát cắt dữ liệu nhất quán tại một thời điểm (statement snapshot) và không bảo đảm tính non-blocking (các shared locks vẫn có thể chặn writer hoặc bị writer chặn). Hệ thống không thay đổi cấu hình database (không bật RCSI/Snapshot Isolation) và không thêm migration.
  - **Phương án Kỹ thuật đã Chốt:** Để bảo đảm snapshot đọc thực sự nhất quán giữa các bảng `Zones`, `PlantingRows`, `PlantPositions`, `Plants` và `ChangeHistories`, dịch vụ truy vấn hạ tầng (`IPlantPositionQueries`) thực thi đọc DTO detached bên trong một **giao dịch read-only tường minh với mức cô lập `IsolationLevel.Serializable` trong thời gian ngắn**:
    - Toàn bộ việc kiểm tra phân cấp sở hữu, đếm kiểm soát ngân sách metadata/count, đọc hình học `Zone`/`Row`, nạp danh sách `PlantPositions`, kiểm tra cờ tồn tại `Plants` và kiểm tra lịch sử biến động `ChangeHistories` cho các vị trí dôi dư được thực thi trong CÙNG một giao dịch Serializable này.
    - SQL Server giữ các khoá đọc và khoá phạm vi (read/range locks) trong suốt thời gian giao dịch để ngăn chặn phantom read và writer xen ngang.
    - **Giải phóng giao dịch ngay lập tức (Immediate Dispose):** Giao dịch Serializable được commit/dispose ngay sau khi sao chép xong toàn bộ dữ liệu DTO detached bất biến vào bộ nhớ, **TRƯỚC KHI** thực hiện bất kỳ phép tính toán nội suy hình học NTS nào, trước khi sinh mã băm SHA-256 digest, trước khi tuần tự hoá JSON và trước khi trả về client.
    - **Ranh giới khóa & Khả năng tranh chấp:** Thao tác xem trước **KHÔNG gọi `ISpatialCommand` và KHÔNG chiếm giữ khoá ứng dụng độc quyền (`sp_getapplock`)** trên tài nguyên `Orchard_Spatial`. Tuy nhiên, vì sử dụng `IsolationLevel.Serializable` trong thời gian ngắn, thao tác **có thể giữ read/range locks và có thể tạm thời block hoặc bị block bởi các writer khác** trên cùng phạm vi dữ liệu; tài liệu không đưa ra cam kết snapshot không khóa hay zero contention.
    - Tầng Application chỉ gọi abstraction `IPlantPositionQueries`, hoàn toàn không phụ thuộc hay sử dụng trực tiếp `DbContext` (tuân thủ triệt để ADR-001 và ADR-001b).
    - Áp dụng cơ chế transaction read-only Serializable ngắn và kiểm soát ngân sách tương tự cho API truy vấn danh sách vị trí phục vụ đối soát (`GET /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions`).
  - **Phát hiện Writer Xen ngang tại Commit:** Bất kỳ thao tác ghi nào diễn ra xen ngang sau khi giao dịch preview đã giải phóng sẽ làm thay đổi trạng thái dữ liệu nền, dẫn đến `ExpectedToken` tính lại tại bước commit bị sai lệch và bị từ chối ngay lập tức với lỗi `409 Conflict` (`PlantPosition.LayoutStale`).
- **Request Body (`PreviewPlantPositionsRequest`):**
  ```json
  {
    "mode": "Generate",
    "count": 10
  }
  ```
  - `mode` (string, required): Giá trị hợp lệ là `"Generate"` hoặc `"Append"`.
  - `count` (integer, required): Số nguyên dương $\ge 1$. Đại diện cho tổng số vị trí mong muốn trong chế độ `"Generate"`, hoặc số vị trí bổ sung thêm trong chế độ `"Append"`.
- **Quy ước đơn vị toạ độ, Thứ tự sắp xếp & Tính toán Mã:**
  - Toạ độ trả về chuẩn WGS84 (`longitude` kinh độ, `latitude` vĩ độ tính theo độ thập phân, số thực chính xác cao `G17`). `measureAlongRow` tính bằng độ dài Euclid kinh/vĩ độ thô (geometry degrees) từ điểm bắt đầu của luống.
  - **Quy tắc cấp mã vị trí (`positionCode`) trong Preview:**
    - Đối với luống trống hoàn toàn: cấp mã tuần tự từ $1 \dots N$.
    - Đối với luống đã có $M$ vị trí trống hiện hữu ($E_1, \dots, E_M$ sắp xếp theo `PositionCode` tăng dần):
      - Phần giao thoa $k = 1 \dots \min(M, N)$: Giữ nguyên `positionCode` hiện có của $E_k$ (kể cả khi dãy mã có khoảng trống như `2, 5`), gắn `expectedAction = "InplaceUpdate"` và `existingPositionId = E_k.Id`.
      - Phần bổ sung khi $N > M$: Cấp mã tuần tự bắt đầu từ $\max(\text{PositionCode}) + 1 \dots \max + (N - M)$, gắn `expectedAction = "Create"` và `existingPositionId = null`. Bắt buộc kiểm tra chống tràn số nguyên (`int.MaxValue`).
      - Phần dôi dư khi $N < M$: Theo chính sách toàn cục đã duyệt, hệ thống từ chối ngay với mã lỗi `409 Conflict` (`PlantPosition.ReductionNotSupported`). Không hỗ trợ giảm số lượng vị trí ở bất kỳ trạng thái nào; không thực hiện xoá thực thể và không nạp lịch sử dư thừa.
    - Đối với chế độ `Append`: Giữ nguyên toàn bộ vị trí hiện hữu, cấp mã cho $K$ vị trí mới bắt đầu từ $\max(\text{PositionCode}) + 1 \dots \max + K$, gắn `expectedAction = "Create"`. **Chế độ `Append` được phép thực hiện ngay cả khi luống đã có cây trồng** (không bị chặn bởi điều kiện cây trồng).
  - Danh sách `positions` trả về luôn được sắp xếp tăng dần theo `positionCode`.
- **Đặc tính Token Preview (`layoutSnapshotToken`):**
  - Token được sinh ra từ snapshot nhất quán tại thời điểm preview, **hoàn toàn không có thời hạn hết hạn theo đồng hồ (no clock-based expiry, không dùng Redis TTL)**. Token có giá trị vô hạn chừng nào trạng thái dữ liệu nền trong DB (Zone, Row, các vị trí hiện hữu) và các tham số đầu vào không thay đổi.
  - Token là mã digest phục vụ kiểm soát đồng thời lạc quan, **không phải vé phân quyền (authorization ticket) hay chứng thư bảo mật**. Mọi quyền hạn, trạng thái cây trồng và ranh giới không gian đều được kiểm tra lại đầy đủ tại thời điểm commit.
- **Xử lý Cây trồng trong Preview:**
  - Nếu `mode == "Generate"` và phát hiện luống đã có bất kỳ cây trồng nào (Active hoặc Ended): endpoint **lập tức từ chối với lỗi `409 Conflict` (`PlantPosition.CannotRegenerateWithPlants`)**, không trả về 200 và không dùng cờ phân tích thay thế.
  - Nếu `mode == "Append"`: luống có cây trồng vẫn xem trước bình thường, trường `cannotRegenerateDueToPlants = false`.
- **Response `200 OK` (`PlantPositionPreviewResponse`):**
  ```json
  {
    "mode": "Generate",
    "count": 10,
    "layoutSnapshotToken": "43_chars_base64url_sha256_digest_no_padding...",
    "positions": [
      {
        "positionCode": 2,
        "coordinates": {
          "longitude": 105.1234567,
          "latitude": 10.1234567
        },
        "measureAlongRow": 0.0,
        "expectedAction": "InplaceUpdate",
        "existingPositionId": "7ca85f64-5717-4562-b3fc-2c963f66afa1"
      },
      {
        "positionCode": 6,
        "coordinates": {
          "longitude": 105.1245678,
          "latitude": 10.1245678
        },
        "measureAlongRow": 0.0011111,
        "expectedAction": "Create",
        "existingPositionId": null
      }
    ],
    "surplusCount": 0,
    "surplusPositionIds": [],
    "cannotReduceDueToHistory": false,
    "cannotRegenerateDueToPlants": false,
    "boundingBox": {
      "minLongitude": 105.1234567,
      "minLatitude": 10.1234567,
      "maxLongitude": 105.1245678,
      "maxLatitude": 10.1245678
    }
  }
  ```

#### 13.4.3 Thực thi Cấu hình Toạ độ (Commit Layout)
- **Phương thức & Tuyến:** `POST /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions`
- **Mục đích:** Lưu trữ cấu hình vị trí sau khi người dùng xác nhận trên giao diện bản đồ, thực thi dưới giao dịch độc quyền cấp vườn (`SpatialTransactionBehaviour` kết hợp `sp_getapplock`).
- **Request Body (`ConfigurePlantPositionsRequest`):**
  ```json
  {
    "mode": "Generate",
    "count": 10,
    "layoutSnapshotToken": "43_chars_base64url_sha256_digest_no_padding..."
  }
  ```
  - `mode` (string, required): Phải khớp chính xác với `mode` đã dùng trong yêu cầu preview (`"Generate"` hoặc `"Append"`).
  - `count` (integer, required): Phải khớp chính xác với `count` đã dùng trong yêu cầu preview.
  - `layoutSnapshotToken` (string, required): Chuỗi Base64Url đại diện cho mã tiêu hoá SHA-256 (đúng 43 ký tự không padding).
    - Nếu thiếu hoặc rỗng $\rightarrow$ `400 Bad Request` (`PlantPosition.LayoutSnapshotToken.Required`).
    - Nếu sai định dạng Base64Url hoặc độ dài khác 43 ký tự $\rightarrow$ `400 Bad Request` (`PlantPosition.LayoutSnapshotToken.InvalidFormat`).
    - Nếu đúng định dạng nhưng digest tính lại từ trạng thái DB hiện tại không khớp $\rightarrow$ `409 Conflict` (`PlantPosition.LayoutStale`).
- **Xử lý Xung đột Bố cục cũ (`409 Conflict - PlantPosition.LayoutStale`):**
  - Khi nhận mã lỗi này, Frontend phải huỷ bỏ bố cục xem trước đang hiển thị, thông báo người dùng dữ liệu luống/phân khu hoặc các vị trí con đã bị thay đổi và yêu cầu người dùng bấm "Xem trước lại" (`POST .../preview`) để lấy token mới nhất.
- **Xử lý Tái tạo Trùng khớp Tuyệt đối (Generate No-op Handling):**
  - Trước khi kết luận No-op, hệ thống **bắt buộc kiểm tra đầy đủ toàn bộ các điều kiện tiên quyết**:
    1. Xác thực danh tính JWT và quyền sở hữu Vườn (`ICurrentUser.Id == OrchardOwnerId`, 401 / 403 / 404).
    2. Xác thực trạng thái `Active` của Vườn thành viên (`MemberOrchard.Status == "Active"`, 409) và xác thực tính tồn tại, đúng thứ bậc không gian của Phân khu và Luống cây (`row.ZoneId == zoneId`, `zone.MemberOrchardId == orchardId`, 404; Phân khu và Luống cây không có trường trạng thái riêng).
    3. Xác thực độ tươi mới của bố cục xem trước (`layoutSnapshotToken` phải khớp tuyệt đối `ExpectedToken`, 409 `PlantPosition.LayoutStale`).
    4. Xác thực không có bất kỳ cây trồng nào trên luống qua kiểm tra DB (`IPlantRepository.HasPlantsOnRowAsync`, 409 `PlantPosition.CannotRegenerateWithPlants`).
    5. Xác thực bao hàm phân khu (`zonePolygon.Covers` cho 100% toạ độ, 400 `PlantPosition.NotWithinZonePolygon`).
    6. Xác thực ngân sách tài nguyên thao tác ($M \le 2.000$, 409 `PlantPosition.ResourceBudgetExceeded`).
  - Sau khi vượt qua toàn bộ các bước kiểm tra tiên quyết trên, nếu yêu cầu `mode == "Generate"`, và số lượng $N$ bằng đúng số lượng vị trí hiện hữu $M$, và toàn bộ toạ độ ứng viên mới trùng khớp tuyệt đối (`Exact Coordinate Equality`) với toạ độ hiện tại của các vị trí tương ứng:
    - Hệ thống xử lý dạng **No-op**: trả về `200 OK` (thay vì 201 Created), không có header `Location`, giữ nguyên `RowVersion` của các thực thể và không ghi nhận bản ghi dư thừa vào `ChangeHistories` (áp dụng hợp lệ ngay cả khi luống đã có các bản ghi lịch sử `ChangeHistory` từ trước).
    - Phản hồi trả về toàn bộ danh sách vị trí trên luống với `actionTaken = "Unchanged"`.
  - Nếu có bất kỳ toạ độ nào bị thay đổi, hoặc có vị trí được thêm mới:
    - Hệ thống thực thi cập nhật các thực thể vị trí, ghi nhận `ChangeHistory` tương ứng với `EntityType = "PlantPosition"`, và trả về `201 Created` kèm header `Location`. Không tự ý touch hoặc bump `RowVersion` của luống cha khi không có thay đổi thuộc tính của luống cha (tính tươi mới của các vị trí con đã được bảo vệ bởi `LayoutSnapshotToken` mang `ExistingPositionsDigest`).
- **Xử lý Sự cố Mạng / Timeout không rõ kết quả (Network Timeout & Reconciliation UX):**
  - Trong trường hợp client gặp sự cố mạng (mất kết nối, timeout HTTP 504), giao dịch commit có thể đã thành công trên server hoặc chưa được commit.
  - **Lưu ý kiến trúc:** API UC-036 **không cung cấp bảo đảm giao hàng chính xác một lần (no exactly-once guarantee)** và hiện không tích hợp lớp middleware idempotency riêng.
  - **CẢNH BÁO CHO FRONTEND:** Client **TUYỆT ĐỐI KHÔNG thực hiện blind retry (gửi lại nguyên văn request)**.
    - Nếu request trước đó đã thay đổi dữ liệu trên server, việc gửi lại sẽ bị từ chối với `409 Conflict` (`PlantPosition.LayoutStale`).
    - Nếu request trước đó là thao tác không đổi DB (no-op), việc gửi lại có thể trả về `200/201`.
    - Do đó, việc gửi lại không an toàn và gây hiểu lầm trạng thái giao dịch cho người dùng.
  - **Quy trình Đối soát (Reconciliation Workflow):**
    1. Khi gặp timeout hoặc mất kết nối mạng, Frontend gọi `GET /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions` để kiểm tra trạng thái luống hiện tại.
    2. Frontend kiểm tra xem **trạng thái hiện tại của luống có đang hội tụ với bố cục mong muốn (converged to desired layout) hay không**:
       - Lưu ý: Việc số lượng hoặc toạ độ khớp **không chứng minh được rằng chính request trước đó của client này đã thành công** (có thể do một người dùng khác vừa cập nhật hoặc bố cục đã trùng khớp từ trước). Tuy nhiên, nó xác nhận rằng mục tiêu nghiệp vụ hiện đã đạt được trên thực tế.
       - Nếu trạng thái luống đã hội tụ với bố cục mong muốn $\rightarrow$ Frontend hiển thị giao diện đã hoàn tất.
       - Nếu trạng thái luống chưa hội tụ hoặc có sai lệch $\rightarrow$ Frontend thông báo người dùng giao dịch chưa xác định (unknown outcome), yêu cầu tải lại dữ liệu (refresh) và thực hiện lại thao tác xem trước để xác nhận lại bố cục mới.
- **Response `201 Created` / `200 OK (No-op)` (`ConfigurePlantPositionsResponse`):**
  - **Header (khi 201 Created):** `Location: /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions`
  - **Quy ước nội dung positions trả về (Total State):**
    - Nhằm hỗ trợ Frontend tái dựng hoàn chỉnh bản đồ và đối soát ngay lập tức mà không cần gọi thêm `GET`, mảng `positions` trong phản hồi trả về **toàn bộ trạng thái của tất cả các vị trí đang hoạt động trên luống cây (total state)**, sắp xếp tăng dần theo `positionCode`.
    - Mỗi phần tử bao gồm thuộc tính `actionTaken` (`"Created"`, `"Updated"`, hoặc `"Unchanged"`).
    - **Quan trọng:** Mỗi phần tử vị trí trong mảng bắt buộc mang trường `rowVersion` (chuỗi Base64 8-byte) của **chính thực thể `PlantPosition` đó (`Position.RowVersion`)** để phục vụ các yêu cầu hiệu chỉnh thủ công (`PATCH /api/.../positions/{positionId}`) tiếp theo. Tuyệt đối không dùng `RowVersion` của luống cha thay thế cho vị trí con.
  - **Response Body:**
    ```json
    {
      "rowId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "mode": "Generate",
      "totalPositions": 10,
      "rowVersion": "AAAAAAAAB9U=",
      "positions": [
        {
          "id": "7ca85f64-5717-4562-b3fc-2c963f66afa1",
          "positionCode": 2,
          "coordinates": {
            "longitude": 105.1234567,
            "latitude": 10.1234567
          },
          "rowVersion": "AAAAAAAAB9M=",
          "hasPlant": false,
          "actionTaken": "Updated"
        },
        {
          "id": "8da85f64-5717-4562-b3fc-2c963f66afa2",
          "positionCode": 3,
          "coordinates": {
            "longitude": 105.1245678,
            "latitude": 10.1245678
          },
          "rowVersion": "AAAAAAAAB9Q=",
          "hasPlant": false,
          "actionTaken": "Created"
        }
      ]
    }
    ```

#### 13.4.4 Hiệu chỉnh Thủ công Toạ độ Vị trí (Manual Correction)
- **Phương thức & Tuyến:** `PATCH /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/{positionId}`
- **Mục đích:** Dịch chuyển toạ độ thực tế của một vị trí cây trồng đơn lẻ trong phân khu.
- **Request Body (`CorrectPlantPositionCoordinatesRequest`):**
  ```json
  {
    "coordinates": {
      "longitude": 105.1234999,
      "latitude": 10.1234999
    },
    "rowVersion": "AAAAAAAAB9M="
  }
  ```
  - `coordinates` (object, required): Toạ độ WGS84 mới.
    - Kinh độ `longitude` $[-180, 180]$, Vĩ độ `latitude` $[-90, 90]$.
    - Giá trị toạ độ không được là `null`, `NaN` hoặc vô hạn (`double.IsInfinity`) $\rightarrow$ `400 Bad Request` (`PlantPosition.Coordinates.InvalidFormat`).
  - `rowVersion` (string, required): Chuỗi Base64 phiên bản đồng thời lạc quan của bản ghi `PlantPosition`.
    - Phải là chuỗi Base64 hợp lệ, giải mã ra đúng chính xác 8 byte timestamp của SQL Server (`byte[8]`).
    - Nếu thiếu hoặc rỗng $\rightarrow$ `400 Bad Request` (`PlantPosition.RowVersion.Required`).
    - Nếu chuỗi Base64 không hợp lệ hoặc sau khi giải mã có độ dài khác 8 byte $\rightarrow$ `400 Bad Request` (`PlantPosition.RowVersion.InvalidFormat`).
    - Nếu đúng 8 byte Base64 nhưng giá trị byte không khớp với `RowVersion` hiện tại trong DB $\rightarrow$ `409 Conflict` (`PlantPosition.ConcurrencyConflict`).
- **Trình tự Kiểm tra & Xử lý Trùng khớp Toạ độ Tuyệt đối (Exact Coordinate Equality No-op):**
  - Hệ thống **tuyệt đối không sử dụng sai số gần đúng ($10^{-9}$)** để tránh nuốt các yêu cầu điều chỉnh vi mô thực tế của người dùng.
  - Phép so sánh toạ độ là so sánh bằng số thực chính xác tuyệt đối (`Exact Coordinate Equality`):
    $$newLongitude == currentLongitude \land newLatitude == currentLatitude$$
  - Ngay cả khi toạ độ mới trùng khớp toạ độ cũ, hệ thống **bắt buộc kiểm tra đầy đủ các điều kiện tiên quyết**:
    1. Xác thực danh tính JWT và vai trò `OrchardOwner` (401 / 403).
    2. Kiểm tra quyền sở hữu vườn và sự tồn tại của tài nguyên (404).
    3. Kiểm tra trạng thái hoạt động của vườn (`Active` vs `Inactive` - 409).
    4. Kiểm tra định dạng và tính khớp của `rowVersion` (400 format / 409 conflict).
    5. Kiểm tra toạ độ nằm trong đa giác phân khu (`zone.ZonePolygon.Covers(point)` - 400).
  - Chỉ khi **vượt qua toàn bộ 5 bước kiểm tra trên** và toạ độ mới trùng khớp tuyệt đối toạ độ cũ, hệ thống mới xử lý dạng No-op: trả về `200 OK` ngay lập tức, giữ nguyên giá trị `RowVersion` hiện tại và không ghi nhận bản ghi dư thừa vào `ChangeHistories`.
- **Response `200 OK` (`PlantPositionResponse`):**
  ```json
  {
    "id": "7ca85f64-5717-4562-b3fc-2c963f66afa1",
    "positionCode": 2,
    "coordinates": {
      "longitude": 105.1234999,
      "latitude": 10.1234999
    },
    "rowVersion": "AAAAAAAAB9Q=",
    "hasPlant": false
  }
  ```

#### 13.4.5 Truy vấn Danh sách Vị trí Cây trồng (List Positions)
- **Phương thức & Tuyến:** `GET /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions`
- **Mục đích:** Lấy danh sách toàn bộ vị trí cây trồng của luống sắp xếp theo `PositionCode` tăng dần.
- **Response `200 OK` (`PlantPositionListResponse`):**
  ```json
  {
    "rowId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "rowCount": 10,
    "positions": [
      {
        "id": "7ca85f64-5717-4562-b3fc-2c963f66afa1",
        "positionCode": 2,
        "coordinates": {
          "longitude": 105.1234567,
          "latitude": 10.1234567
        },
        "hasPlant": false,
        "rowVersion": "AAAAAAAAB9Q="
      }
    ]
  }
  ```

#### 13.4.6 Bảng Danh mục Lỗi ProblemDetails (RFC 9457)

| HTTP Status | Mã lỗi (`errorCode`) | Thuộc tính vi phạm | Diễn giải nguyên nhân |
| --- | --- | --- | --- |
| `400 Bad Request` | `PlantPosition.Mode.Invalid` | `Mode` | Chế độ không hợp lệ (chỉ chấp nhận `"Generate"` hoặc `"Append"`). |
| `400 Bad Request` | `PlantPosition.Count.PositiveRequired` | `Count` | Số lượng cấu hình phải là số nguyên dương $\ge 1$. |
| `400 Bad Request` | `PlantPosition.PositionCode.Overflow` | `Count` | Số lượng yêu cầu kết hợp với mã hiện hữu vượt quá giới hạn số nguyên 32-bit (`int.MaxValue`). |
| `400 Bad Request` | `PlantPosition.LayoutSnapshotToken.Required` | `LayoutSnapshotToken` | Token xem trước là bắt buộc khi thực thi lưu cấu hình. |
| `400 Bad Request` | `PlantPosition.LayoutSnapshotToken.InvalidFormat` | `LayoutSnapshotToken` | Token xem trước không đúng định dạng Base64Url hoặc độ dài khác 43 ký tự (SHA-256). |
| `400 Bad Request` | `PlantPosition.Coordinates.Required` | `Coordinates` | Toạ độ vị trí cây trồng là bắt buộc. |
| `400 Bad Request` | `PlantPosition.Coordinates.InvalidFormat` | `Coordinates` | Toạ độ chứa giá trị không hợp lệ (null, NaN hoặc vô hạn). |
| `400 Bad Request` | `PlantPosition.Coordinates.LongitudeOutOfRange` | `Coordinates.Longitude` | Kinh độ nằm ngoài dải hợp lệ $[-180, 180]$. |
| `400 Bad Request` | `PlantPosition.Coordinates.LatitudeOutOfRange` | `Coordinates.Latitude` | Vĩ độ nằm ngoài dải hợp lệ $[-90, 90]$. |
| `400 Bad Request` | `PlantPosition.NotWithinZonePolygon` | `Coordinates` | Toạ độ vị trí nằm ngoài ranh giới đa giác phân khu (theo `PlantPositionErrors.NotWithinZonePolygon`). |
| `400 Bad Request` | `PlantPosition.RowVersion.Required` | `RowVersion` | Phiên bản đồng thời là bắt buộc khi hiệu chỉnh toạ độ. |
| `400 Bad Request` | `PlantPosition.RowVersion.InvalidFormat` | `RowVersion` | Phiên bản đồng thời không phải Base64 hợp lệ hoặc giải mã khác 8 byte. |
| `400 Bad Request` | `PlantPosition.AppendRequiresExistingPositions` | `Mode` | Không thể thực hiện `Append` trên luống cây chưa có vị trí nào. |
| `401 Unauthorized` | Chuẩn RFC 9457 | Header | Người gọi chưa xác thực hoặc JWT Bearer Token không hợp lệ. |
| `403 Forbidden` | `Auth.Forbidden` | Vai trò | Người gọi không có vai trò `OrchardOwner` (`ApiErrorCodes.Forbidden`). |
| `404 Not Found` | `MemberOrchard.NotFoundForOwner` | `orchardId` | Không tìm thấy vườn hoặc vườn không thuộc quyền sở hữu của người gọi. |
| `404 Not Found` | `Zone.NotFound` | `zoneId` | Phân khu không tồn tại hoặc không thuộc vườn được chỉ định. |
| `404 Not Found` | `PlantingRow.NotFound` | `rowId` | Luống cây không tồn tại hoặc không thuộc phân khu được chỉ định. |
| `404 Not Found` | `PlantPosition.NotFound` | `positionId` | Vị trí cây trồng không tồn tại hoặc không thuộc luống được chỉ định. |
| `409 Conflict` | `MemberOrchard.OrchardInactive` | Trạng thái | Vườn đang ở trạng thái ngừng hoạt động (`Inactive`). |
| `409 Conflict` | `PlantPosition.CannotRegenerateWithPlants` | Luống cây | Luống cây đã có cây trồng (đang hoạt động hoặc đã thanh lý), không thể tái tạo. |
| `409 Conflict` | `PlantPosition.LayoutStale` | `LayoutSnapshotToken` | Dữ liệu hình học luống, phân khu, vị trí hiện hữu hoặc toạ độ ứng viên đã bị thay đổi kể từ lúc xem trước. |
| `409 Conflict` | `PlantPosition.RowLengthExhausted` | Luống cây | Chiều dài phần đuôi luống còn lại không đủ khả dụng ($\Delta L \le 0$ hoặc toạ độ đo không tiến khả dụng). Cần kéo dài luống bằng UC-035 (PUT). |
| `409 Conflict` | `PlantPosition.ReductionNotSupported` | Số lượng vị trí | Giảm số lượng vị trí trên luống cây không được hỗ trợ ở bất kỳ trạng thái nào. |
| `409 Conflict` | `PlantPosition.ConcurrencyConflict` | `RowVersion` | Vị trí cây trồng đã bị sửa đổi bởi giao dịch khác trong quá trình hiệu chỉnh. |

### 13.5 Thuật toán Phân bổ Hình học Tất định

#### 13.5.1 Linear Referencing & Đo lường Chiều dài Hình học
- Phân bổ hình học sử dụng lớp `LengthIndexedLine` từ thư viện NetTopologySuite trên đối tượng `PlantingRow.RowLineGeometry` (kiểu `LineString`, SRID 4326).
- **Định nghĩa chiều dài:** Chiều dài $L$ được tính bằng tổng khoảng cách Euclid từng đoạn giữa các đỉnh toạ độ kinh/vĩ độ thô (piecewise raw longitude/latitude Euclidean length) trong hệ toạ độ hình học phẳng:
  $$L = \sum_{j=1}^{M-1} \sqrt{(x_{j+1} - x_j)^2 + (y_{j+1} - y_j)^2}$$
- **Lý do lựa chọn & Ranh giới kỹ thuật:**
  - Đây là chiều dài trong không gian toạ độ hình học (geometry degrees), được lựa chọn nhằm bảo đảm tính tương thích tuyệt đối với lớp `LengthIndexedLine` của NetTopologySuite và kiểu dữ liệu `geometry` của SQL Server (ADR-020) cũng như hàm `Covers`.
  - **Lưu ý trung thực:** Chiều dài hình học $L$ tính bằng độ (degrees) là **chiều dài trong không gian toạ độ hình học phẳng, không phải khoảng cách mét đều trên thực địa mặt cầu**.
  - Các đỉnh trùng lặp liên tiếp (duplicate vertices) hoặc đoạn có độ dài bằng $0$ được bỏ qua trong phép nội suy. Nếu $L \le 0$, hệ thống từ chối với lỗi `409 Conflict`.

#### 13.5.2 Phân bổ Chế độ Sinh Mới (`Generate`)
- Phân bổ trải đều trên toàn bộ chiều dài luống từ điểm xuất phát đến điểm kết thúc:
  - **Trường hợp $N \ge 2$:** Phân bổ bao gồm cả hai mút (endpoint-inclusive):
    $$s_i = (i - 1) \times \frac{L}{N - 1} \quad \text{với } i = 1, 2, \dots, N$$
    Toạ độ vị trí thứ $i$ được trích xuất bằng `LengthIndexedLine.ExtractPoint(s_i)`.
    Điểm đầu tiên nằm tại mút xuất phát ($s_1 = 0$), điểm cuối cùng nằm tại mút kết thúc ($s_N = L$).
  - **Trường hợp $N = 1$:** Vị trí duy nhất được đặt tại điểm chính giữa luống (midpoint):
    $$s_1 = 0.5 \times L$$
- **Quy tắc Cấp phát Mã Vị trí (`PositionCode`):**
  - **Luống trống hoàn toàn:** Cấp phát mã tuần tự từ $1$ đến $N$ theo thứ tự từ đầu luống đến cuối luống.
  - **Luống đã có $M$ vị trí hiện hữu ($E_1, \dots, E_M$ sắp xếp theo `PositionCode` tăng dần):**
    - Nhóm $\min(M, N)$ vị trí đầu: **Giữ nguyên mã `PositionCode` hiện tại của từng vị trí** ($E_k.\text{PositionCode}$), tuyệt đối không đánh lại mã thành $1 \dots \min(M,N)$ khi dãy mã hiện hữu có khoảng trống (ví dụ: các mã hiện hữu là `2, 5` thì giữ nguyên mã `2` và `5`).
    - Nhóm $N - M$ vị trí bổ sung (khi $N > M$): Cấp mã tăng dần bắt đầu từ $\max(\text{PositionCode}) + 1 \dots \max + (N - M)$.
    - **Kiểm tra chống tràn số nguyên:** Bắt buộc kiểm tra $\max(\text{PositionCode}) + (N - M) \le \text{int.MaxValue}$. Nếu vượt quá giới hạn, từ chối với `400 Bad Request` (`PlantPosition.PositionCode.Overflow`).

#### 13.5.3 Phân bổ Chế độ Bổ sung (`Append`)
- Chế độ `Append` được sử dụng khi luống cây đã có sẵn $M \ge 1$ vị trí và người dùng muốn bổ sung thêm $K \ge 1$ vị trí mới về phía cuối luống.
- **Xác định điểm neo cuối ($P_{last}$):**
  - Điểm neo được định danh bởi vị trí có mã lớn nhất hiện hữu:
    $$P_{last} = \arg\max_{P \in \text{ExistingPositions}} (\text{PositionCode})$$
- **Chiếu vuông góc lên đường luống & Giải quyết điểm trùng (Projection Tie-break):**
  - Chiếu toạ độ thực tế của $P_{last}$ lên `RowLineGeometry` để tìm vị trí đo $m_{last} \in [0, L]$ bằng `LengthIndexedLine.Project(P_{last}.\text{Coordinates})`.
  - Trong trường hợp đường luống gấp khúc (zig-zag) hoặc tự giao cắt dẫn đến có nhiều điểm trên đường luống cùng đạt khoảng cách tối thiểu tới $P_{last}$, hệ thống **bắt buộc chọn điểm có giá trị toạ độ đo lớn nhất ($\max(m)$)** để bảo đảm chiều tịnh tiến luôn hướng về mút cuối của luống:
    $$m_{last} = \max \left\{ m \in [0, L] \mid \text{Distance}(\text{ExtractPoint}(m), P_{last}.\text{Coordinates}) = \text{min\_dist} \right\}$$
- **Kiểm tra cạn kiệt chiều dài luống (Row Length Exhaustion):**
  - Khoảng chiều dài phần đuôi còn lại là $\Delta L = L - m_{last}$.
  - **Điều kiện cạn kiệt đuôi luống:** Xảy ra khi toạ độ đo của điểm neo đã chạm hoặc vượt mút kết thúc ($m_{last} \ge L$), hoặc $\Delta L \le 0$, hoặc phép toán số thực không thể tạo ra bước tiến khả dụng phân biệt (tức $m_{last} + \frac{L - m_{last}}{K}$ không làm tăng giá trị toạ độ đo trong kiểu `double`, hoặc `LengthIndexedLine.ExtractPoint(s_1)` trả về toạ độ trùng khớp tuyệt đối với toạ độ của điểm neo $P_{last}$).
  - Khi đó, hệ thống từ chối thao tác với lỗi `409 Conflict` (`PlantPosition.RowLengthExhausted`).
  - **Quy trình xử lý 2 pha (Two-phase Workflow Remedy):** Người dùng không thể tiếp tục `Append` trực tiếp mà phải sử dụng tính năng quản lý luống cây UC-035 (`PUT /api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}`) để cập nhật kéo dài hình học `RowLineGeometry` ra thực địa (theo GBR-39: cập nhật hình học luống bảo toàn vị trí cây cũ). Lưu ý: Chỉ tăng tổng chiều dài đơn thuần không bảo đảm có đuôi nếu hình học mới vẽ co lại gần hoặc về phía trước $P_{last}$; luống mới phải được kéo dài vượt qua điểm neo $P_{last}$ sao cho khi tính lại phép chiếu projection $m_{last} < L_{new}$ và kiểm tra `zonePolygon.Covers` tạo ra khoảng đuôi khả dụng $\Delta L > 0$. Sau đó, Chủ vườn thực hiện lại thao tác xem trước và bổ sung vị trí.
- **Công thức phân bổ vị trí mới:**
  - $K$ vị trí mới được phân bổ đều trên khoảng nửa mở $(m_{last}, L]$ nhằm **tuyệt đối không trùng lặp toạ độ đo với điểm neo $P_{last}$**:
    $$s_k = m_{last} + k \times \frac{L - m_{last}}{K} \quad \text{với } k = 1, 2, \dots, K$$
  - **Đặc tính giải thuật & Ranh giới claim:**
    - Với $k = 1$: $s_1 = m_{last} + \frac{L - m_{last}}{K} > m_{last}$ (toạ độ đo dọc theo đường luống strictly advances).
    - Khi $K = 1$: $s_1 = m_{last} + (L - m_{last}) = L$ (vị trí duy nhất được đặt chính xác tại mút cuối luống).
    - Với $k = K$: $s_K = L$ (vị trí cuối cùng chạm mút cuối của luống).
    - **Lưu ý ranh giới hình học:** Công thức bảo đảm toạ độ đo $s_k$ dọc theo tim luống tăng nghiêm ngặt ($s_k > m_{last}$), nhưng không loại trừ khả năng trên một đường luống tự giao cắt (self-intersecting) hoặc gấp khúc quay đầu (zig-zag looping), toạ độ không gian 2D có thể nằm gần hoặc cắt ngang các đoạn luống khác.
    - **Bảo toàn vị trí cũ (kể cả vị trí off-line):** Thao tác `Append` bảo toàn 100% mọi vị trí cũ và cây trồng cũ, kể cả các vị trí đã qua điều chỉnh toạ độ thủ công (coordinate correction) nằm lệch khỏi tim đường `RowLineGeometry`. Thuật toán không gán sai tất cả vị trí cũ vào đoạn $(0, m_{last}]$; phép chiếu $P_{last}$ lên đường luống chỉ nhằm xác định điểm mốc đo $m_{last}$ cho phần đuôi mới, trong khi toạ độ lưu trữ thực tế của toàn bộ $M$ vị trí hiện hữu được giữ nguyên vẹn tuyệt đối.
- **Cấp phát mã vị trí:** Mã vị trí được cấp phát tiếp nối tăng dần:
  $$\text{PositionCode}_k = \max(\text{PositionCode}) + k \quad \text{với } k = 1, 2, \dots, K$$
  Kèm theo kiểm tra tràn số nguyên 32-bit (`int.MaxValue`).

#### 13.5.4 Kiểm tra Bao hàm Phân khu (`zonePolygon.Covers(point)`)
- Mọi toạ độ tính toán ra (cả trong `Generate` lẫn `Append`) cũng như toạ độ trong yêu cầu hiệu chỉnh thủ công (`PATCH`) đều phải vượt qua phép kiểm tra hình học nghiêm ngặt:
  $$\text{zone.ZonePolygon.Covers}(Q) == \text{true}$$
- Không mặc định rằng điểm nằm trên `RowLineGeometry` thì đương nhiên nằm trong phân khu (do sai số số học dấu phẩy động hoặc ranh giới vi mô).
- Nếu có bất kỳ toạ độ nào trả về `false`, hệ thống lập tức từ chối và huỷ bỏ toàn bộ giao dịch với lỗi `400 Bad Request` (`PlantPosition.NotWithinZonePolygon`).

### 13.6 Kiểm soát Đồng thời Lạc quan & Snapshot Freshness

#### 13.6.1 Cấu trúc & Thuật toán Sinh Token Digest (`LayoutSnapshotToken`)
- Nhằm bảo đảm tính toàn vẹn và ngăn chặn xung đột đồng thời khi có thay đổi trên thực thể con `PlantPositions` hoặc thực thể cha/phân khu mà không phụ thuộc vào `RowVersion` của cha, hệ thống sử dụng mã băm tiêu hoá toàn diện (comprehensive cryptographic digest) đại diện cho trạng thái xem trước:
  $$\text{LayoutSnapshotToken} = \text{Base64Url}(\text{SHA256}(\text{CanonicalPayload}))$$
- **Chuỗi định dạng chuẩn hoá (`CanonicalPayload`):**
  Các trường thông tin được ghép nối bằng ký tự phân tách đặc biệt `:|:` theo định dạng bất biến:
  $$\text{Scope} \ :|: \ \text{Mode} \ :|: \ \text{Count} \ :|: \ \text{AlgorithmVersion} \ :|: \ \text{InputFingerprint} \ :|: \ \text{CandidateFingerprint}$$
  - `Scope`: Chuỗi định danh phạm vi `"{orchardId}:{zoneId}:{rowId}"`.
  - `Mode`: `"Generate"` hoặc `"Append"`.
  - `Count`: Biểu diễn chuỗi số nguyên của $N$ hoặc $K$.
  - `AlgorithmVersion`: Phiên bản thuật toán hình học, cố định `"1.0"`.
  - `InputFingerprint`: Mã băm SHA-256 của chuỗi thông tin đầu vào hình học và toàn bộ trạng thái vị trí con hiện hữu:
    - WKT chuẩn của `PlantingRow.RowLineGeometry` với toạ độ định dạng chuẩn không làm tròn (Invariant Culture `G17`).
    - `RowVersion` hiện tại của `Zone` (chuỗi Base64 8 byte).
    - `RowVersion` hiện tại của `PlantingRow` (chuỗi Base64 8 byte).
    - **Dấu vân tay vị trí hiện hữu (Existing Positions State Fingerprint):** Mảng JSON canonical chứa toàn bộ vị trí hiện hữu trên luống sắp xếp theo `PositionCode` tăng dần:
      `[{"id":"7ca85f64-...","code":2,"x":105.12345678901234,"y":10.123456789012345,"v":"AAAAAAAAB9M="},...]` sử dụng định dạng số thực chính xác cao bất biến `G17`. Nếu luống chưa có vị trí, là mảng rỗng `[]`.
    - (Nếu là chế độ `Append`): Mã vị trí và toạ độ $P_{last}$ định dạng chuẩn `G17`.
  - `CandidateFingerprint`: Mã băm SHA-256 của mảng JSON tuần tự hoá danh sách toạ độ ứng viên cùng hành động dự kiến:
    `[{"code":2,"x":105.12345678901234,"y":10.123456789012345,"action":"InplaceUpdate","existingId":"7ca85f64-..."},...]` sử dụng định dạng số thực chính xác tuyệt đối `G17`.
    Kèm theo mảng danh sách `surplusPositionIds: ["guid", ...]` khi thực hiện `Generate` giảm số lượng ($N < M$).
- **Đặc tính kỹ thuật:**
  - Token là một giá trị digest thuần túy, không sử dụng khoá bí mật đối xứng (HMAC) nhằm tránh phát sinh nghĩa vụ quản lý và phân phối secret key phức tạp.
  - Token ràng buộc chặt chẽ cả phạm vi, chế độ, số lượng cấu hình, trạng thái dữ liệu nền, toàn bộ danh sách vị trí con hiện hữu và bộ điểm ứng viên.

#### 13.6.2 Quy trình Tái xác thực Freshness dưới Giao dịch Đồng thời
- Khi nhận yêu cầu commit (`POST .../positions`), MediatR Command Handler thực hiện quy trình kiểm tra tuần tự bên trong pipeline được bảo vệ bởi `SpatialTransactionBehaviour`:
  1. Bắt đầu Database Transaction của EF Core.
  2. Thực thi Stored Procedure `sp_getapplock` của SQL Server (`SpatialTransactionManager.cs`):
     `@Resource = $"Orchard_Spatial_{orchardId:N}"`
     `@LockMode = "Exclusive"`
     `@LockOwner = "Transaction"`
     `@LockTimeout = 5000` (5 giây timeout).
     Toàn bộ các thao tác ghi không gian trong cùng Vườn được tuần tự hoá an toàn trên SQL Server ở cấp độ Vườn.
  3. **Kiểm tra Phân cấp Sở hữu và Trạng thái Vườn:**
     - Xác thực quyền sở hữu Vườn (`orchard.OwnerId == currentUser.Id`); nếu không tìm thấy hoặc sai chủ sở hữu, trả về `404 Not Found` (`MemberOrchard.NotFound`) nhằm bảo mật phân cấp, tránh rò rỉ metadata (ownership trước disclosure).
     - Xác thực trạng thái `Active` của Vườn (`orchard.Status == OrchardStatus.Active`); nếu vườn đang ngừng hoạt động, trả về `409 Conflict` (`MemberOrchard.OrchardInactive`). (Lưu ý: API `GET .../positions` chỉ xác thực quyền sở hữu và sự tồn tại cấu trúc, không có guard trạng thái Active này).
  4. **Kiểm tra Phân cấp Thực thể & Ngân sách Đỉnh Hình học Dạng Scalar (Pre-hydration Tier 2):**
     - Đọc số đỉnh phân khu qua truy vấn scalar server-side (`GetVertexCountByIdAsync`): nếu không tồn tại hoặc sai vườn, trả về `404 Not Found` (`Zone.NotFound`); nếu $V_{zone} > 500$, từ chối với `409 Conflict` (`PlantPosition.ResourceBudgetExceeded`).
     - Đọc số đỉnh luống qua truy vấn scalar server-side (`GetVertexCountByIdAsync`): nếu không tồn tại hoặc sai phân khu, trả về `404 Not Found` (`PlantingRow.NotFound`); nếu $V_{row} > 200$, từ chối với `409 Conflict` (`PlantPosition.ResourceBudgetExceeded`).
  5. **Kiểm tra Số lượng Vị trí Hiện hữu Dạng Scalar & Rào chắn Generate / Append (Pre-hydration Tier 3):**
     Thực hiện đếm scalar server-side (`CountAsync` qua `GetCountByRowIdAsync`) trong CÙNG một transaction có applock trước khi nạp chi tiết hình học hoặc nạp danh sách thực thể con vào bộ nhớ:
     - Nếu `Mode == "Generate"`:
       * Kiểm tra ngân sách vị trí hiện hữu: Nếu $M > 2.000$, lập tức từ chối với `409 Conflict` (`PlantPosition.ResourceBudgetExceeded`).
       * Kiểm tra trực tiếp bảng `Plants` qua `IPlantRepository.HasPlantsOnRowAsync(rowId, ct)`: Nếu luống đã có bất kỳ cây trồng nào (dù `Active` hay đã `Ended`), lập tức huỷ bỏ và trả về `409 Conflict` (`PlantPosition.CannotRegenerateWithPlants`).
       * Kiểm tra cấm giảm số lượng vị trí: Nếu $N < M$, lập tức từ chối với `409 Conflict` (`PlantPosition.ReductionNotSupported`) theo chính sách toàn cục không hỗ trợ giảm số lượng; không sử dụng History Guard hay kiểm tra lịch sử riêng cho việc giảm.
     - Nếu `Mode == "Append"`:
       * Kiểm tra ngân sách: Nếu $M > 2.000$ hoặc $M + K > 2.000$, lập tức từ chối với `409 Conflict` (`PlantPosition.ResourceBudgetExceeded`).
       * Kiểm tra luống rỗng: Nếu $M == 0$, từ chối với `400 Bad Request` (`PlantPosition.AppendRequiresExistingPositions`).
  6. **Nạp Dữ liệu Chi tiết Thực thể (Hydration) & Tính toán Bố cục (Layout Calculation):**
     - Đọc dữ liệu `Zone`, `PlantingRow`, danh sách vị trí hiện hữu `existingPositions` và danh sách `positionsWithPlants` từ cơ sở dữ liệu trong cùng transaction có applock (số lượng $M$ đã được bảo vệ nghiêm ngặt $\le 2.000$ bởi bước kiểm tra scalar trước đó).
     - Thực thi thuật toán `PlantPositionLayoutCalculator.Calculate(...)`: tính toán toạ độ ứng viên, kiểm tra chiều dài luống khả dụng (`PlantPosition.RowLengthExhausted` 409), kiểm tra ràng buộc bao hàm `zonePolygon.Covers(point)` cho 100% toạ độ ứng viên (nếu vi phạm trả về `400 Bad Request` - `PlantPosition.NotWithinZonePolygon`).
  7. **Xác thực Freshness qua Snapshot Token:**
     - Sinh `ExpectedToken` từ trạng thái dữ liệu hiện tại trong DB và đối chiếu với `Request.LayoutSnapshotToken`.
     - Nếu không khớp tuyệt đối, lập tức huỷ bỏ và trả về `409 Conflict` (`PlantPosition.LayoutStale`).
  8. **Xử lý No-op (khi `Mode == "Generate"`):**
     - Nếu $N == M$ và 100% toạ độ ứng viên mới trùng khớp tuyệt đối toạ độ hiện tại (`Exact Coordinate Equality`), hệ thống xử lý No-op: trả về `200 OK`, giữ nguyên `RowVersion` của các thực thể và không ghi nhận audit vào `ChangeHistories` (áp dụng hợp lệ kể cả khi luống đã từng có lịch sử audit từ trước).
  9. **Thực thi Cập nhật & Ghi nhận Lịch sử (Commit & Audit):**
     - Thực thi cập nhật dữ liệu (cập nhật toạ độ tại chỗ cho phần giao thoa $1 \dots M$ nếu có toạ độ đổi, thêm mới các vị trí bổ sung từ $M + 1$), ghi nhận `ChangeHistory` tương ứng với `EntityType = "PlantPosition"` và commit giao dịch (giải phóng applock tự động khi transaction kết thúc). Trả về `201 Created` kèm header `Location`. Không tự ý touch/bump `RowVersion` của luống cha.

### 13.7 Chính sách Tái tạo Vị trí (Regeneration) & Bảo toàn Lịch sử

#### 13.7.1 Kiểm tra Sự tồn tại của Cây trồng qua DB (Áp dụng Riêng cho Generate)
- Theo quy tắc nghiệp vụ `GBR-13`, `GBR-36`, `GBR-38`, vị trí cây trồng đang hoặc đã từng gắn với cây trồng (`Plant`) tuyệt đối không được phép tái sinh hoặc xoá bỏ.
- **Phân định phạm vi áp dụng (Generate-only):**
  - Ràng buộc cấm này **CHỈ ÁP DỤNG ĐỐI VỚI CHẾ ĐỘ TÁI TẠO TOÀN BỘ (`Generate`)**: Do `Generate` tính toán lại toàn bộ vị trí từ đầu luống đến cuối luống dẫn tới việc dịch chuyển hoặc ghi đè toạ độ của các vị trí đã có cây trồng.
  - Đối với chế độ bổ sung (`Append`): **ĐƯỢC PHÉP THỰC THI BÌNH THƯỜNG TRÊN LUỐNG ĐÃ CÓ CÂY TRỒNG**. Các vị trí mới được sinh ra ở phần đuôi phía sau ($s_k > m_{last}$), toàn bộ các vị trí cũ và cây trồng liên kết được giữ nguyên vẹn 100%, không bị ảnh hưởng.
- Việc kiểm tra cây trồng trong chế độ `Generate` **bắt buộc thực hiện qua truy vấn cơ sở dữ liệu trực tiếp tại tầng Infrastructure** qua interface:
  ```csharp
  Task<bool> HasPlantsOnRowAsync(Guid rowId, CancellationToken ct);
  ```
  Phương thức thực thi câu lệnh SQL/EF Core kiểm tra sự tồn tại (`EXISTS`) trong bảng `Plants` tham chiếu qua `PlantPositionId`:
  ```sql
  EXISTS (
      SELECT 1 FROM Plants p 
      INNER JOIN PlantPositions pos ON p.PlantPositionId = pos.Id 
      WHERE pos.PlantingRowId = @rowId
  )
  ```
- Lưu ý mô hình dữ liệu thực tế: `Plant` (`src/Domain/Entities/Plant.cs`:38) liên kết qua khoá ngoại `PlantPositionId`, **không có khoá ngoại `PlantingRowId` trực tiếp**.
- Tuyệt đối không kiểm tra qua tập hợp nạp sẵn trong bộ nhớ `PlantPositions.SelectMany(p => p.Plants)` để tránh bỏ sót các bản ghi chưa nạp hoặc các cây trồng đã kết thúc (`Ended`).
- Nếu phát hiện có bất kỳ cây trồng nào từng tồn tại trên luống trong chế độ `Generate` $\rightarrow$ Từ chối thao tác với `409 Conflict` (`PlantPosition.CannotRegenerateWithPlants`).

#### 13.7.2 Cập nhật Tại chỗ (Inplace Mapping) & Cấp phát Mã
- Khi luống cây chưa từng có cây trồng nào và người dùng thực thi `Generate` với số lượng $N$:
  - Giả sử luống đang có $M$ vị trí trống hiện hữu, sắp xếp theo thứ tự `PositionCode` tăng dần: $E_1, E_2, \dots, E_M$.
  - Danh sách toạ độ ứng viên mới gồm $N$ điểm: $C_1, C_2, \dots, C_N$.
  - **Bảo toàn danh tính & Mã hiện hữu (Identity & Code Preservation):**
    - Đối với phần giao thoa $k = 1, 2, \dots, \min(M, N)$:
      Hệ thống giữ nguyên bản ghi thực thể $E_k$, giữ nguyên khoá chính `Id` và **giữ nguyên mã `PositionCode` hiện tại của $E_k$** (kể cả khi dãy mã có khoảng trống), chỉ cập nhật toạ độ mới:
      $$E_k.\text{UpdateCoordinates}(C_k.\text{Coordinates})$$
  - **Trường hợp tăng số lượng ($N > M$):**
    - Tạo mới $N - M$ thực thể `PlantPosition` mới với mã vị trí cấp phát tuần tự bắt đầu từ $\max(\text{PositionCode}) + 1$:
      $$\text{PositionCode}_j = \max_{E \in \text{ExistingPositions}}(\text{PositionCode}) + j \quad \text{với } j = 1, \dots, N - M$$
    - Bắt buộc kiểm tra chống tràn số nguyên 32-bit (`int.MaxValue`).
  - **Trường hợp giảm số lượng ($N < M$):**
    - Căn cứ quyết định của Navigator ngày 2026-11-05 đối chiếu trực tiếp UC-036:455–465 và GBR-11, GBR-13, GBR-36: **Hệ thống KHÔNG hỗ trợ chế độ `Generate` giảm số lượng vị trí ($N < M$) ở bất kỳ trạng thái nào (kể cả có hay không có lịch sử).**
    - Mọi yêu cầu xem trước hoặc cấu hình `Generate` khi $N < M$ đều bị từ chối ngay lập tức với mã lỗi `409 Conflict` (`PlantPosition.ReductionNotSupported`).
    - Không thực hiện xoá cứng (hard-delete), không xoá mềm (soft-delete), không bổ sung cờ `IsDeleted` hay migration, bảo đảm toàn vẹn CONSTITUTION:27 và bất biến định danh vị trí cây trồng.

#### 13.7.3 Chính sách Toàn cục Không Hỗ trợ Giảm số lượng Vị trí ($N < M$)
- Đối chiếu quy định của CONSTITUTION:27 và các quy tắc nghiệp vụ bất biến:
  - Khi người dùng gửi yêu cầu `Generate` với $N < M$, hệ thống chặn ngay tại tầng kiểm tra tiền điều kiện (Pre-condition Guard) trước khi nạp thực thể đầy đủ hoặc tính toán hình học.
  - Phản hồi từ chối mã `409 Conflict` (`PlantPosition.ReductionNotSupported`), thông báo rõ ràng thao tác giảm số lượng vị trí không được hỗ trợ.
  - Không nạp hoặc truy vấn bảng `ChangeHistories` cho các vị trí dôi dư do nhánh xoá không bao giờ được kích hoạt.

#### 13.7.4 Loại bỏ Hoàn toàn Phương án Xoá Luống
- Tài liệu loại bỏ hoàn toàn đề xuất trước đây về việc "hướng dẫn người dùng xoá luống để tạo lại khi muốn giảm số lượng vị trí".
- **Căn cứ kỹ thuật:** Quy tắc nghiệp vụ của UC-035 (Quản lý luống cây) quy định nghiêm ngặt: Một luống cây đang chứa các vị trí cây trồng (`PlantPositions`) thì tuyệt đối không được phép xoá, bất kể các vị trí đó đã có cây trồng hay chưa (`PlantingRow.CannotDeleteWithPositions`). Do đó, không tồn tại đường vòng xoá luống để né tránh ràng buộc bảo vệ lịch sử.

### 13.8 Chính sách Giới hạn Thao tác Phòng vệ Kỹ thuật (Defensive Operation Budget Policy)

- **Ranh giới đặc tả & Định vị chính sách:**
  - Tài liệu nghiệp vụ F05:47–48 và UC-036 chỉ quy định số lượng vị trí cấu hình là số nguyên dương ($N \in \mathbb{Z}^+$).
  - Các ngưỡng kỹ thuật trong mục này là **chính sách thao tác phòng vệ bảo thủ chưa benchmark (defensive operation policy)** được Navigator chốt tại Duyệt ngày 2026-11-05.
  - **Phân định rõ ranh giới:** Đây **KHÔNG phải là quy tắc bất biến (invariant) về sức chứa trong Domain của thực thể `PlantingRow`**, KHÔNG phải giới hạn nghiệp vụ tối đa của ngành nông nghiệp, KHÔNG áp đặt lên các use case khác (như UC-035 hoặc UC-041), và KHÔNG phải cam kết SLA về độ trễ.
- **Mô hình Chi phí Kỹ thuật Đầy đủ (Comprehensive Technical Request Budget Cost Model):**
  - Để bảo vệ hệ thống trước nguy cơ cạn kiệt bộ nhớ (OOM), chiếm giữ CPU quá mức hoặc kéo dài thời gian giữ khoá độc quyền giao dịch không gian cấp vườn (`sp_getapplock` trên `Orchard_Spatial_{orchardId:N}`), mô hình chi phí kỹ thuật bao quát toàn bộ 4 chiều tài nguyên:
    1. *Số lượng yêu cầu trong request ($N$ hoặc $K$):* Ảnh hưởng đến số lượng điểm ứng viên cần tính toán và số thực thể cần tạo mới/cập nhật.
    2. *Số lượng vị trí hiện hữu trên luống ($M$):* Ảnh hưởng trực tiếp đến chi phí truy vấn DB, cấp phát bộ nhớ hydrating thực thể, sắp xếp `PositionCode`, tính toán canonical hash cho `InputFingerprint`, và tuần tự hoá payload phản hồi. Một request `Append` với $K=1$ hoặc `Generate` với $N=1$ nhưng thực hiện trên luống legacy có $M$ cực lớn vẫn tiêu tốn lượng lớn tài nguyên nếu không chặn từ trước.
    3. *Độ phức tạp hình học ($V$ và $V_{zone}$):* Số lượng đỉnh toạ độ của `RowLineGeometry` ($V$) và `ZonePolygon` ($V_{zone}$). Phép nội suy tuyến tính NTS `LengthIndexedLine.ExtractPoint(s)` và kiểm tra bao hàm `zonePolygon.Covers(point)` có độ phức tạp thời gian xấp xỉ $O((N \text{ hoặc } K) \times V + (N \text{ hoặc } K) \times V_{zone})$.
    4. *Kích thước dữ liệu phản hồi (Output Sizing):* Phản hồi preview và commit trả về danh sách vị trí trên luống. Khống chế trần bản ghi để bảo đảm không xảy ra phình to không kiểm soát.
- **Các Ngưỡng Giới hạn Thao tác Phòng vệ đã Chốt:**
  - **Giới hạn Request (Incoming Count):**
    - `Generate`: $N \le 500$ vị trí / request.
    - `Append`: $K \le 500$ vị trí / request.
    - Vi phạm: trả về `400 Bad Request` (`PlantPosition.Count.OutOfRange` hoặc `PlantPosition.Count.PositiveRequired`).
  - **Giới hạn Thao tác & Dữ liệu Nền (State & Operation Budget):**
    - $M \le 2.000$: Tối đa $2.000$ vị trí hiện hữu được phép materialize vào snapshot.
    - Tổng số vị trí trong output danh sách: Tối đa $2.000$ vị trí ($N \le 2.000$ cho `Generate`; $M + K \le 2.000$ cho `Append`; $M \le 2.000$ cho `GET reconciliation`).
    - Độ phức tạp hình học layout: `RowLineGeometry` $\le 200$ đỉnh ($V \le 200$), `ZonePolygon` $\le 500$ đỉnh ($V_{zone} \le 500$). Riêng API `GET reconciliation` không áp dụng vertex guard này vì không thực hiện tính toán layout hình học, đồng thời chỉ xác thực quyền sở hữu và thứ bậc cấu trúc, không áp dụng rào chắn trạng thái Active của Vườn.
    - **Kiểm tra $M$ hiện hữu cho `Generate`:** Đối với chế độ `Generate`, hệ thống **bắt buộc kiểm tra số lượng vị trí hiện hữu $M \le 2.000$ riêng biệt với $N$**. Nếu luống legacy đang có $M > 2.000$ vị trí, dù yêu cầu `Generate` với $N = 1$, hệ thống vẫn từ chối rõ ràng với lỗi `409 Conflict` (`PlantPosition.ResourceBudgetExceeded`) trước khi nạp/hash/surplus thực thể.
    - Vi phạm trạng thái dữ liệu nền/hình học vượt ngân sách: trả về `409 Conflict` (`PlantPosition.ResourceBudgetExceeded`).
- **Cơ chế Thực thi Kiểm soát trước khi Cấp phát (Pre-materialization Execution):**
  - **Kiểm tra Phân cấp Sở hữu Trước:** Luôn xác thực quyền sở hữu và sự tồn tại của Vườn/Phân khu/Luống trước khi trả về bất kỳ thông tin nào về trạng thái ngân sách tài nguyên (tránh rò rỉ metadata qua 409).
  - **Kiểm tra cùng Transaction:** Các câu lệnh kiểm tra metadata/count phải được thực thi trong CÙNG một transaction (read transaction cho Preview/GET, commit transaction cho Commit) để tránh hiện tượng count-then-fetch race condition.
  - **Scalar Count trước Hydrate:** Sử dụng `CountAsync` phía server trước khi nạp chi tiết hình học hoặc nạp danh sách thực thể con vào bộ nhớ.
  - **Bảo vệ Ngân sách qua Scalar Count trong Cùng Transaction có Lock:** Các thao tác nạp danh sách thực thể con dựa trên việc kiểm tra scalar `CountAsync` trong cùng một database transaction tuần tự hoá bằng `sp_getapplock` (hoặc read transaction Serializable cho GET query), ngăn chặn việc cấp phát bộ nhớ vượt ngân sách $M > 2.000$ mà không cần áp dụng `Take(2001)` dư thừa trong production query/repository.
  - **Kiểm tra Cancellation trong Vòng lặp NTS:** Các thao tác tính toán hình học đồng bộ (NetTopologySuite extraction và containment checks) phải chủ động kiểm tra `ct.ThrowIfCancellationRequested()` trong từng vòng lặp để bảo đảm tính ngắt kịp thời khi client huỷ yêu cầu.
  - **Ranh giới Cancellation & Rollback:** Khi phát hiện huỷ yêu cầu trước khi commit giao dịch, hệ thống rollback sạch sẽ DB transaction và giải phóng applock. Tuy nhiên, nếu việc mất kết nối diễn ra quanh hoặc sau thời điểm commit DB, kết quả giao dịch trở thành chưa xác định (unknown outcome); hệ thống không đưa ra cam kết rằng mọi trường hợp disconnect đều bảo đảm rollback tuyệt đối.
- **Loại bỏ Hoàn toàn các Cam kết Không có Cơ sở:**
  - Bỏ cam kết kích thước byte payload $\le 200$ KB: 2.000 DTO chứa GUID, toạ độ số thực, version và action có thể vượt xa 200 KB trong trường hợp xấu nhất. Con số 2.000 chỉ là giới hạn số lượng bản ghi.
  - Bỏ mọi tuyên bố về độ an toàn tuyệt đối hay SLA thời gian giao dịch khi chưa có đo đạc benchmark thực tế.
- **Chiến lược Kiểm thử Biên Giới hạn (Boundary Testing Strategy):**
  - Unit test kiểm tra các ca biên giá trị request: $N = 0$ (400 PositiveRequired), $N = 1$ (hợp lệ), $N = 500$ (hợp lệ), $N = 501$ (400 OutOfRange).
  - Integration test kiểm tra ca biên trạng thái nền và ngân sách:
    - `Generate`: $M = 2.000, N = 1$ (hợp lệ); $M = 2.001, N = 1$ (409 ResourceBudgetExceeded).
    - `Append`: $M = 1.999, K = 1$ (hợp lệ $\implies 2.000$); $M = 1.999, K = 2$ (409 ResourceBudgetExceeded).
    - `GET reconciliation`: $M = 2.000$ (hợp lệ); $M = 2.001$ (409 ResourceBudgetExceeded).
    - Hình học: $V = 200, V_{zone} = 500$ (hợp lệ); $V = 201$ hoặc $V_{zone} = 501$ (409 ResourceBudgetExceeded).
  - Unit test kiểm tra serialization worst-case: Đo kích thước thực tế của 2.000 DTO vị trí với toạ độ số thực đầy đủ độ dài để ghi nhận dữ liệu thực nghiệm khi triển khai code.

### 13.9 Ghi nhận Lịch sử Biến động (`ChangeHistory`) theo ADR-021

- Mọi thao tác thay đổi dữ liệu vị trí cây trồng đều phải chủ động ghi nhận vào bảng `ChangeHistories` trong cùng Database Transaction của Unit of Work:
  - **Tạo mới vị trí (`Generate` thêm mới hoặc `Append`):**
    - `Action`: `"Create"`
    - `EntityType`: `"PlantPosition"`
    - `EntityId`: `position.Id`
    - `NewValues`: Lưu trữ JSON chứa `positionCode`, `coordinates` (kinh độ, vĩ độ) và `plantingRowId`.
  - **Cập nhật tại chỗ toạ độ vị trí (`Generate` inplace mapping hoặc `PATCH` correction):**
    - `Action`: `"Update"`
    - `EntityType`: `"PlantPosition"`
    - `EntityId`: `position.Id`
    - `OldValues`: JSON chứa toạ độ cũ.
    - `NewValues`: JSON chứa toạ độ mới.
  - **Actor:** Định danh actor luôn lấy từ `ICurrentUser.Id` với `ActorType = ActorType.User`.

### 13.10 Tiêu chí Nghiệm thu (Acceptance Criteria) & Chiến lược Kiểm thử

#### 13.10.1 Bảng Tiêu chí Nghiệm thu (TC-36-*)

| Mã TC | Tóm tắt Tiêu chí Nghiệm thu | Test Case tương ứng |
| --- | --- | --- |
| `TC-36-01` | Xem trước `Generate` trả về 200 kèm danh sách toạ độ ứng viên bao gồm 2 mút khi $N \ge 2$, điểm chính giữa khi $N = 1$; luống trống cấp mã $1..N$, luống có sẵn $M$ vị trí giữ nguyên mã hiện hữu của phần giao thoa $\min(M, N)$, cấp $\max(\text{PositionCode}) + 1 \dots \max + (N - M)$ khi $N > M$, bounding box và `layoutSnapshotToken` hợp lệ (không clock TTL). | `Preview_WhenGenerateMode_Returns200WithCandidatesAndToken` (Integration); `Handle_WhenGenerateMode_CalculatesEndpointsAndMidpointCorrectly` (Unit) |
| `TC-36-02` | Thực thi `Generate` trên luống trống với token hợp lệ tạo mới $N$ vị trí, trả về 201 Created kèm header `Location`, toạ độ được lưu đúng SRID 4326 và ghi nhận `ChangeHistory` "Create" (`EntityType = "PlantPosition"`). | `Configure_WhenValidGenerateToken_Returns201AndCreatesPositions` (Integration); `Handle_WhenValidToken_PersistsPositionsAndRecordsAudit` (Unit) |
| `TC-36-03` | Xem trước và thực thi `Append` với $K$ vị trí mới phân bổ trên $(m_{last}, L]$, điểm đầu tiên không trùng điểm neo, $K=1$ chạm mút cuối, mã vị trí nối tiếp $\max(\text{PositionCode}) + 1 \dots \max + K$. | `Append_WhenValidToken_AppendsPositionsOnTailWithSequentialCodes` (Integration); `Handle_WhenAppendMode_CalculatesTailPositionsWithoutAnchorRepetition` (Unit) |
| `TC-36-04` | `Append` khi luống gấp khúc (zig-zag) chọn điểm chiếu có giá trị toạ độ đo lớn nhất ($\max(m)$) để giải quyết tie-break. | `Append_WhenZigzagRow_ResolvesProjectionTieToMaxMeasure` (Unit & Integration) |
| `TC-36-05` | `Append` khi chiều dài phần đuôi luống cạn kiệt ($\Delta L \le 0$ hoặc toạ độ đo không tiến khả dụng) trả về 409 `PlantPosition.RowLengthExhausted`. | `Append_WhenRowLengthExhausted_Returns409` (Integration); `Handle_WhenRemainingLengthTooSmall_ReturnsRowLengthExhausted` (Unit) |
| `TC-36-06` | Thực thi cấu hình với `layoutSnapshotToken` thiếu trả về 400 `LayoutSnapshotToken.Required`, sai định dạng/độ dài khác 43 ký tự trả về 400 `LayoutSnapshotToken.InvalidFormat`; token đúng định dạng nhưng không khớp dữ liệu hoặc dữ liệu hình học luống/phân khu/vị trí con đã bị thay đổi (sửa toạ độ vị trí con, xoá/thêm vị trí) giữa lúc xem trước và xác nhận trả về 409 `PlantPosition.LayoutStale`. | `Configure_WhenTokenMissing_Returns400` (Integration); `Configure_WhenTokenMalformed_Returns400` (Integration); `Configure_WhenTokenStaleOrTampered_Returns409LayoutStale` (Integration); `Configure_WhenChildPositionModifiedAfterPreview_Returns409LayoutStale` (Integration); `Handle_WhenSnapshotTokenMismatch_ReturnsLayoutStale` (Unit) |
| `TC-36-07` | Xem trước hoặc thực thi `Generate` trên luống cây đã có bất kỳ cây trồng nào (Active hoặc Ended) kiểm tra trực tiếp bảng `Plants` qua `PlantPositionId` trả về 409 `PlantPosition.CannotRegenerateWithPlants`; ngược lại, xem trước và thực thi `Append` trên luống đã có cây trồng thành công (Preview 200 OK, Commit 201 Created) và giữ nguyên 100% vị trí/cây trồng cũ. | `Preview_WhenGenerateModeAndRowHasPlants_Returns409CannotRegenerateWithPlants` (Integration); `Preview_WhenAppendModeAndRowHasPlants_Returns200WithCandidates` (Integration); `Configure_WhenGenerateModeAndRowHasPlants_Returns409CannotRegenerateWithPlants` (Integration); `Configure_WhenAppendModeAndRowHasPlants_SucceedsAndPreservesPlants` (Integration); `Handle_WhenPlantsExistOnRow_ReturnsCannotRegenerate` (Unit) |
| `TC-36-08` | Thực thi `Generate` trên luống đã có vị trí trống thực hiện cập nhật tại chỗ (inplace), bảo toàn `Id` và giữ nguyên `PositionCode` hiện tại của $\min(M, N)$ vị trí ban đầu (kể cả khi dãy mã có khoảng trống như `2, 5`). | `Configure_WhenEmptyPositionsExist_PerformsInplaceUpdatePreservingIdsAndCodes` (Integration) |
| `TC-36-09` | Thực thi hoặc xem trước `Generate` giảm số lượng vị trí ($N < M$) không được hỗ trợ ở bất kỳ trạng thái nào (kể cả có hay không có lịch sử), từ chối với 409 `PlantPosition.ReductionNotSupported`. Không xoá bản ghi, không hard-delete, không soft-delete. | `ConfigurePositions_GenerateLessThanExisting_Returns409ReductionNotSupported` (Integration); `Preview_GenerateLessThanExisting_Returns409ReductionNotSupported` (Integration); `Calculate_GenerateMode_WhenCountLessThanExisting_ReturnsReductionNotSupported` (Unit) |
| `TC-36-10` | Bất kỳ toạ độ ứng viên hoặc toạ độ hiệu chỉnh nào nằm ngoài ranh giới đa giác phân khu trả về 400 `PlantPosition.NotWithinZonePolygon`. | `Preview_WhenCandidateOutsideZone_Returns400` (Integration); `Correct_WhenPointOutsideZone_Returns400` (Integration) |
| `TC-36-11` | Hiệu chỉnh thủ công (`PATCH`) toạ độ vị trí hợp lệ trả về 200 OK, cập nhật toạ độ, tăng `RowVersion` và ghi `ChangeHistory` "Update". | `Correct_WhenValidPoint_Returns200UpdatesCoordinatesAndRecordsAudit` (Integration) |
| `TC-36-12` | Hiệu chỉnh thủ công với `RowVersion` thiếu trả về 400 `PlantPosition.RowVersion.Required`, sai định dạng Base64 hoặc khác 8 byte trả về 400 `PlantPosition.RowVersion.InvalidFormat`; `RowVersion` hợp lệ nhưng không khớp DB trả về 409 `PlantPosition.ConcurrencyConflict`. | `Correct_WhenRowVersionMissing_Returns400` (Integration); `Correct_WhenRowVersionMalformed_Returns400` (Integration); `Correct_WhenRowVersionMismatch_Returns409ConcurrencyConflict` (Integration) |
| `TC-36-13` | Truy vấn hoặc thao tác trên Vườn, Phân khu, Luống hoặc Vị trí thuộc vườn khác hoặc không tồn tại trả về 404 Not Found. | `Endpoint_WhenBelongsToAnotherOwner_Returns404` (Integration, chạy trên toàn bộ 4 endpoint) |
| `TC-36-14` | Mọi thao tác ghi trên Vườn ở trạng thái `Inactive` trả về 409 `MemberOrchard.OrchardInactive`. | `Configure_WhenOrchardInactive_Returns409` (Integration); `Correct_WhenOrchardInactive_Returns409` (Integration) |
| `TC-36-15` | Dữ liệu đầu vào không hợp lệ (count $\le 0$, token thiếu/sai format 43 ký tự, `RowVersion` sai 8 byte, toạ độ NaN/vô hạn, tràn số nguyên `PositionCode.Overflow`) trả về 400 Bad Request kèm mã lỗi 3 đoạn theo ADR-016. | `ConfigurePlantPositionsCommandValidatorTests` (Unit, 10 ca); `CorrectPlantPositionCoordinatesCommandValidatorTests` (Unit, 8 ca) |
| `TC-36-16` | Yêu cầu không có JWT trả về 401 Unauthorized; người gọi có vai trò khác `OrchardOwner` trả về 403 Forbidden (`Auth.Forbidden`). | `Positions_WithoutToken_Returns401` (Integration); `Positions_WhenCallerIsRepresentative_Returns403` (Integration) |
| `TC-36-17` | Hiệu chỉnh thủ công có toạ độ mới trùng khớp toạ độ cũ tuyệt đối (Exact Coordinate Equality) xử lý No-op trả về 200 OK, giữ nguyên `RowVersion` và không ghi `ChangeHistory` sau khi đã vượt qua toàn bộ 5 bước kiểm tra điều kiện tiên quyết. | `Correct_WhenExactCoordinateEquality_Returns200NoOp` (Integration); `Handle_WhenExactCoordinates_ReturnsSuccessWithoutAudit` (Unit) |
| `TC-36-18` | Kiểm thử biên giới hạn thao tác phòng vệ kỹ thuật: $N$ hoặc $K > 500$ trả về 400 `PlantPosition.Count.OutOfRange`; luống legacy có $M > 2.000$ khi `Generate` $N=1$ hoặc `GET reconciliation`, hoặc luống có $M$ vị trí mà $M + K > 2.000$ trong `Append`, hoặc hình học $V > 200$, $V_{zone} > 500$ trả về 409 `PlantPosition.ResourceBudgetExceeded`. | `Configure_WhenCountExceedsLimit_Returns400` (Integration); `Configure_WhenGenerateWithExistingMExceedsLimit_Returns409` (Integration); `Configure_WhenAppendTotalCapacityExceedsLimit_Returns409` (Integration); `GetPositions_WhenExistingExceedsLimit_Returns409` (Integration); `Configure_WhenGeometryTooComplex_Returns409` (Integration) |
| `TC-36-19` | Thực thi `Generate` với số lượng $N == M$ và toàn bộ toạ độ ứng viên trùng khớp tuyệt đối với toạ độ hiện tại xử lý No-op trả về 200 OK, giữ nguyên `RowVersion` và không ghi `ChangeHistory` sau khi đã vượt qua đầy đủ toàn bộ các bước kiểm tra điều kiện tiên quyết (xác thực quyền sở hữu, active, freshness token, plants check, containment, history guard, budget guard). | `Configure_WhenGenerateExactMatch_Returns200NoOp` (Integration); `Handle_WhenGenerateExactMatch_ReturnsSuccessWithoutAudit` (Unit) |

### 13.11 Độ lệch so với Thiết kế Gốc & Quyết định Kỹ thuật

1. **Bổ sung bước xem trước (Preview Phase):** Sơ đồ tuần tự `UC-036.seq` (dòng 2, 19–37) đã chủ động phân tách 2 bước: tính toán xem trước trên server (preview) và xác nhận lưu cấu hình (confirm) để người dùng kiểm tra trực quan trên bản đồ trước khi ghi dữ liệu. Thiết kế chuẩn hoá cụ thể hoá mô hình này thành 2 endpoint tường minh (`POST .../preview` và `POST .../positions`).
2. **Cơ chế Freshness Token thay vì phụ thuộc RowVersion của cha:** Không giả định `PlantingRow.RowVersion` tự động thay đổi khi các vị trí con bị sửa đổi. Sử dụng `LayoutSnapshotToken` mã hoá SHA-256 chứa đầy đủ thông tin hình học luống/phân khu, trạng thái toàn bộ vị trí con hiện hữu và toạ độ ứng viên để bảo vệ đồng thời.
3. **Cập nhật tại chỗ (Inplace Update) thay vì xoá sạch tạo lại:** Thiết kế chuẩn hoá chuyển sang cập nhật toạ độ tại chỗ trên các bản ghi cũ nhằm bảo toàn định danh khoá chính `Id`, giữ nguyên `PositionCode` hiện tại (kể cả khi dãy mã có khoảng trống) và tránh làm đứt gãy chuỗi kiểm toán dữ liệu.
4. **Tách biệt kiểm tra sự tồn tại cây trồng ở tầng Hạ tầng:** Thay vì nạp cây trồng qua quan hệ Navigation trong Entity, logic kiểm tra được tách thành câu truy vấn trực tiếp `HasPlantsOnRowAsync` trong `IPlantRepository` tại tầng Infrastructure thông qua khoá ngoại `PlantPositionId`, tuân thủ nghiêm ngặt ADR-001 và ADR-014.
5. **Loại bỏ giải pháp xoá luống:** Xoá bỏ hoàn toàn hướng dẫn xoá luống khi muốn giảm số lượng vị trí, đảm bảo tính nhất quán với quy tắc bảo vệ của UC-035.

### 13.12 Còn mở / Ranh giới Kỹ thuật Triển khai

- **Phê duyệt Thiết kế & Mở Triển khai có Giới hạn:** Thiết kế Mục 13 UC-036 đã được Navigator phê duyệt chính thức ngày 2026-11-05 (v1.6.0-approved-design: giao dịch read-only Serializable ngắn, snapshot token không clock TTL, chính sách giới hạn thao tác phòng vệ, và chính sách toàn cục không hỗ trợ giảm số lượng $N < M$ từ chối 409 `PlantPosition.ReductionNotSupported`). Đã mở triển khai trong worktree riêng `D:\HQSCare_UC036_Integration`.
- **Quy định về Resource Guard Budget:** Đã chốt chính sách thao tác phòng vệ bảo thủ chưa benchmark: $N, K \le 500$, $M \le 2.000$, output $\le 2.000$, $V \le 200, V_{zone} \le 500$, lỗi 409 `PlantPosition.ResourceBudgetExceeded`.
- **Xử lý Timeout Mạng qua Đối soát (Reconciliation):** API UC-036 không cung cấp bảo đảm exactly-once và không có middleware idempotency riêng. Frontend sử dụng quy trình đối soát qua `GET .../positions` để xác nhận trạng thái hội tụ của luống sau sự cố mạng.
- **Ranh giới Use Case tiếp nối (UC-037 / UC-038):** Các use case sau này như UC-037 (Trồng cây vào vị trí) và UC-038 (Cập nhật Thông tin Cây trồng - Update Plant Information) sẽ tiêu thụ `PlantPositionId` được sinh ra từ UC-036; tuy nhiên các use case này hoàn toàn nằm ngoài phạm vi triển khai của UC-036.
- **Chỉ mục không gian (Spatial Index):** Spatial Index cho cột `PlantPositions.Coordinates` tiếp tục được hoãn (Mục 8) theo quyết định của ADR-020 cho tới khi có dữ liệu thực tế và kiểm chuẩn tải trọng.

---

## 14. Application/API — UC-037 Register Plants to Positions (v1.7.1-approved-design, 2026-11-06)

### 14.1 Căn cứ, phạm vi và hiệu lực

Nguồn WHAT: `D:/BMAD/_bmad-output/planning-artifacts/prds/prd-HQSCare-2026-09-28/uc-specifications.md:467–477`, GBR01/04/13/34–38/40; Domain factories và §3/§11 hiện hành. Issue #29, plan `2026-11-06-register-plants-to-positions`. Navigator là writer/approver theo quyền điều phối chuỗi UC đã giao. §14 ưu tiên proposal trong plan nếu khác; agent không sửa SPEC. **Thiết kế được duyệt, chưa code/runtime acceptance.**

Chỉ thêm registration POST; không GET/UI mới, không UC038, không rewrite UC039040, không sửa geometry/UC035036/domain factories/migrations/config/packages/services/rules. Dùng nguyên schema Plant/Position, TimeProvider, Result, CQRS, audit và pipeline đã có.

### 14.2 EARS, actor và history boundary

- THE endpoint SHALL yêu cầu authenticated `OrchardOwner`; actor/audit lấy từ `ICurrentUser`, không request. Anonymous401, authenticated wrong role403 theo pipeline hiện hành.
- WHEN kiểm tài nguyên, THE handler SHALL kiểm orchard tồn tại và owner; missing/foreign orchard trả404 `MemberOrchard.NotFound`. Owned inactive trả409 `MemberOrchard.OrchardInactive` theo shared Domain error hiện hành, không đổi thành404. Selected bất kỳ missing/foreign position trả404 `PlantPosition.NotFound`; AllEmpty kiểm Row thuộc Zone thuộc orchard, mismatch trả404 `PlantingRow.NotFound`. Không tiết lộ count/occupancy/token trước owner/hierarchy.
- THE registration SHALL hỗ trợ selected 1..500 distinct nonempty PositionIds qua nhiều Rows trong cùng orchard, hoặc tất cả noActive positions của một Row. Mỗi vị trí tạo Plant độc lập, không sửa Position.
- WHERE position noActive nhưng đã từng có Plant, THE registration SHALL trả whole-batch409 `Plant.PositionRequiresReplacement`, không tạo Plant/history hoặc token và không skip vị trí đó. UC040 tiếp tục bảo toàn old record/link/date guard; không redefine empty thành never-used trong query.
- WHEN một phần selected occupied, THE system SHALL trả chỉ báo trước ghi; chỉ ghi remaining nếu request confirm với live snapshot khớp. WHERE all selected occupied, SHALL trả409 `Plant.AllPositionsOccupied`, không ghi. AllEmpty không gồm Active trong candidate nên không tự tạo mixed-confirmation flow.
- THE system SHALL ghi một Create ChangeHistory cho mỗi Plant, atomic cùng transaction, actor JWT và thời gian UTC TimeProvider. Lifecycle4status chỉ phản ánh tồn tại, không care/disease.

### 14.3 Contract và validation

`POST /api/orchards/{orchardId:guid}/plants/registrations`, operationId `Plants_RegisterPlants`. Body camelCase:

| Field | Contract |
|---|---|
| mode | Required exact `SelectedPositions` / `AllEmptyInRow`; không fallback unknown/omitted |
| positionIds | Selected required 1..500 GUID nonempty, distinct; AllEmpty null/omitted |
| zoneId, rowId | AllEmpty required nonempty; Selected null/omitted |
| varietyId | Required nonempty; shared catalog missing404 `Variety.NotFound`, inactive409 `Variety.Inactive` theo shared Domain error hiện hành sau owner/hierarchy |
| plantingDate | `DateOnly?` cả request/command, required; <= VietnamToday. Omitted/null400, không default DateOnly.MinValue |
| initialStatus | Nullable/optional enum Active1/Dead2/Removed3/Ended4; omitted/null defaultActive; undefined/wrongtype400 |
| statusEffectiveDate | Active omitted/null hoặc bằng plantingDate; khác400 `Plant.StatusEffectiveDateMismatchWithPlantingDate`. NonActive required, plantingDate<=effectiveDate<=VietnamToday |
| statusReason | Active null/omitted/blank normalize null; nonblank400 với field code `Plant.StatusReason.NotAllowed` trong `validationErrors` (errorCode tổng `Common.ValidationFailed`). NonActive required trimmed nonblank<=500 |
| notes | Optional; normalize trim theo factory; <=500 sau normalization, không silent truncate |
| confirmRemaining | bool defaultfalse, chỉ Selected |
| confirmationSnapshotToken | Optional; confirmtrue required validtoken; false+nonnull kể cả empty string400; AllEmpty cấm token và confirmtrue |

Validation dùng Error catalog/ADR016: field rules có mã ba đoạn, ví dụ `Plant.PlantingDate.Required`, `Plant.PositionIds.Required`, `Plant.PositionIds.Duplicate`, `Plant.ConfirmationSnapshotToken.Invalid`; metadata catalog phải phản ánh đúng location `validationErrors` thay vì tự đặt business errorCode cho validation aggregator. Dùng các Domain date/reason/notes invariants hiện hữu; không sửa factory để làm validator xanh. Malformed route404 `Common.EndpointNotFound`, Guid.Empty400; model binding theo ProblemDetails pipeline hiện hành.

201 JSON luôn nonempty:

```json
{"registeredCount":1,"registeredPlantIds":["guid"],"registeredPositionIds":["guid"],"skippedOccupiedCount":0,"skippedOccupiedPositionIds":[]}
```

Tất cả arrays<=500, IDs sort theo PositionId và plantIds tương ứng cùng index; skipped chỉ selected occupied đã confirmed. AllEmpty skipped0. Không tuyên bố GET resource/location khi chưa có GET; response metadata/OpenAPI phải ghi201,400,401,403,404,409 và pipeline500 hiện hành.

### 14.4 Bounded reads, defensive cap và consistency

**Cap500 inclusive** áp selected input count hoặc AllEmpty noActive candidates gồm history; >500 whole-request400, không truncate/201partial. Selected input >500 bị structural validation với field code `Plant.PositionIds.OutOfRange` và errorCode tổng `Common.ValidationFailed` theo ADR016; AllEmpty scalar/probe vượt500 trả business errorCode `Plant.BatchSizeExceeded`. Không SLA/transaction deadline/storage quota; applock5000ms chỉ wait-to-acquire.

Read methods thuộc Application `IPlantQueries`, Infrastructure PlantRepository thực hiện; Domain repository interfaces không đổi. Thêm cụ thể `Task<long> GetCandidatePositionCountByRowIdAsync(Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default)` vào read interface/FakePlantQueries. **Sau owner/hierarchy, scalar COUNT_BIG/LongCount trước candidate hydration**; >500 return. Sau scalar<=500, query no-tracking projection order PositionCode rồi Id lấy tối đa501 sentinel, gồm candidate IDs/hierarchy và history EXISTS/classification cần dùng trong chính projection. Probe501 reject400 trước track/write, không cắt500 tạo201. Raw defensive probe có thể501; mọi public arrays và tracked Plants<=500. Không nạp toàn bộ Plants/history/row occupied IDs. TotalPositionCount scalar long để phân biệt zero physical positions400 `Plant.RowHasNoPositions` với total>0/candidates0 allActive409.

Selected ownership check đủ full IDs trước trả classification; bounded classification tại read/write boundary, currentActive Id+rowversion, HasAnyHistory, không N+1/full history. AllEmpty dùng **cùng projected candidate state** cho history guard/create set, không query lại rồi âm thầm expand hoặc bỏ history. Scalar và bounded projection là hai statements; sentinel bảo vệ vượtcap khi count/read drift, **không tạo guarantee serializable snapshot toàn hệ thống**. Test drift phải count<=500 rồi projection501 (không chỉ seed501 cho scalar từ chối).

Giữ existing transaction isolation/pipeline. AppLock serialize cooperating ISpatialCommand writers cùngorchard (registration/UC036); UC039040 không tham gia, có thể đổi ngoài snapshot sau read. Unique Active index bảo vệ physicalActive, không terminalexactlyonce/idempotency/ABA mọiwriter. Không giữ transaction qua2HTTPcalls. Không tự thêm isolation manager/lock/migration để giả triệt mọi race. Tests deterministic dùng barriers/seams, không sleep/retry-to-green.

### 14.5 Snapshot confirmation và error precedence

Version tag `uc037-registration-v1`. SHA256 canonical UTF8 JSON typed fixedfieldorder, standard JSON escaping, không delimiterJoin: orchardId:N, mode, rowtarget(null ởSelected), varietyId:N, plantingDate ISO, effective initialStatus/int, effectiveDate ISO, normalizedreason/notes đúng createvalues, fullselected positions sorted PositionId:N với classification, activePlantId và ActivePlant rowversion/Base64 (null nếu khôngActive). Include history classification khi cần; historical conflict vẫn ưu tiên stale. Arrays deterministic, normalized-equivalent payload same digest; delimiter/quotes/Unicode distinctvalues không encodingcollision. Token base64url43 unpadded, alphabet `[A-Za-z0-9_-]`, decode32bytes; kiểm canonical encoding hoặc compare canonical output ordinal. Không HMAC/secret/Redis/store/TTL, không cryptographicproofconsent/maliciousowner protection.

Thứ tự: structuralvalidation400 → spatialtransaction/applock → owner/hierarchy404 hoặc inactive409 → variety check → AllEmpty scalar/probe overflow400/emptyrow400 → historical409 → alloccupied409 → selected mixed unconfirmed409 mới token → **confirmtrue verify digest trước mọi success**, kể cả occupied trở0; mismatch409 `Plant.StaleConfirmationSnapshot` không writes; match chỉ tạo đúngnever-usedremaining. Confirmtrue+missing/invalidtoken400; false+token400; AllEmptyconfirm/token400. No automatic retry on stale; client refresh/review/resubmit. Token issued only mixed unconfirmed, stale không tự issue replacement token hoặc create.

Typed RFC9457 mappings tại ResultExtensions, errorCode giữ chuẩn hiện hành:

| ErrorCode / HTTP | Extensions bounded |
|---|---|
| Plant.OccupiedPositionsConfirmationRequired /409 | occupiedPositionIds, occupiedCount, remainingEmptyCount, confirmationSnapshotToken; không ghi |
| Plant.PositionRequiresReplacement /409 | requiresReplacementPositionIds<=500 sorted; không token |
| Plant.AllPositionsOccupied /409 Selected | occupiedPositionIds<=500, occupiedCount |
| Plant.AllPositionsOccupied /409 AllEmpty | rowId, occupiedCount scalar; không occupiedPositionIds |
| Plant.StaleConfirmationSnapshot /409 | staleSnapshotReason=`SnapshotMismatch`; không replacementtoken |
| Plant.BatchSizeExceeded /400 | business code; không trả count giả chính xác từ501sentinel |

Catalog mới ở layer phát sinh lỗi; typed metadata ở Application, mapping HTTP ởAPI; không Domain phụ thuộc Application. Metadata và schema mô tả đúng extensions, không chỉ documented code mà runtime không gửi.

### 14.6 Atomic writes, index mapping và audit

Command implements ISpatialCommand.OrchardId; Validation→Spatial→Publication(pass-through)→UoW giữ nguyên. Handler dùng factories sẵn có: Active Create, nonActive CreateHistorical; ReplacesPlantIdnull chỉnever-used. UnitOfWork SaveChanges trong spatialtransaction; failure/cancellation/exception rollback cả Plant+ChangeHistory. InitialRegistration audit Create với newvalues positionId,varietyId,plantingDate,lifecycleStatus,statusEffectiveDate,statusReason,notes và actor/time đúng dữ liệu tạo; không sửa history cũ. Không raw SQL mutate production từhandler.

Chỉ map SQL2601/2627 khi message chứa **exact quoted** `'UQ_Plants_ActivePlant_Per_Position'` và relevant exception entry Entity làPlant → `Plant.ActivePlantAlreadyExistsAtPosition`409. Unrelated index/entity giữ fallback và mappingcũ. Hai cooperatingActive registrations: loser re-read business AllPositionsOccupied, không claim đã test DBindex. Hai cooperatingnonActive: loser history→RequiresReplacement. DBindex test phải bypassapplock cókiểmsoát trên DBtest để thật chạy UoWmapping; rollbacktest kiểm cả history/plant, không chỉ HTTPcode.

### 14.7 Acceptance criteria và verification gates

Navigator 2026-11-06 nghiệm thu kỹ thuật AC37-01..07: source review độc lập, Domain493/Application824/Architecture237, UC03728x2 + lifecycle regression39x2; changed-source coverage89.51%line/93.67%branch. AC37-08 sau đó được chốt bằng immutable sourcecommit/publication metadata ghi dưới đây; publication chỉ hiệu lực sau merge. Chưa claim deploy/FE-sync. Hồ sơ nghiệm thu local của Navigator giữ riêng, không đưa raw logs lên GitHub.

- [x] AC37-01 Auth401/role403, actorJWT, missing/foreign404, hierarchyselectedđaRow/AllEmpty; inactive409 theo shared errors, không occupancy/count/token leak.
- [x] AC37-02 Omitted/null plantingdate, defaultstatusActive,4definedstatuses, Activeeffective/reason, nonActivedate/reason, varietyexists/active, normalizednotes và toàn bộ validation rules được kiểm thực tế.
- [x] AC37-03 Selected/AllEmpty tạo1Plant+1CreateHistory mỗinever-usedPosition, response deterministic/nonempty; history2A wholebatchreject, UC040chainkhôngbypass.
- [x] AC37-04 Mixedconfirmation nowrites→token→exactremaining; alloccupiedreject; changedpayload/fullset/activeidentity/rowversion/mixed→0occupied stale; delimiter/escaping/normalization và invalidtokens.
- [x] AC37-05 Scalar long trướcprojection,500accept/501reject cảmodes, count<=500→probe501driftreject, nohistoryfullhydrate, emptyrow/allActiveerrorbounded, khôngtruncate/SLAclaim.
- [x] AC37-06 CooperativeActive/nonActiveoutcomes, physicaluniqueindexmapping positive/negativeindex/entity, atomicrollbackPlant+ChangeHistory, giữfallback/oldmappings.
- [x] AC37-07 Newbusinesslogic>=80%line vàbranch từcoverage thật; Domain/Application/Architecture và API integration assigned suites xanh, build0warning0error; noassertionweakening/retry/suppression.
- [x] AC37-08 Runtime MVCtypedProblemDetails/responsemetadata và generatedOpenAPI/changelogconsistent; realsourcecommit/rawschemahash/publication trongcùngfeaturePR, bàn giaoFE phânbiệtDRAFT/official.

Navigator 2026-11-06 chốt nguồn thực `37c32447aea13b51a19f2c00c1a29d7627a311f7`, schema996623bytes/SHA256 `d21bb6029acd190dd360a024b8378eaf4f14c1fa00e20b312f286162fedadd0e`; publication metadata cùng featurePR, chỉ có hiệu lực khi merge vào develop. FE đã được báo verified snapshot chưa official trước merge; không claim FE-sync/deploy/E2E. Mốc nguồn này hoàn tất acceptance contract; task/issue completion vẫn cần merge/checks thật.

Tests cần đọc assertions/output thực, không lấy tên test làm bằng chứng. Build/test qua exactcanonicalrunner tuần tự, freshlogs; không start/stopSQLRedis/APIservices, không readssecrets, không đụng runtimeFE. APIintegration chỉ DBtest riêng theofactory khi slotđộcquyền đãđiềuphối, không parallelagent/Navigator. OpenAPI dùng phương thức generation đãkiểmnguồn, không bật runtimecùngcổngFE. Logđỏ giữnguyên; failure báoblocker, không rerununchangedwholeAPI đểlàmxanh.

### 14.8 Phê duyệt và ranh giới bàn giao

Navigator phê duyệt thiết kế ngày2026-11-06 sau reviewR3 và snapshotplan/spec trướcDuyệt. PlanHOW tham khảo, §14 làcontract cuối. Agent chỉ triển khai đúng exactallowlist cập nhật theoDuyệt, khôngSPEC/ADR/rules/settings/packages/migrations; agent dừngREVIEW, Navigator tickAC/DoD/DONE sauindependentreview. KhôngFEdeploy/E2E/SLAclaim hoặc mởUC038trướckhiUC037hoàntất. Khôngpublicrawplan/logs/evidence.

---

## 15. Bổ sung tầng Application/API — UC-042 Search and Locate Orchard Objects (v1.6.0, 2026-10-31)

> Trạng thái mục này: **ACCEPTED IMPLEMENTATION — Navigator 2026-11-07**, TC-42-01..10 đạt trên merged tree PR20 với develop986e90c theo plan tích hợp. Nghiệm thu dựa trên nguồn/evidence hiện hành: HTTP/SQL, boundary200/201 từng loại, isolation mutations độc lập Zone/Row/Position/Plant, role/collation, hai full regression và changed coverage; không dùng claims lịch sử ngày2026-10-31 thay bằng chứng. Git/CI/merge và publication kiểm riêng; không chứng nhận FE/deployment.

### 15.1 Bối cảnh & lý do bổ sung

- UC-042 (Report-3 mục 1.42, màn hình 5.1.1 — Search Keyword, Search Criteria, Search Results; sequence diagram "Sq - Search and Locate Orchard
  Objects") cho Chủ vườn tìm Zone, Luống, Vị trí cây và Cây theo từ khoá hoặc tiêu chí (Zone, Luống, giống, trạng thái vòng đời — `GBR-40`)
  trong vườn của mình (`GBR-04`), chọn một kết quả để định vị và tô sáng trên bản đồ. Không ghi dữ liệu nào.
- Dùng lại nền của UC-041 (§12): lấy vườn theo chủ hiện tại (`GetOrchardByOwnerIdAsync`), hình học GeoJSON tự dựng (`GeoJsonGeometryMapper`,
  các `GeoJson*Dto`), `MapPlantDto`, cơ chế giới hạn `Take(max + 1)`. Payload bản đồ không thay được tìm kiếm vì bị giới hạn theo lớp, lọc theo
  vùng và không chứa cây đã kết thúc.

### 15.2 Actor & quyền

- Chỉ **Chủ vườn (`OrchardOwner`)**; role khác nhận 403. Vườn **luôn suy ra từ người gọi** như §12.2; người gọi chưa được gán vườn → 404
  `MemberOrchard.NotFoundForOwner`. Vườn `Inactive` vẫn tìm được.
- `zoneId`, `rowId`, `varietyId` chỉ là **bộ lọc trong vườn của người gọi**: id của vườn khác hoặc không tồn tại không khớp gì (200, danh sách
  rỗng) — không lộ sự tồn tại dữ liệu của vườn khác.

### 15.3 Yêu cầu chức năng (EARS)

- WHEN Chủ vườn tìm đối tượng, THE hệ thống SHALL trả các Zone, Luống, Vị trí và Cây khớp tiêu chí trong vườn của người gọi, nhóm theo loại,
  mỗi kết quả kèm hình học GeoJSON để định vị (Zone → `Polygon`, Luống → `LineString`, Vị trí và Cây → `Point` của vị trí) và mã/tên cấp cha.
- THE hệ thống SHALL khớp từ khoá với **chữ của chính đối tượng**: Zone theo mã/tên, Luống theo mã/tên, Vị trí theo số vị trí (chỉ khi từ khoá
  là số nguyên), Cây theo mã/tên giống; không phân biệt hoa thường; tên **không phân biệt dấu** (kể cả "đ"/"d"); ký tự `%`, `_`, `[` là ký tự
  thường. Lọc, sắp xếp và giới hạn đều trong SQL.
- WHERE một tiêu chí đã cho không áp dụng cho một loại đối tượng, THE hệ thống SHALL trả loại đó rỗng: `rowId` không áp dụng cho Zone;
  `varietyId`, `lifecycleStatuses`, `fruitType` chỉ áp dụng cho Cây; `isEmptyPosition` chỉ áp dụng cho Vị trí; từ khoá không phải số không áp dụng cho Vị trí. Các tiêu chí được kết hợp AND. Vì vậy `isEmptyPosition` cùng variety/fruit/lifecycle không có loại đối tượng chung và trả các nhóm rỗng, không bỏ qua tiêu chí để mở rộng kết quả.
- **Delta thiết kế 2026-11-22, chưa implementation acceptance:** `isEmptyPosition=true` lọc Position không có bất kỳ Plant Active nào; `false` lọc Position có Active; null/bỏ qua không lọc occupancy. Plant Dead/Removed/Ended không chiếm chỗ. `fruitType` khớp `Plant.Variety.FruitType.Code`, trim + ToUpperInvariant, blank thành null, tối đa50ký tự sau trim; quá50 →400 validation `OrchardMap.FruitType.TooLong` (code mới được duyệt thiết kế). Mã không khớp/không tồn tại →200rỗng; không lookup catalog404 cho search. Giữ phạm vi caller, historical lifecycle, SQL filtering/ordering và cap200 mỗi loại.
- **Issue #48 — lọc theo ID, thiết kế duyệt 2026-11-27:** map search nhận thêm `fruitTypeId` (GUID tùy chọn) để lọc cây theo FK của loại, tương tự phạm vi của `fruitType`. Không tìm bằng tên/mã thay cho ID. Không gửi ID thì giữ nguyên kết quả cũ. Nếu gửi cả ID và bộ lọc cũ thì áp dụng AND, không bỏ một điều kiện để mở rộng kết quả. ID hợp lệ về cú pháp nhưng không khớp trả 200 rỗng theo semantics search; giữ phân quyền, ownership, giới hạn và quy tắc riêng từng loại đối tượng.
- THE hệ thống SHALL trả cả cây đã kết thúc (`Dead`/`Removed`/`Ended`) trừ khi `lifecycleStatuses` lọc; cây đã kết thúc định vị tại điểm của vị
  trí cũ (`GBR-36`).
- THE hệ thống SHALL giới hạn mỗi loại 200 kết quả, thứ tự ổn định theo mã (Zone → Luống → số vị trí; cây `Active` trước, rồi ngày trồng mới
  nhất, rồi id); WHERE vượt giới hạn, THE hệ thống SHALL trả đúng giới hạn và ghi loại đó vào `truncatedTypes`.
- WHERE không có kết quả (UC-042 alt "No matching object"), THE hệ thống SHALL trả 200 với các danh sách rỗng (không phải 404).
- WHERE vườn chưa có ranh giới, THE hệ thống SHALL trả 200 với `hasBoundary = false` và danh sách rỗng, không truy vấn.
- WHERE request không có tiêu chí nào (`searchTerm` rỗng sau trim và không có `zoneId`/`rowId`/`varietyId`/`lifecycleStatuses`, `isEmptyPosition` null và `fruitType` rỗng sau chuẩn hóa), THE hệ thống
  SHALL từ chối với 400 `OrchardMap.SearchTerm.Required` (`objectTypes` không tính là tiêu chí; isEmptyPosition=false vẫn là tiêu chí). WHERE `searchTerm` > 100 ký tự → 400
  `Common.SearchTerm.TooLong`. Tại HTTP query binding, giá trị số ngoài định nghĩa enum, tên enum hoặc uuid sai dạng → 400
  `Common.InvalidInputType` (model binding, ADR-016 §4); request bị chặn trước pipeline Application. Khi query được gọi trực tiếp qua
  Application với enum ngoài định nghĩa, validator vẫn trả `OrchardMap.LifecycleStatuses.InvalidValue` / `OrchardMap.ObjectTypes.InvalidValue`.

### 15.4 Hợp đồng API

- `GET /api/orchardmap/search` — operationId `OrchardMap_Search`; tham số query `searchTerm`, `zoneId`, `rowId`, `varietyId`,
  `lifecycleStatuses` (lặp lại; `Active` | `Dead` | `Removed` | `Ended`), `objectTypes` (lặp lại; `Zone` | `Row` | `Position` | `Plant`; bỏ
  trống = cả 4); thành công **200** `MapSearchResultDto` `{ hasBoundary, zones[], rows[], positions[], plants[], truncatedTypes[] }`.
- **Delta approved-design 2026-11-22:** thêm `isEmptyPosition` bool? mặc định null và `fruitType` string? (FruitType.Code,max50). Query arrays lặp key, ví dụ `?objectTypes=Plant&lifecycleStatuses=Active&lifecycleStatuses=Dead&fruitType=DURIAN`; scalar được URL-encode, null bỏ khỏi query. Boolean sai dạng →400 `Common.ValidationFailed` với `Common.InvalidInputType` trong validationErrors; fruit quá50 →400 cùng root với `OrchardMap.FruitType.TooLong`. Không đổi DTO response/owner scope/cap200. Các tên tham số mới chưa có bằng chứng OpenAPI/runtime đã hỗ trợ.
- Mã lỗi: 400 (`Common.ValidationFailed` + `Common.InvalidInputType`; `OrchardMap.SearchTerm.Required`, `Common.SearchTerm.TooLong`,
  `OrchardMap.LifecycleStatuses.InvalidValue`, `OrchardMap.ObjectTypes.InvalidValue`), 401, 403, 404 (`MemberOrchard.NotFoundForOwner`).
  Chi tiết shape trong `API-CHANGELOG.md` (entry 2026-10-31 UC-042).

### 15.5 Thành phần đã thêm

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

### 15.6 Tiêu chí nghiệm thu UC-042 và test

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

**AC bổ sung approved-design ngày2026-11-22, chưa chạy/chưa tick nghiệm thu:**

| # | Tiêu chí delta UC044 | Trạng thái kiểm chứng |
| --- | --- | --- |
| TC-42-11 | isEmptyPosition=true/false là criteria độc lập; chỉ Position, occupancy xét mọi Active; historical terminal không chiếm chỗ; conjunction không áp dụng trả nhóm rỗng; bool sai400; null khônglọc | Not Run; cần test docs/source triển khai riêng |
| TC-42-12 | fruitType theo Code trim/uppercase/blank/max50; unknown200rỗng; chỉPlant, giữ zone/variety/lifecycle intersection; fruit-only không400 no-criteria; query arrays lặpkey, SQL cap/truncated và auth cũ giữ nguyên | Not Run; cần test docs/source triển khai riêng |

### 15.7 Độ lệch so với thiết kế (Report-3, drawio "fixed", Report-5.1 UTC001–UTC023) — đã chốt 2026-10-31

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

### 15.8 Còn mở / việc tiếp theo

- UC-044 (alt4.1 Locate a summary item): thiết kế seam `isEmptyPosition`/`fruitType` đã chốt trong thân §15.3/.4/.6 và §18 ngày2026-11-22. **Đã đóng design dependency, chưa đóng implementation/test/publication dependency**; không nhận search runtime có tham số mới. Zone/Row locate cấu trúc khác filtered Plant locate; totals summary không tính từ map bị truncate.
- UC-043: kết quả Cây chỉ mang `plantId`; chi tiết cây qua `GET /api/plants/{id}` (chưa có). **Đã có ở 1.7.0** (§16).
- Diagram (class + "Sq - Search and Locate Orchard Objects") sẽ cập nhật theo code.

---

## 16. Bổ sung tầng Application/API — UC-043 View Plant Details and History (v1.7.0, 2026-11-02)

> Trạng thái mục này: **ACCEPTED IMPLEMENTATION — Navigator 2026-11-07**, TC-43-01..12 đạt trên merged tree PR20 với develop986e90c theo plan tích hợp, gồm SQL owner/masking/projection/count/bounds/order, role, UC037→detail/history/replacement và các mutation thực đỏ→khôi phục→xanh. Không dùng claims lịch sử ngày2026-11-02 thay bằng chứng. Giữ full detail/history UC043 và quyết định D1 ở §16.8; UC038 chưa sửa/kiểm chứng. Git/CI/merge và publication kiểm riêng; không chứng nhận FE/deployment.

### 16.1 Bối cảnh & lý do bổ sung

- UC-043 (Report-3 mục 1.43, màn hình 5.1.2 "Plant Registration & Plant Details"; sequence diagram "Sq - View Plant Details and History") cho
  Chủ vườn xem thông tin hiện tại của một cây (vị trí, Luống, Zone, giống, ngày trồng, trạng thái vòng đời), lịch sử trạng thái, lịch sử thay
  cây tại vị trí (`GBR-36`, `GBR-38`) và lịch sử chăm sóc/kiểm tra/khắc phục/thu hoạch liên kết từ các module khác (`GBR-13`). Không ghi dữ
  liệu nào.
- Đóng các việc treo: `Location` của UC-040 (§11.9), "inspect a map object" UC-041 hoãn sang đây (§12.7 mục 4), kết quả Cây của UC-042 (§15.8),
  và DTO cây trả `rowVersion` (§10.8).

### 16.2 Actor & quyền

- Chỉ **Chủ vườn (`OrchardOwner`)**; role khác (kể cả `CooperativeRepresentative`) nhận 403.
- Chủ sở hữu kiểm **trong truy vấn**: `Plant → PlantPosition → PlantingRow → Zone → MemberOrchard.OwnerId == currentUser.Id` (`GBR-04`).
  Cây/vị trí của vườn khác, không tồn tại, hoặc người gọi chưa được gán vườn → 404 `Plant.NotFound` / `PlantPosition.NotFound`
  (`.rules/auth.md`). Vườn `Inactive` vẫn xem được.

### 16.3 Yêu cầu chức năng (EARS)

- WHEN Chủ vườn yêu cầu chi tiết một cây của vườn mình, THE hệ thống SHALL trả thông tin hiện tại (vị trí, Luống, Zone kèm toạ độ GeoJSON
  `Point` `[kinh độ, vĩ độ]`, giống, ngày trồng, trạng thái, `isEnded`, ngày/lý do trạng thái, ghi chú, `replacesPlantId`, `rowVersion`), lịch sử
  trạng thái, lịch sử thay cây của vị trí và lịch sử liên kết, trong một phản hồi.
- THE hệ thống SHALL dựng lịch sử trạng thái từ chính bản ghi `Plant`: `Active` tại `PlantingDate`, và trạng thái kết thúc tại
  `StatusEffectiveDate` kèm `StatusReason` nếu cây đã kết thúc; mới nhất trước. Đây là timeline suy dựng từ ngày/trạng thái trên bản ghi, không phải audit trail hoặc khẳng định đã có sự kiện Active→terminal qua API. Với UC037 đăng ký thẳng terminal/historical bằng `CreateHistorical`, vẫn dựng hai mục theo ngày sinh học; cùng ngày thì terminal trước Active. Thời điểm đăng ký/audit `ChangedAt` UTC không thay `PlantingDate` hoặc `StatusEffectiveDate`. Lý do: cây chỉ đổi trạng thái tối đa một lần (Mục 3, State-driven); cây seed/tạo bằng `Plant.Create` không có dòng `ChangeHistory` lúc tạo, nên `ChangeHistory` không làm nguồn được.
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

### 16.4 Hợp đồng API

- `GET /api/plants/{id}` — operationId `Plants_GetById`; thành công **200** `PlantDetailDto` `{ id, rowVersion, location, varietyId,
  varietyCode, varietyName, plantingDate, lifecycleStatus, isEnded, statusEffectiveDate, statusReason, notes, replacesPlantId, statusHistory[],
  positionHistory[], positionHistoryCount, linkedHistory }`; `linkedHistory` = `{ careTasks[], careTaskCount, correctiveTasks[],
  correctiveTaskCount, inspections[], inspectionCount, findings[], findingCount, harvestHistoryAvailable }`.
- `GET /api/plants/positions/{positionId}/history` — operationId `Plants_GetPositionHistory`; thành công **200** `PlantPositionHistoryDto`
  `{ location, plants[], plantCount }`.
- Mã lỗi: 400 (`Common.ValidationFailed` + `Plant.Id.Required` / `Plant.PlantPositionId.Required`), 401, 403, 404 (`Plant.NotFound` /
  `PlantPosition.NotFound`). **Không có mã lỗi mới.** Chi tiết shape trong `API-CHANGELOG.md` (entry 2026-11-02 UC-043).
- `rowVersion` chỉ trả ra; chưa request nào nhận lại (§16.8).

### 16.5 Thành phần đã thêm

| Tầng | Thành phần |
| --- | --- |
| Application | `Features/Plants/`: `IPlantQueries.GetDetailAsync(ownerId, plantId)`, `GetPositionHistoryAsync(ownerId, positionId)`; `PlantStatusHistory.Build`; `GetPlantDetailQuery` + `Validator` + `Handler`, `GetPlantPositionHistoryQuery` + `Validator` + `Handler`; DTO (`PlantDetailDto`, `PlantPositionHistoryDto`, `PlantLocationDto`, `PlantStatusHistoryItemDto`, `PlantPositionHistoryItemDto`, `PlantLinkedHistoryDto`, `PlantTaskHistoryItemDto`, `PlantInspectionHistoryItemDto`, `PlantFindingHistoryItemDto`); dùng lại `GeoJsonPointDto`, `PlantValidationCodes.IdRequired`/`PlantPositionIdRequired` |
| Infrastructure | `PlantRepository`: hai truy vấn trên (lọc chủ sở hữu trong SQL, `Take(50)` + `CountAsync` mỗi danh sách); tách `TasksTargeting` dùng chung điều kiện đích với `OpenTasksTargeting` của UC-039/040 (không đổi hành vi) |
| Api | `PlantsController.GetByIdAsync`, `GetPositionHistoryAsync`; mapping lỗi trong `OpenApiErrorMappingRegistry` |

Không có migration, không cache (ADR-012: lịch sử đổi theo task/finding của module khác), không index mới (index FK `CareTasks.TargetPlantId`,
`CareTaskPlants.PlantId`, `InspectionResults.TargetPlantId`, `Findings.AffectedPlantId` đã có), không sửa code CareTask/Finding/InspectionResult/
HarvestRecord (chỉ đọc bảng). Khi tìm thấy cây thuộc chủ sở hữu, có **12 DB commands tuần tự, đã đo bằng DbCommandInterceptor**: Plant 1 + location 1 + lịch sử vị trí (list + count) 2 + lịch sử liên kết (4 lists + 4 counts) 8. Lịch sử vị trí riêng có 3 commands; search tất cả loại có 4, plant-only có 1. Logs68/89 của plan tích hợp xác nhận counts, owner predicate, explicit projection, scalar COUNT và parameter gắn đúng TOP(50)/TOP(201). Nếu cây không visible thì trả null sau lời gọi đầu tiên. Đây là đính chính số đếm mô tả từ 11 thành 12, không đổi query budget hoặc yêu cầu bỏ query; không cam kết transactional snapshot giữa các reads/counts.

### 16.6 Tiêu chí nghiệm thu UC-043 và test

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

### 16.7 Độ lệch so với thiết kế (Report-3, drawio "fixed", Report-5.1 UTC001–UTC017) — đã chốt 2026-11-02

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
6. **Lịch sử trạng thái** dựng từ bản ghi cây, không từ `ChangeHistory` (§16.3); `ChangeHistory` vẫn là bảng audit, không hiển thị ở UC này.
7. **Bổ sung so với thiết kế:** kiểm chủ sở hữu + 404, danh sách `findings` riêng, giới hạn 50 + tổng, `rowVersion`, toạ độ GeoJSON để định vị
   trên bản đồ, endpoint lịch sử theo vị trí (quyết định người phụ trách 2026-11-02). Diagram sẽ cập nhật theo code.

### 16.8 Còn mở / việc tiếp theo

- **`rowVersion` cho UC-039/040 — ranh giới PR20 và UC038:** PR20 chỉ đọc, giữ request UC039/040 hiện hành trên develop; không claim chúng đã có client-version guard. Khi tích hợp UC038 sửa Active Plant, bắt buộc triển khai đồng bộ version prerequisites đã được Navigator duyệt ở worktree UC038: UC039 required rowVersion SQL8bytes; UC040 required khi currentPlantId nonnull, null/omittedID chỉ chấp nhận null/omittedtoken, ID mismatch ưu tiên trước version mismatch cho request hợp lệ; token task-confirmation độc lập. Không áp dụng đề xuất lịch sử “token tùy chọn, null bỏ qua kiểm”, vì stale client sau commit UC038 vẫn lọt. Full matrix và migration/retention thuộc plan UC038, chưa mở execution qua PR20.
- **Collision GET UC038/043 — D1 Navigator chốt 2026-11-06:** PR20 giữ duy nhất `GET /api/plants/{id}` full PlantDetailDto17 fields và operationId Plants_GetById. UC038 sau này dùng detail làm nguồn đọc/version cho editor (`location.positionId` thay top-level `plantPositionId`), bỏ action GET snapshot trùng; không thêm route hoặc thay response UC043. PUT UC038 được giữ snapshot10 fields/deferred committed rowVersion, không buộc đọc lại toàn bộ detail/history. Đây là quyết định dependency, chưa sửa/kiểm chứng UC038: Navigator phải cập nhật thân SPEC/plan UC038 trước resume, agent PR20 không chạm worktree đó. Không claim backward compatibility hoặc FE sync đã đạt.
- **Tương thích UC037 — D2 Navigator chốt 2026-11-06:** timeline suy dựng theo §16.3 áp dụng cả đăng ký thẳng terminal/historical; không dùng ChangedAt làm effective date hoặc claim audit events thực. Kiểm riêng các trạng thái terminal, ngày khác nhau/cùng ngày và replacement links/order trên merged tree; không giảm test hoặc sửa UC037 để né. Kiểm chứng UC037 liên tính năng đã đạt trong G4 plan tích hợp; detail có 12 DB commands tuần tự thực đo tại §16.5, không bảo đảm transactional snapshot giữa các danh sách/counts.
- **Thu hoạch theo cây:** cần quyết định nghiệp vụ/schema của module thu hoạch (FE-06) — ngoài phạm vi UC-043.
- **Lịch sử đầy đủ có lọc/phân trang** theo cây thuộc các màn hình FE-04/FE-06 của thành viên khác; UC-043 chỉ hiện 50 mục mới nhất + tổng.
- **Phối hợp:** truy vấn đọc trực tiếp bảng `CareTasks`/`CareTaskPlants`/`InspectionResults`/`Findings`; đổi schema/enum ở đó phải chạy lại
  `PlantDetailQueriesIntegrationTests`.
- Diagram (class + "Sq - View Plant Details and History") sẽ cập nhật theo code. Quyền xem của Đại diện HTX vẫn chưa có UC (như §12.8).

---

## 17. UC-038 Update Plant Information và prerequisites giới hạn — v1.8.0

### 17.1 Phê duyệt thiết kế và phạm vi

Navigator phê duyệt thiết kế 2026-11-06 sau đọc nguồn/survey §10–11; snapshot SPEC trướcDuyệt SHA256 `4c6cda8e0e4604634ff61fb85a5e70d5f7e8b4013874914d29194da9013cdb2c`. Người dùng trực tiếp chốt policy persisted audit-IP:30ngày rồi null riêngIP, access hạn chế, backup immutable theo policy riêng được xác minh, restore purge-before-use. Đây là quyết định mới cho DB audit, không sửa ADR011/021 lịch sử hoặc suy retention file log. Issue32 XL/Medium, dependent slices một release: A schema/read/version plumbing; R retention/startup gate; B mutation/guards/tests/publication. Thiết kế được duyệt; HOW/source integration và nonDB gates theo Duyệt continuation plan issue32. Migration generation/SQL/runtime/Git publication chưa mở bởi SPEC. Giới hạn hoãn Plant API §8 không áp dụng phạm vi §17 này; UC043 implementation đã accepted riêng theo §16, không triển khai lại; UC064/feature UC039 mới vẫn ngoài phạm vi.

### 17.2 Read và write contract

- GET `/api/plants/{id:guid}`, operationId `Plants_GetById`, tái dùng duy nhất full `PlantDetailDto` 17 fields của UC043 PR20; không action/query GET snapshot trùng hoặc đổi response UC043. OrchardOwner, missing/foreign404 Plant.NotFound qua ownership projection; owned inactive orchard/terminal Plant đọc read-only. Editor lấy `id`, `varietyId`, `plantingDate`, `notes`, `lifecycleStatus`, `statusEffectiveDate`, `statusReason`, `replacesPlantId`, `rowVersion` base64 SQL8bytes từ detail; vị trí lấy `location.positionId`, không top-level `plantPositionId`. Các histories theo UC043, không IP/audit; không cache/aggregate exposure. D1 Navigator chốt trong PR20 được áp dụng ở thân SPEC này trước resume; đây không phải UC038 compatibility/FE sync đã được kiểm.
- PUT `/api/plants/{id:guid}`, operationId `Plants_UpdateInformation`; full editable set varietyId, plantingDate ISO yyyy-MM-dd, notes, rowVersion. Required value types nullable để validation; thiếu/null/empty variety hoặc date/version sai400 theo catalog. Notes omitted/null/blank=>null, nonblank trim<=500; không omitted-means-preserve. Unknown JSON members giữ behavior hiện hữu, không có quyền sửa identity/lifecycle qua extras, không global JSON changes.
- PUT200 giữ riêng `PlantInformationDto` snapshot10 fields: id, plantPositionId, varietyId, plantingDate, notes, lifecycleStatus, statusEffectiveDate, statusReason, replacesPlantId, rowVersion; rowVersion sau commit thông qua deferred provider/pattern UoW. PUT không reread full detail/history và không buộc GET/PUT cùng response type. GET200 full detail17 theo UC043; auth401/wrong-role403, malformed/wrong-type400 theo MVC hiện hành, unsupported media415. Field errors Plant.Id.Required, Plant.VarietyId.Required, Plant.PlantingDate.Required/InFuture, Plant.Notes.TooLong và Plant.RowVersion.Required/InvalidFormat; tái dùng metadata/constants hiện có, không cùngcode khácHTTP.
- Well-formed write: owner masking trước inactive409 MemberOrchard.OrchardInactive, terminal409 Plant.CannotChangeTerminalPlant, version và catalog. Validation pipeline có thể400 trước handler cho malformed request; không hứa mask validation bằng404. Terminal Dead/Removed/Ended reject kể cả no-op.
- Sau owner/state/version checks, normalized no-op200 version stable, không mutation/history/UPDATE. Stale no-op409 Common.ConcurrencyConflict. Không hứa no-op serialization với writer commit sau thời điểm check.

### 17.3 Correction và chronology (EARS)

- WHEN owned Active Plant được sửa, THE hệ thống SHALL chỉ đổi VarietyId/PlantingDate/Notes và derived StatusEffectiveDate theo quy tắc dưới; không lifecycle/statusReason/position/replacement link, không sửa predecessor hoặc lịch sử cũ.
- WHERE variety không đổi, THE hệ thống SHALL cho giữ giống đã inactive. WHERE đổi variety, THE hệ thống SHALL require existing/active, missing404 Variety.NotFound/inactive409 Variety.Inactive. Correction sang FruitType khác được phép; không cascade task/season/catalog.
- PlantingDate không sau VietnamToday từ TimeProvider. Domain defense400 Plant.PlantingDateInFuture; field validation Plant.PlantingDate.InFuture.
- WHEN Active StatusEffectiveDate bằng PlantingDate cũ, THE hệ thống SHALL đồng bộ effective date bằng ngày trồng mới. WHERE legacy Active hai ngày khác nhau, THE hệ thống SHALL giữ effective date và reject date mới vượt nó bằng400 Plant.StatusEffectiveDateBeforePlantingDate; không normalize legacy/reason.
- WHERE ReplacesPlantId có giá trị, THE hệ thống SHALL kiểm ngày sửa >= predecessor.StatusEffectiveDate bằng một bounded lookup; vi phạm400 Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate. Missing/inconsistent predecessor không được bỏ guard để success; ghi lỗi toàn vẹn theo error handling hiện hành, không lộ dữ liệu. Không hydrate toàn chain hoặc mutate terminal.

### 17.4 Client version prerequisite UC039/040 (BREAKING)

- SQL rowversion từ GET→client→request→repository OriginalValue, không server fresh-read thay token, không tự fetch latest/replay. UC038 compare trước no-op; UC039 sau owner/inactive/terminal trước tasks; UC040 giữ NoPlantToReplace/CurrentPlantChanged precedence trước version khi input hợp lệ. EF chỉ Infrastructure; Plant repository thêm original-version abstraction. UoW save-race409 Common.ConcurrencyConflict, không auto-retry.
- UC039 required rowVersion SQL8bytes; missing/null/blank400 Required, malformed/length400 InvalidFormat. Existing task-confirmation token độc lập; response200 rỗng không đổi.

| UC040 currentPlantId input | rowVersion | Validation và handler |
| --- | --- | --- |
| non-null | omitted/null/blank | 400 Plant.RowVersion.Required |
| non-null | invalid base64/not8bytes | 400 Plant.RowVersion.InvalidFormat |
| non-null | valid8bytes | IDguard trước version; ID lệch409 CurrentPlantChanged, version lệch409 Common.ConcurrencyConflict |
| null/omitted | null/omitted | qua validation; DB Active409 CurrentPlantChanged, terminal path không require token |
| null/omitted | bất kỳ non-null kể cảblank | 400 Plant.RowVersion.NotAllowed |

Required/format cascade tránh duplicate errors. currentPlantId schema required-nullable giữ như publication cũ, runtime omission bind null được mô tả và test. Không JsonRequired/presence tracking mới. UC040 terminal immutable path/201{id}/Location, task/reason/unique conflict hiện hữu giữ nguyên; null-ID terminal không compare originalversion. UC037/map contract không đổi. Body schema descriptions/runtime assertions thể hiện conditional rule, không nâng package generator.

### 17.5 Atomic audit/IP và migration

- Actual UC038 mutation ghi đúng một ChangeHistory Action Update trong cùng UoW; ChangedFields chỉ fields thực đổi, old/new JSON camelCase ISO gồm derived effective date nếu đổi; JWT actor User, UTC TimeProvider, Reason null. Failure/no-op không history; save fail rollback cả Plant/history.
- Nullable ClientIp varchar45 trên ChangeHistory; optional trailing factory argument giữ callers cũ, không retrofit IP toànrepo hoặc claim audit cũ đầy đủ. Legacy rows null, không default/backfill. New UC038 lấy IClientIpProvider qua trusted RemoteIpAddress/forwarded-header pipeline, không body/header tự khai. Audit boundary normalize mappedIPv4 và IPv6 bỏ scope qua address bytes, canonical<=45; null/unknown/unparseable=>unknown, không truncate hoặc fail businesswrite vì IP. Không đổi shared formatter/security log.
- Không public DTO/OpenAPI IP, không old/newJSON nhétIP, không generic log request/entity/notes/IP. Data access/export chỉ authorized security/operations personnel, không mở audit endpoint/UI hoặc grants mới. Xác minh grants/backup thuộc vận hành, chưa claim đã kiểm.
- Migration mới AddColumn nullable + filtered index `(ChangedAt,Id) WHERE ClientIp IS NOT NULL`, không INCLUDE giá trịIP, giữ index/FK/action constraints cũ. Index có căn cứ predicate/order, chưa benchmark; không claim measured SLA. Sinh migration/Designer/model snapshot chỉ sau plan approval qua runner; không sửa committed migrations. Down phải từ chối schema downgrade tường minh, không DROP COLUMN/INDEX; rollback app giữ schema. Không tự apply migration vào DB phục vụFE.

### 17.6 Retention thực thi (policy người dùng chốt)

- Expired khi ChangedAt <= UTC now - 30x24h từ TimeProvider. Xóa thành null **chỉ ClientIp**, giữ actor/timestamp/old/new/reason/rows/Plant rowversion. Mọi ChangeHistory non-null IP trong bảng được áp policy (kể cả restore); không filter Plant/Action. Không audit bản saoIP bịxóa. Unknown cũng được null sau hạn.
- IAuditIpRetentionStore maintenance abstraction Application; Infrastructure/Persistence/Repositories scoped adapter dùng guarded bounded ExecuteUpdate, deterministic order ChangedAt,Id, batch tối đa500. IDs subquery một statement ưu tiên; nếu translator cần bounded select-then-update thì lặp expired/non-null predicate trên UPDATE và kiểm SQL. Không update toàn bảng unbounded/materialize history. Return actual affected; final EXISTS với cutoff mới, không count0/lessthanbatch làm proof drained khi concurrent nodes. Idempotent/multi-instance safe, không distributed lock/package.
- Shared coordinator scoped và worker scope riêng; singleton không capture DbContext. Startup: sau initialiser migration/seed và trước RunAsync, drain batches đến final EXISTS=false; budget2phút, cancellation/SQLfailure/backlog hếtbudget => startupfail, không serve. Linked cancellation deadline truyền xuống SQL, budget còn phụ thuộc cancellation responsiveness; không claim hard process deadline. Không purge trong document generation getdocument theo convention Program/worker, không skip Development/Testing và không production disable toggle.
- Periodic worker: chạy ngay khi host bắt đầu rồi mỗi5phút qua TimeProvider, tối đa20batch hoặc30giây/cycle; nếu final backlog/failure => log safe status và StopApplication (fail-closed node), không fake readiness endpoint. Normal shutdown cancellation không báo thành công hoặcError. Startup catch-up sau restart trướcserve. Không thay authworker.
- Log heartbeat/count/duration/lastsuccess/backlog/cutoff, không IP/IDs/SQLparams/notes. Target vận hành là cleanup vào cycle kế tiếp trong điều kiện healthy, **không hard SLA5phút hoặc physical deletion đúng từng mili-giây sau30ngày**. Downtime/DBunreachable không thể purge: ngừng sử dụng dữ liệu, catch-up trướcresume. Availability phụ thuộc retention là lựa chọn thiết kế đã chốt, không loopretry vô hạn để tiếp tục serve.
- Rollback chỉ retention-capable build; không legacy-only app làm retention biến mất. Không tự thêm independent runner/SQLAgent/sidecar. Không deploy/cấu hình scheduler/killrestart API hiện hữu trong task.
- Restore phải fence **mọi** API/worker/BI/export/direct consumers, restore isolated, purge+final check trước releasefence. Startup gate không chứng minh mọi consumer fenced, không support live online restore dưới nodes đang chạy. Immutable backup không sửa; thời hạn backup xác minh riêng, chưa chốt số ngày; không claim backupxóaIP30ngày. Runbook ghi rõ monitoring/fence/grants/backup evidence UNVERIFIED và điều kiện trước deployment, không coi tài liệu là rehearsalproduction.

### 17.7 Kiểm chứng bắt buộc và nghiệm thu theo phạm vi

Navigator ngày2026-11-07 nhận AC38-01..08 và10 theo source review và execution sandbox trong plan issue32 (R7–R12): Domain525/Application927/Architecture237, fullAPI1015, timer-barrier targeted14; build0warning/error, changed business89.89%line và84.43%branchlowerbound. Runbook tại `docs/audit-ip-retention-runbook.md`; operational grants/monitoring/fence/backup expiry vẫn UNVERIFIED, không production/deploy/FE claim. Navigator đã nhận changelog đính chính và pin sourcecommit `55c79bae2f0516efcca10829c4f1ed3c0c70f338`: schema1056474rawbytes/SHA256`6ef9d8a7e24e9adb453c328857927df9a0ca0ef8f8d47bdd07cbc34b5c62ff3c`,69operations/51paths/159schemas; publicationmetadata cùngfeaturePR và đã thông báo breakingcontract/GETdependency cho NavigatorFE. AC38-09 đạt về contract/sourcepin/publication package; hiệu lực publication chỉ sau merge develop, không chứng nhận FE đã đồng bộ. Acceptance kỹ thuật đủ10AC; task chưa DONE trước merge/localupdate/final evidence. Không thay acceptance PR20/UC043.

- [x] AC38-01 Required/null/wrongtype/notes500-501/trim/VNmidnight/versioninvalid, auth401/403/ownermasking404/inactive/terminal; GET đọcinactive/terminal, không lộIP/audit.
- [x] AC38-02 Date tiến/lùi/derived/legacy/predecessor/sameday/future, inactiveunchanged/newinactive/crossFruitType, identity/lifecycle/history cũ khôngđổi.
- [x] AC38-03 SQL realGETv1→PUTv2→nextupdate roundtrip; no-op versionstable/noUPDATE/noaudit, stale no-op409; versioncompare+OriginalValue và response saucommit.
- [x] AC38-04 UC038×UC038/status/replacement: stale-aftercommit riêng race-at-save, success/loser DBfreshscope và atomic history; independent tasksnapshot không bù Planttoken. Giữ UC040 omitted/nullID/terminal behavior, positive/negative code precedence, cập nhật exact command/testcallers đồngbộ.
- [x] AC38-05 Mutation/IP/history atomic rollback và providerIPv4/IPv6/scoped/mapped/null/invalid/spoofedheader; migration oldrowsnull/newIP45/index/FK/Downrefusal, khôngIP DTO/logs. Không downgrade DBthật.
- [x] AC38-06 Retention exactcutoff/recent1tick/UTC/clockadvance/500bounds/multiplebatches/EXISTS/idempotent/concurrentnodes, onlyIPnull/otherfieldsunchanged/Plantversionstable; SQL generated guarded/bounded query, failure/cancellation/backlog không reported success.
- [x] AC38-07 Production workerloop controlledclock/barriers, startup blocked-before-ready/failure/deadline, periodic failure/backlog StopApplication; documentgeneration noDBI/O, restore simulation gate trướcHTTP. Tests không sleep/retrytolàm xanh; simulation không productionrestoreproof.
- [x] AC38-08 Unit/Domain/Application/Architecture/API assigned suites, source businesslogic>=80%line vàbranch, build0warning0error; no packages/suppression/assertionrelax. Runner tuần tự/freshlogs/SQLslotđộcquyền duyệt riêng, API FE/services/secrets guards còn nguyên.
- [x] AC38-09 Runtime MVCtypedProblemDetails/catalog/OpenAPI/schema descriptions/changelog match, breakingUC039/activeUC040 và GETdependency được báoFE. Sourcecommitthật+schemaSHA256/bytes/immutablepublication trongcùngfeaturePR; noFE/deploy/E2Eclaim.
- [x] AC38-10 Policy/access/export/retention/restore/rollback runbook phảnánh cơ chế testđược và externaloperationalconditions chưaverified; không claim xóabackup30ngày hoặc tạopolicy giả.

### 17.8 Điểm dừng và quyền triển khai

Plan phải nêu exactallowlist/teststrategy/evidence/risks/rollback và estimateXL; Navigator snapshot trước approval HOW. Agent lậpDRAFT rồi dừng, không tựtickAC/DoD/DONE/SPEC/ADR. Migrationgeneration/tests/runtime chỉ được mở theo Duyệtplan riêng; không khởiđộng SQL/Redis/API hoặc đụng FE đang phục vụ. Navigator giữ writer SPEC/decision/runbook, agent chỉ source/test đúngallowlist sauduyệt, dừngREVIEW. Không mởUCkhác sauUC038.

---

## 18. Application/API — UC044 View Orchard Spatial Summary

**APPROVED DESIGN 2026-11-22; chưa implementation/runtime acceptance.** Nguồn: hierarchy/lifecycle trong SPEC này, MemberOrchard.OwnerId, Variety.FruitTypeId→FruitType.Code/Name và UC044 snapshot nghiệp vụ lịch sử tại workspace Navigator. Quyền người dùng ngày2026-11-22 và Duyệt masterplan focused-testing chỉ mở đặc tả/test documentation, không execution. Các quyết định API/bounds mới bên dưới là thiết kế được Navigator chốt, không phải số liệu benchmark hoặc hành vi đã triển khai.

### 18.1 Actor, route, request và lỗi

- THE hệ thống SHALL cung cấp `GET /api/orchards/{orchardId}/spatial-summary`,200 JSON `OrchardSpatialSummaryDto`, chỉ JWT OrchardOwner. Actor lấy từ ICurrentUser; MemberOrchard.OwnerId phải bằng actor. Missing/foreign orchard cùng404 MemberOrchard.NotFound; Inactive vẫn đọc. Không mutation/audit write hoặc cache mới.
- Issue #48 (thiết kế APPROVED): thêm `fruitTypeId` GUID tùy chọn cho spatial summary. Sau kiểm ownership, ID không tồn tại dùng cùng 404 `FruitType.NotFound` của summary; ID tồn tại kết hợp với các filter khác theo AND. Không có cây khớp trả 200 với thống kê lọc bằng 0, không đổi physical occupancy. AC map/summary: so kết quả theo ID với loại tương ứng, thử ID không tồn tại đúng semantics từng endpoint, kết hợp điều kiện không khớp, và hồi quy khi không gửi ID; không thay `fruitType` legacy bằng ID trong cùng tham số.
- Route orchardId Guid. Query zoneId Guid?, varietyId Guid?, fruitType string? và includeRowBreakdown bool mặc địnhfalse. Null query bỏlọc; fruitType là FruitType.Code, trim+ToUpperInvariant, blank→null, max50 sau trim. Variety/FruitType là shared catalog, kể cả inactive đã có lịch sử vẫn có thể lọc; không dùng Name làm identity.
- Precedence: auth401/role403 → HTTPbinding400 → Application field validation400 → orchard ownership404 → Zone.NotFound404 nếu missing/foreign → Variety.NotFound404 nếu id không tồn tại → FruitType.NotFound404 nếu code không tồn tại. Valid catalog nhưng không có cây hoặc variety/fruit không khớp nhau →200 filtered zero, physical khôngđổi. Guid.Empty được coi là id không khớp trong lookup tương ứng, không mở scope.
- Binding UUID/bool sai: root Common.ValidationFailed, validationErrors code Common.InvalidInputType, xảy ra trước MediatR. Fruit>50: cùng root, code mới Orchard.FruitType.TooLong (field fruitType); không lookup unknown trước lỗi độdài. ProblemDetails application/problem+json/errorCode/traceId theo API rule; không tự thêm Auth.Forbidden vào catalog, role403 dùng auth middleware hiện hành. Không error chứa input nhạy cảm.

### 18.2 DTO và oracle

Mọi field dưới đây luôn hiện diện; strings/ids khôngnull trừ nullable filters/locate query. Counts là integer khôngâm, percentages JSONnumber làm tròn2chữ số (midpoint-to-even), arrays khôngnull. Typed locate criteria có zoneId/rowId/varietyId Guid?, fruitType string?, isEmptyPosition bool?, lifecycleStatuses string-enum[] và objectTypes string-enum[] theo §15; chỉ các field áp dụng mới được đưa vào query, null bỏqua.

| Field / typed item | Nội dung và scope |
| --- | --- |
| orchardId Guid, orchardName string, hasBoundary bool, hasSpatialData bool | Orchard đã xác thực; hasSpatialData=true khi boundary có và có ít nhất1Zone trong structural scope |
| filterApplied {zoneId Guid?,varietyId Guid?,fruitType string?} | Các giá trị sau chuẩn hóa |
| physicalMetrics {totalZones,totalPlantingRows,totalTreePositions,physicalOccupiedPositions,physicalEmptyPositions,physicalOccupancyRatePercentage,emptyPositionsLocateCriteria} | Structural scope S=orchard hoặc đúng zoneId; độc lập variety/fruit. totalZones bằng sốZone trong S (lọc1Zone→1); totalRows/positions đếm cấp con. Occupied là DISTINCT Position có bất kỳ Plant Active; empty=positions-occupied; rate=occupied/positions*100, positions0→0. Khôngclamp hoặc che inconsistent data. Empty locate chỉ structural zone+isEmptyPosition=true+objectTypes=Position |
| filteredPlantMetrics {matchingActivePlantsCount,matchingPlantsLifecycleBreakdown} | P=cây gắn vị trí thuộc S, AND varietyId/fruitType nếucó; cả cây historical. matchingActive bằng activeCount trong lifecycle |
| matchingPlantsLifecycleBreakdown {activeCount,deadCount,removedCount,endedCount,totalHistoricalPlantsCount,deadPlantsLocateCriteria,removedPlantsLocateCriteria,endedPlantsLocateCriteria} | Đúng4PlantLifecycleStatus, totalHistorical=sum4. Locate từng trạng thái giữ toàn bộ plant filters và objectTypes=Plant; Active locate dùng cùng quy tắc với lifecycleStatuses=Active |
| varietyBreakdown[] {varietyId,varietyCode,varietyName,fruitTypeCode,fruitTypeName,activePlantCount,percentageOfActivePlants,locateCriteria} | Chỉ nhóm có Active trong P; không trả zero-group catalog. Count Active theo VarietyId; labels từ catalog. Locate giữ zone, variety nhóm, fruitcode và mọi plantfilter đang áp dụng |
| fruitTypeBreakdown[] {fruitTypeCode,fruitTypeName,activePlantCount,percentageOfActivePlants,varietyCount,locateCriteria} | Nhóm Active trong P theo FruitTypeId/code; varietyCount=distinct VarietyId có Active trong nhóm P. Locate giữ **varietyId đang lọc** nếucó, zone, fruitcode nhóm và lifecycle Active |
| zoneBreakdown[] {zoneId,zoneCode,zoneName,rowCount,totalPositions,occupiedPositions,emptyPositions,activePlantCount,locateCriteria} | MọiZone thuộc S kể cả khôngRow/cây; rowCount/positions/occupied/empty là physical củaZone, activePlantCount là Active trong P thuộcZone. Locate chỉzoneId+objectTypes=Zone, highlight geometry không phải filteredplants |
| rowBreakdown[] {rowId,zoneId,zoneCode,rowCode,rowName,totalPositions,occupiedPositions,emptyPositions,activePlantCount,locateCriteria} | MọiRow thuộcS kể cả khôngPosition/cây; physical và filtered count nhưZone. Locate chỉzoneId+rowId+objectTypes=Row |
| totalZonesInScope,totalRowsInScope,totalVarietiesInScope,totalFruitTypesInScope | Counts độc lập của tập item đầyđủ trước cap. Zone/Row physical, Variety/Fruit theo Active trongP; không count sharedcatalog ngoàiP |
| isZoneBreakdownTruncated,isRowBreakdownTruncated,isVarietyBreakdownTruncated,isFruitTypeBreakdownTruncated bool | Metadata cap theo §18.3 |

THE hệ thống SHALL tính percentageOfActivePlants của cả variety/fruit trên **physicalOccupiedPositions trong S**, không trên filtered count; denominator0→0. Với10positionsđầy,4A+6B, lọcA: physical occupied10/empty0, matchingActive4, chỉA trong varietybreakdown với40%; fruit củaA active4/40%, varietyCount1. Tổng percentages saulọc/cap khôngnhấtthiết100. Plant Dead/Removed/Ended khôngchiếm vịtrí, nhưng có trong historical counts kể cả có Active thaythế cùngposition. Không healthstatus/KPIarea/center/findings trong contract này.

### 18.3 Hierarchy, bounds, consistency và locate

- Boundary absent:200 hasBoundary=false/hasSpatialData=false, tấtcảcount/percentage/totalmetadata0, arrays[], truncatedflagsfalse; locate criteria không làm phát sinh dữ liệu, search cùngcaller cũng rỗng theo §15. Boundary có nhưng khôngZone trongS: hasBoundary=true/hasSpatialData=false, các cấp rỗngzero. Có2Zone chưaRow: totalZones=2, zoneBreakdown có2item physicalzero; hasSpatialData=true. CóRow chưaPosition: giữZone/Row, chỉpositions/câyzero. CóPosition chưaActive: empty=positions; không xoá lịch sử terminal nếu vẫn có. Rules này áp dụng sau auth/validation/lookups; không bỏ qua foreignzone check vì boundarymissing.
- Bounded breakdown: Zone cap50 orderZoneCode,Id ASC; Variety cap50 orderactivePlantCount DESC,VarietyName ASC,VarietyId ASC; Fruit cap20 orderactivePlantCount DESC,FruitTypeName ASC,FruitTypeCode ASC; Row cap200 orderZoneCode,RowCode,Id ASC. SQL filter/group/order/cap; tổng tính từ fullscope không từ map hoặc array bịcap. Không lấy all rồi cắt memory. Bounds là guard thiết kế, chưa performance evidence.
- Cácflags bằng total vượtcap; riêng includeRowBreakdown=false trảrowBreakdown[], totalRowsInScope vẫnđúng, isRowBreakdownTruncated=false. true trảtốiđa200/flag theo total>200. Không silentlytruncate thiếumetadata.
- THE hệ thống SHALL tạo toànresponse (ownership/scope/catalog/counts/breakdowns) từ **một point-in-time read snapshot nhấtquán**. Triển khai phải chứngminh transaction SNAPSHOT hoặc cơchế thực sự tươngđương; AsNoTracking/single roundtrip/multipleSELECT READ COMMITTED khôngđủ. SQL snapshot options hiện tại UNVERIFIED; cấuhình DB/permission/deployment là dependency implementation phải duyệt riêng, không tự bật hoặc fallback dữliệu mâu thuẫn. Không nhận READ_COMMITTED_SNAPSHOT per-statement là snapshot chung cho nhiềuSELECT.
- Locate dùng duy nhất `/api/orchardmap/search`, vườn từcaller; structural Zone/Row chỉgeometry, physicalempty khôngplantfilters; filteredPlant locates giữ ANDzone/variety/fruit/lifecycle. FE encode scalars/arrays theo §15.4; mapcap200/truncatedTypes không giới hạn tổng summary. Summary không claim cùng snapshot với request search xảyra sau: dữliệu có thể đổi giữa2request. Plantlocate fruitgroup đanglọcvariety phải giữvarietyId, không literalnull như vídụ proposal cũ.

### 18.4 Acceptance criteria — contract, chưa runtime nghiệm thu

| ID | Oracle / phạm vi kiểm thử phải thiết kế | Trạng thái |
| --- | --- | --- |
| AC44-01 | JWT401/role403, missing/foreign masked404, actor OwnerId, Inactive read; khôngmutation/crossowner leak | Not Run |
| AC44-02 | Boundary/noZone/Zone-noRow/Row-noPosition/positions-noActive; giữ cấpcha/totals/historical, zonefilter đúngscope | Not Run |
| AC44-03 | 10positions4A6B oracle; physical độc lập filters, filtered AND/zero, occupancy DISTINCT Active và khôngclamp | Not Run |
| AC44-04 | Lifecycle4state/historysum, replacement cùngposition; fruitCode canonical, labels, distinctvariety và physical percentages/zero | Not Run |
| AC44-05 | Locate hierarchy khác filteredset; fruit giữvariety/zone; lifecycle và emptycriteria; UC042 delta TC42-11/12, không tổngtừmaptruncated | Not Run |
| AC44-06 | Zone51/Variety51/Fruit21/Row201 cap/total/flags/orderties; includeRowBreakdown=false vẫntotal,flagfalse | Not Run |
| AC44-07 | Binding/malformed/bool, fruitblank/case/max50/51; validation trướclookup; missingcatalog404 summary khác unknownfruit200 search; ProblemDetails theo rule | Not Run |
| AC44-08 | Concurrent mutation không tạo aggregate mâu thuẫn trongresponse; fullscope SQL projection/bounds; snapshot prerequisite chưaverified không được claim runtime đạt | Not Run |

Author test documents theo Report5.0–5.5 và dedup baseline đã nhận; Pending/Not Run/Not Executed, không suitePASS→casePASS. NUnit/source/runtime, DB options, OpenAPI/API-CHANGELOG publication và các gate performance/security cần plan/quyền riêng; không dùng bảng AC này để tự tickDONE. Chưa claim FE đãsinhclient hoặc endpoint live.

---

## Trước khi chuyển sang APPROVED

- [x] Đã chạy AI review: Đã review qua các đợt W1–W4, P1–P4, quyết định Q1–Q4 và F1 bởi Navigator (2026-10-22).
- [x] Mọi issue AI tìm ra đã được xử lý hoặc ghi vào Out of Scope (xử lý W1–W4, P1–P4, F1 và chuyển nghĩa vụ deferred vào Mục 8).
- [x] Không còn từ mơ hồ: "nhanh", "hợp lý", "thân thiện", "phù hợp"
- [x] Không còn Câu hỏi chưa giải quyết (Q1–Q4 đã đóng cho phạm vi Batch 2 per Duyệt Navigator 2026-10-22).
- [x] Có người review ngoài tác giả (Navigator review độc lập: `BE-domain-batch2-topology-acceptance-2026-10-22.md`).
- [x] Đổi Status → APPROVED, tăng version lên 1.0.0 (chưa commit do chính sách cấm Git trong phiên).
