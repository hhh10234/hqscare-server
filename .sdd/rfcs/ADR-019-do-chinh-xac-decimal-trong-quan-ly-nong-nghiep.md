# ADR-019: Phân định độ chính xác Decimal cho Tiền tệ, Số lượng và Đơn giá vốn trong SQL Server

| | |
| --- | --- |
| Trạng thái | ✅ Đã chốt (Người dùng duyệt 2026-10-20) |
| Ngày | 2026-10-20 |
| Liên quan | [ADR-001](ADR-001-ef-core-chi-o-infrastructure.md) · `.rules/sqlserver.md` |
| Cơ chế kiểm tra dự kiến | [Quy tắc tài liệu] Kiểm tra cấu hình `HasPrecision` trong `*Configuration.cs` và integration test kiểm tra làm tròn số học |

## Bối cảnh

Tại `.rules/sqlserver.md:160` quy định: *"Mọi cột decimal có .HasPrecision(18, 2)"*. Quy định này phù hợp cho dữ liệu tiền tệ VND (không có phần thập phân hoặc chỉ cần 2 chữ số thập phân). Tuy nhiên, trong quản lý sản xuất nông nghiệp HQSCare:
1. Số lượng vật tư tiêu hao (GBR-84, GBR-89, GBR-90) như thuốc bảo vệ thực vật, hóa chất vi lượng thường đo bằng lít, kg và yêu cầu liều lượng nhỏ tới cấp 0.0001 (0.1 ml hoặc 0.1 gram).
2. Hệ số quy đổi đơn vị đóng gói (GBR-84) (ví dụ: 1 thùng = 24 chai; 1 chai = 0.5 lít) cần độ chính xác cao để chống sai số lũy kế.
3. Đơn giá vốn bình quân gia quyền (GBR-93, GBR-118) đòi hỏi tối thiểu 4 chữ số thập phân để đảm bảo giá trị tồn kho không bị méo mó khi nhân với số lượng lớn.

## Quyết định

1. Phân định rõ 2 nhóm độ chính xác Decimal trong toàn bộ cơ sở dữ liệu:
   - **Nhóm Tiền tệ VND:** Sử dụng `decimal(18,2)` cho mọi cột giá bán, chi phí nhân công, tổng doanh thu, thành tiền (VND). Ví dụ: `TotalLaborCost`, `Amount`, `TotalMaterialCost`.
   - **Nhóm Số lượng, Quy đổi & Đơn giá vốn:** Sử dụng `decimal(18,4)` cho mọi cột số lượng tồn kho, số lượng thực tế, số lượng kế hoạch, hệ số quy đổi đơn vị và đơn giá vốn bình quân gia quyền. Ví dụ: `OnHandQuantity`, `ReservedQuantity`, `PackageSize`, `ConversionFactor`, `WeightedAverageUnitPrice`, `ActualQuantity`, `DeliveredQuantity`.
2. Bổ sung cấu hình Fluent API chuẩn trong `IEntityTypeConfiguration<T>`:
   ```csharp
   // Tiền tệ VND
   builder.Property(x => x.Amount).HasPrecision(18, 2);

   // Số lượng vật tư, hệ số quy đổi, đơn giá vốn bình quân
   builder.Property(x => x.Quantity).HasPrecision(18, 4);
   ```

## Hệ quả

- **Tích cực:** Phản ánh tự nhiên các đơn vị đo lường thực tế ngoài nông trường, triệt tiêu sai số làm tròn số lượng vật tư, không cần các thuật toán nhân chia đổi đơn vị phức tạp ở Application.
- **Tiêu cực:** Sửa đổi quy định trong `.rules/sqlserver.md:160` thành quy định độ chính xác tường minh theo nghiệp vụ.
