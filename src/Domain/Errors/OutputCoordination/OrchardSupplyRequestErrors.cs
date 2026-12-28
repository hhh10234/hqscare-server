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

    public const string CodeAlreadyExistsCode = "OrchardSupplyRequest.CodeAlreadyExists";
    [ErrorMetadata(CodeAlreadyExistsCode, Description = "The request code is already used.",
        Conditions = "Another supply request, of any contract, has the same request code (not case-sensitive).",
        Distinctions = "Distinct from Common.UniqueConstraintViolation, so the form can point at the code.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CodeAlreadyExists = Error.Conflict(CodeAlreadyExistsCode, "The request code is already used.");

    public const string AlreadyClosedCode = "OrchardSupplyRequest.AlreadyClosed";
    public const string NoChangesCode = "OrchardSupplyRequest.NoChanges";

    [ErrorMetadata(
        Description = "The supply request has already been closed.",
        Conditions = "Changing or closing a supply request whose status is Closed (MSG-13).",
        Distinctions = "Closed early by the cooperative or because its contract ended; Draft requests return InvalidStatusTransition.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyClosed =
        Error.Conflict(AlreadyClosedCode, "The supply request has already been closed.");

    [ErrorMetadata(
        Description = "A supply request change line does not change anything.",
        Conditions = "Every supplied field of a change line equals the current item value.",
        Distinctions = "Checked per line after trimming quality criteria; a request needs at least one real change per line.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NoChanges =
        Error.Validation(NoChangesCode, "The change does not modify the supply request item.");
}
