# VietGAP #99 · Vòng đời hồ sơ và kiểm soát giao hàng

Status: APPROVED

Nguồn duyệt thiết kế là yêu cầu triển khai D-01 đến D-09 ngày 23/12/2026 của người dùng, [bản trình và ma trận](../../plans/2026-12-23-vietgap-99-hoan-thien-be-fe.md) và ba câu trả lời bổ sung trong cùng lượt. Trạng thái chỉ áp dụng cho quy tắc dưới đây. Chưa nghiệm thu mã, dữ liệu, chứng nhận hay phát hành.

## Phạm vi và quyền

Một HTX mỗi DB. Actor lấy từ ICurrentUser. Chủ vườn chỉ đọc và xác nhận dữ liệu thuộc vườn của mình. HTX quản trị phiên bản, hồ sơ và phân công. Người xác minh phải là đại diện HTX được phân công, khác người xử lý, có bằng chứng tham chiếu cho từng lý do. Chỉ HTX phụ trách thấy dữ liệu người mua. Từ chối ngoài quyền sở hữu bằng 404, sai vai trò bằng 403, thiếu xác thực bằng 401. Ghi audit cùng giao dịch, thời gian UTC, ngày nghiệp vụ VN. Token cũ hoặc thay đổi phạm vi trả 409. Không lấy actor từ DTO.

## D-02 · Chuyển vụ

Vụ hết hạn, đã đóng hoặc hủy không được chuyển. Vụ mở chưa áp có chi phí và vụ đang thực hiện giữ bản ghim cho đến khi có so sánh, HTX duyệt và chủ vụ xác nhận. So sánh gồm phiên bản, giai đoạn, nghĩa vụ, vật tư, phiếu, dự toán và chi phí đã ghi. Mọi phiếu đã làm giữ nguyên. Việc đang làm phải có ánh xạ được duyệt. Việc tương lai giữ, thay hoặc hủy có lý do. Không mất liên kết đến tệp, lô hoặc chi phí. Kiểm lại snapshot, quyền, ngày, phạm vi và token trong giao dịch. Lưu lịch sử trước và sau, người duyệt, người xác nhận, lý do, mốc thời gian. Gửi lặp cùng khóa và nội dung trả cùng biên nhận. Lỗi giữa chừng không tạo thêm kế hoạch hoặc phiếu.

## D-03 · An toàn

Áp cảnh báo theo vật tư, giống, vườn, vụ và lô xuyên phiên bản. Thu thật ghi nhận độc lập. Đánh giá PHI theo ngày thu với bằng chứng hiện hành ngay trong đường cấp phép. Lô giao trước cảnh báo giữ lịch sử và vào diện điều tra. Mỗi lệnh giữ có lý do và bằng chứng gỡ riêng. Gỡ một lệnh không gỡ các lệnh khác. Không ngoại lệ PHI, không dựa vào tiến độ job. Thử giao muộn sau thu sớm, sửa hồi tố, hai lệnh giữ và gỡ đồng thời.

## D-04 và D-05 · Chứng nhận và điều khoản

Nhập hồ sơ có nguồn. Không seed dữ liệu chuẩn, tự gán chứng nhận hoặc suy hiệu lực từ tiếp nhận. Lưu nhóm, thành viên, địa điểm, vườn, khu, sản phẩm, cơ sở, khoảng tham gia, hiệu lực và các quyết định đình chỉ hoặc thu hẹp cục bộ. Kiểm tại thu và giao riêng. Giao sau hạn cần xác minh của đơn vị cấp gắn đúng lô. Cấp lại không lấp khoảng trống. Chặn tuyên bố thiếu căn cứ, vẫn lưu sản xuất.

Giữ căn cứ 2017. Danh mục 2026 có phiên bản, nguồn, điều khoản, phạm vi nhóm hoặc giống, tính bắt buộc, người phụ trách, cách kiểm tra và tham chiếu bằng chứng trong hoặc ngoài hệ thống. Nháp có thể thiếu. Chặn phát hành cần xác minh khi nguồn thiếu, mã sai, thiếu, trùng, hết hạn hoặc sai phiên bản. Không áp dụng cần lý do. Chốt snapshot khi phát hành.

## D-06 · Đánh giá nội bộ

Chốt thành viên và địa điểm tại kỳ đánh giá. Tách kiểm tra lô khỏi đánh giá nhóm. Theo dõi thiếu hồ sơ, mức độ, nguyên nhân, người xử lý, hạn, hành động, bằng chứng, xác minh đóng và mở lại. Chỉ nhập quy tắc có nguồn, không tự áp hạn 12 tháng hay 3 tháng. Hoàn thành phiếu không đóng phát hiện. Kiểm trường hợp đủ phiếu nhưng còn phát hiện cản giao.

## D-07 · Truy xuất và thu hồi

Mọi lượng truy xuất và thu hồi tính bằng kg, không tự quy đổi. Mỗi sự kiện chia, gộp, giao, thông báo và nhận lại có định danh bất biến. Không tiêu vượt lượng nguồn, không cộng lại một sự kiện khi đi qua nhiều nhánh. Giữ mọi nguồn có nguy cơ, dừng bán, xác định phần đã giao và ghi nhận liên lạc. Chỉ kết thúc khi cân đủ từng phần và xác minh độc lập. Không gửi thông báo thật trong test. Báo cáo tách tiến độ, tuân thủ, đánh giá, chứng nhận, giữ lô và thu hồi.

## D-01, D-08, D-09 và hồi quy

Theo phụ lục của SPEC variety-lifecycle-api và seasonal-care-plan-adjustment-api. Rollout theo schema, BE, FE, đối soát, bật flag. Sau phân kỳ giữ reader grant và khóa writer cũ, không hạ schema mất dữ liệu. Giữ một worker khi ghi mới, đọc đủ lịch sử. Giữ rowVersion, hasFindings và recentCorrections của inspection, recentCorrections của expense và Cancelled của trạng thái vụ.
