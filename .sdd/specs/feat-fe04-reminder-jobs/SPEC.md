# SPEC — FE-04 Background Reminder Jobs (`JOB-02` & `JOB-03`)

> **Version:** 1.0.0  
> **Owner:** hhh10234  
> **Issue:** #58  
> **Ngày:** 2026-11-25  
> **Status:** APPROVED DESIGN (BMAD JOB-02 & JOB-03 v1.0.0; khóa OD-1..OD-5; source, migration, NUnit và runtime vẫn ở trạng thái Not Run / UNVERIFIED)  
> **Phạm vi tài liệu:** Đặc tả kỹ thuật cho hai background jobs tạo thông báo nhắc việc của phân hệ FE-04 (`JOB-02` — Care Due Reminder và `JOB-03` — Crop Season Stage Review Reminder). Các quyết định `OD-1..OD-5` đã khóa ngày 2026-11-25; không tự mở sửa mã nguồn, migration hoặc `.test/fe03-fe04/` khi chưa được mở cổng thực thi.

---

## 1. Bối cảnh, Phạm vi & Liên kết các SPEC hiện hành

### 1.1. Nguồn nghiệp vụ và thiết kế gốc (BMAD)
- **Use Case & Job Inventory** (`D:\BMAD\HQSCare_Final_Use_Case_Inventory_v2.0.md`, lines 129–130):
  - **`JOB-02` (`Generate Care Due Reminders`)**: Khoảng 1 ngày trước mỗi mốc `ExpectedCare` đến hạn trong giai đoạn mùa vụ đang hoạt động, hệ thống tự động tạo thông báo nhắc chủ vườn (`OrchardOwner`) rà soát điều kiện thực tế tại vườn và quyết định có tạo `CareTask` thực hiện hay không.
  - **`JOB-03` (`Generate Crop Season Stage Review Reminder`)**: Vào ngày dự kiến rà soát (`ExpectedReviewDate` hoặc ngày rà soát tiếp theo sau quyết định giữ nguyên giai đoạn) của giai đoạn mùa vụ đang hoạt động (`CropSeasonStageStatus.Active`), hệ thống tạo thông báo nhắc chủ vườn thực hiện rà soát giai đoạn; không tự động chuyển giai đoạn.
- **Global Business Rules** (`D:\BMAD\HQSCare_Global_Business_Rules_v1.0.md`):
  - `GBR-07`: Background job là tác nhân tự động nội bộ, không phải Use Case do người dùng kích hoạt qua giao diện hay API công khai.
  - `GBR-08`, `GBR-11`: Tài khoản bị vô hiệu hóa (`User.IsActive == false`) hoặc đã xóa mềm (`User.IsDeleted == true`) không được nhận thông báo mới; vườn ngưng hoạt động (`MemberOrchard.Status == OrchardStatus.Inactive`) bị loại trừ.
  - `GBR-47`: Chỉ giai đoạn đang hoạt động (`CropSeasonStageStatus.Active`) của mùa vụ đang hoạt động (`CropSeasonStatus.Active`) mới phát sinh nhắc việc `ExpectedCare`.
  - `GBR-48`: Giai đoạn mùa vụ không bao giờ tự động chuyển trạng thái; `JOB-03` chỉ gửi thông báo nhắc chủ vườn kiểm tra.
  - `GBR-49`: Khi chủ vườn chọn giữ nguyên giai đoạn (`StageReviewDecision.Keep`), phải ghi nhận lý do và ngày rà soát tiếp theo (`NextReviewDate`), đồng thời các chăm sóc định kỳ vẫn tiếp tục hoạt động.
  - `GBR-50`, `GBR-51`: `ExpectedCare` (mốc kế hoạch) tách biệt với `CareTask` (công việc thực địa). `JOB-02` chỉ nhắc nhở, tuyệt đối không tự động sinh `CareTask`.
  - `GBR-52`: Đối với công việc định kỳ (`CareActionRecurrence.Recurring`), ngày dự kiến tiếp theo được tính từ ngày xác minh hoàn tất thực tế cộng thêm chu kỳ (`CycleIntervalDays`).
  - `GBR-61`: `CareTask` bị hủy (`CareTaskStatus.Cancelled`) không được tính là đã thực hiện và không đóng vai trò hoàn thành mốc `ExpectedCare`.
- **Chi tiết thiết kế & Phi chức năng (BMAD Detailed Design)**:
  - `D:\BMAD\_bmad-output\planning-artifacts\prds\prd-HQSCare-2026-09-28\detailed-design\report4-part2-detailed-code-design.md` (lines 716–718, 1322–1332, 1362): Khai báo `CareDueReminderJob`, `StageReviewReminderJob` (thuộc lớp Infrastructure) phát `Notification` cho chủ vườn mà không tạo `CareTask` hay chuyển stage.
  - `D:\BMAD\_bmad-output\planning-artifacts\prds\prd-HQSCare-2026-09-28\nfr-design\report4-part3-part4-nfr-and-other-design.md` (lines 65–85): Quy định `JOB-02` và `JOB-03` chạy hằng ngày lúc **`05:00` giờ Việt Nam (`UTC+7`)**, lưu timestamp chuẩn UTC, quy đổi ngày nghiệp vụ theo `UTC+7`, phải ghi log đầy đủ và **không bao giờ phát thông báo trùng lặp** khi chạy lại hoặc chạy bù sau downtime.

### 1.2. Liên kết với các SPEC đang hiện hành
| Tài liệu SPEC | Mối quan hệ & Ràng buộc |
| --- | --- |
| `.sdd/specs/feat-crop-season/SPEC.md` (`§8`) & `feat-crop-season-api/SPEC.md` (`§9`) | Định nghĩa `CropSeason`, `CropSeasonStage`, `StageReview` (`Keep` vs `Transition`), khóa chỉ mục `UQ_ActiveStage_Per_Season` và hành vi `UC-050` (`CropSeason.ReviewStageTransition`). Ghi nhận nguồn thực tế: khi `Decision == StageReviewDecision.Keep`, `CropSeasonStage.ExpectedReviewDate` **không bị ghi đè** — ngày rà soát mới nằm ở `StageReview.NextReviewDate`. |
| `.sdd/specs/feat-care-task/SPEC.md` (`§8`) & `feat-care-task-management-api/SPEC.md` (`§11.2`) | Định nghĩa vòng đời `CareTaskStatus` (`Scheduled`, `InProgress`, `Completed`, `Verified`, `Cancelled`) và quy tắc đối soát `ExpectedCare` với `CareTask` có `ExpectedCareId`. Ghi nhận cảnh báo phụ thuộc `GBR-52` trên đường ghi của `VerifyCareTask`. |
| `.sdd/specs/feat-care-task-execution-verification-api/SPEC.md` | Đặc tả `VerifyCareTaskCommandHandler`: hiện tại `CareTask.Verify` tính `CareTask.NextExpectedDate` trên chính `CareTask`, chưa cập nhật ngược lại `ExpectedCare.ExpectedDate`. Theo quyết định `OD-1` đã chốt ngày 2026-11-25 (`§7`), `VerifyCareTaskCommandHandler` SHALL cập nhật `ExpectedCare.ExpectedDate = task.NextExpectedDate.Value` cho công việc `Recurring` ngay trong cùng transaction `Verify`; **phụ thuộc tuần tự sau khi `Issue #50` (`UC-058`) hoàn tất** (`GitHub Assignee: hhh10234`). |
| `.sdd/specs/feat-seasonal-care-plan-adjustment-api/SPEC.md` | Hình mẫu kiến trúc cho background worker chuẩn của repo (`SeasonalCarePlanEffectiveAdjustmentProcessor` — `JOB-04`): sử dụng `BackgroundService`, `TimeProvider`, `VietnamTime`, khóa phân tán Redis với cơ chế fallback an toàn về SQL, phân trang keyset cursor, giới hạn batch và thời gian chạy mỗi chu kỳ, chống rò rỉ dữ liệu nhạy cảm trong log, và bảo vệ `IsDocumentGenerationRun()`. |
| `.sdd/specs/feat-monitoring-reporting/SPEC.md` (`§3.6`, `§9.3`) | Đặc tả `UC-086` (`GET /api/notifications`, `POST /api/notifications/{id}/open`) và `RecordTypeWhitelist`. Mục `§9.3` (line 174) từng ghi nhận thiếu producer tạo `Notification` từ background jobs của FE-04; SPEC này lấp đúng khoảng trống đó cho `JOB-02` và `JOB-03`, đồng thời giữ nguyên 100% hợp đồng API và `RecordTypeWhitelist` của `UC-086` theo quyết định `OD-4` đã chốt. |

### 1.3. Phạm vi & Ngoài phạm vi
- **Trong phạm vi:**
  - Triển khai hai `BackgroundService` và các dịch vụ điều phối/truy vấn nội bộ trong `HQSCare.Infrastructure` (kèm các giao diện Application/Domain tối thiểu nếu cần thiết kế sạch và dễ unit test):
    1. `CareDueReminderJob` (`JOB-02`)
    2. `StageReviewReminderJob` (`JOB-03`)
  - Mở rộng cơ chế chống trùng bền vững ở tầng SQL cho bản ghi `Notification` sinh bởi background job (kèm EF Core configuration và migration cộng thêm an toàn cho dữ liệu hiện có).
  - Bổ sung đồng bộ `ExpectedCare.ExpectedDate = task.NextExpectedDate.Value` trong `VerifyCareTaskCommandHandler` (`GBR-52`, theo quyết định `OD-1` đã chốt, **phụ thuộc tuần tự sau khi `Issue #50` / `UC-058` hoàn tất**).
  - Đăng ký Dependency Injection trong `HQSCare.Infrastructure.DependencyInjection` và tắt mặc định trong test web host `CustomWebApplicationFactory` (tương tự `EnableSeasonalCarePlanProcessor`) để tích hợp chạy kiểm soát bằng cờ riêng và `FakeTimeProvider`.
- **Ngoài phạm vi:**
  - Không thay đổi endpoint hoặc DTO của `UC-086` (`GET /api/notifications`, `POST /api/notifications/{id}/open`), `OpenNotificationCommandHandler`, hay `RecordTypeWhitelist` (đã chốt tại `OD-4`).
  - Không gửi email, SMS, Web Push hay tích hợp dịch vụ nhắn tin ngoài hệ thống.
  - Không tự động tạo `CareTask`, không tự động chuyển `CropSeasonStage`, không sửa lịch `ExpectedCare` trong lúc job nhắc nhở chạy.
  - Không bao gồm `JOB-01` (nếu thuộc FE khác) hoặc các event notification phát sinh đồng bộ từ command handlers của FE-01..FE-06 (`UC-086` producer scope khác).

---

## 2. Actor, Ranh giới Hệ thống & Quyền dữ liệu

| Thành phần | Vai trò & Quy tắc |
| --- | --- |
| **Actor thực thi (`JOB-02`, `JOB-03`)** | Tiến trình nền nội bộ (`BackgroundService`, tương ứng khái niệm `ActorType.BackgroundJob` trong `GBR-07`). Không có HTTP controller, không nhận tham số từ request người dùng. |
| **Người nhận thông báo (`Recipient`)** | Duy nhất **`MemberOrchard.OwnerId`** (tài khoản `OrchardOwner` đang sở hữu hợp lệ của vườn chứa `CropSeason`). |
| **Các vai trò bị loại trừ** | `CooperativeRepresentative`, `TemporaryWorker`, `Admin` **KHÔNG** nhận thông báo nhắc chăm sóc vườn hoặc nhắc rà soát giai đoạn riêng tư của chủ vườn. |

- **Ràng buộc sở hữu và tính riêng tư (Enforced at Query & Write):**
  - Mỗi `Notification` chỉ được tạo khi `MemberOrchard.OwnerId` khác `null`, `User.IsActive == true` (`GBR-08`), `User.IsDeleted == false` (`GBR-11`), và `MemberOrchard.Status == OrchardStatus.Active`.
  - Việc kiểm tra quyền đọc khi người dùng mở thông báo (`POST /api/notifications/{id}/open`) tiếp tục đi qua `OpenNotificationCommandHandler` và `RecordDetailQueries` hiện có (`notification.UserId == currentUser.Id`, từ chối `Roles.CooperativeRepresentative`, xác minh `OwnerId == userId`), bảo đảm thông báo không bao giờ mở rộng quyền truy cập dữ liệu ngoài sở hữu của user.

---

## 3. Yêu cầu Chức năng (EARS) — `JOB-02` (`CareDueReminderJob`)

### 3.1. Điều kiện đủ tư cách của thực thể nguồn (`Eligibility Criteria`)
- **THE hệ thống SHALL** chỉ xem xét các bản ghi `ExpectedCare` thỏa mãn **đồng thời tất cả** các điều kiện sau tại thời điểm truy vấn:
  1. `CropSeasonStage.Status == CropSeasonStageStatus.Active` (`GBR-47`; loại bỏ hoàn toàn `NotStarted` và `Closed`).
  2. `CropSeason.Status == CropSeasonStatus.Active` (loại bỏ `CropSeasonStatus.Closed`).
  3. `MemberOrchard.Status == OrchardStatus.Active` (loại bỏ `OrchardStatus.Inactive`; lưu ý trong codebase thực tế, `MemberOrchard` chỉ dùng enum `Status`, không có thuộc tính `IsActive` hay `IsDeleted`).
  4. `MemberOrchard.OwnerId != null` VÀ `MemberOrchard.Owner != null && MemberOrchard.Owner.IsActive && !MemberOrchard.Owner.IsDeleted` (kiểm tra tường minh cả hai cờ trên `User` dù `UserConfiguration` đã có `HasQueryFilter(u => !u.IsDeleted)`).

### 3.2. Cửa sổ ngày nhắc nhở & Cơ chế chạy bù (`Due Window & Catch-up`)
- Định nghĩa **ngày chạy nghiệp vụ hiệu lực (`effectiveRunDate`)** theo giờ Việt Nam (`UTC+7`, chi tiết ở §5.1):
  - Từ `05:00:00 UTC+7` trở đi trong ngày `T`: `effectiveRunDate = T`.
  - Trước `05:00:00 UTC+7` trong ngày `T`: `effectiveRunDate = T.AddDays(-1)` (bảo đảm khởi động lại hệ thống vào rạng sáng trước `05:00` không phát sớm thông báo của ngày `T`, nhưng vẫn chạy bù được cho các ngày `<= T - 1` bị bỏ lỡ).
- Đối với `ExpectedCare` có ngày dự kiến là `E = ExpectedCare.ExpectedDate`:
  - Theo BMAD `JOB-02` ("khoảng 1 ngày trước khi Expected Care đến hạn"), ngày nhắc nhở lý tưởng là `E.AddDays(-1)`.
  - **WHEN** hệ thống thực thi một chu kỳ của `JOB-02` với `effectiveRunDate`, **THE hệ thống SHALL** chọn các `ExpectedCare` đủ điều kiện có **`E <= effectiveRunDate.AddDays(1)`** VÀ **`E >= effectiveRunDate.AddDays(-MaxCatchUpDays)`**, trong đó `MaxCatchUpDays` được cấu hình qua `ReminderJobsOptions` (`IOptions`) với giá trị mặc định **`7` ngày** (theo quyết định `OD-2`). Các mốc quá hạn hơn `MaxCatchUpDays` vẫn hiển thị ở dashboard `UC-083` và lịch `UC-051` nhưng không phát thông báo bù hàng loạt.
  - Nhờ điều kiện `E <= effectiveRunDate.AddDays(1)` kết hợp với khóa chống trùng gắn theo **`ExpectedCare.ExpectedDate` (`E`)** (không gắn theo `effectiveRunDate`):
    - Trường hợp chuẩn: Chạy lúc `05:00 UTC+7` ngày `E - 1` -> tạo đúng **1** thông báo.
    - Trường hợp trễ/chạy bù trong cửa sổ 7 ngày: Nếu hệ thống chết máy ngày `E - 1` và khởi động lại vào ngày `E` (hoặc sau đó tối đa `MaxCatchUpDays`) -> vẫn bắt kịp để nhắc, nhưng **không phát sinh thông báo thứ hai** nếu ngày `E - 1` đã phát thành công trước đó.
    - Trường hợp tạo mới sát ngày: Nếu `UC-048` (`ApplyCarePlan`) hoặc `UC-049` (`AdjustCarePlan`) đặt `ExpectedDate == todayVn` ngay trong ngày hôm nay -> vẫn được nhắc một lần trong lần quét hiện tại.

### 3.3. Ma trận ức chế dựa trên `CareTask` liên kết (`CareTask` Suppression Rules)
Mục tiêu nghiệp vụ: Nếu chủ vườn đã lên lịch, đang thực hiện, đã làm xong chờ nghiệm thu, hoặc đã hoàn thành dứt điểm công việc gắn với `ExpectedCare` đó (`CareTask.ExpectedCareId == expectedCare.Id`), thì **không làm phiền** bằng thông báo nhắc việc trùng lặp. Ngược lại, công việc bị hủy (`Cancelled`) hoặc công việc rời rạc không liên kết (`ExpectedCareId == null`) không được phép che mất lời nhắc của kế hoạch.

**THE hệ thống SHALL** áp dụng chính xác ma trận sau đối với tập tất cả `CareTask` có `task.ExpectedCareId == expectedCare.Id`:

| Trạng thái `CareTask` liên kết (`CareTaskStatus`) | `CareActionRecurrence.OneTime` | `CareActionRecurrence.Recurring` | Giải thích & Tham chiếu |
| --- | --- | --- | --- |
| Không có `CareTask` nào có `ExpectedCareId == expectedCare.Id` | **PHÁT thông báo** | **PHÁT thông báo** | Chủ vườn chưa tạo task thực hiện cho mốc kế hoạch này (kể cả khi có task khác trong cùng stage nhưng `ExpectedCareId == null`). |
| Có ít nhất một task `Scheduled` (1) | **ỨC CHẾ (Không phát)** | **ỨC CHẾ (Không phát)** | Công việc đã được chủ vườn lên lịch thực địa (`UC-051` Subsumption Rule). |
| Có ít nhất một task `InProgress` (2) | **ỨC CHẾ (Không phát)** | **ỨC CHẾ (Không phát)** | Công việc đang được chủ vườn hoặc thợ mùa vụ thực hiện. |
| Có ít nhất một task `Completed` (3) | **ỨC CHẾ (Không phát)** | **ỨC CHẾ (Không phát)** | Công việc đã làm xong, đang chờ chủ vườn xác minh (`UC-058`). |
| Chỉ có các task `Cancelled` (5) | **PHÁT thông báo** | **PHÁT thông báo** | `GBR-61`: Task bị hủy không được tính là đã làm; chủ vườn vẫn cần được nhắc xử lý mốc `ExpectedCare`. |
| Có task `Verified` (4) | **ỨC CHẾ**, *ngoại trừ khi có `CarePlanAdjustment` `Applied` với `NewOneTimeDate != null` & `AppliedAt > verifiedTask.VerifiedAt`* (`OD-3`) | **Đánh giá trên `ExpectedCare.ExpectedDate` đã được `VerifyCareTask` cập nhật sang `NextExpectedDate`** (`OD-1`, `GBR-52`) | Quy tắc đã được chốt chính thức tại `§7` (`OD-1` và `OD-3`). |

#### Quy tắc bắt buộc đối với `CareTaskStatus.Verified` (Đã chốt theo `OD-1` & `OD-3`):
1. **Đối với `CareActionRecurrence.OneTime` (`OD-3`):**
   - **THE hệ thống SHALL** ức chế nhắc việc nếu tồn tại bất kỳ `CareTask` liên kết (`ExpectedCareId == expectedCare.Id`) đạt `CareTaskStatus.Verified` (bao gồm cả trường hợp làm và xác minh sớm hơn `ExpectedCare.ExpectedDate`, tránh nhắc nhầm khi `ExecutionDate < ExpectedDate`).
   - **WHERE** tồn tại bản ghi `CarePlanAdjustment` gắn với `(TargetCropSeasonStageId == expectedCare.CropSeasonStageId, CareActionId == expectedCare.CareActionId)` thỏa đồng thời **`Status == CarePlanAdjustmentStatus.Applied && NewOneTimeDate != null && AppliedAt != null && AppliedAt > latestVerifiedTask.VerifiedAt`** (kiểm chứng tại `CarePlanAdjustment.cs:83-89`; lưu ý thực thể `ExpectedCare` kế thừa `BaseEntity` không có cột `UpdatedAt`), **THE hệ thống SHALL** không ức chế bởi lần `Verified` cũ đó mà cho phép `JOB-02` phát một thông báo mới cho mốc `NewOneTimeDate` vừa điều chỉnh (chặn trùng theo khóa `ExpectedDate` mới).
2. **Đối với `CareActionRecurrence.Recurring` (`OD-1`, `GBR-52`):**
   - Trong mã nguồn nền hiện tại (`CareTask.cs:1037–1042`, `VerifyCareTaskCommandHandler.cs:102–194`), `Verify` mới tính `CareTask.NextExpectedDate = baseDate.AddDays(CycleIntervalDays.Value)` trên `CareTask` mà chưa cập nhật ngược lại `ExpectedCare.ExpectedDate`.
   - Theo quyết định `OD-1` đã chốt, **`VerifyCareTaskCommandHandler` SHALL cập nhật `ExpectedCare.ExpectedDate = task.NextExpectedDate.Value` ngay trong cùng transaction `Verify` bất cứ khi nào `task.ExpectedCareId != null && careAction.Recurrence == CareActionRecurrence.Recurring && task.NextExpectedDate.HasValue`** (**phụ thuộc tuần tự sau khi `Issue #50` / `UC-058` `feat-care-task-execution-verification-api` hoàn tất**).
   - Hệ quả nhất quán cho `JOB-02`:
     - Vì `VerifyCareTask` đã đẩy `ExpectedCare.ExpectedDate` lên ngày chu kỳ kế tiếp `D_next` (lớn hơn ngày hoàn tất `baseDate`), nên ngay cả khi chủ vườn hoàn tất và xác minh sớm hơn `ExpectedDate` cũ, bản ghi `ExpectedCare` lập tức rời khỏi cửa sổ due hiện tại để không phát nhắc nhầm cho chu kỳ vừa xong.
     - Khi thời gian tiến tới `D_next - 1` (`05:00:00 UTC+7`), `ExpectedCare` chưa có task mới (`Scheduled`/`InProgress`/`Completed`) và bản ghi `Verified` của chu kỳ trước có `VerifiedBaseDate < ExpectedCare.ExpectedDate` (tức `NextExpectedDate <= ExpectedCare.ExpectedDate`), nên `JOB-02` tự động phát đúng **1** thông báo cho chu kỳ mới với khóa gắn `D_next`.

### 3.4. Tính bất biến của dữ liệu nguồn (`GBR-51`)
- **THE hệ thống SHALL** tuyệt đối không tạo `CareTask`, không sửa `ExpectedCare.ExpectedDate`, không sửa `CropSeasonStage`, và không sửa `CropSeason` trong quá trình chạy `JOB-02`.

---

## 4. Yêu cầu Chức năng (EARS) — `JOB-03` (`StageReviewReminderJob`)

### 4.1. Điều kiện đủ tư cách (`Eligibility Criteria`)
- **THE hệ thống SHALL** chỉ xem xét các `CropSeasonStage` thỏa mãn **đồng thời**:
  1. `CropSeasonStage.Status == CropSeasonStageStatus.Active`.
  2. `CropSeason.Status == CropSeasonStatus.Active`.
  3. `MemberOrchard.Status == OrchardStatus.Active`.
  4. `MemberOrchard.OwnerId != null` VÀ `MemberOrchard.Owner != null && MemberOrchard.Owner.IsActive && !MemberOrchard.Owner.IsDeleted`.

### 4.2. Tính toán `EffectiveReviewDate` (Xử lý chính xác `UC-050 Keep`)
- **Bằng chứng từ mã nguồn hiện tại (`CropSeason.cs:1296–1315`, `StageReview.cs:6–64`, `StageReviewConfiguration.cs:9–50`):**
  - Khi chủ vườn rà soát giai đoạn và chọn giữ nguyên (`StageReviewDecision.Keep`), Domain tạo một bản ghi `StageReview` mới với `Decision = StageReviewDecision.Keep`, `Reason` bắt buộc khác rỗng, và `NextReviewDate > ReviewDate` (được bảo vệ bởi SQL check constraint `CK_StageReviews_KeepRule`), nhưng **giữ nguyên thuộc tính `CropSeasonStage.ExpectedReviewDate` không thay đổi**. Lưu ý `StageReview` kế thừa `BaseEntity` (`StageReview.cs:6`) và không có thuộc tính hay shadow column `CreatedAt`.
- Do đó, **THE hệ thống SHALL** xác định ngày rà soát hiệu lực (`EffectiveReviewDate`) cho mỗi `CropSeasonStage` đang hoạt động bằng công thức sau:
  - Tìm bản ghi `StageReview` gắn với `CropSeasonStageId` có `Decision == StageReviewDecision.Keep` và `NextReviewDate != null` mới nhất (sắp xếp theo **`ReviewDate DESC, NextReviewDate DESC, Id DESC`** làm tie-breaker xác định; do ràng buộc `CK_StageReviews_KeepRule` bảo đảm `NextReviewDate > ReviewDate` và các lần gia hạn cùng ngày tiến về sau nên thứ tự này dịch được hoàn toàn sang SQL qua EF Core mà không cần thêm cột mới trên bảng `StageReviews`).
  - Nếu tồn tại bản ghi đó: `EffectiveReviewDate = latestKeepReview.NextReviewDate.Value`.
  - Nếu chưa từng có quyết định `Keep`: `EffectiveReviewDate = stage.ExpectedReviewDate`.

### 4.3. Cửa sổ kích hoạt & Catch-up cho `JOB-03`
- Theo BMAD `JOB-03` ("vào thời điểm dự kiến rà soát giai đoạn đang hoạt động"):
  - **WHEN** một chu kỳ `JOB-03` thực thi với `effectiveRunDate`, **THE hệ thống SHALL** phát thông báo cho các giai đoạn đủ điều kiện có **`EffectiveReviewDate <= effectiveRunDate`** VÀ **`EffectiveReviewDate >= effectiveRunDate.AddDays(-MaxCatchUpDays)`** (với `MaxCatchUpDays = 7` mặc định, cấu hình qua `ReminderJobsOptions`, theo quyết định `OD-2`).
  - Hệ quả đúng đắn trên mọi kịch bản vòng đời:
    - Chưa đến hạn (`EffectiveReviewDate > effectiveRunDate`): không phát.
    - Đúng ngày (`EffectiveReviewDate == effectiveRunDate` lúc `>= 05:00:00 UTC+7`): phát đúng 1 thông báo.
    - Chủ vườn chọn `UC-050 Keep` với `NextReviewDate = D2` sau khi đã nhận thông báo ở `D1`: `EffectiveReviewDate` chuyển thành `D2 > effectiveRunDate`, không phát lại cho `D1`, và khi đến ngày `D2` sẽ phát thông báo mới nhờ khóa chống trùng gắn `EffectiveReviewDate = D2`.
    - Chủ vườn chọn `UC-050 Keep` **trước** ngày `D1` với `NextReviewDate = D2 > D1`: `EffectiveReviewDate = D2`, nên vào ngày `D1` cũ sẽ **không** phát nhắc thừa nữa.
    - Chủ vườn chọn `UC-050 Transition`: stage cũ sang `Closed`, stage kế tiếp sang `Active` với `StageId` mới và `ExpectedReviewDate` riêng -> đánh giá độc lập hoàn toàn.

### 4.4. Tính bất biến của giai đoạn mùa vụ (`GBR-48`)
- **THE hệ thống SHALL** không bao giờ tự động chuyển trạng thái `CropSeasonStage`, không tự tạo `StageReview`, và không sửa `CropSeasonStage.ExpectedReviewDate` trong lúc chạy `JOB-03`.

---

## 5. Kiến trúc Lập lịch (`UTC+7`), Catch-up, Batching, Khóa Phân tán & Xử lý Lỗi

Kiến trúc thực thi của `CareDueReminderJob` và `StageReviewReminderJob` **SHALL** tuân theo cùng các chuẩn đã được kiểm chứng của `SeasonalCarePlanEffectiveAdjustmentProcessor` (`JOB-04`) trong `HQSCare.Infrastructure/BackgroundJobs/`:

### 5.1. Múi giờ Việt Nam (`UTC+7`), Lịch trình `05:00:00 UTC+7` & Logic đánh thức (`ComputeNextWakeDelay`)
- Mọi tính toán ngày nghiệp vụ **SHALL** dùng `TimeProvider` tiêm vào DI và múi giờ `VietnamTime.TimeZoneId` (`"Asia/Ho_Chi_Minh"`, UTC+7), tuân thủ `.rules/datetime.md`. Tuyệt đối không dùng `DateTime.Today` / `DateTimeOffset.Now`.
- Lưu trữ `Notification.CreatedAt` bằng `timeProvider.GetUtcNow()` (`DateTimeOffset` UTC).
- **Quy tắc xác định `effectiveRunDate`:**
  - `vnNow = TimeZoneInfo.ConvertTime(utcNow, vietnamTimeZone)`
  - `todayVn = DateOnly.FromDateTime(vnNow.DateTime)`
  - `effectiveRunDate = vnNow.TimeOfDay >= TimeSpan.FromHours(5) ? todayVn : todayVn.AddDays(-1)`
  - Giải thích ranh giới UTC: `05:00:00 UTC+7` của ngày `D` tương ứng chính xác với **`22:00:00 UTC` của ngày `D - 1`**. Vào `21:59:59 UTC` (`04:59:59 UTC+7`), `effectiveRunDate` vẫn là `D - 1`; sang `22:00:00 UTC` (`05:00:00 UTC+7`), `effectiveRunDate` nhảy sang `D`.
- **Chiến lược ngủ & đánh thức (Sleep / Wake Scheduling):**
  - Sau mỗi chu kỳ hoàn tất toàn bộ dữ liệu tồn đọng (`cursor == Guid.Empty`), worker tính mốc kế tiếp là **`05:00:00 UTC+7` sắp tới** (đặt mốc kích hoạt chuẩn tại đúng `05:00:00 UTC+7` để tương thích tự nhiên với các mốc kiểm thử chính xác `05:00:00`).
  - Nếu một chu kỳ chạm giới hạn `MaxNotificationsPerCycle` hoặc `MaxCycleRunTime` và vẫn còn dữ liệu tồn đọng (`cursor != Guid.Empty`), worker tiếp tục lượt quét nối tiếp sau khoảng nghỉ ngắn (`ContinuationDelay`, ví dụ `30 giây` hoặc `1 phút` cấu hình được qua `TimeProvider`) thay vì chờ tới `05:00` ngày hôm sau gây đói tài nguyên cho các vườn có `Id` lớn.
  - Trên các lượt khởi động (`ExecuteAsync` lần đầu): chạy ngay lượt kiểm tra ban đầu bằng `effectiveRunDate` hiện tại (bảo đảm catch-up tức thì nếu ứng dụng bật lên sau `05:00 UTC+7` hoặc sau sự cố downtime).
  - Bắt buộc kiểm tra `IsDocumentGenerationRun()` ở đầu `ExecuteAsync` để NSwag/OpenAPI CLI không kích hoạt background loop lúc build.

### 5.2. Phân lô có giới hạn (Bounded Batching), Keyset Cursor & Cô lập Lỗi (Fault Isolation)
- Mỗi job tách riêng Interface thực thi và khóa để dễ cô lập/kiểm thử:
  - `ICareDueReminderCycleExecutor` + `ICareDueReminderCoordinationLock` + `CareDueReminderJob`
  - `IStageReviewReminderCycleExecutor` + `IStageReviewReminderCoordinationLock` + `StageReviewReminderJob`
- **Thông số giới hạn mặc định (mirror `JOB-04`):**
  - `BatchSize = 50` bản ghi nguồn mỗi truy vấn keyset (`ORDER BY Entity.Id ASC`, điều kiện `Entity.Id > lastProcessedId`).
  - `MaxNotificationsPerCycle = 500` bản ghi được xử lý mỗi chu kỳ (khi vượt hoặc còn dữ liệu -> trả về `lastCompletedId` để chu kỳ nối tiếp chạy tiếp, khi đọc `< BatchSize` -> reset `Guid.Empty`).
  - `MaxCycleRunTime = TimeSpan.FromMinutes(5)` (kết hợp `CancellationTokenSource(MaxCycleRunTime, timeProvider)` liên kết với `stoppingToken`; nếu hết budget thời gian thì log `LogInformation` và dừng êm để nhường lượt sau, không coi là lỗi).
  - `LockTtl = TimeSpan.FromMinutes(10)` (> `MaxCycleRunTime` để lock không hết hạn giữa chừng khi chu kỳ hợp lệ vẫn đang chạy).
- **Cô lập phạm vi (`IServiceScopeFactory.CreateAsyncScope()`) và Fault Isolation:**
  - Mỗi item ứng viên (hoặc mỗi đơn vị lưu độc lập) thực thi lưu `Notification` trong phạm vi tách biệt (hoặc bắt ngoại lệ cấp item kèm `ChangeTracker.Clear()`), bảo đảm:
    1. Lỗi dữ liệu / timeout / ràng buộc SQL trên 1 `ExpectedCare` hay 1 `CropSeasonStage` **KHÔNG** làm rollback hay bỏ đói các vườn hợp lệ đứng sau trong batch hoặc các chu kỳ tiếp theo.
    2. Cursor chỉ tiến qua item vừa xử lý xong hoặc item lỗi sau khi đã ghi nhận thất bại an toàn (tránh kẹt vĩnh viễn ở đầu danh sách khi 1 bản ghi gặp lỗi lặp lại); nếu chu kỳ gặp lỗi hạ tầng SQL nghiêm trọng mất kết nối, kết thúc batch an toàn và để chu kỳ retry backoff sau (ví dụ `RetryBackoff = TimeSpan.FromMinutes(5)` hoặc `15 phút`).

### 5.3. Khóa phân tán Redis & Fallback an toàn xuống SQL
- Tái sử dụng mẫu `CoordinationLockLease` và Lua script xóa khóa kiểm tra token (`if redis.call('GET', KEYS[1]) == ARGV[1] then return redis.call('DEL', KEYS[1]) end return 0`):
  - Lock key prefix lấy từ `RedisOptions.KeyPrefix`:
    - `JOB-02`: `"{KeyPrefix}lock:reminder:care-due:processor"`
    - `JOB-03`: `"{KeyPrefix}lock:reminder:stage-review:processor"`
- **Hành vi khi giữ khóa / tranh chấp / sự cố Redis:**
  - `Acquired`: thực thi chu kỳ, nhả khóa khi xong qua `DisposeAsync()` (lỗi khi release được nuốt an toàn nhờ TTL tự hết hạn).
  - `NotAcquired`: một replica khác đang giữ khóa -> bỏ qua chu kỳ hiện tại mà không truy vấn DB.
  - Redis không cấu hình (`IConnectionMultiplexer == null`) hoặc lỗi kết nối Redis (`RedisException`, `TimeoutException`...): ghi log cảnh báo an toàn (không chứa connection string/exception raw message), trả về `CoordinationLockLease.FallbackProceed()` để hệ thống vẫn hoạt động bình thường dựa trên **rào chắn chống trùng bền vững ở tầng SQL** (§6.2).

### 5.4. Chú trọng Thiết kế Đồng bộ với Kiến trúc Clean / ArchitectureTests
- Kiểm tra đối chiếu với `HQSCare.ArchitectureTests/ArchitectureTests.cs`:
  - Toàn bộ class implementation tầng Infrastructure dùng `internal sealed` (ngoại trừ hai `BackgroundService` public nếu test hoặc DI host cần tham chiếu trực tiếp như `public sealed class SeasonalCarePlanEffectiveAdjustmentProcessor`).
  - Domain và Application không tham chiếu `EntityFrameworkCore` hay `StackExchange.Redis`.
  - Lớp `Error` chỉ đặt tại `HQSCare.Domain.Errors` (nếu có dùng `Error`).
  - Chuẩn NUnit & TimeProvider tuân thủ `.rules/datetime.md` và `.rules/nunit.md`.

---

## 6. Tương thích `UC-086` (`Notifications`), Chống trùng Bền vững SQL & Ghi log / Audit

### 6.1. Tương thích Hoàn toàn với `UC-086` (`OpenNotificationCommandHandler` & `RecordTypeWhitelist`)
Mỗi bản ghi `Notification` do `JOB-02` và `JOB-03` tạo ra thông qua `Notification.Create(...)` (hoặc overload nhận `deduplicationKey`) **SHALL** điền chính xác các trường sau để tương thích trực tiếp với `GET /api/notifications` và `POST /api/notifications/{id}/open`:

| Thuộc tính trên `Notification` | Giá trị cho `JOB-02` (`CareDueReminderJob`) | Giá trị cho `JOB-03` (`StageReviewReminderJob`) | Giới hạn & Ghi chú kiểm chứng từ mã nguồn |
| --- | --- | --- | --- |
| `UserId` | `memberOrchard.OwnerId.Value` | `memberOrchard.OwnerId.Value` | Kiểu `Guid`, FK tới `Users.Id` (`Cascade`). |
| `EventType` | `"CareDueReminder"` *(15 ký tự)* | `"StageReviewReminder"` *(19 ký tự)* | `varchar(50)` ASCII (`Notification.MaxEventTypeLength = 50`). Khớp phong cách PascalCase hiện có trong test (`"TaskDue"`, `"SeasonStarted"`). |
| `ReferenceRecordType` | `RecordTypeWhitelist.ExpectedCare` (`"ExpectedCare"`) | `RecordTypeWhitelist.CropSeason` (`"CropSeason"`) | Đã chốt theo `OD-4`: `JOB-03` dùng `"CropSeason"` để tương thích 100% với `RecordTypeWhitelist` (`RecordTypeWhitelist.cs:5-26`) và `feat-monitoring-reporting/SPEC.md` mà không làm phát sinh `"UnsupportedType"` như `"CropSeasonStage"`. |
| `ReferenceRecordId` | `expectedCare.Id` | `cropSeason.Id` | `Guid?`; đối với `JOB-03` trỏ về `CropSeason.Id` để `RecordDetailQueries.GetCropSeasonDetailAsync` trả `SafeCropSeasonDetailDto` hợp lệ. |
| `Content` | Plain-text tiếng Việt chuẩn (`OD-5`):<br>`"Nhắc nhở chăm sóc: Công việc \"{CareType}\" trong mùa vụ \"{SeasonName}\" (vùng {ZoneName}) dự kiến ngày {ExpectedDate:dd/MM/yyyy}. Vui lòng kiểm tra vườn và tạo công việc nếu cần."` | Plain-text tiếng Việt chuẩn (`OD-5`):<br>`"Nhắc nhở rà soát giai đoạn: Giai đoạn \"{StageName}\" của mùa vụ \"{SeasonName}\" (vùng {ZoneName}) đến hạn rà soát ngày {EffectiveReviewDate:dd/MM/yyyy}. Vui lòng đánh giá và xác nhận chuyển hoặc giữ giai đoạn."` | `nvarchar(1000)` (`Notification.MaxContentLength = 1000`). Nếu `ZoneName` trống, bỏ phần `(vùng ...)`; mọi chuỗi vượt 1000 ký tự được cắt gọn an toàn về `<= 1000` ký tự kết thúc bằng `"..."` trước khi gọi `Notification.Create`. |
| `IsRead` | `false` | `false` | Mặc định chưa đọc. |
| `CreatedAt` | `timeProvider.GetUtcNow()` | `timeProvider.GetUtcNow()` | `DateTimeOffset` chuẩn UTC. |

- **Kết quả xác nhận khi chủ vườn mở thông báo (`POST /api/notifications/{id}/open`):**
  - Với `JOB-02`: `TargetAvailability == "Available"`, `Target.RecordType == "ExpectedCare"`, `Target.Status == "Pending"`, `Target.Title == CareType`, `Target.ExpectedCare == SafeExpectedCareDetailDto(Id, CareType, ExpectedDate, StageName, CropSeasonId)`.
  - Với `JOB-03`: `TargetAvailability == "Available"`, `Target.RecordType == "CropSeason"`, `Target.Status == season.Status.ToString()`, `Target.Title == season.SeasonName`, `Target.CropSeason == SafeCropSeasonDetailDto(...)`.
  - Với người dùng khác hoặc `CooperativeRepresentative`: `GET /api/notifications` không thấy bản ghi; `POST /api/notifications/{id}/open` trả `404 Notification.NotFound` và không đổi `IsRead`.

### 6.2. Thiết kế Chống trùng Bền vững tại SQL (`Durable SQL Deduplication`)

#### Tại sao Khóa Chống trùng PHẢI chứa `(EventType, TargetEntityId, TargetScheduleDate)`?
1. **Do tái sử dụng `Id` trong `JOB-02`:** Một `ExpectedCare` giữ nguyên một `ExpectedCare.Id` duy nhất khi lịch lặp lại được cập nhật cho chu kỳ kế tiếp (`GBR-52`) hoặc khi chủ vườn điều chỉnh ngày bằng `UC-049` (`CropSeasonStage.UpdateExpectedCareDate`). Nếu khóa chỉ gồm `(EventType, ExpectedCare.Id)`, chủ vườn sẽ chỉ nhận được duy nhất 1 thông báo trong suốt cả giai đoạn mùa vụ và mất sạch thông báo ở mọi chu kỳ lặp sau hoặc sau `UC-049`.
2. **Do tái sử dụng `Id` trong `JOB-03`:** Khi chủ vườn chọn `UC-050 Keep`, `CropSeasonStage.Id` được giữ nguyên nhưng sinh ra `StageReview.NextReviewDate` mới. Nếu khóa chỉ gồm `(EventType, CropSeasonStage.Id)`, lần nhắc tiếp theo sau `Keep` sẽ bị chặn nhầm.
3. **Do chạy bù (catch-up) và chạy nhiều lần trong ngày:** Nếu khóa dùng ngày thực chạy (`effectiveRunDate`) thay cho ngày đích của lịch (`ExpectedCare.ExpectedDate` / `EffectiveReviewDate`), một job chạy bù vào ngày hôm sau khi bị lỡ ngày hôm trước (hoặc chạy nhầm lúc sửa cấu hình) sẽ tạo thành hai khóa khác nhau và gửi **trùng** thông báo.
4. **Chuỗi khóa chuẩn đề xuất (`Canonical Deduplication Key`):**
   - `JOB-02`: `$"JOB02:CareDue:{expectedCare.Id:N}:{expectedCare.ExpectedDate:yyyy-MM-dd}"` *(57 ký tự ASCII)*
   - `JOB-03`: `$"JOB03:StageReview:{stage.Id:N}:{effectiveReviewDate:yyyy-MM-dd}"` *(61 ký tự ASCII)*

#### So sánh hai kiến trúc lưu trữ khóa chống trùng
| Tiêu chí | Kiến trúc đề xuất: Thêm cột nullable `DeduplicationKey` kèm Filtered Unique Index trên bảng `Notifications` | Kiến trúc thay thế: Tạo bảng biên nhận tách biệt (`ReminderDispatchReceipts`) |
| --- | --- | --- |
| **Tính nguyên tử (Atomicity)** | **Tuyệt đối trong 1 lệnh `INSERT` duy nhất:** Thông báo và bằng chứng chống trùng cùng tồn tại hoặc cùng thất bại; không bao giờ có biên nhận mà thiếu thông báo hoặc ngược lại. | Cần transaction bao trùm 2 lệnh `INSERT` trên 2 bảng; phức tạp hơn khi cleanup hoặc rollback một phần. |
| **Tương thích dữ liệu & test hiện có** | Cột `DeduplicationKey` là **nullable** (`varchar(160)` NULL) kèm **Filtered Unique Index `UQ_Notifications_DeduplicationKey` với `WHERE [DeduplicationKey] IS NOT NULL`**: mọi `Notification.Create(...)` hiện hữu (chẳng hạn trong `NotificationsIntegrationTests`, thông báo sự kiện khác có `DeduplicationKey = null`) được insert tự do với số lượng `NULL` không giới hạn, không cần backfill và không làm vỡ test cũ. | Cũng tương thích test cũ vì bảng `Notifications` không đổi. |
| **Ảnh hưởng EF Core & Migration** | Một migration cộng thêm gọn nhẹ (1 `AddColumn` nullable + 1 `CreateIndex` filtered unique) trên `Notifications`. Cập nhật `Notification`, `NotificationConfiguration` và model snapshot. | Cần thêm entity Domain/Persistence mới, `DbSet`, `IEntityTypeConfiguration`, migration tạo bảng + index. |
| **Độ phức tạp truy vấn & dọn dẹp** | Chỉ 1 bảng `Notifications` (truy vấn kiểm tra trước bằng `AsNoTracking().AnyAsync(...)` hoặc để DB chặn ngay trên index khi race). Khi xóa user (`DeleteBehavior.Cascade`), khóa cũng tự động biến mất sạch sẽ. | Cần thêm chính sách cascade/cleanup riêng nếu xóa `User`/`Notification`. |

- **Kết luận đề xuất:** Áp dụng **Kiến trúc thêm cột `DeduplicationKey` (`MaxDeduplicationKeyLength = 160`, `varchar(160)`, `IsUnicode(false)`, nullable) trên `Notifications` kèm Filtered Unique Index `UQ_Notifications_DeduplicationKey` (`HasFilter("[DeduplicationKey] IS NOT NULL").IsUnique()`)**.
- **Mở rộng hàm khởi tạo Domain `Notification.Create(...)` (`Notification.cs:50–89`):**
  - Thêm thuộc tính `public string? DeduplicationKey { get; private set; }` và tham số tùy chọn cuối cùng `string? deduplicationKey = null` (có giá trị mặc định `null`) vào `Notification.Create(...)`.
  - Chuẩn hóa đầu vào: `string.IsNullOrWhiteSpace(deduplicationKey) ? null : deduplicationKey.Trim()`, kiểm tra độ dài tối đa `MaxDeduplicationKeyLength = 160` (ném `ArgumentException` nếu vượt quá).
  - Tham số mặc định `= null` giữ nguyên **100% tương thích nguồn và hành vi** cho tất cả lời gọi 5–6 tham số hiện có (bao gồm `NotificationsIntegrationTests.cs:69–70`, `96–97`, `153`, `177`, `206`, `239` và mọi producer tương lai không cần khóa chống trùng).

#### Xử lý xung đột đồng thời SQL (`2601` / `2627`) theo phạm vi hẹp
- Trước khi insert, worker có thể lọc sẵn các khóa đã tồn tại trong batch (giảm ngoại lệ không cần thiết ở đường thông thường).
- Trong trường hợp hai tiến trình chạy đồng thời (ví dụ Redis bị tắt hoặc hết hạn TTL giữa chừng) cùng cố insert một `DeduplicationKey` giống nhau:
  - Lớp executor của job **SHALL** bắt riêng `DbUpdateException` khi `InnerException is SqlException { Number: 2601 or 2627 } sqlEx` **VÀ** `sqlEx.Message.Contains("UQ_Notifications_DeduplicationKey", StringComparison.Ordinal)`.
  - Hành vi bắt hẹp này coi đó là kết quả **đã phát thành công ở worker thắng cuộc (Idempotent Deduplicated)**, tách/xóa trạng thái tracked `Notification` vừa lỗi khỏi `DbContext` (hoặc hủy bỏ scope riêng của item đó) để không làm nhiễm độc `ChangeTracker` đối với các item tiếp theo.
  - Mọi ngoại lệ SQL khác (FK 547, truncation, timeout, hoặc unique constraint khác) **không được nuốt nhầm** mà phải được xử lý như lỗi thật theo cơ chế fault isolation tại §5.2.
  - Không thay đổi các nhánh mapping unique index hiện có của `UnitOfWork.cs` dành cho API requests.

### 6.3. Chính sách Logging có Cấu trúc & Loại trừ `ChangeHistory`
- **Không ghi `ChangeHistory` cho `Notification` được tạo bởi `JOB-02` / `JOB-03`:**
  - Theo thực tế hiện hành của mã nguồn: `Notification` kế thừa `BaseEntity` (không phải `BaseAuditableEntity`), `NotificationConfiguration` không có shadow audit columns, và cả `OpenNotificationCommandHandler` lẫn `NotificationsIntegrationTests` đều không ghi `ChangeHistory` cho `Notification`. Khác với `JOB-04` (sửa đổi trạng thái nghiệp vụ của `CropSeason`, `ExpectedCare`, `CarePlanAdjustment` bắt buộc audit theo `GBR-46`), `JOB-02` và `JOB-03` chỉ phát thông báo đọc nhắc nhở nên **không** sinh bản ghi `ChangeHistory` để tránh phình to bảng audit vận hành.
- **Structured Logging (Serilog) An toàn & Không PII:**
  - Log ở mức `Information` tóm tắt chu kỳ: `JobName`, `EffectiveRunDate`, `EvaluatedCount`, `CreatedCount`, `DeduplicatedCount`, `SuppressedCount`, `SkippedCount`, `FailedCount`, `ElapsedMs`.
  - Log ở mức `Warning`/`Error` khi có sự cố: chỉ ghi tên job, mã lỗi an toàn hằng số (ví dụ `TransientTimeout`, `TransientDatabaseError`, `UnexpectedProcessingError`, `RedisCoordinationFallback`), và `Guid` thực thể (`ExpectedCareId`, `StageId`, `CropSeasonId`).
  - **CẤM TUYỆT ĐỐI trong log:** Không ghi `ex.Message` thô của SQL/Redis (tránh rò connection string/host), không ghi tên chủ vườn, email, số điện thoại, hoặc toàn văn `Notification.Content`.

---

## 7. Quyết định Thiết kế Đã Chốt bởi Người Dùng (Ratified Design Decisions — 2026-11-25)

Toàn bộ 5 quyết định thiết kế dưới đây đã được người dùng phê duyệt ngày **2026-11-25** (`GitHub Assignee: hhh10234`) và trở thành ràng buộc chuẩn hóa trong tài liệu này:

| Mã & Trạng thái | Vấn đề thiết kế | Quyết định đã chốt (`Ratified Choice`) | Cơ sở & Lưu ý phối hợp |
| --- | --- | --- | --- |
| **[x] `OD-1`** *(2026-11-25)* | Đồng bộ chuyển tiếp lịch định kỳ sau khi `VerifyCareTask` (`GBR-52`). | **Chốt `OD-1` (Cập nhật `ExpectedCare.ExpectedDate` trong `VerifyCareTaskCommandHandler`):** `VerifyCareTaskCommandHandler` SHALL cập nhật `ExpectedCare.ExpectedDate = task.NextExpectedDate.Value` ngay trong cùng transaction `Verify` khi `task.ExpectedCareId != null && careAction.Recurrence == CareActionRecurrence.Recurring && task.NextExpectedDate.HasValue`. | Giữ một nguồn chân lý duy nhất cho `JOB-02`, `UC-051`, `UC-083` và `UC-049`, xử lý chính xác cả trường hợp nghiệm thu sớm. **Phụ thuộc phối hợp tuần tự:** `VerifyCareTaskCommandHandler.cs` thuộc phạm vi luồng `UC-058` (`Issue #50` / `feat-care-task-execution-verification-api`) nên thay đổi này **phải phối hợp triển khai tuần tự sau khi `Issue #50` (`UC-058`) hoàn tất**. `UT-RMJ-015` và `IT-RMJ-006` kiểm chứng trực tiếp luồng này. |
| **[x] `OD-2`** *(2026-11-25)* | Giới hạn cửa sổ nhìn lại khi chạy bù sau downtime (`MaxCatchUpDays`). | **Chốt `OD-2` (Cửa sổ nhìn lại cấu hình, mặc định `7` ngày):** Giới hạn `E >= effectiveRunDate.AddDays(-MaxCatchUpDays)` (`JOB-02`) và `EffectiveReviewDate >= effectiveRunDate.AddDays(-MaxCatchUpDays)` (`JOB-03`), mặc định `MaxCatchUpDays = 7` qua `ReminderJobsOptions` (`IOptions`). | Ngăn bùng nổ thông báo quá khứ (notification storm) sau kỳ bảo trì dài hoặc khi bật job trên dữ liệu lịch sử cũ, vẫn bảo đảm phục hồi đầy đủ sự cố gián đoạn trong tuần gần nhất. |
| **[x] `OD-3`** *(2026-11-25)* | Ức chế đối với `OneTime` `ExpectedCare` đã `Verified` khi về sau có điều chỉnh `UC-049`. | **Chốt `OD-3` (Ức chế sau `Verified`, mở lại nếu có `CarePlanAdjustment` `Applied` mới hơn):** Mọi `CareTask` `Verified` gắn với `OneTime` `ExpectedCare` đều ức chế nhắc việc (kể cả làm sớm), **trừ khi** tồn tại `CarePlanAdjustment` khớp `(TargetCropSeasonStageId, CareActionId)` có `Status == CarePlanAdjustmentStatus.Applied && NewOneTimeDate != null && AppliedAt != null && AppliedAt > latestVerifiedTask.VerifiedAt`. | Chặn tuyệt đối nhắc nhầm khi người dùng làm sớm, đồng thời vẫn nhắc lại đúng một lần nếu chủ vườn chủ động dời mốc `OneTime` sau khi đã nghiệm thu (`CarePlanAdjustment.cs:83-89`, không giả định cột `UpdatedAt` trên `ExpectedCare`). Bao phủ bởi `UT-RMJ-025` và `IT-RMJ-019`. |
| **[x] `OD-4`** *(2026-11-25)* | `ReferenceRecordType` cho `JOB-03` trong `UC-086`. | **Chốt `OD-4` (Dùng `RecordTypeWhitelist.CropSeason`):** Đặt `ReferenceRecordType = "CropSeason"`, `ReferenceRecordId = cropSeason.Id`, và ghi rõ tên giai đoạn + `EffectiveReviewDate` trong `Notification.Content`. | Tương thích tức thì 100% với `OpenNotificationCommandHandler` (`Available`, `SafeCropSeasonDetailDto`) và giữ nguyên không thay đổi `feat-monitoring-reporting/SPEC.md` hay `RecordTypeWhitelist`. |
| **[x] `OD-5`** *(2026-11-25)* | Ngôn ngữ và template của `Notification.Content`. | **Chốt `OD-5` (Plain-text tiếng Việt chuẩn, ngày `dd/MM/yyyy`):** Áp dụng hai mẫu câu tiếng Việt nêu tại `§6.1` với cắt gọn an toàn về `<= 1000` ký tự. | Hiển thị trực tiếp cho chủ vườn Việt Nam trong `GET /api/notifications`, tương thích cấu trúc plain-text sẵn có của `UC-086`. |

---

## 8. Tiêu chí Nghiệm thu Kiểm chứng được (`Not Run / UNVERIFIED — Chưa kiểm chứng thực thi`)

> **Trạng thái kiểm chứng:** Tất cả tiêu chí nghiệm thu dưới đây đều ở trạng thái **`[ ] Not Run / UNVERIFIED`**. Chưa có mã nguồn, migration hoặc kết quả NUnit/SQL/runtime được xác nhận từ bản đặc tả thiết kế này.

- [ ] `CareDueReminderJob` (`JOB-02`) và `StageReviewReminderJob` (`JOB-03`) kế thừa `BackgroundService`, có bảo vệ `IsDocumentGenerationRun()`, không chạy khi sinh OpenAPI, và đăng ký đầy đủ trong `Infrastructure/DependencyInjection.cs` (tắt mặc định trong `CustomWebApplicationFactory` trừ khi bật cờ test).
- [ ] Mọi tính toán lịch và cửa sổ ngày thực hiện qua `TimeProvider` + `VietnamTime` (`Asia/Ho_Chi_Minh`, `UTC+7`), chuyển đúng ngày tại ranh giới `05:00:00 UTC+7` (`22:00:00 UTC` ngày hôm trước), hỗ trợ chạy bù không trùng lặp trong cửa sổ `MaxCatchUpDays = 7` mặc định (`ReminderJobsOptions`).
- [ ] `JOB-02` và `JOB-03` chỉ xử lý bản ghi thuộc `MemberOrchard.Status == OrchardStatus.Active`, `OwnerId != null`, `Owner.IsActive && !Owner.IsDeleted`, `CropSeason.Status == CropSeasonStatus.Active`, và `CropSeasonStage.Status == CropSeasonStageStatus.Active`.
- [ ] `JOB-02` ức chế chính xác khi tồn tại `CareTask` (`ExpectedCareId == expectedCare.Id`) ở trạng thái `Scheduled`, `InProgress`, hoặc `Completed`; **không** ức chế với task `Cancelled` (`GBR-61`) hoặc task không liên kết (`ExpectedCareId == null`); với `OneTime` `Verified` ức chế trừ khi có `CarePlanAdjustment` `Applied` (`NewOneTimeDate != null`, `AppliedAt > VerifiedAt`); với `Recurring` cập nhật `ExpectedCare.ExpectedDate = task.NextExpectedDate.Value` ngay trong transaction của `VerifyCareTaskCommandHandler` (`OD-1`, `GBR-52`, phối hợp tuần tự sau khi `Issue #50` / `UC-058` hoàn tất).
- [ ] `JOB-03` tính `EffectiveReviewDate` dựa trên `StageReview.NextReviewDate` của bản ghi `StageReviewDecision.Keep` mới nhất theo thứ tự `ReviewDate DESC, NextReviewDate DESC, Id DESC` (fallback về `CropSeasonStage.ExpectedReviewDate` nếu chưa có `Keep`).
- [ ] Cả hai job tuyệt đối không tạo `CareTask` (`GBR-51`), không tự chuyển giai đoạn (`GBR-48`), và không ghi thừa `ChangeHistory` cho thao tác tạo `Notification`.
- [ ] `Notification` sinh ra có `EventType` (`<= 50` ký tự), `Content` theo mẫu tiếng Việt `dd/MM/yyyy` (`<= 1000` ký tự, cắt gọn an toàn, chứa tên giai đoạn & ngày cho `JOB-03`), `ReferenceRecordType = "ExpectedCare"` (`JOB-02`) và `"CropSeason"` (`JOB-03`), mở được thành công qua `POST /api/notifications/{id}/open` (`TargetAvailability == "Available"`) cho chủ vườn và bị từ chối `404` đối với người dùng khác / `CooperativeRepresentative`.
- [ ] Cột `DeduplicationKey` nullable (`Notification.Create(..., string? deduplicationKey = null)`) kèm Filtered Unique Index `UQ_Notifications_DeduplicationKey` (`WHERE [DeduplicationKey] IS NOT NULL`) chặn 100% bản ghi trùng khi chạy lại hoặc hai replica đua nhau; bắt hẹp SQL error `2601`/`2627` trên đúng tên index này một cách idempotent mà không ảnh hưởng các `Notification` ad-hoc có `DeduplicationKey = null`.
- [ ] Cơ chế khóa phân tán Redis dùng Lua release an toàn, trả về `FallbackProceed()` khi Redis không sẵn có hoặc lỗi, phân lô keyset bounded không bỏ đói các vườn đứng sau, và cô lập lỗi cấp item không làm rớt các vườn hợp lệ; log hoàn toàn không chứa PII hay chuỗi bí mật.
- [ ] Toàn bộ bộ test mới (`25` Unit `UT-RMJ-001..025` + `19` Integration `IT-RMJ-001..019` theo danh mục kiểm thử `.test/fe03-fe04/Reminder-Jobs`) và `HQSCare.ArchitectureTests` biên dịch 0 lỗi, 0 warning và PASS sau lần chỉnh sửa cuối cùng.
