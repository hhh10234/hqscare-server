using HQSCare.Domain.Common;

namespace HQSCare.Api.Errors;

/// <summary>
/// API-layer error codes emitted by strict Worker Portal JSON and query parsing guards (WIRE-03).
/// </summary>
public static class WorkerPortalApiErrorCodes
{
    [ApiErrorMetadata(
        Description = "Duplicate JSON property encountered in request payload.",
        Conditions = "Request JSON payload contains the same property name more than once within an object.",
        Distinctions = "Emitted by StrictWorkerPortalJson before model binding without echoing secret values.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DuplicateField = "WorkerPortal.DuplicateField";

    [ApiErrorMetadata(
        Description = "Unknown field encountered in Worker Portal request payload or query string.",
        Conditions = "Request JSON root object or query string contains a parameter outside the endpoint allowlist.",
        Distinctions = "Enforces strict WIRE-03 schema allowlisting on all Worker Portal endpoints.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string UnknownField = "WorkerPortal.UnknownField";
}
