using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.VarietyLifecycles.Validation;

public static class VarietyLifecycleValidationCodes
{
    [ValidationCodeMetadata(Description = "A preview must be for one create or update proposal.",
        Conditions = "The payload contains both proposals, no proposal, or does not match its target identifier.",
        Distinctions = "Applies to read-only publication impact previews.", DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PreviewProposalRequired = "VarietyLifecycle.Preview.ProposalRequired";

    [ValidationCodeMetadata(Description = "Excluded orchard identifiers must be unique and nonempty.",
        Conditions = "The excluded list has duplicate or empty identifiers or exceeds 500 entries.",
        Distinctions = "Applies to exclusions, separate from designated orchards.", DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ExcludedOrchardsInvalid = "VarietyLifecycle.ExcludedOrchardIds.Invalid";

    [ValidationCodeMetadata(
        Description = "Variety lifecycle identifier is required.",
        Conditions = "Variety lifecycle identifier is missing, null, or empty GUID.",
        Distinctions = "Field-level validation error for variety lifecycle identifier reference.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdRequired = "VarietyLifecycle.Id.Required";

    [ValidationCodeMetadata(
        Description = "Variety identifier is required.",
        Conditions = "Variety identifier is missing, null, or empty GUID.",
        Distinctions = "Field-level validation error for target variety reference.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string VarietyIdRequired = "VarietyLifecycle.VarietyId.Required";

    [ValidationCodeMetadata(
        Description = "Effective date is required.",
        Conditions = "Effective date field is missing or default.",
        Distinctions = "Field-level validation error for template effective date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string EffectiveDateRequired = "VarietyLifecycle.EffectiveDate.Required";

    [ValidationCodeMetadata(
        Description = "Row version concurrency token is required.",
        Conditions = "Row version is missing, null, empty, or whitespace when updating a variety lifecycle template.",
        Distinctions = "Field-level validation error for optimistic concurrency check.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "VarietyLifecycle.RowVersion.Required";

    [ValidationCodeMetadata(
        Description = "Row version must be a valid base64 string decoding to 8 bytes.",
        Conditions = "Row version is not valid base64 or does not decode to exactly 8 bytes.",
        Distinctions = "Malformed client row version format error.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionInvalid = "VarietyLifecycle.RowVersion.Invalid";

    [ValidationCodeMetadata(
        Description = "Reason cannot exceed 500 characters.",
        Conditions = "Update reason exceeds the maximum allowed length of 500 characters.",
        Distinctions = "Audit change reason length limit per ADR-021.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonTooLong = "VarietyLifecycle.Reason.TooLong";

    [ValidationCodeMetadata(
        Description = "Variety lifecycle must contain at least one lifecycle stage.",
        Conditions = "Stages collection is null or empty.",
        Distinctions = "Enforces baseline lifecycle template completeness per UC-045.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StagesRequired = "VarietyLifecycle.Stages.Required";

    [ValidationCodeMetadata(
        Description = "Lifecycle stage element cannot be null.",
        Conditions = "Stages collection contains a null element.",
        Distinctions = "Null element guard in stages collection.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StagesElementRequired = "VarietyLifecycle.Stages.ElementRequired";

    [ValidationCodeMetadata(
        Description = "Stage order must be greater than zero.",
        Conditions = "Stage order is less than or equal to zero.",
        Distinctions = "Enforces positive integer stage order per GBR-42.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StageOrderInvalid = "VarietyLifecycle.StageOrder.Invalid";

    [ValidationCodeMetadata(
        Description = "Duplicate stage order within the same lifecycle stages.",
        Conditions = "Stage order is repeated within the stages collection.",
        Distinctions = "Enforces unique stage ordering per GBR-42.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StageOrderDuplicate = "VarietyLifecycle.StageOrder.Duplicate";

    [ValidationCodeMetadata(
        Description = "Stage name is required.",
        Conditions = "Stage name is missing, null, empty, or whitespace.",
        Distinctions = "Enforces mandatory stage identification.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StageNameRequired = "VarietyLifecycle.StageName.Required";

    [ValidationCodeMetadata(
        Description = "Stage name cannot exceed 100 characters.",
        Conditions = "Stage name exceeds maximum allowed length of 100 characters.",
        Distinctions = "Field length restriction per schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StageNameTooLong = "VarietyLifecycle.StageName.TooLong";

    [ValidationCodeMetadata(
        Description = "Seasonal stages collection cannot be null.",
        Conditions = "Seasonal stages collection is null.",
        Distinctions = "Null collection guard for seasonal stages.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SeasonalStagesNotNull = "VarietyLifecycle.SeasonalStages.NotNull";

    [ValidationCodeMetadata(
        Description = "At least one lifecycle stage must contain seasonal stages.",
        Conditions = "Across all lifecycle stages, no seasonal stage is defined.",
        Distinctions = "Enforces biological stage hierarchy per GBR-42 and UC-045.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SeasonalStagesRequired = "VarietyLifecycle.SeasonalStages.Required";

    [ValidationCodeMetadata(
        Description = "Seasonal stage element cannot be null.",
        Conditions = "Seasonal stages collection contains a null element.",
        Distinctions = "Null element guard in seasonal stages collection.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SeasonalStagesElementRequired = "VarietyLifecycle.SeasonalStages.ElementRequired";

    [ValidationCodeMetadata(
        Description = "Seasonal stage order must be greater than zero.",
        Conditions = "Seasonal stage order is less than or equal to zero.",
        Distinctions = "Enforces positive integer seasonal stage order per GBR-42.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SeasonalStageOrderInvalid = "VarietyLifecycle.SeasonalStageOrder.Invalid";

    [ValidationCodeMetadata(
        Description = "Duplicate seasonal stage order within the same lifecycle stage.",
        Conditions = "Seasonal stage order is repeated within the same parent lifecycle stage.",
        Distinctions = "Enforces unique seasonal stage ordering per GBR-42.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SeasonalStageOrderDuplicate = "VarietyLifecycle.SeasonalStageOrder.Duplicate";

    [ValidationCodeMetadata(
        Description = "Seasonal stage name is required.",
        Conditions = "Seasonal stage name is missing, null, empty, or whitespace.",
        Distinctions = "Enforces mandatory seasonal stage identification.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SeasonalStageNameRequired = "VarietyLifecycle.SeasonalStageName.Required";

    [ValidationCodeMetadata(
        Description = "Seasonal stage name cannot exceed 100 characters.",
        Conditions = "Seasonal stage name exceeds maximum allowed length of 100 characters.",
        Distinctions = "Field length restriction per schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SeasonalStageNameTooLong = "VarietyLifecycle.SeasonalStageName.TooLong";

    [ValidationCodeMetadata(
        Description = "Care actions collection cannot be null.",
        Conditions = "Care actions collection is null.",
        Distinctions = "Null collection guard for care actions.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CareActionsNotNull = "VarietyLifecycle.CareActions.NotNull";

    [ValidationCodeMetadata(
        Description = "Care action element cannot be null.",
        Conditions = "Care actions collection contains a null element.",
        Distinctions = "Null element guard in care actions collection.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CareActionsElementRequired = "VarietyLifecycle.CareActions.ElementRequired";

    [ValidationCodeMetadata(
        Description = "Care type is required.",
        Conditions = "Care type is missing, null, empty, or whitespace.",
        Distinctions = "Enforces mandatory care type specification per GBR-43.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CareTypeRequired = "VarietyLifecycle.CareType.Required";

    [ValidationCodeMetadata(
        Description = "Care type cannot exceed 100 characters.",
        Conditions = "Care type exceeds maximum allowed length of 100 characters.",
        Distinctions = "Field length restriction per schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CareTypeTooLong = "VarietyLifecycle.CareType.TooLong";

    [ValidationCodeMetadata(
        Description = "Recurrence must be either Recurring or OneTime.",
        Conditions = "Recurrence value is not Recurring or OneTime.",
        Distinctions = "Enum validity check per GBR-43.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RecurrenceInvalid = "VarietyLifecycle.Recurrence.Invalid";

    [ValidationCodeMetadata(
        Description = "Recurring care action must have cycle interval days greater than zero and no milestone.",
        Conditions = "Recurrence is Recurring but cycleIntervalDays is null or <= 0, or milestone is specified.",
        Distinctions = "Enforces mutual exclusivity of recurring care action rules per GBR-43.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RecurringRuleInvalid = "VarietyLifecycle.RecurringRule.Invalid";

    [ValidationCodeMetadata(
        Description = "One-time care action must have milestone and no cycle interval days.",
        Conditions = "Recurrence is OneTime but milestone is missing, empty, exceeds 150 characters, or cycleIntervalDays is specified.",
        Distinctions = "Enforces mutual exclusivity of one-time care action rules per GBR-43.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OneTimeRuleInvalid = "VarietyLifecycle.OneTimeRule.Invalid";

    [ValidationCodeMetadata(
        Description = "Default quantity must be greater than zero when specified.",
        Conditions = "Default quantity is less than or equal to zero or exceeds maximum decimal precision.",
        Distinctions = "Enforces positive material quantity per ADR-019.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DefaultQuantityInvalid = "VarietyLifecycle.DefaultQuantity.Invalid";

    [ValidationCodeMetadata(
        Description = "Default quantity cannot have more than 4 decimal places.",
        Conditions = "Default quantity scale exceeds 4 decimal places.",
        Distinctions = "Decimal(18,4) scale restriction per ADR-019.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DefaultQuantityScalePrecision = "VarietyLifecycle.DefaultQuantity.ScalePrecision";

    [ValidationCodeMetadata(
        Description = "Default input product identifier cannot be empty.",
        Conditions = "Default input product ID is specified as empty GUID.",
        Distinctions = "Guid non-empty validation for cooperative input product reference.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DefaultInputProductIdInvalid = "VarietyLifecycle.DefaultInputProductId.Invalid";

    [ValidationCodeMetadata(
        Description = "Protocol code is required.",
        Conditions = "Protocol code is missing, null, empty, or whitespace.",
        Distinctions = "Mandatory cooperative protocol identifier code.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ProtocolCodeRequired = "VarietyLifecycle.ProtocolCode.Required";

    [ValidationCodeMetadata(
        Description = "Protocol code cannot exceed 50 characters.",
        Conditions = "Trimmed protocol code exceeds 50 characters.",
        Distinctions = "Field length restriction per VarietyLifecycles schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ProtocolCodeTooLong = "VarietyLifecycle.ProtocolCode.TooLong";

    [ValidationCodeMetadata(
        Description = "Protocol name is required.",
        Conditions = "Protocol name is missing, null, empty, or whitespace.",
        Distinctions = "Mandatory human-readable VietGAP protocol title.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ProtocolNameRequired = "VarietyLifecycle.ProtocolName.Required";

    [ValidationCodeMetadata(
        Description = "Protocol name cannot exceed 200 characters.",
        Conditions = "Trimmed protocol name exceeds 200 characters.",
        Distinctions = "Field length restriction per VarietyLifecycles schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ProtocolNameTooLong = "VarietyLifecycle.ProtocolName.TooLong";

    [ValidationCodeMetadata(
        Description = "Standard code is required.",
        Conditions = "Standard code is missing, empty, or whitespace when supplied.",
        Distinctions = "Mandatory VietGAP standard reference such as TCVN 11892-1:2017.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StandardCodeRequired = "VarietyLifecycle.StandardCode.Required";

    [ValidationCodeMetadata(
        Description = "Standard code cannot exceed 50 characters.",
        Conditions = "Trimmed standard code exceeds 50 characters.",
        Distinctions = "Field length restriction per VarietyLifecycles schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StandardCodeTooLong = "VarietyLifecycle.StandardCode.TooLong";

    [ValidationCodeMetadata(
        Description = "Standard version is required.",
        Conditions = "Standard version is missing, empty, or whitespace when supplied.",
        Distinctions = "Mandatory standard edition identifier.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StandardVersionRequired = "VarietyLifecycle.StandardVersion.Required";

    [ValidationCodeMetadata(
        Description = "Standard version cannot exceed 30 characters.",
        Conditions = "Trimmed standard version exceeds 30 characters.",
        Distinctions = "Field length restriction per VarietyLifecycles schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StandardVersionTooLong = "VarietyLifecycle.StandardVersion.TooLong";

    [ValidationCodeMetadata(
        Description = "Technical reference cannot exceed 500 characters.",
        Conditions = "Trimmed technical reference exceeds 500 characters.",
        Distinctions = "Optional regulatory citation storage cap.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TechnicalReferenceTooLong = "VarietyLifecycle.TechnicalReference.TooLong";

    [ValidationCodeMetadata(
        Description = "Protocol scope type is invalid.",
        Conditions = "Scope type is outside AllVarietyOrchards and DesignatedOrchards.",
        Distinctions = "Enum validity check per GBR-119.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ScopeTypeInvalid = "VarietyLifecycle.ScopeType.Invalid";

    [ValidationCodeMetadata(
        Description = "Designated orchard identifiers are required.",
        Conditions = "ScopeType is DesignatedOrchards and designatedOrchardIds is missing or empty.",
        Distinctions = "Required target orchard list when using DesignatedOrchards scope.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DesignatedOrchardsRequired = "VarietyLifecycle.DesignatedOrchards.Required";

    [ValidationCodeMetadata(
        Description = "Designated orchard identifier cannot be empty.",
        Conditions = "designatedOrchardIds contains an empty GUID.",
        Distinctions = "Element GUID validation for designated orchards.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DesignatedOrchardsInvalidId = "VarietyLifecycle.DesignatedOrchards.InvalidId";

    [ValidationCodeMetadata(
        Description = "Approver technical title is required to publish a protocol.",
        Conditions = "PublishImmediately is true and approverTechnicalTitle is missing or whitespace.",
        Distinctions = "Enforces qualified technical signatory per GBR-120.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ApproverTechnicalTitleRequired = "VarietyLifecycle.ApproverTechnicalTitle.Required";

    [ValidationCodeMetadata(
        Description = "Approver technical title cannot exceed 150 characters.",
        Conditions = "Trimmed approver technical title exceeds 150 characters.",
        Distinctions = "Field length restriction per VarietyLifecycles schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ApproverTechnicalTitleTooLong = "VarietyLifecycle.ApproverTechnicalTitle.TooLong";

    [ValidationCodeMetadata(
        Description = "Approver credential reference is required to publish a protocol.",
        Conditions = "PublishImmediately is true and approverCredentialRef is missing or whitespace.",
        Distinctions = "Enforces technical certification reference per GBR-120.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ApproverCredentialRefRequired = "VarietyLifecycle.ApproverCredentialRef.Required";

    [ValidationCodeMetadata(
        Description = "Approver credential reference cannot exceed 200 characters.",
        Conditions = "Trimmed approver credential reference exceeds 200 characters.",
        Distinctions = "Field length restriction per VarietyLifecycles schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ApproverCredentialRefTooLong = "VarietyLifecycle.ApproverCredentialRef.TooLong";

    [ValidationCodeMetadata(
        Description = "Change summary is required when publishing a new protocol version.",
        Conditions = "Publishing a new version of a published protocol without a change summary.",
        Distinctions = "Enforces version diff auditability per UC-046.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ChangeSummaryRequired = "VarietyLifecycle.ChangeSummary.Required";

    [ValidationCodeMetadata(
        Description = "Change summary cannot exceed 1000 characters.",
        Conditions = "Trimmed change summary exceeds 1000 characters.",
        Distinctions = "Field length restriction per VarietyLifecycles schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ChangeSummaryTooLong = "VarietyLifecycle.ChangeSummary.TooLong";

    [ValidationCodeMetadata(
        Description = "Stage description cannot exceed 500 characters.",
        Conditions = "Trimmed stage description exceeds 500 characters.",
        Distinctions = "Field length restriction per stage schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StageDescriptionTooLong = "VarietyLifecycle.StageDescription.TooLong";

    [ValidationCodeMetadata(
        Description = "VietGAP clause reference cannot exceed 100 characters.",
        Conditions = "Trimmed VietGAP clause reference exceeds 100 characters.",
        Distinctions = "Field length restriction per stage schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string VietGapClauseRefTooLong = "VarietyLifecycle.VietGapClauseRef.TooLong";

    [ValidationCodeMetadata(
        Description = "Expected seasonal stage duration days must be greater than zero.",
        Conditions = "ExpectedDurationDays is specified and less than or equal to zero.",
        Distinctions = "Field-level positivity check for seasonal stage duration.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ExpectedDurationDaysInvalid = "VarietyLifecycle.ExpectedDurationDays.Invalid";

    [ValidationCodeMetadata(
        Description = "Transition criteria cannot exceed 500 characters.",
        Conditions = "Trimmed transition criteria exceeds 500 characters.",
        Distinctions = "Field length restriction per SeasonalStages schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string TransitionCriteriaTooLong = "VarietyLifecycle.TransitionCriteria.TooLong";

    [ValidationCodeMetadata(
        Description = "Care action enforcement level is invalid.",
        Conditions = "Supplied enforcement level is outside Mandatory, Recommended, and Advisory.",
        Distinctions = "Enum validity check per GBR-121.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string EnforcementLevelInvalid = "VarietyLifecycle.EnforcementLevel.Invalid";

    [ValidationCodeMetadata(
        Description = "Allowed tolerance days must be zero or greater.",
        Conditions = "AllowedToleranceDays is less than zero.",
        Distinctions = "Non-negative tolerance check per CareActions schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AllowedToleranceDaysInvalid = "VarietyLifecycle.AllowedToleranceDays.Invalid";

    [ValidationCodeMetadata(
        Description = "VietGAP criterion code cannot exceed 100 characters.",
        Conditions = "Trimmed VietGAP criterion code exceeds 100 characters.",
        Distinctions = "Field length restriction per CareActions schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string VietGapCriterionCodeTooLong = "VarietyLifecycle.VietGapCriterionCode.TooLong";

    [ValidationCodeMetadata(
        Description = "Recommended dosage cannot exceed 200 characters.",
        Conditions = "Trimmed recommended dosage exceeds 200 characters.",
        Distinctions = "Field length restriction per CareActions schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RecommendedDosageTooLong = "VarietyLifecycle.RecommendedDosage.TooLong";

    [ValidationCodeMetadata(
        Description = "Pre-harvest cutoff days must be zero or greater.",
        Conditions = "PreHarvestCutoffDays is specified and less than zero.",
        Distinctions = "Non-negative cutoff days check per CareActions schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PreHarvestCutoffDaysInvalid = "VarietyLifecycle.PreHarvestCutoffDays.Invalid";

    [ValidationCodeMetadata(
        Description = "Exception review decision is required.",
        Conditions = "Decision is missing, null, empty, or whitespace when reviewing an exception.",
        Distinctions = "Mandatory decision input in UC-088.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ExceptionDecisionRequired = "VarietyLifecycle.ExceptionDecision.Required";

    [ValidationCodeMetadata(
        Description = "Exception review decision must be Approve or Reject.",
        Conditions = "Non-empty decision value is not Approve or Reject.",
        Distinctions = "Case-sensitive decision literal validation in UC-088.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ExceptionDecisionInvalid = "VarietyLifecycle.ExceptionDecision.Invalid";

    [ValidationCodeMetadata(
        Description = "Review decision note is required.",
        Conditions = "ReviewDecisionNote is missing or whitespace when reviewing an exception.",
        Distinctions = "Mandatory cooperative justification in UC-088.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReviewDecisionNoteRequired = "VarietyLifecycle.ReviewDecisionNote.Required";

    [ValidationCodeMetadata(
        Description = "Review decision note cannot exceed 500 characters.",
        Conditions = "Trimmed review decision note exceeds 500 characters.",
        Distinctions = "Field length restriction per CarePlanAdjustments schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReviewDecisionNoteTooLong = "VarietyLifecycle.ReviewDecisionNote.TooLong";

    [ValidationCodeMetadata(
        Description = "Reviewer credential reference is required.",
        Conditions = "ReviewerCredentialRef is missing or whitespace when reviewing an exception.",
        Distinctions = "Mandatory technical reviewer credential reference per UC-088.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReviewerCredentialRefRequired = "VarietyLifecycle.ReviewerCredentialRef.Required";

    [ValidationCodeMetadata(
        Description = "Reviewer credential reference cannot exceed 200 characters.",
        Conditions = "Trimmed reviewer credential reference exceeds 200 characters.",
        Distinctions = "Field length restriction per CarePlanAdjustments schema.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReviewerCredentialRefTooLong = "VarietyLifecycle.ReviewerCredentialRef.TooLong";

    [ValidationCodeMetadata(
        Description = "Orchard identifier cannot be empty GUID.",
        Conditions = "Optional memberOrchardId parameter is provided as empty GUID.",
        Distinctions = "Guid non-empty check when filtering by orchard.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AdoptionOrchardIdInvalid = "VarietyLifecycle.OrchardId.Invalid";
}
