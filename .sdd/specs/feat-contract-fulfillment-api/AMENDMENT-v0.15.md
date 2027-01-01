# AMENDMENT v0.15 — FE-02: đổi hạn giao sau khi phát hành

> Version: 0.15 | Ngày: 2027-01-02
> Status: **APPROVED.** Người dùng yêu cầu sau khi chốt góp ý RS-09. Không phải nghiệm thu, không cho phép push/PR/merge.
> Nền: SPEC v0.2 → [AMENDMENT-v0.14](AMENDMENT-v0.14.md). Thuộc **BF-02**.

## Vì sao
HTX và các vườn hẹn ngày giao với nhau bên ngoài hệ thống và có thể hẹn lại. Trước đây, thông báo nhu cầu đã phát hành thì không sửa được hạn giao, nên hệ thống vẫn nhắc theo ngày cũ.

## GBR-123 (sửa)
- Hạn giao của mặt hàng trong thông báo **đang phát hành** đổi được, sớm hơn hoặc muộn hơn.
- Hạn mới không trước hôm nay, không trước hạn phản hồi của mặt hàng và không sau hạn giao của mặt hàng đó trong hợp đồng (GBR-122). Cần muộn hơn nữa thì sửa hạn trong hợp đồng trước.
- Hạn phản hồi vẫn chỉ được gia hạn như cũ. Hạn phản hồi đã qua không cản việc đổi hạn giao.
- Bắt buộc ghi lý do; lưu lịch sử hạn cũ và hạn mới. Lý do không gửi cho vườn (GBR-135).

## GBR-131 (làm rõ)
Đổi hạn giao **không** yêu cầu vườn xác nhận lại cam kết: hai bên đã thỏa thuận bên ngoài và hệ thống không chặn lô giao trễ. Vườn nhận thông báo MSG-81 ghi hạn cũ và hạn mới.

## GBR-144 (sửa)
Lời nhắc trước hạn giao 2 ngày tính theo từng hạn. Hạn đổi thì vườn được nhắc lại theo hạn mới, kể cả khi đã được nhắc theo hạn cũ.

## Không đổi
- Thông báo đã đóng hoặc hợp đồng đã kết thúc thì không điều chỉnh được.
- Yêu cầu bổ sung có hạn giao riêng, không đổi theo.

## API
`POST /api/supply-requests/{id}/changes`: thêm `deliveryDeadline` (tùy chọn) ở từng mặt hàng. Mã lỗi mới `SupplyRequestItem.DeliveryDeadlineInPast` (400). Không có migration.
