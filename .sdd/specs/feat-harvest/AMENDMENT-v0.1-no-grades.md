# AMENDMENT v0.1 — Bỏ hạng thu hoạch

> Ngày: 2026-12-31 | Status: **APPROVED.** Người dùng chọn bỏ hạng quả, không đặt làm tiêu chí đánh giá sản lượng trên hệ thống.
> Không phải nghiệm thu, không cho phép push/PR/merge.
> Thay mọi chỗ nói về `HarvestGrade`, `HarvestGradeQuantity`, `SeasonProductionSummaryGrades` trong [SPEC.md](SPEC.md). Nguồn: Report 3 v1.2 (bỏ UC-078, GBR-107; sửa UC-079, 080, 082, 085, 087, GBR-114).
> Đi cùng [bỏ hạng trong hợp đồng và lô giao](../feat-contract-fulfillment-api/AMENDMENT-v0.11.md).

## Vì sao bỏ
Sản lượng của mùa vụ là tổng số cân được và phần bỏ đi. Mỗi vườn đặt hạng một kiểu nên số theo hạng không so sánh được giữa các vườn, và không bước nào dùng nó để tính tiền hay quyết định.

## Luật
- Phiếu hái chỉ có ngày, đơn vị, tổng sản lượng, phần bỏ đi ước tính (không bắt buộc) và lý do khi sửa. Phần bỏ đi không được lớn hơn tổng, so bằng kg → 400 `HarvestRecord.ExceedsTotalHarvested`.
- Doanh thu không còn hạng. Kết quả mùa vụ, so sánh mùa và báo cáo công bố chỉ có tổng sản lượng, số lần hái, phần bỏ đi.

## API
- Bỏ sáu thao tác `/api/orchards/{orchardId}/varieties/{varietyId}/harvest-grades`.
- Bỏ `gradeQuantities`, `gradedQuantityKg`, `ungradedQuantityKg`, `grades`, `summaryGrades`, `gradeDistributions` trong phiếu hái, kết quả mùa vụ, so sánh mùa, báo cáo công bố và chi tiết trên dashboard. Web bản cũ còn gửi `gradeQuantities` thì trường này bị bỏ qua.
- Bỏ các mã lỗi `HarvestGrade.*`, `HarvestGradeQuantity.*`, `SeasonProductionSummaryGrades.*`, và các mã về hạng của `HarvestRecord.*`, `RevenueTransaction.*`.

## Dữ liệu cũ
Migration `RemoveHarvestGrades` bỏ ba bảng `HarvestGrades`, `HarvestGradeQuantities`, `SeasonProductionSummaryGrades` và cột `RevenueTransactions.HarvestGradeId`.
Tổng sản lượng, phần bỏ đi và doanh thu giữ nguyên. **Số kg theo hạng bị xóa hẳn và không phục hồi được bằng cách hạ migration**, nên phải sao lưu DB trước khi phát hành.
