using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class OperationalExpenseErrors
{
    public const string NotFoundCode = "OperationalExpense.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The operational expense was not found.",
        Conditions = "The requested operational expense ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Operational expense with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Operational expense amount must be greater than zero.",
        Conditions = "Attempting to create an operational expense with an amount less than or equal to zero.",
        Distinctions = "Enforces UC-075:950 alt 4.2 tiered Domain validation rule.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidAmount =
        Error.Validation("OperationalExpense.InvalidAmount", "Operational expense amount must be greater than zero.");

    [ErrorMetadata(
        Description = "Expense category cannot be empty.",
        Conditions = "Attempting to create an operational expense without a category.",
        Distinctions = "Enforces mandatory category invariant per UC-075.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CategoryRequired =
        Error.Validation("OperationalExpense.CategoryRequired", "Expense category cannot be empty.");

    [ErrorMetadata(
        Description = "Linking to care tasks is deferred and not supported in Batch 4.",
        Conditions = "Attempting to specify non-null RelatedCareTaskId before Batch 5.",
        Distinctions = "Enforces fail-closed orphan prevention policy for deferred care task foreign keys.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DeferredTargetNotSupported =
        Error.Validation("OperationalExpense.DeferredTargetNotSupported", "Linking to care tasks is deferred and not supported in Batch 4.");

    [ErrorMetadata(
        Description = "Related care task entity is required when RelatedCareTaskId is specified.",
        Conditions = "Attempting to create an operational expense with a non-null RelatedCareTaskId without providing the CareTask entity.",
        Distinctions = "Enforces fail-closed orphan and cross-orchard verification on CareTask linkage.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RelatedCareTaskRequired =
        Error.Validation("OperationalExpense.RelatedCareTaskRequired", "Related care task entity is required to verify orchard ownership when RelatedCareTaskId is specified.");

    [ErrorMetadata(
        Description = "RelatedCareTask entity ID does not match RelatedCareTaskId.",
        Conditions = "The provided CareTask entity has an Id that differs from RelatedCareTaskId.",
        Distinctions = "Prevents entity-identifier mismatch when verifying care task ownership.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CareTaskMismatch =
        Error.Validation("OperationalExpense.CareTaskMismatch", "RelatedCareTask entity ID does not match RelatedCareTaskId.");

    [ErrorMetadata(
        Description = "Operational expense cannot be linked to a care task belonging to a different orchard.",
        Conditions = "The linked CareTask belongs to a MemberOrchardId different from the operational expense's MemberOrchardId.",
        Distinctions = "Enforces GBR-73 and GBR-100 same-orchard invariant between operational expenses and care tasks.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CrossOrchardCareTask =
        Error.Validation("OperationalExpense.CrossOrchardCareTask", "Operational expense cannot be linked to a care task belonging to a different orchard.");

    [ErrorMetadata(
        Description = "Related zone entity is required when RelatedZoneId is specified.",
        Conditions = "Attempting to create an operational expense with a non-null RelatedZoneId without providing the Zone entity.",
        Distinctions = "Domain guard: the API handler loads the zone first and returns Zone.NotFound when it is missing.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RelatedZoneRequired =
        Error.Validation("OperationalExpense.RelatedZoneRequired", "Related zone entity is required to validate orchard ownership.");

    [ErrorMetadata(
        Description = "RelatedZone entity ID does not match RelatedZoneId.",
        Conditions = "The provided Zone entity has an Id that differs from RelatedZoneId.",
        Distinctions = "Prevents entity-identifier mismatch when verifying zone ownership.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ZoneMismatch =
        Error.Validation("OperationalExpense.ZoneMismatch", "Related zone identifier does not match.");

    [ErrorMetadata(
        Description = "Operational expense cannot be linked to a zone belonging to a different orchard.",
        Conditions = "The linked Zone belongs to a MemberOrchardId different from the operational expense's MemberOrchardId.",
        Distinctions = "Domain guard for GBR-04; the API handler returns Zone.NotFound for a zone of another orchard.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CrossOrchardZone =
        Error.Validation("OperationalExpense.CrossOrchardZone", "Related zone must belong to the same member orchard as the operational expense.");

    [ErrorMetadata(
        Description = "Related crop season entity is required when RelatedCropSeasonId is specified.",
        Conditions = "Attempting to create an operational expense with a non-null RelatedCropSeasonId without providing the CropSeason entity.",
        Distinctions = "Domain guard: the API handler loads the crop season first and returns CropSeason.NotFound when it is missing.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RelatedCropSeasonRequired =
        Error.Validation("OperationalExpense.RelatedCropSeasonRequired", "Related crop season entity is required to validate orchard ownership.");

    [ErrorMetadata(
        Description = "RelatedCropSeason entity ID does not match RelatedCropSeasonId.",
        Conditions = "The provided CropSeason entity has an Id that differs from RelatedCropSeasonId.",
        Distinctions = "Prevents entity-identifier mismatch when verifying crop season ownership.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CropSeasonMismatch =
        Error.Validation("OperationalExpense.CropSeasonMismatch", "Related crop season identifier does not match.");

    [ErrorMetadata(
        Description = "The orchard of the related crop season cannot be verified.",
        Conditions = "The provided CropSeason entity has neither its Zone nor its BaselineLifecycle loaded.",
        Distinctions = "Fail-closed guard: ownership of a crop season is resolved through its zone or baseline lifecycle.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CropSeasonOrchardUnverifiable =
        Error.Validation("OperationalExpense.CropSeasonOrchardUnverifiable", "Related crop season must have its Zone or BaselineLifecycle loaded to verify orchard ownership.");

    [ErrorMetadata(
        Description = "Operational expense cannot be linked to a cancelled care task.",
        Conditions = "The linked CareTask has status Cancelled.",
        Distinctions = "Enforces UC-075 SPEC §18.4; Scheduled, InProgress, Completed and Verified tasks can be linked.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RelatedCareTaskCancelled =
        Error.Conflict("OperationalExpense.RelatedCareTaskCancelled", "Operational expense cannot be linked to a cancelled care task.");
}
