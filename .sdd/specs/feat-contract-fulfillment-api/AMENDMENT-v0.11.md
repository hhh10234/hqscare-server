# AMENDMENT v0.11 — FE-02: bỏ hạng quả trong hợp đồng và lô giao

> Version: 0.11 | Ngày: 2026-12-31
> Status: **APPROVED.** Người dùng chọn bỏ hạng quả, không dùng làm tiêu chí đánh giá sản lượng. Không phải nghiệm thu, không cho phép push/PR/merge.
> Nền: SPEC v0.2 → [AMENDMENT-v0.10](AMENDMENT-v0.10.md). Bỏ phần F1 (a) của [AMENDMENT-v0.7](AMENDMENT-v0.7.md) và mọi chỗ nói về `grade` trong SPEC. Thuộc **BF-02**.

## Vì sao bỏ
Hạng chỉ là chữ kèm theo, không quyết định bước nào: chất lượng đã nằm ở "Yêu cầu chất lượng" của mặt hàng, tiền tính theo số đạt và số mua dưới chuẩn.

## Luật (UC-023, 029, 088, 098; bỏ GBR-138)
- Mặt hàng hợp đồng không còn hạng. Người mua trả giá khác nhau theo chất lượng thì tách thành các mặt hàng có yêu cầu chất lượng và đơn giá riêng (GBR-25).
- Kiểm định chỉ ghi kết quả chất lượng, số đạt, số loại và cách xử lý phần loại (GBR-126, 139). Bảng kê ghi tên loại quả và giống.

## API
- Bỏ trường `grade` ở hợp đồng, thông báo nhu cầu, chỉ tiêu, lô giao, chuyến giao người mua, bảng kê. Bỏ `GET /api/grade-suggestions`.
- Web bản cũ còn gửi `grade` thì trường này bị bỏ qua, không báo lỗi.

## Dữ liệu cũ
Migration `RemoveGradeFromContracts` chép hạng đã thỏa thuận vào cuối yêu cầu chất lượng của mặt hàng và của thông báo nhu cầu, dạng `(Hạng: Loại 1)`, rồi mới bỏ hai cột.
Yêu cầu chất lượng đã có tên hạng, hoặc không còn đủ 1.000 ký tự, thì giữ nguyên; lịch sử thay đổi vẫn còn hạng.
