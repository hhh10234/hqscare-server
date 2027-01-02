# AMENDMENT v0.14 — FE-02: ước tính sản lượng và năng lực cung ứng

> Version: 0.14 | Ngày: 2027-01-01
> Status: **APPROVED (duyệt tạm).** Người dùng duyệt hướng làm ngày 31/12/2026 sau khi rà soát trên bản demo (góp ý RS-08). Mức chênh 25% còn có thể chỉnh. Không phải nghiệm thu, không cho phép push/PR/merge.
> Nền: SPEC v0.2 → [AMENDMENT-v0.13](AMENDMENT-v0.13.md). Thuộc **BF-02**. Thay mục 6 của [AMENDMENT-v0.9](AMENDMENT-v0.9.md).

## Vì sao
Trang cũ cộng con số chủ vườn tự gõ rồi trừ cam kết của vườn. Nó không trừ phần HTX đã hứa với người mua, không trừ phần đã hái, tính cả ngày đã qua, và hiện số lẻ tới hai chữ số thập phân. HTX dễ ký quá khả năng.

## GBR-153 (sửa): ước theo mùa trước, hiện theo khoảng
1. Hệ thống lấy sản lượng đã hái, trừ phần loại bỏ, của các mùa đã đóng **cùng khu và cùng giống**; có nhiều mùa thì lấy trung bình tối đa **ba mùa gần nhất**. Chưa có mùa nào thì chủ vườn nhập con số nhớ được.
2. Chủ vườn chọn năm nay **ít hơn**, **như mùa trước** hay **nhiều hơn**: mức giữa là 75%, 100% hoặc 125% của mùa trước.
3. Khoảng ước là mức giữa trừ và cộng 25%, làm tròn đến 100 kg từ 1 tấn trở lên, 10 kg từ 100 kg, 1 kg với số nhỏ hơn.
4. Thời gian hái gợi ý theo mùa trước, dời nguyên năm. Chủ vườn sửa được trong mùa.
5. HTX chỉ thấy khoảng, không thấy sản lượng mùa trước hay lựa chọn của vườn (GBR-116).
6. Vườn chưa ước thì hiện "Chưa ước tính", không coi là 0.

Hằng số 25% nằm ở `YieldEstimate.Margin`; web nhận giá trị này từ API.

## GBR-164 (mới): lượng còn nhận thêm được
- **Nguồn** = khoảng ước của từng mùa đang mở trừ phần đã hái, chia đều cho những ngày hái còn lại. Ngày đã qua không còn nguồn.
- **Đã hứa** = số lượng của hợp đồng đang mở, trừ hàng đã giao người mua và hàng HTX đang giữ, tính theo hạn từng đợt. Hợp đồng quá hạn tính là nợ hôm nay. Mặt hàng ghi "giống bất kỳ" vẫn tính khi lọc theo một giống.
- **Còn nhận thêm được đến một ngày** = mức nhỏ nhất của (nguồn cộng dồn − đã hứa cộng dồn) tính từ ngày đó trở đi, để không lấy mất phần của hợp đồng đến hạn sau.
- Với một đơn mới: không vượt mức thấp là **Nhận được**; giữa hai mức là **Cân nhắc**; vượt mức cao là **Không nên nhận**. Đây là gợi ý, không chặn việc tạo hợp đồng.

## MSG-132
Giữ nguyên: vườn cam kết vượt phần còn lại thì hỏi lại một lần. Phần còn lại so với **mức giữa**.

## API
| API | Thay đổi |
|---|---|
| `GET /api/crop-seasons/{id}/yield-history` | Mới, chỉ chủ vườn: các mùa trước, trung bình, thời gian hái gợi ý, `marginPercent` |
| `PUT /api/crop-seasons/{id}/expected-yield` | Nhận `outlook`, `previousYieldKg`, `harvestFrom`, `harvestTo`, `rowVersion`. Có mùa trước trong hệ thống thì bỏ qua `previousYieldKg` |
| `GET /api/crop-seasons/{id}` | Bỏ `expectedYieldKg`; thêm `yieldOutlook`, `previousYieldKg`, `expectedYieldLowKg`, `expectedYieldHighKg` |
| `GET /api/supply-capacity?fruitTypeId=&varietyId=&deliverBy=` | Bỏ `from`, `to`. Trả `months` cộng dồn, `byDeadline`, `orchards`, `orchardsWithoutEstimate`, `overdueKg` |

## Cơ sở dữ liệu
Migration `AddYieldOutlookToCropSeasons`: hai cột `PreviousYieldKg`, `YieldOutlook` ở `CropSeasons`, cho phép trống. Ước tính đã nhập trước đây giữ nguyên làm mức giữa.
