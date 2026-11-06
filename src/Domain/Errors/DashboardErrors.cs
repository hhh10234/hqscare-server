using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class DashboardErrors
{
    public const string NotFoundCode = "Dashboard.NotFound";
    public const string OrchardNotFoundCode = "Dashboard.OrchardNotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The requested dashboard record was not found or is out of scope.",
        Conditions = "The record ID does not exist in the database or does not belong to the authorized scope.",
        Distinctions = "Returns 404 to avoid leaking existence of out-of-scope records.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(string recordType, Guid id) =>
        Error.NotFound(NotFoundCode, $"Record of type '{recordType}' with identifier '{id}' was not found.");

    [ErrorMetadata(OrchardNotFoundCode,
        Description = "No member orchard was found for the current user.",
        Conditions = "The current user does not own any member orchard.",
        Distinctions = "Enforces requirement that orchard operational dashboard requires an owned orchard.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OrchardNotFound =
        Error.NotFound(OrchardNotFoundCode, "No member orchard was found for the current user.");
}
