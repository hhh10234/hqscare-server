using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class SupplyRequestItemErrors
{
    public const string NotFoundCode = "SupplyRequestItem.NotFound";
    public const string ResponseDeadlineExceedsDeliveryCode = "SupplyRequestItem.ResponseDeadlineExceedsDelivery";
    public const string QualityCriteriaRequiredCode = "SupplyRequestItem.QualityCriteriaRequired";

    [ErrorMetadata(NotFoundCode,
        Description = "The supply request item was not found.",
        Conditions = "The specified supply request item identifier does not exist.",
        Distinctions = "Distinct from supply request header errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Supply request item with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Response deadline cannot exceed the delivery deadline.",
        Conditions = "ResponseDeadline is strictly later than DeliveryDeadline.",
        Distinctions = "Enforces chronological order on supply request deadlines per SPEC FE-02:155.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ResponseDeadlineExceedsDelivery =
        Error.Validation(ResponseDeadlineExceedsDeliveryCode, "Response deadline cannot be later than the delivery deadline.");

    [ErrorMetadata(
        Description = "Quality criteria is mandatory and cannot be empty.",
        Conditions = "Supply request item quality criteria is null, empty, or whitespace.",
        Distinctions = "Enforces non-empty quality specifications per SPEC FE-02:156.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QualityCriteriaRequired =
        Error.Validation(QualityCriteriaRequiredCode, "Quality criteria is mandatory for supply request items.");
}
