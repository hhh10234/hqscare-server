# Rà soát quy trình VietGAP trồng trọt trong HQSCare

Ngày 21/12/2026 · Đánh giá tĩnh tài liệu và mã nguồn · Đề xuất để HTX và nhóm dự án xem xét, chưa phải đặc tả được phê duyệt.

**Kết luận.** Hệ thống có thể quản lý hướng dẫn theo giống, phiên bản và kế hoạch chăm sóc. Chưa đủ căn cứ để dùng tỷ lệ hoàn thành công việc làm kết luận lô hàng đạt VietGAP. Rủi ro trước mắt là chọn sai phiên bản theo ngày, mất phạm vi khi cập nhật một phần và vụ đã tạo không áp được kế hoạch.

## 1. Căn cứ và giới hạn

- [VSQI](https://tieuchuan.vsqi.gov.vn/tieuchuan/view?sohieu=TCVN+11892-1%3A2017) ghi nhận hủy TCVN 11892-1:2017 ngày 08/07/2026 theo Quyết định 3058/QĐ-BKHCN. [Bản đăng TCVN 11892-1:2026](https://www.hpap.vn/tai-lieu/trong-trot/tieu-chuan-quoc-gia-tcvn-11892-12026-thuc-hanh-nong-nghiep-tot-vietgap-106.html) nêu rõ bản thay thế. Phạm vi rà soát là trồng trọt.
- [Viện Nghiên cứu hạt nhân](https://nri.gov.vn/thong-bao-v-v-danh-gia-chuyen-doi-chung-nhan-phu-hop-vietgap-trong-trot.html) và [Trung tâm Kỹ thuật TCĐLCL Lâm Đồng](https://tdc.lamdong.gov.vn/bai-viet/thong-bao-chuyen-doi-ap-dung-tieu-chuan-vietgap-trong-trot-phien-ban-moi-tcvn-11892-12026-815.html) hướng dẫn khách hàng có giấy 2017 còn hạn tiếp tục duy trì đến hạn ghi trên giấy. Cần xác minh với đơn vị cấp của HTX, kể cả phạm vi, giám sát, đình chỉ và chuyển đổi. Không tự đổi giấy cũ thành giấy 2026.
- Đọc phần văn bản Report-3 Software Requirement Specification (12), Report-4 Software Design Specification mục 6, SPEC mùa vụ, API changelog, backend và một số thành phần frontend. Chưa kiểm chứng sơ đồ nhúng, dữ liệu triển khai, tác vụ bên ngoài repo hoặc chạy thử API. Chưa có hồ sơ chứng nhận cụ thể của HTX để kết luận cho từng vườn.

## 2. Hành vi và khoảng trống

| Tình huống | Hành vi trong mã nguồn | Rủi ro hoặc quyết định cần chốt |
|---|---|---|
| Ai ban hành | Đại diện HTX (CooperativeRepresentative) tạo và phát hành. Chủ vườn tiếp nhận và áp kế hoạch. | Report-3 UC045–046 vẫn giao chủ vườn tạo/sửa, mô tả mỗi vườn và giống một quy trình. Cần thống nhất vai trò với API và sơ đồ UC045–046. |
| Phát hành toàn giống | Hệ thống tìm vườn hoạt động có cây hoạt động đúng giống để giao quy trình. Áp kế hoạch là bước riêng cho từng vụ. Nếu thiếu bản ghi tiếp nhận có thể tạo khi áp dụng. | Phải phân biệt được giao, đã đọc, đã áp cho vụ nào và thuộc phạm vi chứng nhận. Vườn mới trồng sau ngày phát hành cần được rà soát và thông báo. |
| Chỉ định vườn | Khi phát hành kiểm tra vườn tồn tại và hoạt động. Khi mở vụ kiểm tra cây đúng giống trong khu và quyền áp dụng. | Có thể giao trước cho vườn chưa có giống. Cần hiển thị rõ là chuẩn bị hay đủ điều kiện thực hiện. |
| Cập nhật bản đã phát hành | Tạo phiên bản kế tiếp kể cả khi cờ phát hành ngay bằng false. Nếu bản mới có hiệu lực ngay, bản trước chuyển Superseded. | Không có bước lưu nháp sửa đổi độc lập trong đường cập nhật này. Cần tách lưu nháp, duyệt và phát hành, xem trước danh sách vườn/vụ chịu tác động. |
| V1 cho A và B, V2 chỉ cho A | Chỉ một bản hiện hành trên mỗi giống. V1 bị thay thế toàn giống, B không được chọn V2. | B có thể không mở được vụ mới. Chặn phát hành nếu còn phạm vi bỏ trống chưa có quyết định hoặc duy trì hiệu lực V1 riêng cho B. |
| Vụ đã áp kế hoạch V1 | Vụ lưu BaselineLifecycleId. Không thấy luồng tự chuyển hay sinh lại phiếu khi phát hành V2. | Tiếp tục V1 với thay đổi thông thường. Cần luồng riêng cho cảnh báo an toàn và thay đổi bắt buộc. |
| Đã mở vụ V1, chưa áp kế hoạch | Khi V1 bị thay thế, áp kế hoạch yêu cầu Published nên bị từ chối. Có thể chọn lại nếu vụ chưa có dữ liệu liên kết. Chi phí, sơ đồ vườn hoặc hồ sơ khác có thể khóa sửa. | Không yêu cầu người dùng xóa lịch sử. Cho phép hoàn tất theo chính sách chuyển tiếp đã duyệt hoặc chuyển phiên bản có đối chiếu giai đoạn. |
| Đặt ngày hiệu lực tương lai | Bản có thể Published trong khi IsCurrent bằng false. Khi tạo vụ và áp kế hoạch chưa thấy kiểm tra ngày hiệu lực. Có hàm lấy và kích hoạt bản đến hạn nhưng chưa tìm thấy nơi gọi trong src. | Có thể dùng sớm qua ID, trong khi danh sách hiện hành có thể vẫn trả bản cũ sau hạn. Dùng cùng quy tắc xét hiệu lực cho đọc và ghi, kể cả khi tác vụ nền bị trễ. |
| Hết hạn giữa vụ | Quy trình có ngày bắt đầu, trạng thái thay thế và ngừng sử dụng. Chưa thấy ngày hết hạn riêng hoặc quy tắc tự xử lý chứng nhận hết hạn theo lô. | Không dùng ngày kết thúc mùa vụ hay hạn cách ly để suy ra hạn giấy. |
| Xác nhận | MarkSeasonApplied có thể tự điền người và thời gian xác nhận khi áp kế hoạch. | Báo cáo cần phân biệt xác nhận chủ động và ghi nhận qua thao tác áp dụng. Cả hai đều chưa chứng minh đã được đào tạo. |

## 3. Đối chiếu trọng điểm với TCVN 11892-1:2026

Các mục dưới đây dựa trên [nội dung tiêu chuẩn](https://www.hpap.vn/tai-lieu/trong-trot/tieu-chuan-quoc-gia-tcvn-11892-12026-thuc-hanh-nong-nghiep-tot-vietgap-106.html). Cột cuối là phương án phần mềm đề xuất. HTX có thể quản lý một số hồ sơ bên ngoài và liên kết bằng chứng.

| Điều | Nội dung cần kiểm soát | Việc cần bổ sung hoặc xác minh |
|---|---|---|
| 5.1.9 | Nhóm quản lý thống nhất các thành viên tham gia | Quản lý danh sách đăng ký, địa điểm, khu/lô, sản phẩm, cơ sở sơ chế và thời gian tham gia. Áp quy định chung toàn nhóm, hướng dẫn kỹ thuật theo giống và điều kiện thực tế. |
| 5.1.8 | Đánh giá nội bộ cách nhau tối đa 12 tháng, kiểm tra toàn bộ thành viên đăng ký và địa điểm thuộc phạm vi nhóm, lưu kết quả và khắc phục | Theo dõi từng phát hiện, nguyên nhân, người xử lý, bằng chứng và xác minh đóng. Theo điều 5.1.8.1, kiểm soát khắc phục trước giao hàng và giới hạn tối đa 3 tháng tùy bản chất. |
| 5.2.6.1 | Bảo đảm thời gian cách ly thuốc BVTV khi thu hoạch | Đã có đánh giá PHI lúc ghi thu hoạch và kiểm soát lô giao. Cảnh báo trước khi thu hái, kiểm tra lần sử dụng thực tế và bằng chứng cho cây trồng. Nếu đã hái sớm, giữ nhật ký thật và cách ly lô, không tự hợp thức hóa khi ngày giao đã đủ xa. |
| 5.1.4.1.3 | Xử lý sản phẩm có nguy cơ mất an toàn | Kiểm tra luồng dừng bán, truy ngược và xuôi, cách ly, thông báo người mua, điều tra, khắc phục và lưu hồ sơ. Kiểm thử cả lô đã chia hoặc gộp. |

Mã chuẩn 2026 đã được đưa vào lúc phát hành. Mã tiêu chí công việc có thể để trống và bộ kiểm tra đầu vào chủ yếu giới hạn độ dài. Một số mô tả lỗi còn dẫn bản 2017. Nên lập bảng đối chiếu theo phiên bản gồm điều khoản, phạm vi, bằng chứng, người chịu trách nhiệm, cách kiểm tra và lý do không áp dụng. Giữ nguyên căn cứ lịch sử. Phân biệt trên báo cáo giữa tiến độ công việc, kết quả đánh giá nội bộ và tình trạng chứng nhận.

## 4. Chính sách chuyển tiếp đề xuất

1. Khi duyệt, hiển thị phiên bản, ngày áp dụng theo giờ Việt Nam, thay đổi, danh sách vườn được thêm/bỏ, vụ đang chạy, việc chưa làm và lô có thể bị ảnh hưởng. Tách ngày cần rà soát khỏi ngày thực sự ngừng áp dụng.
2. Với thay đổi kỹ thuật thông thường, vụ đã áp dụng giữ bản cũ nếu còn được phép. Vụ mới chọn đúng bản theo khu, giống và thời điểm áp dụng. Vụ chỉ lập trước có thể xem trước, phải kiểm tra lại khi thực hiện. Bản hết hạn cứng không tự gia hạn. Nếu chưa có bản kế nhiệm thì chặn áp mới và yêu cầu HTX xử lý, vẫn cho ghi nhật ký thực tế.
3. Nếu phải chuyển giữa vụ, lưu người duyệt, lý do và mốc thời gian. Giữ việc đã làm, đối chiếu việc đang làm, thay hoặc hủy có lý do các việc tương lai, tránh sinh trùng. Cho phép truy lại bản áp dụng của từng thao tác.
4. Nếu có nguy cơ an toàn, tạm dừng thao tác hoặc lô chịu ảnh hưởng ngay, kể cả vụ dùng bản cũ. Rà lại vật tư đã dùng và thời gian cách ly. Chỉ mở lại sau khi có căn cứ xử lý. Không dùng ngoại lệ nội bộ để bỏ qua yêu cầu an toàn.
5. Nếu giấy hết hạn, đình chỉ hoặc thu hẹp phạm vi, vẫn lưu hoạt động sản xuất. Tạm chặn xác nhận hoặc xuất dưới danh nghĩa VietGAP cho phần chưa đủ căn cứ. Với lô thu trước hạn nhưng giao sau hạn, lưu cả hai mốc và xác minh với đơn vị cấp trước khi quyết định. Không tự hủy cả vụ.

## 5. Ca nghiệm thu ưu tiên

| Mức | Dữ liệu và thao tác | Kết quả đề xuất |
|---|---|---|
| P0 | A và B cùng giống, V2 chỉ cho A, B mở vụ mới | Có bản hợp lệ cho B hoặc có quyết định loại khỏi phạm vi rõ ràng trước phát hành. |
| P0 | Gửi ID bản tương lai trước ngày áp dụng, đúng 00 giờ Việt Nam và sau đó khi tác vụ nền trễ | Không áp sớm. Đọc và ghi chọn cùng phiên bản đúng thời điểm. |
| P0 | Mở vụ V1, ghi chi phí, phát hành V2, áp kế hoạch | Có đường xử lý chuyển tiếp, không mất chi phí và không tạo hai kế hoạch. |
| P0 | V1 đang chạy, V2 thay lịch thông thường rồi phát sinh cảnh báo thuốc | Lịch cũ còn truy được. Thao tác có nguy cơ bị giữ trên mọi bản thuộc phạm vi. |
| P0 | Thu sớm, giao sau ngày an toàn hoặc thiếu bằng chứng PHI | Ghi nhận đúng thực tế, không giải phóng lô chỉ vì đã đến ngày giao. |
| P0 | Giấy hết hạn giữa vụ, bị đình chỉ riêng một khu hoặc cấp lại có khoảng trống | Không gắn nhãn tự động cho khoảng trống. Khu khác được đánh giá độc lập. |
| P1 | Vườn mới trồng giống, vườn ngừng hoạt động, chủ vườn có nhiều vườn | Cập nhật phạm vi và thông báo đúng từng vườn, không suy quyền từ vườn khác. |
| P1 | Hoàn thành toàn bộ phiếu nhưng còn điểm đánh giá nội bộ chưa khắc phục | Báo cáo vẫn hiển thị điểm tồn tại và điều kiện giao hàng liên quan. |

## 6. Vị trí đối chiếu trong repo

- [Quyền và API](../API-CHANGELOG.md#L120), [SPEC mùa vụ](../.sdd/specs/feat-crop-season-api/SPEC.md#L21). SPEC còn nhắc đối chiếu MemberOrchardId trực tiếp, cần thống nhất lại với phạm vi cấp HTX.
- [Chọn vườn và thông báo](../src/Application/Features/VarietyLifecycles/Common/ProtocolPublicationHelper.cs#L225), [trạng thái tiếp nhận](../src/Domain/Entities/CropSeasons/ProtocolAdoption.cs), [ràng buộc theo giống](../src/Infrastructure/Persistence/Configurations/CropSeasons/VarietyLifecycleConfiguration.cs#L98).
- [Chuẩn và phiên bản](../src/Domain/Entities/CropSeasons/VarietyLifecycle.cs#L65), [cập nhật](../src/Application/Features/VarietyLifecycles/Commands/UpdateVarietyLifecycle/UpdateVarietyLifecycleCommandHandler.cs#L79), [bản đến ngày](../src/Infrastructure/Persistence/Repositories/CropSeasons/VarietyLifecycleRepository.cs#L51).
- [Tạo vụ](../src/Application/Features/CropSeasons/Commands/CreateCropSeason/CreateCropSeasonCommandHandler.cs#L64), [khóa sửa](../src/Infrastructure/Persistence/Repositories/CropSeasons/CropSeasonSetupQueries.cs#L9), [áp kế hoạch](../src/Application/Features/CropSeasons/Commands/ApplySeasonalCarePlan/ApplySeasonalCarePlanCommandHandler.cs#L65).
- [Mã tiêu chí](../src/Application/Features/VarietyLifecycles/Validation/LifecycleStageInputValidator.cs#L174), [mô tả lỗi còn viện dẫn 2017](../src/Domain/Errors/CropSeasons/VarietyLifecycleErrors.cs#L113), [chính sách PHI khi giao](../src/Application/Features/DeliveryLots/Common/DeliveryPhiPolicy.cs).
