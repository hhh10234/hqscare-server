using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class SecurityOperationErrors
{
    [ErrorMetadata(
        Description = "The caller is not permitted to dispatch this security operation.",
        Conditions = "The authenticated caller does not have the cooperative representative role.",
        Distinctions = "Authorization failure, not an idempotency binding conflict or target account role failure.",
        DefaultHttpStatus = 403,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotAuthorized =
        Error.Forbidden("SecurityOperation.NotAuthorized", "The caller is not permitted to dispatch this security operation.");

    [ErrorMetadata(
        Description = "The idempotency key is bound to a different request.",
        Conditions = "The stored operation does not match the authenticated actor, target, operation type or normalized request fingerprint.",
        Distinctions = "Does not disclose the identity or contents of the existing operation.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error BindingConflict =
        Error.Conflict("SecurityOperation.BindingConflict", "The idempotency key is bound to a different request.");

    [ErrorMetadata(
        Description = "The security operation is pending or its outcome is unknown.",
        Conditions = "The operation has already been dispatched, is being completed, lacks confirmed receipt evidence or cannot be claimed by this request.",
        Distinctions = "Does not authorize another Redis mutation or imply rollback of an earlier security change.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error Pending =
        Error.Conflict("SecurityOperation.Pending", "The security operation is pending or its outcome is unknown.");

    [ErrorMetadata(
        Description = "The completed password reset cannot return the temporary password again.",
        Conditions = "A replay refers to a password reset whose credential transaction has already committed.",
        Distinctions = "A new reset requires a new idempotency key and the current account row version.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CredentialAlreadyIssued =
        Error.Conflict("SecurityOperation.CredentialAlreadyIssued", "The completed password reset cannot return the temporary password again.");
}
