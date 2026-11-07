using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class VarietyLifecycleValidationCodes
{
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
        Description = "Default inventory item identifier cannot be empty.",
        Conditions = "Default inventory item ID is specified as empty GUID.",
        Distinctions = "Guid non-empty validation for inventory reference.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DefaultInventoryItemIdInvalid = "VarietyLifecycle.DefaultInventoryItemId.Invalid";
}
