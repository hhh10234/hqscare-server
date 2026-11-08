using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class CropSeasonErrors
{
    public const string NotFoundCode = "CropSeason.NotFound";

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
}
