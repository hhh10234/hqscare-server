using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class VarietyLifecycleErrors
{
    public const string NotFoundCode = "VarietyLifecycle.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The variety lifecycle template was not found.",
        Conditions = "The requested variety lifecycle template ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Variety lifecycle with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Variety lifecycle must contain at least one lifecycle stage.",
        Conditions = "Attempting to create or validate a variety lifecycle template without any lifecycle stages.",
        Distinctions = "Enforces baseline lifecycle template completeness per UC-045.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error StagesRequired =
        Error.Validation("VarietyLifecycle.StagesRequired", "Variety lifecycle must contain at least one lifecycle stage.");

    [ErrorMetadata(
        Description = "At least one lifecycle stage must contain seasonal stages.",
        Conditions = "Attempting to validate a variety lifecycle template where no stage contains seasonal stages.",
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
        Conditions = "Attempting to initialize a variety lifecycle template with a version less than one.",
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
        Distinctions = "Enforces positive inventory norm per ADR-019 and GBR-83.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidDefaultQuantity =
        Error.Validation("VarietyLifecycle.InvalidDefaultQuantity", "Default quantity must be greater than zero when specified.");

    [ErrorMetadata(
        Description = "Default inventory item must belong to the same member orchard.",
        Conditions = "Attempting to link a care action to an inventory item of a different orchard.",
        Distinctions = "Enforces orchard multi-tenancy boundary per GBR-83 and Decision 10.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CrossOrchardInventoryItem =
        Error.Validation("VarietyLifecycle.CrossOrchardInventoryItem", "Default inventory item must belong to the same member orchard.");

    public const string CannotUpdateHistoricalVersionCode = "VarietyLifecycle.CannotUpdateHistoricalVersion";

    [ErrorMetadata(CannotUpdateHistoricalVersionCode,
        Description = "Only the current active lifecycle template can be updated.",
        Conditions = "Attempting to update a historical or inactive variety lifecycle template.",
        Distinctions = "Prevents historical version branching per GBR-13 and GBR-45.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CannotUpdateHistoricalVersion =
        Error.Conflict(CannotUpdateHistoricalVersionCode, "Only the current active lifecycle template can be updated.");

    public const string ActiveLifecycleAlreadyExistsCode = "VarietyLifecycle.ActiveLifecycleAlreadyExists";

    [ErrorMetadata(ActiveLifecycleAlreadyExistsCode,
        Description = "An active variety lifecycle template already exists for this variety in the member orchard.",
        Conditions = "Attempting to create a duplicate active variety lifecycle template when one is already active.",
        Distinctions = "Enforces single active template per orchard and variety per GBR-41 and GBR-45.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ActiveLifecycleAlreadyExists =
        Error.Conflict(ActiveLifecycleAlreadyExistsCode, "An active variety lifecycle template already exists for this variety in the member orchard.");

    public const string EffectiveDatePrecedesCurrentCode = "VarietyLifecycle.EffectiveDatePrecedesCurrent";

    [ErrorMetadata(EffectiveDatePrecedesCurrentCode,
        Description = "New version effective date must be on or after current version effective date.",
        Conditions = "Attempting to create a new version with an effective date earlier than the current version.",
        Distinctions = "Enforces chronological version ordering per GBR-45.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error EffectiveDatePrecedesCurrent =
        Error.Validation(EffectiveDatePrecedesCurrentCode, "New version effective date must be on or after current version effective date.");
}
