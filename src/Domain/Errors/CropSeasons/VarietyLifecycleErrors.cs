using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class VarietyLifecycleErrors
{
    [ErrorMetadata(Description = "The proposed publication dates are invalid.",
        Conditions = "The effective end date precedes the start date or publication would be retroactive.",
        Distinctions = "Applies to the proposed publication calendar before evaluating orchard conflicts.",
        DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidEffectiveRange =
        Error.Validation("VarietyLifecycle.InvalidEffectiveRange", "The proposed publication dates are invalid.");

    [ErrorMetadata(Description = "The publication impact must be reviewed again.",
        Conditions = "The preview is missing or its inputs, relevant records or effective day changed.",
        Distinctions = "A new preview is required. A conflicting orchard range is reported separately.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ImpactChanged =
        Error.Conflict("VarietyLifecycle.ImpactChanged", "Review the current publication impact before publishing.");

    public const string ScopeConflictCode = "VarietyLifecycle.ScopeConflict";

    [ErrorMetadata(ScopeConflictCode,
        Description = "Cooperative VietGAP protocol scopes or effective dates conflict.",
        Conditions = "There is no unique effective protocol, or publication would replace a different orchard scope.",
        Distinctions = "An orchard scope conflict requires reconciliation before a protocol can be selected or published.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ScopeConflict =
        Error.Conflict(ScopeConflictCode, "The effective dates or orchard scopes of the cooperative VietGAP protocols conflict.");

    [ErrorMetadata(
        Description = "The protocol draft cannot be deleted.",
        Conditions = "The protocol is not a draft or another record references its definition.",
        Distinctions = "Published protocol versions remain available for historical records.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DraftDeletionNotAllowed =
        Error.Conflict("VarietyLifecycle.DraftDeletionNotAllowed", "Only an unused protocol draft may be deleted.");

    public const string NotFoundCode = "VarietyLifecycle.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The cooperative variety VietGAP protocol was not found.",
        Conditions = "The requested variety lifecycle protocol ID does not exist or is not accessible to the caller.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Variety lifecycle with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Variety lifecycle must contain at least one lifecycle stage.",
        Conditions = "Attempting to create or validate a cooperative protocol without any lifecycle stages.",
        Distinctions = "Enforces baseline protocol completeness per UC-045.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StagesRequired =
        Error.Validation("VarietyLifecycle.StagesRequired", "Variety lifecycle must contain at least one lifecycle stage.");

    [ErrorMetadata(
        Description = "At least one lifecycle stage must contain seasonal stages.",
        Conditions = "Attempting to validate a cooperative protocol where no stage contains seasonal stages.",
        Distinctions = "Enforces biological stage hierarchy per GBR-42 and UC-045.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SeasonalStagesRequired =
        Error.Validation("VarietyLifecycle.SeasonalStagesRequired", "At least one lifecycle stage must contain seasonal stages.");

    [ErrorMetadata(
        Description = "Duplicate stage order within the same lifecycle parent scope.",
        Conditions = "Attempting to assign a stage order that already exists within the same parent lifecycle stage.",
        Distinctions = "Enforces unique stage ordering per GBR-42.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DuplicateStageOrder =
        Error.Validation("VarietyLifecycle.DuplicateStageOrder", "Duplicate stage order within the same parent scope.");

    [ErrorMetadata(
        Description = "Stage order must be greater than zero.",
        Conditions = "Attempting to assign a stage order less than or equal to zero.",
        Distinctions = "Enforces positive integer stage order per GBR-42.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidStageOrder =
        Error.Validation("VarietyLifecycle.InvalidStageOrder", "Stage order must be greater than zero.");

    [ErrorMetadata(
        Description = "Lifecycle version must be greater than or equal to one.",
        Conditions = "Attempting to initialize a variety lifecycle protocol with a version less than one.",
        Distinctions = "Enforces version sequencing per GBR-13 and GBR-45.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidVersion =
        Error.Validation("VarietyLifecycle.InvalidVersion", "Lifecycle version must be greater than or equal to one.");

    [ErrorMetadata(
        Description = "Stage name cannot be empty.",
        Conditions = "Attempting to create a lifecycle stage or seasonal stage with an empty name.",
        Distinctions = "Enforces mandatory stage identification per UC-045.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StageNameRequired =
        Error.Validation("VarietyLifecycle.StageNameRequired", "Stage name cannot be empty.");

    [ErrorMetadata(
        Description = "Care action care type cannot be empty.",
        Conditions = "Attempting to define a care action without specifying the care type.",
        Distinctions = "Enforces mandatory care action specification per GBR-43.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CareTypeRequired =
        Error.Validation("VarietyLifecycle.CareTypeRequired", "Care action care type cannot be empty.");

    [ErrorMetadata(
        Description = "Care action recurrence rule is invalid.",
        Conditions = "Recurring action lacks positive cycle interval or specifies milestone; or one-time action lacks milestone or specifies cycle interval.",
        Distinctions = "Enforces mutual exclusivity of recurrence rules per GBR-43.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidRecurrenceRule =
        Error.Validation("VarietyLifecycle.InvalidRecurrenceRule", "Care action recurrence rule is invalid.");

    [ErrorMetadata(
        Description = "Default quantity must be greater than zero when specified.",
        Conditions = "Attempting to specify a non-positive default material quantity for a care action.",
        Distinctions = "Enforces positive material dosage norm per ADR-019 and GBR-83.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidDefaultQuantity =
        Error.Validation("VarietyLifecycle.InvalidDefaultQuantity", "Default quantity must be greater than zero when specified.");

    public const string ProhibitedInputProductCode = "VarietyLifecycle.ProhibitedInputProduct";

    [ErrorMetadata(ProhibitedInputProductCode,
        Description = "Prohibited agricultural input product cannot be configured in a VietGAP protocol care action.",
        Conditions = "Attempting to link a default input product whose VietGapPermittedStatus is Prohibited.",
        Distinctions = "Enforces TCVN 11892-1:2017 §3.2.2.2 pesticide/fertilizer prohibition per GBR-43 and GBR-122.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ProhibitedInputProduct =
        Error.Validation(ProhibitedInputProductCode, "Prohibited agricultural input products cannot be configured in a VietGAP protocol.");

    public const string CannotUpdateHistoricalVersionCode = "VarietyLifecycle.CannotUpdateHistoricalVersion";

    [ErrorMetadata(CannotUpdateHistoricalVersionCode,
        Description = "Only the current active protocol or a draft protocol can be updated.",
        Conditions = "Attempting to update a superseded, retired, or non-current historical variety lifecycle version.",
        Distinctions = "Prevents historical version branching per GBR-13 and GBR-45.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotUpdateHistoricalVersion =
        Error.Conflict(CannotUpdateHistoricalVersionCode, "Only the current active protocol or a draft protocol can be updated.");

    public const string ActiveLifecycleAlreadyExistsCode = "VarietyLifecycle.ActiveLifecycleAlreadyExists";

    [ErrorMetadata(ActiveLifecycleAlreadyExistsCode,
        Description = "A cooperative VietGAP protocol already exists for this variety.",
        Conditions = "Attempting to create a duplicate cooperative variety lifecycle protocol when one already exists for the variety.",
        Distinctions = "Enforces single cooperative protocol lineage per variety per GBR-41 and GBR-45.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ActiveLifecycleAlreadyExists =
        Error.Conflict(ActiveLifecycleAlreadyExistsCode, "A cooperative variety lifecycle protocol already exists for this variety.");

    public const string EffectiveDatePrecedesCurrentCode = "VarietyLifecycle.EffectiveDatePrecedesCurrent";

    [ErrorMetadata(EffectiveDatePrecedesCurrentCode,
        Description = "New version effective date must be on or after current version effective date.",
        Conditions = "Attempting to publish a new protocol version with an effective date earlier than the current version.",
        Distinctions = "Enforces chronological version ordering per GBR-45.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error EffectiveDatePrecedesCurrent =
        Error.Validation(EffectiveDatePrecedesCurrentCode, "New version effective date must be on or after current version effective date.");

    public const string ApproverCredentialsRequiredCode = "VarietyLifecycle.ApproverCredentialsRequired";

    [ErrorMetadata(ApproverCredentialsRequiredCode,
        Description = "Approver technical title and credential reference are required to publish a VietGAP protocol.",
        Conditions = "Attempting to publish a cooperative protocol without technical approver metadata.",
        Distinctions = "Enforces VietGAP governance qualification proof per TCVN 11892-1:2017 and GBR-120.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ApproverCredentialsRequired =
        Error.Validation(ApproverCredentialsRequiredCode, "Approver technical title and credential reference are required to publish a VietGAP protocol.");

    public const string ChangeSummaryRequiredCode = "VarietyLifecycle.ChangeSummaryRequired";

    [ErrorMetadata(ChangeSummaryRequiredCode,
        Description = "A change summary is required when publishing a new protocol version.",
        Conditions = "Attempting to revise and publish a new version of an existing protocol without specifying changeSummary.",
        Distinctions = "Enforces version revision traceability per GBR-120 and UC-046.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ChangeSummaryRequired =
        Error.Validation(ChangeSummaryRequiredCode, "A change summary is required when publishing a new protocol version.");

    public const string DesignatedOrchardsRequiredCode = "VarietyLifecycle.DesignatedOrchardsRequired";

    [ErrorMetadata(DesignatedOrchardsRequiredCode,
        Description = "Designated orchard identifiers are required when protocol scope is DesignatedOrchards.",
        Conditions = "Creating or publishing a protocol with ScopeType equal to DesignatedOrchards and an empty orchard list.",
        Distinctions = "Distinct from invalid orchard ID format; enforces non-empty targeted assignment.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DesignatedOrchardsRequired =
        Error.Validation(DesignatedOrchardsRequiredCode, "At least one designated orchard must be specified when scopeType is DesignatedOrchards.");

    public const string InvalidExpectedDurationDaysCode = "VarietyLifecycle.InvalidExpectedDurationDays";

    [ErrorMetadata(InvalidExpectedDurationDaysCode,
        Description = "Expected seasonal stage duration days must be greater than zero when specified.",
        Conditions = "Specifying a zero or negative expectedDurationDays on a seasonal stage.",
        Distinctions = "Matches database check constraint CK_SeasonalStages_ExpectedDurationDays.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidExpectedDurationDays =
        Error.Validation(InvalidExpectedDurationDaysCode, "Expected duration days must be greater than zero when specified.");

    public const string InvalidToleranceDaysCode = "VarietyLifecycle.InvalidToleranceDays";

    [ErrorMetadata(InvalidToleranceDaysCode,
        Description = "Allowed tolerance days must be zero or greater.",
        Conditions = "Specifying a negative allowedToleranceDays on a care action.",
        Distinctions = "Enforces non-negative tolerance window for 3-tier enforcement per GBR-121.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidToleranceDays =
        Error.Validation(InvalidToleranceDaysCode, "Allowed tolerance days must be greater than or equal to zero.");

    public const string InvalidPreHarvestCutoffDaysCode = "VarietyLifecycle.InvalidPreHarvestCutoffDays";

    [ErrorMetadata(InvalidPreHarvestCutoffDaysCode,
        Description = "Pre-harvest cutoff days must be zero or greater when specified.",
        Conditions = "Specifying a negative preHarvestCutoffDays on a care action.",
        Distinctions = "Enforces non-negative pre-harvest withholding rule per TCVN 11892-1:2017 §3.2.3.1.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidPreHarvestCutoffDays =
        Error.Validation(InvalidPreHarvestCutoffDaysCode, "Pre-harvest cutoff days must be greater than or equal to zero when specified.");

    public const string AdoptionNotFoundCode = "VarietyLifecycle.AdoptionNotFound";

    [ErrorMetadata(AdoptionNotFoundCode,
        Description = "Protocol adoption record was not found for the member orchard.",
        Conditions = "Attempting to acknowledge a cooperative protocol that has not been published or does not apply to the orchard.",
        Distinctions = "Enforces scope visibility and adoption existence per GBR-45.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdoptionNotFound =
        Error.NotFound(AdoptionNotFoundCode, "Protocol adoption record was not found for this orchard.");

    public const string AdoptionSupersededCode = "VarietyLifecycle.AdoptionSuperseded";

    [ErrorMetadata(AdoptionSupersededCode,
        Description = "Protocol adoption has already been superseded by a newer protocol version.",
        Conditions = "Attempting to acknowledge a protocol adoption whose protocol version has already been superseded or retired.",
        Distinctions = "Orchard owners must acknowledge the latest applicable protocol version.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdoptionSuperseded =
        Error.Conflict(AdoptionSupersededCode, "This protocol adoption has been superseded and cannot be acknowledged.");

    public const string ExceptionAdjustmentNotFoundCode = "VarietyLifecycle.ExceptionAdjustmentNotFound";

    [ErrorMetadata(ExceptionAdjustmentNotFoundCode,
        Description = "Care plan exception request was not found.",
        Conditions = "The specified care plan adjustment ID does not exist or does not require cooperative exception review.",
        Distinctions = "Scoped to UC-088 exception review operations.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error ExceptionAdjustmentNotFound(Guid adjustmentId) =>
        Error.NotFound(ExceptionAdjustmentNotFoundCode, $"Protocol exception adjustment '{adjustmentId}' was not found.");

    public const string ExceptionAlreadyReviewedCode = "VarietyLifecycle.ExceptionAlreadyReviewed";

    [ErrorMetadata(ExceptionAlreadyReviewedCode,
        Description = "Protocol exception request has already been reviewed or is no longer pending approval.",
        Conditions = "Attempting to approve or reject a care plan adjustment whose ApprovalStatus is not PendingExceptionReview.",
        Distinctions = "Prevents double-review state transitions in UC-088.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ExceptionAlreadyReviewed =
        Error.Conflict(ExceptionAlreadyReviewedCode, "This protocol exception request has already been reviewed.");
}
