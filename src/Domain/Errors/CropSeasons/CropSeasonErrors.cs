using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class CropSeasonErrors
{
    [ErrorMetadata(
        Description = "Crop season setup fields are locked.",
        Conditions = "The season already has linked business records.",
        Distinctions = "The season remains active and can still be renamed.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error EditFieldsLocked =
        Error.Conflict("CropSeason.EditFieldsLocked", "Crop season setup cannot change after linked records have been created.");

    [ErrorMetadata(
        Description = "The crop season cannot be cancelled.",
        Conditions = "The season already has linked business records.",
        Distinctions = "Closing a season is a separate operation that preserves its business history.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CancelDependenciesExist =
        Error.Conflict("CropSeason.CancelDependenciesExist", "A crop season with linked records cannot be cancelled.");

    public const string NotFoundCode = "CropSeason.NotFound";
    public const string NoCarePlanCode = "CropSeason.NoCarePlan";

    [ErrorMetadata(
        Description = "The proposed care plan date is outside the supported calendar.",
        Conditions = "The request would produce a review, expected care, or due window date beyond the calendar limit.",
        Distinctions = "The proposed plan or review date is out of range. A conflict with saved occurrence data uses CropSeason.CarePlanOccurrenceDateOutOfRange.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CarePlanDateOutOfRange =
        Error.Validation("CropSeason.CarePlanDateOutOfRange", "The proposed care plan date is outside the supported calendar.");

    [ErrorMetadata(
        Description = "A persisted care plan adjustment cannot produce a date within the supported calendar.",
        Conditions = "A pending adjustment and its current schedule would exceed the calendar limit before being applied.",
        Distinctions = "Saved occurrence data prevents the adjustment. An out-of-range proposed date uses CropSeason.CarePlanDateOutOfRange.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CarePlanOccurrenceDateOutOfRange =
        Error.Conflict("CropSeason.CarePlanOccurrenceDateOutOfRange", "A pending care plan adjustment is outside the supported calendar.");

    [ErrorMetadata(NotFoundCode,
        Description = "The crop season was not found.",
        Conditions = "The requested crop season ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Crop season with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Season name cannot be empty.",
        Conditions = "Attempting to create or update a crop season without a season name.",
        Distinctions = "Enforces mandatory season naming per UC-047.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SeasonNameRequired =
        Error.Validation("CropSeason.SeasonNameRequired", "Season name cannot be empty.");

    [ErrorMetadata(
        Description = "The normalized season name exceeds 150 characters.",
        Conditions = "The proposed season name remains longer than the maximum after trimming.",
        Distinctions = "A blank name uses CropSeason.SeasonNameRequired.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SeasonNameTooLong =
        Error.Validation("CropSeason.SeasonNameTooLong", "Season name cannot exceed 150 characters.");

    [ErrorMetadata(
        Description = "Season end date must be greater than or equal to start date.",
        Conditions = "Attempting to close or set a season end date earlier than the start date.",
        Distinctions = "Enforces temporal integrity per UC-047 and UC-081.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidDates =
        Error.Validation("CropSeason.InvalidDates", "Season end date must be greater than or equal to start date.");

    [ErrorMetadata(
        Description = "Initial seasonal stage does not belong to the selected current lifecycle stage.",
        Conditions = "Attempting to create a crop season with an initial seasonal stage not matching the lifecycle stage.",
        Distinctions = "Enforces stage hierarchy consistency per UC-047:599 and F1.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InitialSeasonalStageMismatch =
        Error.Validation("CropSeason.InitialSeasonalStageMismatch", "Initial seasonal stage does not belong to the selected current lifecycle stage.");

    [ErrorMetadata(
        Description = "An active crop season already exists for this zone and variety.",
        Conditions = "Attempting to activate or open a crop season when one is already active in the same zone.",
        Distinctions = "Enforces single active season constraint per GBR-44.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ActiveSeasonAlreadyExists =
        Error.Conflict("CropSeason.ActiveSeasonAlreadyExists", "An active crop season already exists for this zone and variety.");

    [ErrorMetadata(
        Description = "Operation requires an active crop season.",
        Conditions = "Attempting to apply care plans, adjust tasks, or review stages on a closed season.",
        Distinctions = "Enforces active lifecycle state invariant per GBR-78.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SeasonNotActive =
        Error.Validation("CropSeason.SeasonNotActive", "Operation requires an active crop season.");

    [ErrorMetadata(
        Description = "Seasonal care plan has already been applied to this crop season.",
        Conditions = "Attempting to apply a care plan to a crop season that already has an existing care plan.",
        Distinctions = "Enforces 1-1 relationship between crop season and seasonal care plan per GBR-45.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CarePlanAlreadyApplied =
        Error.Conflict("CropSeason.CarePlanAlreadyApplied", "Seasonal care plan has already been applied to this crop season.");

    [ErrorMetadata(
        Description = "An active stage already exists for this crop season.",
        Conditions = "Attempting to activate multiple stages concurrently within a single crop season.",
        Distinctions = "Enforces single active stage invariant per GBR-47.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ActiveStageAlreadyExists =
        Error.Conflict("CropSeason.ActiveStageAlreadyExists", "An active stage already exists for this crop season.");

    [ErrorMetadata(
        Description = "Care plan adjustment reason cannot be empty.",
        Conditions = "Attempting to adjust a care plan rule without providing a mandatory justification.",
        Distinctions = "Enforces audit trail and reason recording per GBR-46 and UC-049.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdjustmentReasonRequired =
        Error.Validation("CropSeason.AdjustmentReasonRequired", "Care plan adjustment reason cannot be empty.");

    [ErrorMetadata(
        Description = "Care action was not found in the seasonal care plan.",
        Conditions = "Attempting to adjust an action that is not present in the current care plan.",
        Distinctions = "Enforces care action existence in care plan adjustments per UC-049.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CareActionNotFound =
        Error.NotFound("CropSeason.CareActionNotFound", "Care action was not found in the seasonal care plan.");

    [ErrorMetadata(
        Description = "Crop season stage was not found.",
        Conditions = "Attempting to review or transition a stage ID that does not exist in the crop season.",
        Distinctions = "Enforces stage existence for review operations per UC-050.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StageNotFound =
        Error.NotFound("CropSeason.StageNotFound", "Crop season stage was not found.");

    [ErrorMetadata(
        Description = "Invalid crop season stage transition.",
        Conditions = "Attempting an invalid stage lifecycle state transition (e.g. from closed to active).",
        Distinctions = "Enforces unidirectional stage transition NotStarted -> Active -> Closed per GBR-77.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidStageTransition =
        Error.Validation("CropSeason.InvalidStageTransition", "Invalid crop season stage transition.");

    [ErrorMetadata(
        Description = "Cannot transition or close stage while unfinished care tasks remain.",
        Conditions = "Attempting to transition stage before all tasks are verified or cancelled with reason.",
        Distinctions = "Enforces stage transition gate requirement per GBR-48, GBR-49, and GBR-77.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error UnfinishedTasksRemain =
        Error.Validation("CropSeason.UnfinishedTasksRemain", "Cannot transition stage while unfinished care tasks remain.");

    [ErrorMetadata(
        Description = "Keep decision requires a non-empty reason and a future review date.",
        Conditions = "Attempting to retain current stage without reason or with non-future review date.",
        Distinctions = "Enforces stage extension review rules per GBR-49 and UC-050.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error KeepReviewRequiresReasonAndNextDate =
        Error.Validation("CropSeason.KeepReviewRequiresReasonAndNextDate", "Keep decision requires a non-empty reason and a future review date.");

    [ErrorMetadata(
        Description = "Field observations cannot be empty.",
        Conditions = "Attempting to record a stage review without entering field observations.",
        Distinctions = "Enforces mandatory observational recording per UC-050.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ObservationsRequired =
        Error.Validation("CropSeason.ObservationsRequired", "Field observations cannot be empty.");

    [ErrorMetadata(
        Description = "Expected date is required for one-time care action.",
        Conditions = "Attempting to schedule one-time care action without concrete date supplied by orchard owner.",
        Distinctions = "Enforces manual date entry for one-time milestone actions per Q4.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OneTimeExpectedDateRequired =
        Error.Validation("CropSeason.OneTimeExpectedDateRequired", "Expected date is required for one-time care action.");

    [ErrorMetadata(
        Description = "Operational expense cannot reference a crop season from a different member orchard.",
        Conditions = "Attempting to associate an operational expense with a crop season belonging to another orchard.",
        Distinctions = "Enforces cross-orchard boundary isolation per GBR-04 and UC-075 alt 4.3.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CrossOrchardExpense =
        Error.Validation("CropSeason.CrossOrchardExpense", "Operational expense cannot reference a crop season from a different member orchard.");

    [ErrorMetadata(
        Description = "The selected zone does not contain any active plants of the specified variety.",
        Conditions = "Attempting to create a crop season on a zone with zero active plants for the given variety.",
        Distinctions = "Enforces active planting precondition per UC-047:598–600.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NoActivePlantsInZone =
        Error.Validation("CropSeason.NoActivePlantsInZone", "The selected zone does not contain any active plants of the specified variety.");

    [ErrorMetadata(
        Description = "One or more care action IDs in oneTimeDates do not belong to the initial seasonal stage.",
        Conditions = "Attempting to supply one-time execution dates for care action IDs not configured in the initial seasonal stage.",
        Distinctions = "Enforces action key validity against the pinned initial stage per UC-048.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidCareActionInOneTimeDates =
        Error.Validation("CropSeason.InvalidCareActionInOneTimeDates", "One or more care action IDs in oneTimeDates do not belong to the initial seasonal stage.");

    [ErrorMetadata(
        Description = "One or more stage IDs in expectedReviewDates do not belong to the current lifecycle stage.",
        Conditions = "Attempting to supply review dates for seasonal stage IDs not belonging to the pinned current lifecycle stage.",
        Distinctions = "Enforces stage key validity against the pinned lifecycle stage per UC-048.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidSeasonalStageInExpectedReviewDates =
        Error.Validation("CropSeason.InvalidSeasonalStageInExpectedReviewDates", "One or more stage IDs in expectedReviewDates do not belong to the current lifecycle stage.");

    [ErrorMetadata(
        Description = "Baseline lifecycle variety does not match season variety.",
        Conditions = "Attempting to create a crop season with a baseline lifecycle configured for a different variety.",
        Distinctions = "Enforces variety consistency between season and baseline lifecycle.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error VarietyMismatch =
        Error.Validation("CropSeason.VarietyMismatch", "Baseline lifecycle variety does not match season variety.");

    [ErrorMetadata(
        Description = "Current lifecycle stage does not belong to the baseline lifecycle.",
        Conditions = "Attempting to create a crop season or apply a care plan with a current lifecycle stage ID not present in the baseline.",
        Distinctions = "Enforces lifecycle stage existence in the pinned baseline lifecycle.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error LifecycleStageNotFound =
        Error.Validation("CropSeason.LifecycleStageNotFound", "Current lifecycle stage does not belong to the baseline lifecycle.");

    [ErrorMetadata(
        Description = "Baseline lifecycle is required for stage transition.",
        Conditions = "Attempting a stage transition when the pinned baseline lifecycle is missing or could not be loaded.",
        Distinctions = "Enforces pinned baseline availability before generating expected care items for the next stage.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BaselineLifecycleRequired =
        Error.Validation("CropSeason.BaselineLifecycleRequired", "Baseline lifecycle is required for stage transition.");

    [ErrorMetadata(
        Description = "Baseline lifecycle identifier does not match.",
        Conditions = "Attempting a stage transition using a baseline lifecycle whose identifier differs from the season's pinned BaselineLifecycleId.",
        Distinctions = "Prevents evaluating care actions against an unpinned or mismatched variety lifecycle.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BaselineLifecycleMismatch =
        Error.Validation("CropSeason.BaselineLifecycleMismatch", "Baseline lifecycle identifier does not match.");

    [ErrorMetadata(
        Description = "Next seasonal stage does not belong to the baseline lifecycle.",
        Conditions = "Attempting a stage transition where the next CropSeasonStage references a seasonal stage missing from the pinned baseline lifecycle stage.",
        Distinctions = "Enforces baseline hierarchy consistency for the destination seasonal stage.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SeasonalStageNotFound =
        Error.Validation("CropSeason.SeasonalStageNotFound", "Next seasonal stage does not belong to the baseline lifecycle.");

    [ErrorMetadata(
        Description = "An adjustment already exists for this care action on the specified effective date.",
        Conditions = "Attempting to create multiple care plan adjustments for the same care action and effective date.",
        Distinctions = "Enforces unique effective date per action in care plan adjustments per SPEC 2.1.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdjustmentAlreadyExistsForDate =
        Error.Validation("CropSeason.AdjustmentAlreadyExistsForDate", "An adjustment already exists for this care action on the specified effective date.");

    [ErrorMetadata(
        Description = "Effective date cannot be earlier than or equal to an already applied adjustment for the same action.",
        Conditions = "Attempting to backdate an adjustment to a date on or before an already applied adjustment.",
        Distinctions = "Enforces monotonic progression of applied adjustments per SPEC 2.1.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BackdatedAdjustmentConflict =
        Error.Conflict("CropSeason.BackdatedAdjustmentConflict", "Effective date cannot be earlier than or equal to an already applied adjustment for the same action.");

    [ErrorMetadata(
        Description = "Adjustment queue for this care action is blocked by a failed adjustment.",
        Conditions = "Attempting to schedule or apply adjustments when a prior adjustment in the chain has failed.",
        Distinctions = "Prevents out-of-order execution when an earlier adjustment failed per SPEC 2.1.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdjustmentChainBlocked =
        Error.Conflict("CropSeason.AdjustmentChainBlocked", "Adjustment queue for this care action is blocked by a failed adjustment.");

    [ErrorMetadata(
        Description = "Too many pending adjustments queued for this care action.",
        Conditions = "Attempting to queue more than 50 pending adjustments for an action.",
        Distinctions = "Enforces bounded backlog for worker catch-up per SPEC 2.1.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdjustmentBacklogPending =
        Error.Conflict("CropSeason.AdjustmentBacklogPending", "Too many pending adjustments queued for this care action.");

    [ErrorMetadata(
        Description = "Care plan read limit exceeded.",
        Conditions = "Attempting to read care plan with more than 200 expected care items.",
        Distinctions = "Enforces bounded pure read limit per SPEC 2.2.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CarePlanReadLimitExceeded =
        Error.Conflict("CropSeason.CarePlanReadLimitExceeded", "Care plan read limit exceeded.");

    [ErrorMetadata(
        Description = "Adjustment payload is invalid or mutually exclusive fields were provided.",
        Conditions = "Providing both newCycleIntervalDays and newOneTimeDate.",
        Distinctions = "Enforces mutual exclusivity between recurring and one-time adjustment parameters.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidAdjustmentPayload =
        Error.Validation("CropSeason.InvalidAdjustmentPayload", "Adjustment payload is invalid or mutually exclusive fields were provided.");

    [ErrorMetadata(
        Description = "Target crop season stage is not active or does not match.",
        Conditions = "Attempting to apply an adjustment to an inactive or mismatched stage.",
        Distinctions = "Enforces target stage alignment per SPEC 2.1.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error TargetStageMismatch =
        Error.Validation("CropSeason.TargetStageMismatch", "Target crop season stage is not active or does not match.");

    [ErrorMetadata(
        Description = "New cycle interval days must be a positive integer.",
        Conditions = "Providing zero or negative cycle interval days for recurring care action adjustment.",
        Distinctions = "Enforces positive interval for recurring tasks.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidCycleIntervalDays =
        Error.Validation("CropSeason.InvalidCycleIntervalDays", "New cycle interval days must be a positive integer.");

    [ErrorMetadata(
        Description = "One-time execution date must be null for recurring care actions.",
        Conditions = "Providing newOneTimeDate when adjusting a recurring care action.",
        Distinctions = "Enforces typed payload matrix for recurring actions per SPEC 2.1.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OneTimeDateNotAllowedForRecurring =
        Error.Validation("CropSeason.OneTimeDateNotAllowedForRecurring", "One-time execution date must be null for recurring care actions.");

    [ErrorMetadata(
        Description = "Cycle interval days must be null for one-time care actions.",
        Conditions = "Providing newCycleIntervalDays when adjusting a one-time care action.",
        Distinctions = "Enforces typed payload matrix for one-time actions per SPEC 2.1.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CycleIntervalNotAllowedForOneTime =
        Error.Validation("CropSeason.CycleIntervalNotAllowedForOneTime", "Cycle interval days must be null for one-time care actions.");

    [ErrorMetadata(
        Description = "A valid UTC timestamp is required when applying a care plan adjustment receipt.",
        Conditions = "Attempting to apply an adjustment receipt or record retry timestamp without a valid UTC timestamp.",
        Distinctions = "Enforces AppliedIntegrity and TimeProvider boundary per SPEC 5.2 and ADR-010.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AppliedTimestampRequired =
        Error.Validation("CropSeason.AppliedTimestampRequired", "A valid UTC timestamp is required when applying a care plan adjustment receipt.");

    [ErrorMetadata(
        Description = "Care plan adjustment is in a terminal state and cannot transition.",
        Conditions = "Attempting to mutate an adjustment that is already Applied, Superseded, or Failed.",
        Distinctions = "Enforces terminal receipt immutability per SPEC 4.3 and 5.2.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidAdjustmentStatusTransition =
        Error.Conflict("CropSeason.InvalidAdjustmentStatusTransition", "Care plan adjustment is in a terminal state and cannot transition.");

    [ErrorMetadata(
        Description = "Failure error code is not in the allowed safe error code catalog.",
        Conditions = "Attempting to record an unapproved or raw exception error message on a care plan adjustment.",
        Distinctions = "Prevents raw exception or sensitive data persistence per SPEC 4.2.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidFailureErrorCode =
        Error.Validation("CropSeason.InvalidFailureErrorCode", "Failure error code is not in the allowed safe error code catalog.");

    [ErrorMetadata(
        Description = "An older due pending adjustment exists on the same target and must be applied first.",
        Conditions = "Attempting to apply a newer adjustment out of chronological order while an older due pending adjustment exists.",
        Distinctions = "Enforces chronological target chain ordering per SPEC 3.1.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdjustmentOrderViolation =
        Error.Conflict("CropSeason.AdjustmentOrderViolation", "An older due pending adjustment exists on the same target and must be applied first.");

    [ErrorMetadata(NoCarePlanCode,
        Description = "Care plan has not been applied to this crop season.",
        Conditions = "Attempting to view or adjust a care plan on a crop season that does not have an applied care plan yet.",
        Distinctions = "Distinct from CropSeason.NotFound (the crop season exists and belongs to the caller, but has no care plan applied).",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NoCarePlan =
        Error.NotFound(NoCarePlanCode, "Care plan has not been applied to this crop season.");

    public const string ProtocolNotPublishedCode = "CropSeason.ProtocolNotPublished";

    [ErrorMetadata(ProtocolNotPublishedCode,
        Description = "Selected cooperative VietGAP protocol is not published.",
        Conditions = "Attempting to start a crop season or apply a care plan against a Draft, Superseded, or Retired protocol version.",
        Distinctions = "Enforces cooperative protocol governance release gate per GBR-44 and GBR-119.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ProtocolNotPublished =
        Error.Conflict(ProtocolNotPublishedCode, "The selected cooperative VietGAP protocol must be published before use in a crop season.");

    public const string ProtocolNotEffectiveCode = "CropSeason.ProtocolNotEffective";

    [ErrorMetadata(ProtocolNotEffectiveCode,
        Description = "The selected cooperative VietGAP protocol is not effective.",
        Conditions = "Selecting or applying a protocol that is not effective for the orchard on the current Vietnam date.",
        Distinctions = "Publication and effectiveness are validated separately.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ProtocolNotEffective =
        Error.Conflict(ProtocolNotEffectiveCode, "The selected cooperative VietGAP protocol is not effective for this orchard.");

    public const string ProtocolScopeExcludedCode = "CropSeason.ProtocolScopeExcluded";

    [ErrorMetadata(ProtocolScopeExcludedCode,
        Description = "Member orchard is outside the designated scope of the selected cooperative protocol.",
        Conditions = "Attempting to create a crop season with a DesignatedOrchards protocol that was not assigned to the orchard.",
        Distinctions = "Enforces cooperative designation scope boundary per GBR-44 and GBR-119.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ProtocolScopeExcluded =
        Error.Conflict(ProtocolScopeExcludedCode, "This orchard is not included in the designated scope of the selected cooperative protocol.");

    public const string UnresolvedMandatoryObligationsCode = "CropSeason.UnresolvedMandatoryObligations";

    [ErrorMetadata(UnresolvedMandatoryObligationsCode,
        Description = "Cannot transition stage or close season while due mandatory VietGAP obligations remain unresolved.",
        Conditions = "One or more due Mandatory expected care items have not reached Verified or ExceptionApproved compliance status.",
        Distinctions = "Distinct from CropSeason.UnfinishedTasksRemain; enforces VietGAP protocol compliance gate per GBR-77, GBR-79, and GBR-124.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error UnresolvedMandatoryObligations =
        Error.Conflict(UnresolvedMandatoryObligationsCode, "Cannot proceed while due mandatory VietGAP protocol obligations remain unresolved.");

    public const string PendingExceptionAlreadyExistsCode = "CropSeason.PendingExceptionAlreadyExists";

    [ErrorMetadata(PendingExceptionAlreadyExistsCode,
        Description = "A cooperative exception review request is already pending for this care action.",
        Conditions = "Submitting a care plan adjustment while a prior MajorExceptionRequired request on the same action is still PendingExceptionReview.",
        Distinctions = "Prevents conflicting pending exception requests per UC-049 and UC-088.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PendingExceptionAlreadyExists =
        Error.Conflict(PendingExceptionAlreadyExistsCode, "An exception review request is already pending cooperative approval for this care action.");

    [ErrorMetadata(
        Description = "The change would put an application inside its pre-harvest cutoff.",
        Conditions = "An application window overlaps the cutoff for the verified planned harvest, or a protocol proposes a cutoff below the prior rule or the product label.",
        Distinctions = "Schedule changes remain forbidden at any enforcement level and within schedule tolerance.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PhiShorteningForbidden = Error.Conflict(
        "CarePlanAdjustment.PhiShorteningForbidden", "The adjustment would shorten the verified pre-harvest interval.");

    [ErrorMetadata(
        Description = "Verified planned harvest or applicable label evidence is incomplete.",
        Conditions = "A schedule change cannot be proved safe, or an update to a published protocol replaces a pinned product or adds or increases its default quantity.",
        Distinctions = "A change is blocked before a shorter pre-harvest interval can be established.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PhiEvidenceInsufficient = Error.Conflict(
        "CarePlanAdjustment.PhiEvidenceInsufficient", "Verified planned harvest and applicable label evidence are required.");

    public const string ExpectedYieldInvalidCode = "CropSeason.ExpectedYieldInvalid";
    [ErrorMetadata(ExpectedYieldInvalidCode, Description = "The expected yield is invalid.",
        Conditions = "Only part of the outlook, the previous yield, start and end is given, the previous yield is not positive with at most two decimals, the period ends before it starts, starts before the season or is longer than one year.",
        Distinctions = "Leaving all values empty clears the estimate.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ExpectedYieldInvalid = Error.Validation(ExpectedYieldInvalidCode, "The expected yield or harvest period is invalid.");
}
