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
}
