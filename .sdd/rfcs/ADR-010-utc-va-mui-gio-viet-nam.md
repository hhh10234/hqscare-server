# ADR-010: Lưu UTC, hiển thị UTC+7 — biên "ngày" tính theo giờ Việt Nam

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt |
| Ngày | [DATE] |
| Liên quan | `.rules/datetime.md` · `.rules/sqlserver.md` |
| Cơ chế kiểm tra dự kiến | Không gọi `DateTime.Now/UtcNow/Today`, `DateTimeOffset.Now/UtcNow` trong `src/`: `[Đã chạy đạt]` BannedApiAnalyzers `RS0030` theo `BannedSymbols.txt` (người duyệt chạy lại 2026-09-30: chèn một lệnh gọi bị cấm vào mỗi project src → cả 4 build đỏ RS0030) · biên "ngày" theo giờ VN: `[Quy tắc tài liệu]` PR checklist · `FakeTimeProvider` trong test khi scaffold |

## Bối cảnh

Người dùng ở Việt Nam (UTC+7), máy chủ và container chạy UTC. Có ba lựa chọn lưu trữ:
`DateTime` (không mang offset), `DateTimeOffset`, hoặc Unix timestamp dạng `bigint`.

Unix timestamp từng được cân nhắc vì tránh được mơ hồ múi giờ, nhưng bị loại: mất toàn bộ
hàm ngày tháng của SQL Server, và index trên cột đó **không dùng được** vì mọi query
phải tính toán mới so sánh được. Đồ án có màn hình báo cáo theo ngày/tháng nên đây là
chi phí lớn.

## Quyết định

| Khái niệm | Kiểu C# | Cột SQL Server |
| --- | --- | --- |
| Mốc thời gian | `DateTimeOffset` | `datetimeoffset` |
| Ngày thuần (ngày sinh, hạn nộp) | `DateOnly` | `date` |
| Giờ thuần | `TimeOnly` | `time` |

- Luôn lưu UTC. Lấy giờ hiện tại qua `TimeProvider` inject, không `DateTime.Now`/`UtcNow`
- Backend **không** đổi sang giờ VN khi trả API — để frontend hiển thị theo múi giờ
  trình duyệt. Ngoại lệ: file Excel/PDF xuất ra thì đổi ngay tại chỗ sinh file

## Hệ quả

- **Điểm dễ sai nhất:** "hôm nay" với người dùng VN là 00:00–23:59 UTC+7,
  tức **17:00 hôm trước đến 16:59 hôm nay** theo UTC. Query lọc/nhóm theo ngày phải tính
  biên theo giờ VN rồi đổi sang UTC
- Lọc sai chỉ lệch vài bản ghi ở rìa ngày nên **rất lâu mới bị phát hiện** — thường là
  khi kế toán đối chiếu số liệu
- Không được gọi hàm trên cột thời gian trong `WHERE` (`o.CreatedAt.Date == ...`) —
  vô hiệu hoá index, SQL Server quét toàn bảng
- Chuỗi múi giờ khai báo ở một hằng số dùng chung: Windows dùng `SE Asia Standard Time`,
  Linux dùng `Asia/Ho_Chi_Minh`. Hardcode tên Windows rồi deploy Linux là lỗi lúc chạy
- Test phải dùng `FakeTimeProvider`, không phụ thuộc giờ thật của máy chạy test
