# Khôi phục kiểm soát VietGAP #99

Phạm vi kỹ thuật theo feat-vietgap-governance dòng 9, 13–35 và ADR-029 dòng 7–13. Bản diễn tập dùng SQL Server localhost và dữ liệu giả. Hồ sơ vận hành do người có thẩm quyền xác nhận riêng.

1. HTX và người vận hành dừng cấp phép giao, chuyển, bán và công bố. Ngăn truy cập ghi từ mọi phiên, công cụ quản trị, tích hợp, outbox và worker. Ghi lại người thực hiện, nguồn, đích dự kiến, giờ UTC, phiên SQL còn mở và trạng thái hàng đợi. Chờ giao dịch cũ kết thúc. Đóng cờ ghi 1B riêng lẻ chưa đủ cô lập.
2. Trên nguồn đã đứng yên, đối chiếu danh sách grant do người có thẩm quyền duyệt, migration, phạm vi dữ liệu, tệp và thời điểm phục hồi. Chốt giờ một lần cho cả hai lệnh. Giữ nguyên nguồn tới khi backup xong. Tạo manifest trước backup bằng PowerShell 7, SQL Server cục bộ, xác thực tích hợp. Đổi ví dụ bên dưới sang tên tệp tuyệt đối mới và tên DB đã kiểm. Mốc truyền vào là mốc do người vận hành chốt, cần kèm LSN/backup set và xác minh không có writer. Chưa tự động xác nhận chuỗi LSN hoặc danh tính người duyệt.

~~~powershell
$point = [DateTimeOffset]::UtcNow
$settings = @{
    Source = 'HQSCareDb_IntegrationTests'
    Target = 'HQSCareExample_IntegrationTests'
    Grants = 'C:\fixture\reviewed-grants.json'
    Manifest = 'C:\fixture\point.hex'
    Point = $point
}
./Invoke-OperationsManifest.ps1 -Mode Capture @settings
~~~

3. Niêm phong manifest, SHA-256, tham số, bản mã script, danh sách grant và chứng cứ audit nguồn ở nơi độc lập với đích. Bảo vệ như hồ sơ nội bộ. Bản kê bao gồm khóa chính, tên bảng, dấu cấu trúc cột, số dòng và SHA-256 từng bản ghi của tất cả bảng người dùng trong dbo. Dùng JSON có thứ tự cột, giữ NULL, kiểu số và thời gian của SQL Server, kiểu không gian dùng nhị phân. Khác biệt văn bản JSON cũng bị báo. Các khóa ngoại, snapshot và lượng từng phần được đối chiếu ở mức nội dung. Cùng hash không chứng minh dữ liệu nguồn vốn đúng nghiệp vụ. Lưu riêng nội dung tệp ngoài DB cùng hash, ACL và sổ đối chiếu. Không tự suy grant còn thiếu.
4. BACKUP COPY_ONLY với CHECKSUM đến tệp mới, RESTORE VERIFYONLY, kiểm logical file và đường dẫn. Từ chối DB hoặc tệp đích đã tồn tại. RESTORE với MOVE vào tên và đường dẫn mới, không dùng REPLACE, chạy DBCC CHECKDB, kiểm snapshot isolation, migration, phiên bản ứng dụng, user mapping và quyền tối thiểu. Giữ đích cách ly. Không đưa đích thử vào routing. Không ghi đè nguồn.
5. Đọc lại SHA-256 từ hồ sơ niêm phong độc lập. Chạy ở thư mục tools/VietGap với cùng tham số. Bất kỳ mã thoát khác 0, thiếu quyền đọc, thiếu nhóm, sai mốc, lỗi grant, sai ID hoặc hash đều phải dừng. Lưu đầu ra theo nhóm/ID. Không sửa tự động hay tạo lại kỳ vọng từ đích.

~~~powershell
./Invoke-OperationsManifest.ps1 -Mode Verify @settings -ExpectedSha256 $sealedSha256
~~~

6. Kiểm riêng quyền SQL và ứng dụng, cô lập HTX, ACL tệp và nội dung lưu ngoài DB. Đọc lại grant theo vườn ở ngày VN, kể cả khi tắt ghi. Kiểm dashboard, bản ghim vụ, phê duyệt, audit, doanh thu và số dư từng cặp giao/nhánh. Đối chiếu chứng cứ PHI, cảnh báo, thu hồi chưa đóng và các lần đình chỉ. Chạy smoke API đọc trên host thử được cấu hình riêng. Không trỏ IntegrationTestSetup vào bản phục hồi. Chạy hai ca P0 trên fixture dùng một lần, xác nhận 409 cho cả ba đường di chuyển và C-42 không phục hồi. Bản sao chưa đủ tệp hoặc thiếu bằng chứng không được coi đạt.
7. Navigator kiểm chứng độc lập. Chỉ người được HTX và đơn vị vận hành ủy quyền mới quyết định mở lại sau đối soát và phê duyệt. Dự kiến giữ schema, cập nhật BE trước FE, kiểm lịch sử và capability, chỉ bật ghi sau đối soát. Chạy đúng một worker. Nếu lỗi, cô lập lại, giữ reader theo grant và giữ khóa xuất bản cũ. Không hạ schema hoặc chạy lại giao dịch lịch sử. Giữ hồ sơ truy xuất ít nhất 24 tháng kể từ thu hoạch hoặc lâu hơn theo yêu cầu.

## Hợp đồng thu hồi

POST và GET operations giữ nguyên schema. Với một phần cho mỗi DeliveryLot, outcome của recall giữ bản đồ ID giao sang kg. Khi một lần giao trải trên nhiều nhánh, outcome là JSON có Parts gồm DeliveryId, NodeId và Kilograms. Mỗi nhận lại dùng SubjectId là ID giao và DestinationId là nút trong snapshot Parts. Liên hệ theo ID giao, không yêu cầu người mua mới cho chuyển nội bộ. Với bản đồ đơn, nhận lại không gửi DestinationId. Sau 409 nạp lại, không tự gửi lại. Client cũ không thể nhận tổng thay các nhánh. Hồ sơ mở chỉ lưu tổng nhưng đồ thị còn nhiều phần cần đối soát thủ công. Không tự phân bổ, sửa lịch sử hoặc mở khóa. Không dùng biên nhận lịch sử để cấp quyền mới.
