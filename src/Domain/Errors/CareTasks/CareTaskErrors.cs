using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class CareTaskErrors
{
    public const string NotFoundCode = "CareTask.NotFound";

    [ErrorMetadata(
        Description = "The verification date cannot produce a recurring occurrence within the supported calendar.",
        Conditions = "The submitted actual verification date would put the next occurrence beyond the calendar limit.",
        Distinctions = "The submitted verification date causes the failure. A stored recurrence conflict uses CareTask.NextOccurrenceDateOutOfRange.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error VerificationDateOutOfRange =
        Error.Validation("CareTask.VerificationDateOutOfRange", "The verification date places the next occurrence outside the supported calendar.");

    [ErrorMetadata(
        Description = "The next recurring occurrence or its due window is outside the supported calendar.",
        Conditions = "The stored recurring interval or tolerance would produce an unsupported next schedule date.",
        Distinctions = "The next recurrence conflicts with persisted scheduling data. An out-of-range submitted verification date uses CareTask.VerificationDateOutOfRange.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NextOccurrenceDateOutOfRange =
        Error.Conflict("CareTask.NextOccurrenceDateOutOfRange", "The next occurrence or its due window is outside the supported calendar.");

    [ErrorMetadata(NotFoundCode,
        Description = "The care task was not found.",
        Conditions = "The requested care task ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Care task with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Invalid care task lifecycle status transition.",
        Conditions = "Attempting to perform an operation or status transition not permitted from the current CareTaskStatus.",
        Distinctions = "Enforces CareTask finite state machine transitions per GBR-57 and GBR-74.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidStatusTransition =
        Error.Conflict("CareTask.InvalidStatusTransition", "The requested care task status transition is not valid from the current status.");

    [ErrorMetadata(
        Description = "A plan-generated care task already exists for this expected care occurrence.",
        Conditions = "Creating routine care when a non-cancelled plan-generated task already covers the current occurrence.",
        Distinctions = "Use the existing ticket for the same expected care occurrence.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ExpectedCareTaskAlreadyExists =
        Error.Conflict("CareTask.ExpectedCareTaskAlreadyExists", "Open the existing care task for this expected care occurrence.");

    [ErrorMetadata(
        Description = "Rework reason is required when requesting rework.",
        Conditions = "Attempting to request rework on a completed care task with an empty or whitespace reason.",
        Distinctions = "Enforces GBR-59 mandatory rework reason rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReworkReasonRequired =
        Error.Validation("CareTask.ReworkReasonRequired", "A rework reason is required when requesting task rework.");

    [ErrorMetadata(
        Description = "Cancellation reason is required when cancelling a care task.",
        Conditions = "Attempting to cancel a care task with an empty or whitespace cancellation reason.",
        Distinctions = "Enforces GBR-61 mandatory cancellation reason rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CancellationReasonRequired =
        Error.Validation("CareTask.CancellationReasonRequired", "A cancellation reason is required when cancelling a care task.");

    [ErrorMetadata(
        Description = "Corrective care task requires a chosen treatment and an active finding.",
        Conditions = "Creating a Corrective care task without ChosenTreatment or without an active Finding.",
        Distinctions = "Enforces GBR-70 and GBR-71 corrective treatment requirements.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error TreatmentRequired =
        Error.Validation("CareTask.TreatmentRequired", "Corrective care task requires an active finding and a chosen treatment.");

    [ErrorMetadata(
        Description = "Care task target or linked entity belongs to a different orchard or invalid scope.",
        Conditions = "Target Zone, Row, Plant, SpecificPlants item, CropSeason, ExpectedCare, Finding, Worker, or InventoryItem does not match the task's MemberOrchardId or TargetScope.",
        Distinctions = "Enforces GBR-04 and GBR-53 orchard isolation and target consistency.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CrossOrchardTarget =
        Error.Validation("CareTask.CrossOrchardTarget", "Care task target and linked entities must belong to the same member orchard and match the target scope.");

    [ErrorMetadata(
        Description = "Worker invitation can only be activated when the task is Scheduled or InProgress.",
        Conditions = "Attempting to activate or use a worker invitation when CareTaskStatus is Completed, Verified, or Cancelled, or when ExecutionMethod is Personal.",
        Distinctions = "Enforces UC-056 state lifecycle rule for worker invitations.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvitationNotAllowed =
        Error.Conflict("CareTask.InvitationNotAllowed", "Worker invitation is only allowed for worker-executed tasks in Scheduled or InProgress status.");

    [ErrorMetadata(
        Description = "Worker invitation token or state is invalid.",
        Conditions = "The worker invitation token hash or protected token is empty, invalid, or the invitation is inactive.",
        Distinctions = "Enforces UC-059 worker invitation validation.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvitationInvalid =
        Error.Validation("CareTask.InvitationInvalid", "The worker invitation is invalid or no longer active.");

    [ErrorMetadata(
        Description = "Execution date cannot be in the past when rescheduling a care task.",
        Conditions = "Attempting to reschedule a Scheduled care task to a new ExecutionDate earlier than today in Vietnam timezone.",
        Distinctions = "Enforces UC-054 reschedule date validation rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PastExecutionDateNotAllowed =
        Error.Validation("CareTask.PastExecutionDateNotAllowed", "Rescheduled execution date cannot be in the past.");

    [ErrorMetadata(
        Description = "The execution date must fall inside the linked care occurrence's inclusive due window.",
        Conditions = "The requested date is outside the current window or the linked occurrence no longer has a usable window.",
        Distinctions = "Only linked routine tasks use this rule. Past execution dates are rejected separately.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ExecutionDateOutsideDueWindow =
        Error.Validation("CareTask.ExecutionDateOutsideDueWindow", "Choose a date within the current care window or reload the care plan.");

    [ErrorMetadata(
        Description = "Care task execution details are locked after the task has started.",
        Conditions = "Attempting to modify ExecutionDate, TargetScope, Targets, WorkInstructions, or planned resources when Status is no longer Scheduled.",
        Distinctions = "Enforces UC-053:26-28 in-progress details lock.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DetailsLockedAfterStart =
        Error.Conflict("CareTask.DetailsLockedAfterStart", "Execution details cannot be modified after the care task has started.");

    [ErrorMetadata(
        Description = "Routine care task requires a crop season and crop season stage.",
        Conditions = "Attempting to create a RoutineCare task without a valid CropSeasonId and CropSeasonStageId.",
        Distinctions = "Enforces F07:13-14 mandatory season linkage for routine care tasks.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CropSeasonRequired =
        Error.Validation("CareTask.CropSeasonRequired", "Routine care task requires both a crop season and a crop season stage.");

    [ErrorMetadata(
        Description = "Routine care task requires an active crop season.",
        Conditions = "Attempting to create a RoutineCare task linked to a CropSeason that is not in Active status.",
        Distinctions = "Enforces active season state requirement for routine care tasks.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CropSeasonNotActive =
        Error.Conflict("CareTask.CropSeasonNotActive", "Routine care task can only be created for an active crop season.");

    [ErrorMetadata(
        Description = "Reusable tool reconciliation quantities do not equal planned quantity.",
        Conditions = "During verification, ReturnedQuantity + DamagedQuantity + LostQuantity does not equal PlannedQuantity for a tool resource.",
        Distinctions = "Enforces GBR-90 and UC-058 step 5 tool conservation law.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ToolQuantityMismatch =
        Error.Validation("CareTask.ToolQuantityMismatch", "Total of returned, damaged, and lost tool quantities must equal the planned quantity.");

    [ErrorMetadata(
        Description = "Task resource quantity is invalid.",
        Conditions = "PlannedQuantity is less than or equal to zero, or actual/returned/damaged/lost quantity is negative.",
        Distinctions = "Enforces GBR-88, GBR-90, and ADR-019 resource quantity bounds.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidResourceQuantity =
        Error.Validation("CareTask.InvalidResourceQuantity", "Planned quantity must be greater than zero, and actual/reconciled quantities cannot be negative.");

    [ErrorMetadata(
        Description = "Planned resource quantity is invalid.",
        Conditions = "PlannedQuantity is less than or equal to zero.",
        Distinctions = "Enforces GBR-88 positive planned quantity rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidPlannedQuantity =
        Error.Validation("CareTask.InvalidPlannedQuantity", "Planned resource quantity must be greater than zero.");

    [ErrorMetadata(
        Description = "Completion report requires at least one photo attachment.",
        Conditions = "Attempting to complete a care task without providing at least one valid photo attachment ID, or verifying a task without a current completion report.",
        Distinctions = "Enforces UC-057:71, UC-062:47, and SPEC §5.2.1 mandatory completion evidence rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CompletionReportRequired =
        Error.Validation("CareTask.CompletionReportRequired", "At least one completion photo attachment is required to report or verify task completion.");

    [ErrorMetadata(
        Description = "Duplicate inventory item or worker on the same care task.",
        Conditions = "Attempting to allocate the same InventoryItemId or join the same WorkerId twice on the same CareTask.",
        Distinctions = "Enforces UQ_TaskResource_Task_Item and UQ_CareTaskWorker uniqueness invariants.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DuplicateAssignment =
        Error.Conflict("CareTask.DuplicateAssignment", "The specified worker or inventory item is already assigned to this care task.");

    [ErrorMetadata(
        Description = "Insufficient reserved material quantity to release.",
        Conditions = "Attempting to release a material reservation quantity greater than the item's current ReservedQuantity.",
        Distinctions = "Enforces CK_InventoryItems_ReservedQuantity_NonNegative invariant during reservation release.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InsufficientMaterialReservation =
        Error.Validation("CareTask.InsufficientMaterialReservation", "Cannot release more reserved material quantity than is currently reserved.");

    [ErrorMetadata(
        Description = "Only a worker on this task may submit completion evidence.",
        Conditions = "The orchard owner tries to upload a completion photo or complete a worker-executed task.",
        Distinctions = "The owner can review evidence and verify or request rework, but cannot report for a worker.",
        DefaultHttpStatus = 403,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OnlyWorkerCanReportCompletion =
        Error.Forbidden("CareTask.OnlyWorkerCanReportCompletion", "Only the assigned worker can report completion for this task.");

    [ErrorMetadata(
        Description = "Only the orchard owner can verify or request rework on a care task.",
        Conditions = "A user who is not the owner of the member orchard attempts to verify or request rework on a care task.",
        Distinctions = "Enforces GBR-58 and UC-058 exclusive orchard owner verification authority.",
        DefaultHttpStatus = 403,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OnlyOwnerCanVerify =
        Error.Forbidden("CareTask.OnlyOwnerCanVerify", "Only the owner of the member orchard can verify or request rework on a care task.");

    [ErrorMetadata(
        Description = "Labor cost can only be recorded for an executed care task.",
        Conditions = "Attempting to record or correct the labor cost while CareTaskStatus is Scheduled, InProgress, or Cancelled.",
        Distinctions = "Enforces UC-074 precondition: the task must be Completed or Verified.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error LaborCostNotAllowed =
        Error.Conflict("CareTask.LaborCostNotAllowed", "Labor cost can only be recorded for a completed or verified care task.");

    [ErrorMetadata(
        Description = "A reason is required when correcting a recorded labor cost.",
        Conditions = "The care task already has a recorded labor cost and the correction reason is empty or whitespace.",
        Distinctions = "Enforces UC-074 alternative flow 1.1; a first-time record does not need a reason.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error LaborCostCorrectionReasonRequired =
        Error.Validation("CareTask.LaborCostCorrectionReasonRequired", "A reason is required when correcting a recorded labor cost.");

    [ErrorMetadata(
        Description = "The corrected labor cost and note equal the recorded values.",
        Conditions = "The care task already has a recorded labor cost and both the amount and the normalized note are unchanged.",
        Distinctions = "A correction must change the amount or the note; unchanged corrections are not recorded.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error LaborCostUnchanged =
        Error.Validation("CareTask.LaborCostUnchanged", "The labor cost and note are the same as the recorded values; nothing to correct.");

    [ErrorMetadata(
        Description = "Labor cost amount, note, or correction reason is outside the supported range.",
        Conditions = "The amount is negative, above 9999999999999999.99, or has more than two decimal places; or the note or correction reason exceeds 500 characters after trimming.",
        Distinctions = "Domain guard behind the request validator; enforces ADR-019 VND precision for TotalLaborCost.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidLaborCost =
        Error.Validation("CareTask.InvalidLaborCost", "Labor cost must be between 0 and 9999999999999999.99 with at most two decimal places, and the note or correction reason must not exceed 500 characters.");

    [ErrorMetadata(
        Description = "Care plan structural adjustment contains an invalid cycle interval.",
        Conditions = "Attempting to snapshot care task cycle from a structural care plan adjustment where NewCycleIntervalDays is less than or equal to zero.",
        Distinctions = "Enforces positive structural adjustment cycle interval policy per SPEC §4.2 and ADR-014.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidStructuralAdjustmentInterval =
        Error.Validation("CareTask.InvalidStructuralAdjustmentInterval", "Care plan structural adjustment contains an invalid cycle interval.");

    [ErrorMetadata(
        Description = "Multiple structural care plan adjustments exist on the same effective date.",
        Conditions = "Attempting to snapshot care task cycle when two or more structural adjustments for the same care action share the winning maximum effective date.",
        Distinctions = "Enforces fail-closed tie-breaker policy on ambiguous cycle adjustments per SPEC §4.2.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AmbiguousCarePlanAdjustment =
        Error.Validation("CareTask.AmbiguousCarePlanAdjustment", "Multiple structural care plan adjustments exist for the same care action on the same effective date.");

    public static class PhotoAttachment
    {
        [ErrorMetadata(
            Description = "Image dimensions exceed maximum allowed size.",
            Conditions = "Preflight image probe reveals width > 4096 or height > 4096.",
            Distinctions = "Enforces SPEC §3.2 PHOTO-03 and ERR-11 dimension ceiling.",
            DefaultHttpStatus = 400,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error DimensionsExceeded = Error.Validation(
            "CareTask.PhotoAttachment.DimensionsExceeded",
            "Image dimensions exceed maximum allowed size (4096 x 4096 pixels).");

        [ErrorMetadata(
            Description = "Animated images are not allowed.",
            Conditions = "Detected animated PNG (acTL chunk before IDAT), animated WebP (VP8X animation bit), or animated GIF.",
            Distinctions = "Enforces SPEC §3.2 PHOTO-03 and ERR-12 animation rejection.",
            DefaultHttpStatus = 400,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error AnimatedImagesNotAllowed = Error.Validation(
            "CareTask.PhotoAttachment.AnimatedImagesNotAllowed",
            "Animated images (GIF, Animated WebP, APNG) are not allowed.");

        [ErrorMetadata(
            Description = "The image envelope or structure is corrupt or unproven.",
            Conditions = "PNG IEND encountered before IDAT, truncated chunk header, negative chunk length, or excessive chunk budget exceeded.",
            Distinctions = "Enforces SPEC §3.2 PHOTO-03 and ERR-12 fail-closed envelope integrity.",
            DefaultHttpStatus = 400,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error InvalidImageEnvelope = Error.Validation(
            "CareTask.PhotoAttachment.InvalidImageEnvelope",
            "The image envelope or structure is corrupt or unproven.");

        [ErrorMetadata(
            Description = "The image raster decoding failed or payload is corrupt.",
            Conditions = "Corrupted compressed deflate raster in IDAT, decode exception, or process crash/OOM during decoding.",
            Distinctions = "Enforces SPEC §3.2 PHOTO-03 and ERR-13. Uses Error.Validation to map to HTTP 400 Bad Request.",
            DefaultHttpStatus = 400,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error DecodeFailed = Error.Validation(
            "CareTask.PhotoAttachment.DecodeFailed",
            "The image raster decoding failed or payload is corrupt.");

        [ErrorMetadata(
            Description = "The image decoding operation timed out.",
            Conditions = "Hard 2.0s startup watchdog or 1.5s cooperative decode cancellation exceeded.",
            Distinctions = "Enforces SPEC §3.2 PHOTO-03 and ERR-13. Uses Error.Validation to map to HTTP 400 Bad Request.",
            DefaultHttpStatus = 400,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error DecodeTimeout = Error.Validation(
            "CareTask.PhotoAttachment.DecodeTimeout",
            "The image decoding operation timed out.");

        [ErrorMetadata(
            Description = "The per-task unreferenced photo staging quota has been exceeded.",
            Conditions = "Unreferenced staging reservations for the task would exceed 15 slots or 150 MiB (including cleanup-claimed rows).",
            Distinctions = "Enforces SPEC §3.3 ERR-16 and §5.2 DATA-03.",
            DefaultHttpStatus = 400,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error StagingQuotaExceeded = Error.Validation(
            "CareTask.PhotoAttachment.StagingQuotaExceeded",
            "The task has reached the maximum pending photo upload staging quota.");

        [ErrorMetadata(
            Description = "One or more submitted photo attachments are invalid, purged, claimed for cleanup, or do not belong to the task.",
            Conditions = "Attachment binding, ownership, or CAS transition to Referenced failed during task completion.",
            Distinctions = "Enforces SPEC §3.3 ERR-17 and §5.2 DATA-04.",
            DefaultHttpStatus = 400,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error InvalidAttachment = Error.Validation(
            "CareTask.PhotoAttachment.InvalidAttachment",
            "One or more photo attachments are invalid or unavailable for completion.");

        [ErrorMetadata(
            Description = "An upload with the same idempotency key is currently in progress.",
            Conditions = "Idempotency key matches an existing Reserved or Uploaded reservation for the same task and owner.",
            Distinctions = "Enforces SPEC §3.3 ERR-19 and §5.2 DATA-03 (HTTP 409 Conflict).",
            DefaultHttpStatus = 409,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error UploadInProgress = Error.Conflict(
            "CareTask.PhotoAttachment.UploadInProgress",
            "A photo upload with this idempotency key is already in progress.");

        [ErrorMetadata(
            Description = "The upload lease was fenced out by background cleanup or state transition.",
            Conditions = "PurgeClaimedAt was already set or the reservation is no longer eligible for finalize/reconcile.",
            Distinctions = "Enforces SPEC §3.3 ERR-19 and §5.2 DATA-04 (HTTP 409 Conflict).",
            DefaultHttpStatus = 409,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error LeaseFencedOut = Error.Conflict(
            "CareTask.PhotoAttachment.LeaseFencedOut",
            "The upload lease has been fenced out and can no longer be finalized.");

        [ErrorMetadata(
            Description = "The upload reservation lease or idempotency window has expired.",
            Conditions = "Reservation exceeded its 30-minute TTL or entered Expired/Purged/Cancelled status.",
            Distinctions = "Enforces SPEC §3.3 ERR-20 (HTTP 410 Gone).",
            DefaultHttpStatus = 410,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error LeaseExpired = Error.Failure(
            "CareTask.PhotoAttachment.LeaseExpired",
            "The photo upload lease has expired.");

        [ErrorMetadata(
            Description = "The replayed idempotency key payload SHA-256 hash does not match the committed upload.",
            Conditions = "Replaying a committed or referenced idempotency key with different binary content.",
            Distinctions = "Enforces SPEC §3.3 ERR-21 (HTTP 422 Unprocessable Entity).",
            DefaultHttpStatus = 422,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error IdempotencyKeyPayloadMismatch = Error.Failure(
            "CareTask.PhotoAttachment.IdempotencyKeyPayloadMismatch",
            "The uploaded image content does not match the original request for this idempotency key.");

        [ErrorMetadata(
            Description = "The uploaded photo binary format or size is invalid.",
            Conditions = "File size is outside the [1 KiB, 10 MiB] range, prefix is shorter than 12 bytes, or magic bytes do not match JPEG, PNG, or WebP.",
            Distinctions = "Enforces SPEC §3.2 PHOTO-01..02 and ERR-11 fail-closed magic-byte and size checks.",
            DefaultHttpStatus = 400,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error InvalidBinaryFormat = Error.Validation(
            "CareTask.PhotoAttachment.InvalidBinaryFormat",
            "Uploaded photo must be a valid JPEG, PNG, or WebP file between 1 KiB and 10 MiB.");

        [ErrorMetadata(
            Description = "The multipart upload request contains missing, unexpected, or invalid sections.",
            Conditions = "Request lacks multipart/form-data content, omits the 'file' section/filename, or includes extra/unexpected multipart sections.",
            Distinctions = "Enforces SPEC §3.1 API-01 strict single-section multipart streaming.",
            DefaultHttpStatus = 400,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error UnexpectedMultipartSection = Error.Validation(
            "CareTask.PhotoAttachment.UnexpectedMultipartSection",
            "Request must contain exactly one multipart file section named 'file'.");

        [ErrorMetadata(
            Description = "A submitted photo attachment was already used in a previous completion round before rework.",
            Conditions = "Attempting to complete a care task with a photo ID recorded in prior completion history.",
            Distinctions = "Enforces SPEC §3.1 SEC-02 and §3.3 ERR-18 anti-reuse of historic completion photos after rework.",
            DefaultHttpStatus = 400,
            Location = ErrorPayloadLocation.ErrorCode)]
        public static readonly Error ReusedHistoricPhoto = Error.Validation(
            "CareTask.PhotoAttachment.ReusedHistoricPhoto",
            "Photos used in a prior completion report cannot be reused after rework; please upload new photos.");
    }
}
