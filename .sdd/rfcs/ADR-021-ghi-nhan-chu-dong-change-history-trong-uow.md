# ADR-021: Ghi nhận chủ động Lịch sử Biến động Dữ liệu Nghiệp vụ (ChangeHistory) trong cùng Transaction của Unit of Work

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt (Người dùng duyệt 2026-10-20) |
| Ngày | 2026-10-20 |
| Liên quan | [ADR-009](ADR-009-unit-of-work-behaviour.md) · [ADR-014](ADR-014-lam-ro-ranh-gioi-result-dinh-danh-va-luu-du-lieu.md) · `.rules/sqlserver.md` |
| Cơ chế kiểm tra dự kiến | [Quy tắc tài liệu] Unit test nghiệp vụ ghi nhận ChangeHistory và integration test đảm bảo tính nguyên tử (Atomicity) |

## Bối cảnh

GBR-13, GBR-46, GBR-80 yêu cầu ghi nhận lịch sử biến động và bắt buộc nhập lý do (`Reason`) khi điều chỉnh kế hoạch mùa vụ, kiểm kê kho, đóng mùa vụ.
Hạ tầng hiện tại có `AuditableEntityInterceptor` chỉ ghi nhận `CreatedBy/ModifiedBy`, và `DispatchDomainEventsInterceptor` phát sự kiện SAU KHI commit (theo ADR-014, không cùng transaction). Mặt khác, việc dùng EF Interceptor tự động chụp ChangeTracker không lấy được lý do nghiệp vụ do người dùng nhập từ request DTO và dễ chụp thừa thông tin nhạy cảm.

## Quyết định

1. Thiết kế bảng `ChangeHistories` đa hình tập trung (`EntityName`, `EntityId`, `Action`, `PreviousValue`, `NewValue`, `ChangedFields`, `Reason`, `ChangedBy`, `ActorType`, `ChangedAt`).
2. Ghi nhận **chủ động (explicit recording)**: Command Handler hoặc Domain Service khởi tạo đối tượng `ChangeHistory` và đưa vào DbContext thông qua repository chuyên biệt trong CÙNG database transaction trước khi `UnitOfWorkBehaviour` commit.
3. Thuộc tính `Reason` (nvarchar(500)) là bắt buộc đối với các thao tác nhạy cảm (điều chỉnh kế hoạch, kho, đóng mùa).
4. Chuẩn hóa Tác tử (Actor Attribution) không dùng tài khoản JWT:
   - Cột `ChangedBy` (Guid, NULLABLE).
   - Cột `ActorType` (`varchar(30)` CHK IN `'User'`, `'WorkerToken'`, `'BackgroundJob'`).
   - Khi Worker tác nghiệp qua Invitation Token: `ChangedBy` nhận giá trị `NULL` hoặc Sentinel Guid; định danh Worker được lưu ở trường nghiệp vụ của bảng thao tác (`WorkerId`).
   - Khi tác tử là Background Job: `ChangedBy` mang giá trị `NULL`.
   - Tuyệt đối không tạo tài khoản giả trong bảng `Users` cho Worker hoặc Background Job (tuân thủ GBR-02, GBR-05).

## Hệ quả

- **Tích cực:** Đảm bảo 100% tính nguyên tử (Atomicity), nắm bắt chính xác lý do thay đổi nghiệp vụ, kiểm soát chặt chẽ dung lượng và an toàn thông tin.
- **Tiêu cực:** Cần khởi tạo và ghi nhận chủ động trong các Command Handler tương ứng thay vì tự động chụp ngầm toàn bộ.
