# AMENDMENT v0.4 — FE-02: DTO mặt hàng thông báo nhu cầu, tệp đính kèm, response hoàn tất UC-031

> Version: 0.4 | Ngày: 2026-11-25
> Status: **APPROVED — thiết kế.** Người dùng trả lời "Duyệt đề xuất" ngày 2026-11-25 cho
> `.sdd/reports/2026-11-25-fe02-spec-amendment-proposal.md` (repo HQSCare, chấp nhận F1–F7 và mục 4; mục 5 chỉ ghi nhận),
> rồi chọn "Cho phép ghi SPEC" cùng ngày. Không phải nghiệm thu implementation, không cho phép commit/push/PR.
> Nền: SPEC v0.2 + [AMENDMENT-v0.3](AMENDMENT-v0.3.md). Amendment này chỉ **bổ sung** chỗ SPEC chưa định nghĩa; không thay quyết định D01–D13.

## 1. Mặt hàng trong thông báo nhu cầu (UC-024/025, additive)

- `SupplyRequestItemDto` (detail và list của `GET /api/supply-requests`, cả HTX và chủ vườn) SHALL có thêm:
  `fruitTypeId` (uuid), `fruitTypeName` (string), `varietyId` (uuid?), `varietyName` (string?), `unitId` (uuid), `unitName` (string),
  `unitCode` (string), `grade` (string?) lấy từ ContractItem và **tên danh mục hiện tại** (không snapshot).
- Projection tại SQL; SHALL NOT trả buyer, đơn giá, `requiredQuantity` của mặt hàng hợp đồng hay tổng giá trị (giữ Safe DTO SPEC §3, A40).
- Thay đổi additive: response cũ giữ nguyên các trường hiện có; OpenAPI + changelog ADDED.

## 2. Tệp đính kèm hợp đồng (UC-023/031)

- `AttachmentMetadataDto` của `GET /api/output-contracts/{id}/attachments` SHALL gồm đúng:
  `id` (uuid), `documentKind` (`Commercial` | `FinalDeliveryReceipt`), `fileName` (đã sanitize, ≤255), `contentType`, `fileSize` (int64 byte),
  `uploadedAt` (UTC), `isPrimary` (bool — chứng từ bàn giao chính).
  SHALL NOT trả người upload, blob key, URL, ETag, SAS, IP.
- Phân trang `pageNumber`/`pageSize` mặc định 1/20, tối đa 100; sắp xếp ổn định `uploadedAt`, rồi `id`.
- List và `GET /api/output-contracts/{id}/attachments/{attachmentId}/content` SHALL chỉ cho `CooperativeRepresentative`;
  chủ vườn và anonymous bị từ chối (403/401) cho cả hai loại tài liệu. Hành vi download giữ AMENDMENT-v0.3 §5 (attachment disposition, nosniff, no-store,
  404 `Attachment.NotFound` / `Attachment.ContentNotFound`, không stream rỗng/redirect public). Giới hạn kích thước theo upload hiện có (10 MB/tệp).

## 3. Response hoàn tất UC-031

- `POST /api/output-contracts/{id}/complete` (request giữ AMENDMENT-v0.3 dòng 74–79) SHALL trả 200 với `OutputContractDetailDto` đã mở rộng:
  `completedAt` (date-time?), `handoverDate` (date?), `finalHandoverDocumentRef` (string?), `primaryAttachmentId` (uuid?),
  `finalAttachmentIds` (uuid[]), `rowVersion` mới; `items[].quantityDeliveredToBuyer` giữ nguyên. Khi hợp đồng Open các trường hoàn tất là null/rỗng.
- `GET /api/output-contracts/{id}` dùng cùng shape. Bảng lỗi giữ nguyên SPEC/AMENDMENT-v0.3.
- FE SHALL có màn hoàn tất hợp đồng cho HTX (upload biên bản cuối, nhập lượng giao người mua từng mặt hàng, ngày bàn giao, chọn chứng từ chính).

## 4. Kiểm thử Azure thật

- Trước nghiệm thu SHALL có một lượt Live Azure riêng (opt-in QA hiện có, chỉ container `hqscare-qa-staging`/`hqscare-qa-attachments`, đăng nhập Azure CLI,
  không account key/secret): upload HTTP, claim khi tạo và hoàn tất, **download đúng từng byte**, object thiếu → 404 `Attachment.ContentNotFound`,
  cleanup chỉ trong prefix QA. Suite thường không chạy Live Azure.

## 5. Tiêu chí kiểm chứng (chưa nghiệm thu)

- [ ] DTO mặt hàng có đủ trường mới cho HTX và chủ vườn, không có trường thương mại; FE hiển thị tên loại quả/giống/đơn vị.
- [ ] List tệp đúng DTO/phân trang/sắp xếp; download đúng header và byte; chủ vườn/anonymous bị từ chối; object thiếu 404.
- [ ] Complete trả detail mở rộng; lỗi theo bảng; FE màn hoàn tất.
- [ ] Lượt Live Azure đạt và có evidence riêng; OpenAPI + `API-CHANGELOG.md`; FE sync; workbook report cập nhật.
