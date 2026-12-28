# Prompt tiếp tục VietGAP cho HQSCare

Mở workspace D:\Ky9\DO_AN có cả code_be và code_fe. Thêm cả hai thư mục vào vùng làm việc nếu cần. Không sửa thư mục Report. Các đường dẫn bên dưới tính từ workspace chung. Nếu dùng worktree hoặc máy khác, bảo đảm đọc được hai tệp local trong code_be trước khi bắt đầu.

## Session 1 — Navigator, đồng bộ SPEC và chuẩn bị đợt 1

~~~text
Bạn là Navigator của HQSCare. Tôi đã chốt các đề xuất nghiệp vụ trong code_be/docs/vietgap-review-2026-12-21.md. Giữ nguyên các Report đến khi tôi yêu cầu. Đọc code_be/.sdd/plans/2026-12-21-vietgap-be-fe.md, đặc biệt Issues, rồi đọc AGENTS.md, CONSTITUTION.md, CLAUDE.md và rule tương ứng của từng repo. Xác minh HEAD, diff đang có, vùng ghi được, code sau refactor và quyết định #99 mới nhất. Không đụng thay đổi của người khác.

Chỉ thực hiện đợt 0 để mở đường đợt 1A và 1B. Đối chiếu UC045–048, SPEC BE feat-variety-lifecycle-api, feat-crop-season, feat-crop-season-api, SPEC FE feat-vietgap-protocol-governance-fe, OpenAPI và code thực. Kiểm tra nguồn thay thế SPEC cũ trước. Vai trò đã chốt là đại diện HTX quản trị, chủ vườn tiếp nhận và áp theo phạm vi. Không khôi phục quyền chủ vườn tạo quy trình chỉ vì SPEC cũ.

Soạn phần bổ sung SPEC cần thiết dưới dạng đề xuất để duyệt, không tự sửa tài liệu bị bảo vệ khi chưa có quyền, không tự ghi APPROVED. Lập bảng quyết định có đầu vào, ngày VN, trạng thái, kết quả đọc/ghi và lỗi cho các ca trong plan. Chốt rõ trường hợp V1 cho A/B, V2 riêng A, kích hoạt theo lịch, vườn bị loại, vụ đã mở chưa áp nhưng có chi phí, vụ đã áp, cùng ngày có hai bản và cảnh báo khẩn. Xác định thay đổi tối thiểu về hợp đồng, dữ liệu, migration, đường lùi và ca kiểm thử. Tách yêu cầu tiêu chuẩn có nguồn khỏi chính sách nội bộ. Nếu quyết định còn thiếu, gom thành một danh sách ngắn kèm phương án khuyến nghị và hệ quả.

Rà soát Shadow Plan đợt 1A của BE và chuẩn bị plan tương ứng FE theo quy trình từng repo, chỉ rõ file thực tế, vùng không sửa, tiêu chí nghiệm thu, snapshot Navigator trước duyệt. Nêu chính xác phần nào cần người có thẩm quyền phê duyệt. Không sửa code trong vai Navigator, không sửa Report, không push hoặc tự tạo tác vụ bên ngoài.
~~~

## Session 2 — Triển khai từng đợt đã được duyệt

~~~text
Triển khai HQSCare VietGAP xuyên backend .NET và frontend Angular. Đợt mục tiêu là 1A. Ở lần tiếp theo chỉ thay mã đợt này bằng đợt sắp làm đã có phê duyệt. Đọc code_be/.sdd/plans/2026-12-21-vietgap-be-fe.md, code_be/docs/vietgap-review-2026-12-21.md và plan chi tiết hai repo. Đọc AGENTS.md, CLAUDE.md, CONSTITUTION.md, rule theo loại file, SPEC, ADR và các quyết định được duyệt mới nhất của từng repo. Không coi prompt này là bằng chứng duyệt SPEC, plan hay thay đổi contract. Xác minh đúng trạng thái trước code, không xin lại quyết định đã có. Nếu SPEC mâu thuẫn, ghi Issues và dừng đúng quy tắc.

Khi đủ điều kiện, thực sự sửa code và kiểm thử trọn đợt. Xác minh git status, HEAD và diff trước khi sửa. Lần theo một tính năng tương tự sau refactor ở từng repo, ghi ngắn gọn đường đi request, các file sẽ sửa và phần phải giữ. Không refactor diện rộng, đổi tên hàng loạt, tạo abstraction không dùng, thêm package, sửa migration cũ, đọc secret, tự sửa SPEC/ADR/rule, sửa tài liệu Report, push hoặc merge.

Làm ca kiểm thử tái hiện trước. BE giữ Clean Architecture, CQRS, EF ở Infrastructure, validator và mã lỗi catalog, ProblemDetails, TimeProvider ngày VN, actor từ ICurrentUser và kiểm tra phạm vi server. Kiểm tra đồng thời, giao dịch, lịch sử và quyền. Với 1A kiểm tra ID tương lai gửi trực tiếp, ngày hiệu lực đúng 00 giờ VN, worker trễ/chạy lại, danh sách và chi tiết, tạo/sửa vụ, áp kế hoạch, xem bản cũ đã ghim, A/B khác phạm vi. Không biến bản mới nhất thành bản mặc định cho mọi mùa vụ. Không tự mở rộng sang schema 1B nếu chưa duyệt.

Nếu đổi API đã duyệt, cập nhật OpenAPI, changelog và sinh client FE theo rule, không chỉnh output sinh bằng tay. FE tái sử dụng route quản trị, trang catalogs, service và components crop-seasons hiện hữu. Giữ kiểu dữ liệu sinh, alias, i18n, token PrimeNG, xử lý lỗi và khả năng tải lại khi phiên bản thay đổi. Không viết lại quy tắc phân quyền hoặc hiệu lực độc lập ở FE. Kiểm tra người dùng thật theo vai trò trên môi trường test được phép, không ghi bí mật vào log.

Chạy từng lệnh kiểm chứng BE qua run-evidence theo AGENTS, kể cả lần lỗi và lần thử. NUnit, build 0 warning, test đầy đủ gồm ArchitectureTests, kiểm tra OpenAPI khi liên quan. FE chạy generator/check, lint, test, build và kiểm thử giao diện theo script repo. Cập nhật plan sau từng bước, bằng chứng thật, kết thúc REVIEW theo quy trình từng repo, Insert-Excerpts -Check cuối cùng cho BE. Báo cáo tệp thay đổi, kết quả, tồn đọng và điều kiện phát hành. Không tự đánh dấu DONE. Nếu không chạy được bước nào, ghi rõ nguyên nhân và phần chưa xác minh.
~~~

## Session review độc lập

~~~text
Review đợt VietGAP vừa triển khai ở cả code_be và code_fe theo plan đã duyệt và snapshot Navigator. Đọc quy tắc hai repo. Đối chiếu diff, hợp đồng sinh, quyền theo vườn, mốc ngày VN, khi worker trễ, race condition, bản lịch sử, chuyển tiếp, dữ liệu cũ và nguy cơ sai PHI. Tự chạy lại kiểm chứng đúng quy trình evidence riêng, không sửa plan đã khóa hoặc tự sửa code. Trả findings theo mức độ, file và dòng, tình huống tái hiện, tác động, đề xuất nhỏ nhất và test còn thiếu. Nêu rõ giới hạn kiểm chứng. Không tự nghiệm thu hay đổi Report.
~~~
