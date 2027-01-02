# AMENDMENT v0.13 — FE-02: số thập phân của số lượng

> Version: 0.13 | Ngày: 2027-01-01
> Status: **APPROVED.** Người dùng yêu cầu sau khi rà soát trên bản demo (góp ý RS-05). Không phải nghiệm thu, không cho phép push/PR/merge.
> Nền: SPEC v0.2 → [AMENDMENT-v0.12](AMENDMENT-v0.12.md). Thuộc **BF-02**.

## Vì sao
Mọi ô số lượng nhận tới bốn số thập phân. Cân ở vườn và ở HTX không đọc được tới mức đó, nên số lẻ chỉ làm tổng các đợt hoặc đạt cộng loại khó khớp.

## GBR-163: số lượng theo đơn vị
| Đơn vị | Số thập phân tối đa | Chính xác tới |
|---|---|---|
| kg | 2 | 10 g |
| Tạ | 2 | 1 kg |
| Tấn | 3 | 1 kg |

- Áp dụng cho số lượng của mặt hàng hợp đồng, lịch giao, thông báo nhu cầu, cam kết, phân bổ, yêu cầu bổ sung, lô giao, cân, kiểm định, chuyến giao và hàng người mua trả.
- Mặt hàng hợp đồng, thông báo nhu cầu và lô giao được kiểm tra đúng theo đơn vị. Các yêu cầu còn lại không mang đơn vị nên server chặn từ số thập phân thứ tư; màn hình chặn theo đơn vị.
- Cột trong cơ sở dữ liệu giữ `decimal(18,4)`, không có migration. Số đã ghi trước đây giữ nguyên; quy tắc chỉ kiểm tra số được nhập mới hoặc sửa.
- Phiếu hái và vật tư không đổi, vì thuộc phần khác.

## API
Không thêm mã lỗi. Vượt số thập phân trả các mã đang có: `OutputContract.Items.InvalidValue`, `OutputContract.DeliverySchedule.InvalidValue`, `OrchardSupplyRequest.Items.InvalidValue`, `DeliveryLot.Field.InvalidValue`, `OutputCommitment.QuantityPrecisionInvalid`…
