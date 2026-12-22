using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OperationalExpenses.Validation;

public static class OperationalExpenseValidationCodes
{
    [ValidationCodeMetadata(
        Description = "An expense change reason is required.",
        Conditions = "The trimmed reason is empty or exceeds 500 characters.",
        Distinctions = "Required for an expense correction or void.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CorrectionReasonInvalid = "OperationalExpense.Reason.Invalid";

    [ValidationCodeMetadata(
        Description = "The expense row version is invalid.",
        Conditions = "The token is missing or is not an eight-byte base64 value.",
        Distinctions = "A valid stale token produces a concurrency conflict.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CorrectionRowVersionInvalid = "OperationalExpense.RowVersion.Invalid";

    [ValidationCodeMetadata(
        Description = "Orchard identifier is required.",
        Conditions = "The route orchard identifier is missing, null, or an empty GUID.",
        Distinctions = "Field-level validation error for route orchard identifier in operational expense commands and queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string OrchardIdRequired = "OperationalExpense.OrchardId.Required";

    [ValidationCodeMetadata(
        Description = "Operational expense identifier is required.",
        Conditions = "The operational expense identifier is missing, null, or an empty GUID.",
        Distinctions = "Field-level validation error for route operational expense identifier in by-id queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdRequired = "OperationalExpense.Id.Required";

    [ValidationCodeMetadata(
        Description = "Expense date is required.",
        Conditions = "Expense date is missing or null.",
        Distinctions = "Field-level validation error for operational expense date.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ExpenseDateRequired = "OperationalExpense.ExpenseDate.Required";

    [ValidationCodeMetadata(
        Description = "Expense amount is required.",
        Conditions = "Expense amount is missing or null.",
        Distinctions = "Field-level validation error for missing operational expense amount.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AmountRequired = "OperationalExpense.Amount.Required";

    [ValidationCodeMetadata(
        Description = "Expense amount is out of range.",
        Conditions = "Expense amount is less than or equal to 0, exceeds 9999999999999999.99, or has more than two decimal places.",
        Distinctions = "Amount must be strictly positive, within decimal(18,2) limits, and not exceed two decimal places without rounding.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string AmountOutOfRange = "OperationalExpense.Amount.OutOfRange";

    [ValidationCodeMetadata(
        Description = "Expense category is required.",
        Conditions = "Expense category is missing or null.",
        Distinctions = "Field-level validation error for missing operational expense category.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CategoryRequired = "OperationalExpense.Category.Required";

    [ValidationCodeMetadata(
        Description = "Expense category is invalid.",
        Conditions = "Expense category value is not a defined ExpenseCategory enum member.",
        Distinctions = "Field-level validation error for undefined operational expense category in creation commands or filter queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string CategoryInvalidValue = "OperationalExpense.Category.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Expense note exceeds maximum length.",
        Conditions = "Expense note exceeds 500 characters after trimming.",
        Distinctions = "Expense note is optional; whitespace is permitted but must not exceed 500 characters after trimming.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NoteTooLong = "OperationalExpense.Note.TooLong";

    [ValidationCodeMetadata(
        Description = "Related care task identifier is invalid.",
        Conditions = "Related care task identifier is provided as an empty GUID.",
        Distinctions = "Field-level validation error for empty GUID provided as related care task link.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RelatedCareTaskIdInvalidValue = "OperationalExpense.RelatedCareTaskId.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Related zone identifier is invalid.",
        Conditions = "Related zone identifier is provided as an empty GUID.",
        Distinctions = "Field-level validation error for empty GUID provided as related zone link.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RelatedZoneIdInvalidValue = "OperationalExpense.RelatedZoneId.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Related crop season identifier is invalid.",
        Conditions = "Related crop season identifier is provided as an empty GUID.",
        Distinctions = "Field-level validation error for empty GUID provided as related crop season link.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RelatedCropSeasonIdInvalidValue = "OperationalExpense.RelatedCropSeasonId.InvalidValue";

    [ValidationCodeMetadata(
        Description = "Multiple related targets are not allowed.",
        Conditions = "More than one related link (care task, zone, or crop season) is provided for the operational expense.",
        Distinctions = "An operational expense can be linked to at most one entity among care task, zone, or crop season.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RelatedTargetMultipleNotAllowed = "OperationalExpense.RelatedTarget.MultipleNotAllowed";

    [ValidationCodeMetadata(
        Description = "From date filter is outside the supported range.",
        Conditions = "From date filter is earlier than 2000-01-01 or later than 2100-12-31.",
        Distinctions = "Field-level validation error for filter start date in operational expense list queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FromDateOutOfRange = "OperationalExpense.FromDate.OutOfRange";

    [ValidationCodeMetadata(
        Description = "To date filter is outside the supported range.",
        Conditions = "To date filter is earlier than 2000-01-01 or later than 2100-12-31.",
        Distinctions = "Field-level validation error for filter end date in operational expense list queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ToDateOutOfRange = "OperationalExpense.ToDate.OutOfRange";

    [ValidationCodeMetadata(
        Description = "To date cannot be earlier than from date.",
        Conditions = "To date filter is earlier than from date filter when both dates are within the supported range.",
        Distinctions = "Field-level validation error for date range coherence in operational expense list queries.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ToDateBeforeFromDate = "OperationalExpense.ToDate.BeforeFromDate";
}
