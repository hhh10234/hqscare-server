using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class OrchardSupplyRequestErrors
{
    public const string ResponseDeadlineExpiredCode = "OrchardSupplyRequest.ResponseDeadlineExpired";
    [ErrorMetadata(Description = "The response deadline has expired.", Conditions = "Publishing after an item response deadline in Vietnam.",
        Distinctions = "Checked after acquiring the contract lock; today is allowed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ResponseDeadlineExpired = Error.Validation(ResponseDeadlineExpiredCode, "The response deadline has expired.");
    public const string NotFoundCode = "OrchardSupplyRequest.NotFound";
    public const string InvalidStatusTransitionCode = "OrchardSupplyRequest.InvalidStatusTransition";

    [ErrorMetadata(NotFoundCode,
        Description = "The orchard supply request was not found.",
        Conditions = "The specified supply request identifier does not exist.",
        Distinctions = "Distinct from contract item or commitment errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Orchard supply request with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Invalid status transition for orchard supply request.",
        Conditions = "Attempting an invalid status transition (e.g. publishing an already published request).",
        Distinctions = "Enforces supply request lifecycle state machine.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidStatusTransition =
        Error.Validation(InvalidStatusTransitionCode, "Invalid status transition for the orchard supply request.");
}
