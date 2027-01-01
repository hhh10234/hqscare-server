# AMENDMENT v0.12 — FE-02: tìm và lọc danh sách hợp đồng

> Version: 0.12 | Ngày: 2027-01-01
> Status: **APPROVED.** Người dùng yêu cầu sau khi rà soát trên bản demo (góp ý RS-02). Không phải nghiệm thu, không cho phép push/PR/merge.
> Nền: SPEC v0.2 → [AMENDMENT-v0.11](AMENDMENT-v0.11.md). Thuộc **BF-02**.

## Vì sao
Danh sách hợp đồng mượn API số liệu của trang tổng quan nên chỉ phân trang được. HTX phải dò từng trang; hợp đồng ký cùng ngày xếp theo mã nội bộ nên hợp đồng vừa tạo nằm ở chỗ bất kỳ.

## API
`GET /api/output-contracts` (Đại diện HTX):

| Tham số | Ý nghĩa |
|---|---|
| `searchTerm` | Một phần mã hợp đồng hoặc tên người mua, tối đa 200 ký tự, bỏ khoảng trắng hai đầu |
| `status` | Một trạng thái hợp đồng |
| `signedFrom`, `signedTo` | Khoảng ngày ký, tính cả hai đầu; bỏ trống một đầu được |
| `pageNumber`, `pageSize` | Như các danh sách khác |

- Trả mã, người mua, trạng thái, ngày ký, ngày hết hạn. Giá và mặt hàng chỉ có ở chi tiết.
- Xếp ngày ký mới nhất trước; cùng ngày thì hợp đồng ghi sau đứng trước.
- `GET /api/dashboards/cooperative-coordination/indicators/…` giữ nguyên cho trang tổng quan.

## Màn hình (UC-023, 032)
- Trên danh sách có ô tìm kiếm, trạng thái và khoảng ngày ký; bộ lọc nằm trên địa chỉ trang nên quay lại không mất.
- Tạo hợp đồng xong thì báo thành công (MSG-11) và mở luôn hợp đồng đó, vì bước tiếp theo là lập thông báo nhu cầu.
