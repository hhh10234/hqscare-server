# API Specification Draft — UC-049: Điều Chỉnh Kế Hoạch Chăm Sóc Mùa Vụ & BMAD JOB-04

> **Version:** 1.1.0
> Người dùng duyệt D-09 ngày 23/12/2026 theo Shadow Plan #99. Bảo toàn Pending cũ, kiểm duyệt ngoại lệ và audit của người gửi cùng JOB-04.
> **Status:** APPROVED — người dùng duyệt trực tiếp ngày 2026-11-17; bản local chuẩn, chưa phải publication/backend deployment  
> **Scope:** Application & Api Layer (REST API) + Infrastructure Background Processor (BMAD JOB-04, GBR-47)  
> **Baseline:** `85f8e45d506ff0ec155bc5fad26570dbc0ffc71a` (remote `develop`)  
> **Issue:** [Issue #47](https://github.com/hhh10234/hqscare-server/issues/47) (OPEN, enhancement, assignee: `hhh10234`)  
> **Reference Specs:** `.sdd/specs/feat-crop-season/SPEC.md` (Domain/Persistence baseline), BMAD `JOB-04`, `GBR-45`, `GBR-46`, `GBR-47`, `GBR-52`, `GBR-61`

---

## 1. Bối Cảnh Nghiệp Vụ & Quyết Định Nền Tảng

### 1.1. Quyết định đã có nguồn & Người dùng đã phê duyệt
1. **Thuật toán sinh lịch mùa vụ (`feat-crop-season` SPEC Mục 9 — Phê duyệt ngày 2026-10-23):**
   - **Q1:** Mốc dự kiến đầu tiên phát sinh ngay ngày bắt đầu giai đoạn (`activeStage.StartDate`), không cộng dồn chu kỳ `CycleIntervalDays`.
   - **Q2:** Điểm neo khi đổi chu kỳ là ngày nghiệm thu thực tế gần nhất `lastTaskVerifiedDate + NewCycleIntervalDays`.
   - **Q2a:** Khi chưa có task nghiệm thu nào trong giai đoạn active, giữ nguyên mốc đầu tại `activeStage.StartDate`.
   - **Q2b:** Mốc tính lại trước `EffectiveDate` giữ nguyên để thể hiện quá hạn/đến hạn, tuyệt đối không chặn (clamp) tại `EffectiveDate`.
   - **Q3:** Chân trời lập lịch duy trì đúng 01 mốc kế tiếp (`Rolling Single Next Expected Date`).
   - **Q4:** Mốc ngày cho hành động một lần (`OneTime`) do chủ vườn nhập khi kích hoạt giai đoạn.
   - **GBR-45, GBR-46, GBR-52, GBR-61:** Bảo toàn baseline quy trình mẫu và lịch sử các lần điều chỉnh; task bị `Cancelled` không tính là đã hoàn thành và không reset chu kỳ.
2. **Quyết định về Bộ xử lý nền (Người dùng phê duyệt ngày 2026-11-17 per BMAD JOB-04 & GBR-47):**
   - Điều chỉnh có hiệu lực tương lai (`EffectiveDate > todayVn`) được tự động áp dụng bởi Background Processor (JOB-04) khi đến hạn, không phụ thuộc vào thao tác GET thủ công hay trigger của các use case khác.
3. **Quyết định về Mốc neo nghiệm thu (Người dùng phê duyệt ngày 2026-11-17):**
   - Cả API apply-now và Background Worker apply-due đều đọc **lần nghiệm thu hợp lệ mới nhất của đúng season/targetStage/ExpectedCare/action tại thời điểm giao dịch áp dụng thực tế** (loại bỏ hoàn toàn cutoff `VerifiedDate <= EffectiveDate`).
   - Timestamp UTC được chuyển sang ngày Việt Nam (`Asia/Ho_Chi_Minh`) sau khi materialize từ DB; mốc neo thực tế và kết quả tính toán được lưu bền vững vào receipt SQL (`AppliedAt`, `AppliedExpectedDate`, `AnchorVerifiedDate`), khi đã `Applied` thì không recompute/replay lại.
4. **Quyết định về Hỗ trợ Hành động OneTime (Người dùng phê duyệt ngày 2026-11-17):**
   - Hỗ trợ đầy đủ điều chỉnh cả hành động định kỳ (`Recurring`), hành động một lần (`OneTime`) và điều chỉnh hướng dẫn kỹ thuật (`Instructions-only`). Không thu hẹp phạm vi chỉ hỗ trợ Recurring.
5. **Quyết định về `OriginalRule` (Navigator phê duyệt thiết kế ngày 2026-11-17):**
   - `OriginalRule` là bản chụp (snapshot) quy tắc có hiệu lực trước đó do server tự động quan sát tại thời điểm tiếp nhận yêu cầu, không cho phép client tự nhập. Khi chèn một điều chỉnh pending vào giữa chuỗi, không viết lại `OriginalRule` của các bản ghi đã tạo trước đó.
6. **Quy tắc Kiểm toán & Kiến trúc (ADR-001, ADR-001b, ADR-010, ADR-014, ADR-021):**
   - Kiểm toán tự động từ worker: `ActorType.BackgroundJob`, `ChangedBy = null` (tuân thủ ràng buộc `CK_ChangeHistories_ActorType` và `ChangeHistory.Create` L111–113).
   - Kiểm toán thủ công từ API: `ActorType.User`, `ChangedBy = currentUser.Id`.
   - Concurrency trên aggregate root cha `CropSeason` được quản lý qua abstraction `SetOriginalRowVersion` trong repository tại Infrastructure layer, không rò rỉ EF Core vào Application.

### 1.2. Quyết định Nghiệp vụ Đã Chốt (Closed Scenarios per UC-049 & Navigator)
- **OPEN-1 (Ranh giới điều chỉnh OneTime đối với các CareTask đã phát sinh): ĐÃ ĐÓNG per UC-049 alt 6.1 & GBR-50.**
  - Điều chỉnh kế hoạch mùa vụ (`UC-049`) chỉ cập nhật mốc ngày dự kiến `ExpectedCare.ExpectedDate` và lưu vết quy tắc điều chỉnh.
  - Tuyệt đối không tự động thay đổi các nhiệm vụ `CareTask` đã phát sinh (kể cả ở trạng thái `Scheduled`, `Completed` hay `Verified`), không tự động đổi `ExecutionDate`, và không từ chối điều chỉnh OneTime chỉ vì đã có task thực địa. Việc điều phối lại task cụ thể thuộc về use case quản lý công việc thực địa (`UC-054`).
- **OPEN-2 (Quy tắc `OriginalRule` snapshot): ĐÃ ĐÓNG per Navigator Decision.**
  - `OriginalRule` là bản chụp (snapshot) quy tắc có hiệu lực trước đó do server tự động quan sát tại thời điểm tiếp nhận yêu cầu từ quy tắc của điều chỉnh liền trước (hoặc baseline nếu chưa có).
  - Không viết lại lịch sử (no history rewriting) của các bản ghi đã tạo khi chèn pending vào giữa chuỗi.

---

## 2. Đặc Tả Giao Diện Lập Trình (REST API Endpoints)

### 2.1. Endpoint Ghi: Điều chỉnh kế hoạch chăm sóc (Adjustment Command)
- **Method & Path:** `POST /api/crop-seasons/{id}/care-plan/adjustments`
- **Mô tả:** Chủ vườn nộp yêu cầu điều chỉnh quy tắc chăm sóc cho một hành động (Recurring, OneTime, hoặc Instructions-only) trong mùa vụ thực tế.
- **Xác thực & Phân quyền:**
  - Yêu cầu Bearer JWT token hợp lệ của tài khoản có vai trò `OrchardOwner`.
  - Kiểm tra quyền sở hữu: `season.Zone.MemberOrchard.OwnerId == currentUser.Id`. Nếu không khớp hoặc không tìm thấy mùa vụ, trả về **404 ProblemDetails** (`CropSeasonErrors.NotFound`), che giấu hoàn toàn sự tồn tại của tài nguyên (ADR-014).
- **Request Headers:**
  - `Authorization: Bearer <jwt_token>` (bắt buộc)
  - `Content-Type: application/json`
- **Request Body JSON (`AdjustCarePlanRequestDto`):**
  ```json
  {
    "careActionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "adjustedRule": "Tưới nước định kỳ 3 ngày/lần vào sáng sớm",
    "reason": "Thời tiết nắng nóng kéo dài, đất khô nhanh cần tăng tần suất tưới",
    "effectiveDate": "2026-11-20",
    "newCycleIntervalDays": 3,
    "newOneTimeDate": null,
    "rowVersion": "AAAAAAAAB9M="
  }
  ```
- **Ma trận Kiểm tra Tính Hợp lệ Đầu vào (Input Validation Matrix per ADR-016):**

| Hình Thức Lặp (CareActionRecurrence) | `newCycleIntervalDays` | `newOneTimeDate` | `adjustedRule` | Quy Tắc Kiểm Tra & Ràng Buộc |
| --- | --- | --- | --- | --- |
| **Recurring (Đổi Chu Kỳ)** | Bắt buộc `> 0` | Phải là `null` | Bắt buộc (1–500 ký tự) | `newCycleIntervalDays` là số nguyên dương; `newOneTimeDate` phải null nếu là hành động recurring (`CropSeasonValidationCodes.OneTimeDateMustBeNullForRecurring`). |
| **OneTime (Đổi Ngày Thực Hiện)** | Phải là `null` | Bắt buộc có giá trị | Bắt buộc (1–500 ký tự) | `newCycleIntervalDays` phải null; `newOneTimeDate` phải thỏa mãn: `>= activeStage.StartDate` và `<= season.EndDate` (nếu `EndDate` có giá trị) (`CropSeasonValidationCodes.InvalidOneTimeDate`). Không áp đặt trần `ExpectedReviewDate` (vì review date chỉ là mốc nhắc rà soát, không phải giới hạn cứng). |
| **Instructions-only (Chỉ Đổi Hướng Dẫn)** | `null` | `null` | Bắt buộc (1–500 ký tự) | Áp dụng cho cả Recurring và OneTime; giữ nguyên mốc ngày `ExpectedCare.ExpectedDate` hiện hành; chỉ cập nhật nội dung quy tắc `adjustedRule` và lưu vết kiểm toán. |

- **Các trường chung:**
  - `careActionId`: Bắt buộc, không được rỗng (`CropSeasonValidationCodes.CareActionIdRequired`).
  - `reason`: Bắt buộc, chuỗi không rỗng, tối đa 500 ký tự (`CropSeasonValidationCodes.AdjustmentReasonRequired`, `AdjustmentReasonTooLong`).
  - `effectiveDate` có thể bỏ qua hoặc null để dùng hôm nay giờ Việt Nam. Kiểm ngày trong vụ kể cả hai biên, bỏ biên cuối nếu chưa có. Ngoài vụ trả 400. Ngày tương lai hợp lệ tạo Pending chờ JOB-04.
  - `rowVersion`: Bắt buộc, phải là chuỗi Base64 hợp lệ đại diện 8 byte concurrency token (`CropSeasonValidationCodes.RowVersionRequired`, `RowVersionInvalidFormat`).
  - Pending chưa bị từ chối cùng ngày trên cùng target chặn ghi trùng với `CropSeason.AdjustmentAlreadyExistsForDate` (400). Sau Applied có thể điều chỉnh cùng ngày với rowVersion mới, giữ từng biên nhận.
- **Response Headers:** `Content-Type: application/json`
- **Response Body JSON (200 OK — `AdjustCarePlanResponseDto`):**
  ```json
  {
    "adjustmentId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
    "cropSeasonId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
    "careActionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "targetStageId": "5f3c9210-9a2b-4221-a123-8b7a6c9d0e1f",
    "originalRule": "Tưới nước định kỳ 7 ngày/lần",
    "adjustedRule": "Tưới nước định kỳ 3 ngày/lần vào sáng sớm",
    "reason": "Thời tiết nắng nóng kéo dài, đất khô nhanh cần tăng tần suất tưới",
    "effectiveDate": "2026-11-20",
    "newCycleIntervalDays": 3,
    "newOneTimeDate": null,
    "status": "Applied",
    "appliedAt": "2026-11-20T07:15:30.1234567+00:00",
    "appliedExpectedDate": "2026-11-18",
    "anchorVerifiedDate": "2026-11-15",
    "newRowVersion": "AAAAAAAAB9Q="
  }
  ```
- **Xử lý Lỗi (Error Contract per ADR-003, RFC 9457):**
  - `400 Bad Request`: Vi phạm validation dữ liệu đầu vào hoặc trùng Pending cùng ngày; mùa vụ không Active dùng mã `CropSeason.SeasonNotActive` (Error.Validation trong source hiện hành).
  - `404 Not Found`: Không tìm thấy mùa vụ, hoặc mùa vụ không thuộc sở hữu của caller (`CropSeasonErrors.NotFound`); mùa vụ chưa gán quy trình (`CropSeason.NoCarePlan`, đề xuất cho read/API mới); action không có trong kế hoạch/giai đoạn active dùng `CropSeason.CareActionNotFound` (Error.NotFound trong source hiện hành).
  - `409 Conflict`:
    - `Common.ConcurrencyConflict`: Mismatch concurrency token `RowVersion` trên entity `CropSeason`.
    - `CropSeason.BackdatedAdjustmentConflict`: Ngày hiệu lực nhỏ hơn hoặc bằng một điều chỉnh đã `Applied` trên cùng target stage và action.
    - `CropSeason.AdjustmentChainBlocked`: Hàng đợi pending của target đang bị chặn bởi một điều chỉnh ở trạng thái `Failed`.
    - `CropSeason.AdjustmentBacklogPending`: Số lượng pending cũ hơn vượt quá hạn mức xả nguyên tử (> 50 items), yêu cầu chờ worker quét xử lý.

---

### 2.2. Endpoint Đọc: Tổng quan kế hoạch chăm sóc mùa vụ (Care Plan Overview)
- **Method & Path:** `GET /api/crop-seasons/{id}/care-plan`
- **Mô tả:** Cung cấp thông tin tổng quan kế hoạch chăm sóc của mùa vụ đang hoạt động, danh sách các mốc chăm sóc dự kiến trong giai đoạn active (Bounded Pure Read-Only).
- **Xác thực & Phân quyền:** Yêu cầu Bearer token chủ vườn, kiểm tra quyền sở hữu (404 nếu không khớp per ADR-014).
- **Hành vi thuần đọc (Pure Read-Only):** Tuyệt đối không thay đổi trạng thái cơ sở dữ liệu, không gọi `SaveChangesAsync`, không bump `RowVersion`, không tạo audit log.
- **Giới hạn số lượng (Hard Limit):** Giới hạn tối đa 200 mốc `ExpectedCare`. Nếu vượt quá 200 mốc (bất thường), API trả về `409 Conflict` (`CropSeason.CarePlanReadLimitExceeded`), tuyệt đối không cắt xén dữ liệu ngầm (silent truncation).
- **Response Body JSON (200 OK — `SeasonalCarePlanDetailDto`):**
  ```json
  {
    "cropSeasonId": "9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d",
    "seasonName": "Vụ Mùa Bưởi Năm Roi 2026",
    "seasonStatus": "Active",
    "appliedLifecycleVersion": 1,
    "createdDate": "2026-10-01",
    "activeStage": {
      "stageId": "5f3c9210-9a2b-4221-a123-8b7a6c9d0e1f",
      "stageName": "Phát triển lộc xuân",
      "startDate": "2026-10-01",
      "expectedReviewDate": "2026-12-15"
    },
    "expectedCares": [
      {
        "expectedCareId": "1a2b3c4d-5e6f-7a8b-9c0d-1e2f3a4b5c6d",
        "careActionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "actionName": "Tưới nước",
        "actionType": "Recurring",
        "expectedDate": "2026-11-18",
        "cycleIntervalDays": 3,
        "isOverdue": false
      }
    ],
    "rowVersion": "AAAAAAAAB9Q="
  }
  ```

---

### 2.3. Endpoint Đọc: Lịch sử điều chỉnh kế hoạch mùa vụ (Adjustments History)
- **Method & Path:** `GET /api/crop-seasons/{id}/care-plan/adjustments`
- **Mô tả:** Truy vấn danh sách lịch sử các lần điều chỉnh quy tắc chăm sóc của mùa vụ, hỗ trợ phân trang theo con trỏ (Keyset Cursor Pagination).
- **Query Parameters:**
  - `limit`: Số bản ghi mỗi trang (mặc định 20, tối đa 50). Nếu truyền `limit <= 0` hoặc `limit > 50`, trả về `400 Bad Request`.
  - `cursor`: Chuỗi Base64 opaque token mã hóa `(EffectiveDate, Id)` của bản ghi cuối cùng của trang trước.
- **Nguyên tắc Sắp xếp:** `ORDER BY EffectiveDate DESC, Id DESC` (luôn hiển thị các điều chỉnh mới nhất trước).
- **Response Body JSON (200 OK — `PagedAdjustmentsDto`):**
  ```json
  {
    "items": [
      {
        "adjustmentId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
        "careActionId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
        "targetStageId": "5f3c9210-9a2b-4221-a123-8b7a6c9d0e1f",
        "originalRule": "Tưới nước định kỳ 7 ngày/lần",
        "adjustedRule": "Tưới nước định kỳ 3 ngày/lần vào sáng sớm",
        "reason": "Thời tiết nắng nóng kéo dài, đất khô nhanh cần tăng tần suất tưới",
        "effectiveDate": "2026-11-20",
        "newCycleIntervalDays": 3,
        "newOneTimeDate": null,
        "status": "Applied",
        "appliedAt": "2026-11-20T07:15:30.1234567+00:00",
        "appliedExpectedDate": "2026-11-18",
        "anchorVerifiedDate": "2026-11-15",
        "createdAt": "2026-11-17T08:30:00.0000000+00:00"
      }
    ],
    "nextCursor": null,
    "hasMore": false
  }
  ```
  *(Lưu ý: Khi `hasMore` là `false`, `nextCursor` luôn là `null` theo đúng hợp đồng phân trang).*

---

## 3. Quy Tắc Lập Lịch, Chuỗi Tuần Tự & Xả Hàng Đợi Nguyên Tử

### 3.1. Chuỗi điều chỉnh tuần tự theo mục tiêu (Target Chronological Chain)
- **Định danh mục tiêu (Target Scope):** Mỗi chuỗi điều chỉnh được xác định duy nhất bởi bộ ba:
  `Target = (CropSeasonId, TargetCropSeasonStageId, CareActionId)`.
- **Thứ tự thực thi:** Bất kỳ thao tác áp dụng nào (do API hoặc Background Worker thực hiện) đều phải tuân thủ nghiêm ngặt theo thứ tự thời gian:
  `ORDER BY EffectiveDate ASC, Id ASC`.

### 3.2. Kiểm tra Độc lập Bản ghi Lỗi (Independent Check for Blocking Failed Predecessor)
- Trước khi nộp hoặc xả chuỗi pending, hệ thống **bắt buộc kiểm tra độc lập** xem có bản ghi nào trên cùng `Target` đang ở trạng thái `Failed` hay không:
  ```csharp
  var hasBlockingFailed = await context.CarePlanAdjustments
      .AnyAsync(a => a.SeasonalCarePlan.CropSeasonId == season.Id
                  && a.TargetCropSeasonStageId == targetStageId
                  && a.CareActionId == careActionId
                  && a.Status == CarePlanAdjustmentStatus.Failed
                  && a.EffectiveDate <= request.EffectiveDate, ct);

  if (hasBlockingFailed)
  {
      return Result.Failure(CropSeasonErrors.AdjustmentChainBlocked);
  }
  ```
- Nếu có bản ghi `Failed` phía trước, toàn bộ chuỗi bị chặn (chặn áp dụng các adjustment mới hơn) nhằm bảo vệ tính toàn vẹn và ngăn ngừa việc đè rule sai lệch lên dữ liệu sản xuất.

### 3.3. Xả hàng đợi nguyên tử tại API (Atomic Drain on Apply-Now)
- Khi chủ vườn gọi `POST /adjustments` với `effectiveDate <= todayVn`:
- Handler tìm các điều chỉnh cũ hơn đang ở trạng thái `Pending` (`EffectiveDate < effectiveDate`):
  - Nếu số lượng pending cũ hơn `> 50`: Trả về `409 Conflict` (`CropSeason.AdjustmentBacklogPending`), không thực hiện xả để tránh nghẽn giao dịch.
  - Nếu số lượng `<= 50`: Handler nạp và áp dụng tuần tự từng pending adjustment cũ hơn theo `EffectiveDate ASC, Id ASC`, cập nhật mốc `ExpectedCare` và lưu biên nhận `Status = Applied` trong **cùng một transaction UoW** trước khi áp dụng adjustment hiện tại.
  - Nếu bất kỳ bước nào thất bại: Toàn bộ transaction bị hủy bỏ (rollback), không có dữ liệu nào bị áp dụng dở dang.

### 3.4. Chính sách chèn điều chỉnh hồi tố (Late / Backdated Insert Policy)
- **Bảo vệ tính bất biến của lịch sử (Immutable History):**
  - Không cho phép chèn một quy tắc điều chỉnh có ngày hiệu lực nhỏ hơn ngày hiệu lực của một điều chỉnh đã được áp dụng (`Status == Applied`) trên cùng `Target`.
  - Nếu vi phạm: API trả về **409 Conflict** (`CropSeason.BackdatedAdjustmentConflict`).

---

## 4. Thiết Kế Bộ Xử Lý Nền (BMAD JOB-04 Background Processor)

### 4.1. Cấu hình Vận hành & Giới hạn Thực thi (Operational Bounds — PROPOSED)
- **Service Registration:** Triển khai `SeasonalCarePlanEffectiveAdjustmentProcessor : BackgroundService` tại tầng `Infrastructure/BackgroundJobs/`.
- **Tần suất quét (Cadence):**
  - Quét định kỳ mỗi **30 phút** một lần.
  - Tự động thức dậy thực thi ngay tại thời điểm chuyển giao ngày mới theo giờ Việt Nam (**00:00:05 UTC+7**).
  - Tự động thực hiện bù đắp (Catch-up) ngay khi ứng dụng khởi động lại sau downtime.
- **Ngân sách thực thi (Execution Limits):**
  - Mỗi lượt quét xử lý tối đa **50 mùa vụ** (`BatchSize = 50`) và tối đa **500 adjustments**.
  - Ngân sách thời gian tối đa **5 phút** cho mỗi chu kỳ quét (`MaxRunTime = 5 minutes`). Nếu hết thời gian, processor cooperative yield và tiếp tục ở chu kỳ tiếp theo.
- **Phân trang Keyset:** Quét các mùa vụ theo cursor `WHERE Id > @lastProcessedId ORDER BY Id ASC`. Khi duyệt đến cuối bảng, reset cursor về `Guid.Empty` để bắt đầu chu kỳ quét mới (không bỏ sót mùa vụ có ID nhỏ hơn mới nộp điều chỉnh).
- **Khóa phân tán Redis (Coordination Optimization Only):**
  - Sử dụng Redis lock `lock:cropseason:careplan:processor` với TTL 10 phút qua `IConnectionMultiplexer` singleton.
  - *Nguyên tắc bảo vệ:* Khóa Redis chỉ tối ưu hóa điều phối đa node. Tính toàn vẹn và chống trùng lặp tuyệt đối dựa vào **Biên nhận SQL (SQL State Receipt)** và **Concurrency Token Parent**.

### 4.2. Cơ chế Bền vững & Cách ly Bản ghi Lỗi (Failure Quarantine)
- **Tách biệt siêu dữ liệu lỗi và kiểm toán nghiệp vụ:**
  - Khi xảy ra lỗi trong quá trình xử lý nền: Transaction nghiệp vụ được rollback sạch sẽ.
  - Ghi nhận siêu dữ liệu thất bại (`FailureCount`, `NextAttemptAt`, `ErrorMessage`) bằng một lệnh UPDATE độc lập:
    `UPDATE CarePlanAdjustments SET FailureCount = FailureCount + 1, NextAttemptAt = @nextAttempt, ErrorMessage = @safeErrorCode WHERE Id = @id AND Status = 'Pending';`
  - Tuyệt đối không ghi nhận bản ghi `ChangeHistory` nghiệp vụ khi thao tác thất bại.
- **Cách ly bản ghi lỗi (Quarantine):**
  - Nếu một điều chỉnh thất bại liên tiếp 3 lần (`FailureCount >= 3`): Chuyển trạng thái sang `Status = Failed`, lưu mã lỗi an toàn trong whitelist vào `ErrorMessage` (không lưu raw stacktrace hoặc credential) và gửi cảnh báo Serilog `Error`.
  - Processor bỏ qua bản ghi này để tiếp tục xử lý các mùa vụ khác trong hàng đợi (không starve queue).

### 4.3. Quy Trình Xác Thực Lại & Lưu Biên Nhận Bền Vững của Worker (Worker Revalidation & Typed Receipts)
1. **Quy tắc Kiểm tra Tính hợp lệ khi Worker Áp dụng (Worker Revalidation Rules):**
   - Trước khi áp dụng bất kỳ điều chỉnh nào, worker thực hiện kiểm tra:
     - `season.Status == CropSeasonStatus.Active`: Nếu mùa vụ đã đóng (`Closed`), điều chỉnh chuyển `Status = Superseded` (`"Crop season is closed"`).
     - `activeStage != null && adjustment.TargetCropSeasonStageId == activeStage.Id`: Nếu mùa vụ đã chuyển sang giai đoạn khác (stage mục tiêu đã đóng), điều chỉnh chuyển `Status = Superseded` (`"Target stage is no longer active"`).
     - Đối với điều chỉnh **OneTime**: Kiểm tra `adjustment.NewOneTimeDate.Value >= activeStage.StartDate && (season.EndDate == null || adjustment.NewOneTimeDate.Value <= season.EndDate.Value)`. Nếu vi phạm khoảng ngày của mùa vụ, chuyển `Status = Superseded` (`"OneTime date out of active season bounds"`).
2. **Cơ chế Lưu Biên Nhận theo Loại Hành Động (Typed Receipt Generation):**
   - **Recurring:** `AppliedExpectedDate = recalculatedDate` (theo Q2/Q2a/Q2b), `AnchorVerifiedDate = lastTaskVerifiedDate` (ngày VN của task nghiệm thu mới nhất trong active stage tại thời điểm chạy, hoặc null nếu chưa có task), `Status = Applied`, `AppliedAt = nowUtc`.
   - **OneTime:** `AppliedExpectedDate = adjustment.NewOneTimeDate.Value`, `AnchorVerifiedDate = null` (OneTime không có chu kỳ nghiệm thu lặp lại), `Status = Applied`, `AppliedAt = nowUtc`.
   - **Instructions-only:** `AppliedExpectedDate = expectedCare.ExpectedDate` (mốc ngày giữ nguyên giá trị hiện hành), `AnchorVerifiedDate = null`, `Status = Applied`, `AppliedAt = nowUtc`.
   - Tất cả đều thỏa mãn ràng buộc toàn vẹn `CK_CarePlanAdjustments_AppliedIntegrity` (`AppliedAt IS NOT NULL AND AppliedExpectedDate IS NOT NULL`).

---

## 5. Đặc Tả Thay Đổi Mô Hình Dữ Liệu & Lưu Trữ (Persistence Schema Delta)

### 5.1. Cập nhật Thực thể `CarePlanAdjustment` (Domain & Persistence)
Bổ sung các thuộc tính biên nhận bền vững vào entity `CarePlanAdjustment`:
```csharp
public sealed class CarePlanAdjustment : BaseEntity
{
    // Các thuộc tính hiện có: Id, SeasonalCarePlanId, CareActionId, OriginalRule, AdjustedRule, Reason, EffectiveDate, NewCycleIntervalDays, LastTaskVerifiedDate...

    // Bổ sung các thuộc tính mới phục vụ JOB-04 & Biên nhận SQL:
    public Guid TargetCropSeasonStageId { get; private set; }
    public DateOnly? NewOneTimeDate { get; private set; }
    public CarePlanAdjustmentStatus Status { get; private set; } = CarePlanAdjustmentStatus.Pending;
    public DateTimeOffset? AppliedAt { get; private set; }
    public DateOnly? AppliedExpectedDate { get; private set; }
    public DateOnly? AnchorVerifiedDate { get; private set; }
    public int FailureCount { get; private set; } = 0;
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public string? ErrorMessage { get; private set; }

    // Domain methods:
    internal void MarkApplied(DateOnly appliedExpectedDate, DateOnly? anchorVerifiedDate, DateTimeOffset appliedAt);
    internal void MarkSuperseded(string reason);
    internal void MarkFailed(string errorCode, DateTimeOffset nextAttemptAt);
}
```

Enum mới `CarePlanAdjustmentStatus`:
```csharp
namespace HQSCare.Domain.Enums;

public enum CarePlanAdjustmentStatus
{
    Pending = 1,
    Applied = 2,
    Superseded = 3,
    Failed = 4
}
```

### 5.2. Cấu hình EF Core & Ràng buộc Kiểm tra (Check Constraints)
Cập nhật `CarePlanAdjustmentConfiguration.cs`:
- Bảng: `CarePlanAdjustments`
- Ràng buộc kiểm tra mới:
  - `CK_CarePlanAdjustments_Status`: `[Status] IN ('Pending', 'Applied', 'Superseded', 'Failed')`
  - `CK_CarePlanAdjustments_AppliedIntegrity`: `([Status] != 'Applied') OR ([AppliedAt] IS NOT NULL AND [AppliedExpectedDate] IS NOT NULL)`
  - `CK_CarePlanAdjustments_ActionPayload`: `([NewCycleIntervalDays] IS NOT NULL AND [NewOneTimeDate] IS NULL) OR ([NewCycleIntervalDays] IS NULL AND [NewOneTimeDate] IS NOT NULL) OR ([NewCycleIntervalDays] IS NULL AND [NewOneTimeDate] IS NULL)`
- Khóa ngoại: `TargetCropSeasonStageId` tham chiếu `CropSeasonStages.Id` (`OnDelete(DeleteBehavior.Restrict)`).
- Chỉ mục (Index):
  - `IX_CarePlanAdjustments_Target_Pending`: Index có filter trên `(TargetCropSeasonStageId, CareActionId, EffectiveDate)` với filter `[Status] = 'Pending'`.

### 5.3. Chiến Lược Di Chuyển Dữ Liệu Lịch Sử Fail-Closed (Fail-Closed Legacy Data Migration Strategy)
- **Nguyên tắc an toàn:** Tuyệt đối không tạo bằng chứng lịch sử giả (không tự ý đánh dấu `Applied` dựa trên ngày deploy, không tự ý gán `AppliedExpectedDate = currentExpectedCare`, không tự ý gán stage hiện tại cho các bản ghi mơ hồ).
- **Cơ chế Triển khai An Toàn:**
  1. **Kiểm tra sơ bộ (Preflight Check):** Khi khởi động migration, kiểm tra số lượng bản ghi `CarePlanAdjustments` hiện có trong database:
     - Nếu bảng rỗng (0 bản ghi): Migration schema mới chạy thành công bình thường.
     - Nếu có bản ghi lịch sử: Bắt buộc phải có tệp kê khai đối soát nội bộ (Reconciliation Manifest) được phê duyệt trước, ánh xạ từng `Id` lịch sử với `TargetCropSeasonStageId` và trạng thái đã được xác minh.
  2. **Fail-Closed Gate:** Nếu phát hiện bất kỳ bản ghi lịch sử nào không có đối soát hoặc không xác định được giai đoạn gốc: **Migration lập tức dừng lại và hủy bỏ (Abort Deployment)**, chờ quyết định xử lý rõ ràng từ quản trị viên hệ thống. Tuyệt đối không tự động backfill dữ liệu giả.

---

## 6. Quy Cách Kiểm Toán Giao Dịch (Audit Compliance per ADR-021)

| Kịch Bản Thực Hiện | ActorType | ChangedBy | Action | EntityType | ChangedFields |
| --- | --- | --- | --- | --- | --- |
| **API Chủ Vườn Nộp Điều Chỉnh** | `ActorType.User` | `currentUser.Id` (JWT Guid) | `"Update"` | `"CropSeason"` | `"CarePlanAdjustments"` (kèm `"ExpectedCares"` nếu áp dụng ngay) |
| **Background Processor Áp Dụng Đến Hạn** | `ActorType.BackgroundJob` | `null` (không có user ID) | `"Update"` | `"CropSeason"` | `"ExpectedCares,CarePlanAdjustments"` |
| **Background Processor Đánh Dấu Superseded** | `ActorType.BackgroundJob` | `null` | `"Update"` | `"CropSeason"` | `"CarePlanAdjustments"` |

- **Tính nguyên tử:** Bản ghi `ChangeHistory` được tạo tự động trong cùng database transaction. Nếu có lỗi (lỗi dữ liệu, khóa ngoại hoặc concurrency conflict), transaction bị rollback và không có bản ghi audit nào được lưu vào DB.

---

## 7. Kế Hoạch Kiểm Thử & Ma Trận Truy Vết Tiêu Chí Nghiệm Thu (AC Traceability Matrix)

- **Quy hoạch đường dẫn tài liệu kiểm thử mới:**  
  Toàn bộ hồ sơ kiểm thử Report cho UC-049 được đặt tại:  
  `.test/fe03-fe04/CropSeasonCarePlanAdjustmentTests-*.md`  
  (Tuyệt đối không ghi đè vào các module cũ `.test/integration-test/modules/` đã release).

| Tiêu Chí Nghiệm Thu (Issue #47 AC) | Hạng Mục Kiểm Thử (Test Category) | Kịch Bản Kiểm Thử Trọng Tâm |
| --- | --- | --- |
| **AC-1: Phân quyền sở hữu & Che giấu 404** | Integration Test (API Layer) | Caller chưa xác thực →401; sai role →403 theo authorization pipeline. Caller OrchardOwner truy cập mùa vụ của người khác hoặc không tồn tại →404 ProblemDetails. Áp dụng cho POST và cả hai GET. |
| **AC-2: Đổi chu kỳ Recurring (Q2, Q2a, Q2b)** | Unit & Integration Test | Nộp điều chỉnh recurring: neo theo task nghiệm thu gần nhất trong active stage (Q2); chưa có task giữ mốc đầu (Q2a); mốc trước effectiveDate giữ overdue không clamp (Q2b). |
| **AC-3: Đổi mốc ngày OneTime (Q4)** | Unit & Integration Test | Nộp điều chỉnh OneTime với `newOneTimeDate`: cập nhật đúng `ExpectedCare.ExpectedDate`, không cộng cycle lặp, ràng buộc ngày trong stage/season. |
| **AC-4: Chuỗi tuần tự & Atomic Drain** | Integration Test | Nộp điều chỉnh có ngày hiệu lực hiện tại khi có các pending cũ hơn: API tự động xả và áp dụng các pending cũ trước theo đúng thứ tự thời gian trong 1 transaction. |
| **AC-5: Chặn chèn hồi tố (Backdated Rejection)** | Unit & Integration Test | Nộp điều chỉnh có `EffectiveDate <` điều chỉnh đã `Applied` trên cùng target -> nhận `409 Conflict`. |
| **AC-6: Xử lý đồng thời (Parent Concurrency 409)** | Integration Test (2 DbContext Scopes) | Hai request đồng thời gửi cùng `RowVersion` -> 1 request commit thành công và bump token; request thứ hai nhận `409 ConcurrencyConflict` và rollback sạch sẽ. |
| **AC-7: Bù đắp Background Processor (JOB-04 Catch-up)** | Integration Test (Hosted Service) | Khởi động worker với `todayVn` giả lập qua `FakeTimeProvider`: tự động quét và áp dụng đầy đủ các điều chỉnh pending đến hạn, lưu biên nhận SQL bền vững. |
| **AC-8: Tính bất biến lặp (Durable Idempotence)** | Integration Test (Hosted Service) | Chạy worker 2 lần liên tiếp trên cùng dữ liệu: lần 2 bỏ qua các điều chỉnh đã có `Status == Applied`, không sinh double audit hay duplicate updates. |
| **AC-9: Cách ly lỗi (Poison Record Quarantine)** | Integration Test (Hosted Service) | Điều chỉnh gặp lỗi 3 lần liên tiếp chuyển sang `Status = Failed`, worker tiếp tục xử lý các mùa vụ khác mà không bị nghẽn hàng đợi. |
| **AC-10: Fail-Closed Legacy Migration** | Migration Test | Kiểm tra preflight check của migration: phát hiện bản ghi không có đối soát sẽ lập tức dừng migration (fail-closed), bảo vệ tính toàn vẹn dữ liệu. |
