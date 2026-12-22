using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class WorkerPortalErrors
{
    [ErrorMetadata(
        Description = "This care task has already been assigned.",
        Conditions = "A new worker tries to join an assigned task or a recovery request does not match an existing participant.",
        Distinctions = "The original worker can request access again with owner approval. No participant details are disclosed.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error TaskAlreadyAssigned =
        Error.Conflict("WorkerPortal.TaskAlreadyAssigned", "This care task has already been assigned.");

    [ErrorMetadata(
        Description = "The worker invitation token is rejected.",
        Conditions = "Bootstrap received a token that is missing, fails canonical 43-char base64url validation, does not match any active invitation, belongs to a closed/cancelled/personal task, or precedes the active RestoreEpoch.",
        Distinctions = "Uniform failure response preventing invitation existence or status oracle leaks.",
        DefaultHttpStatus = 401,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvitationRejected =
        Error.Unauthorized("WorkerPortal.InvitationRejected", "The worker invitation is invalid or no longer active.");

    [ErrorMetadata(
        Description = "No active worker invitation was found for this care task.",
        Conditions = "An authenticated OrchardOwner queried GET worker-invitation when no invitation was created or the invitation is inactive.",
        Distinctions = "Distinct from CareTask.NotFound (missing or foreign care task) and WorkerPortal.InvitationRejected (anonymous bootstrap).",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvitationNotFound =
        Error.NotFound("WorkerPortal.InvitationNotFound", "No active worker invitation exists for this care task.");

    [ErrorMetadata(
        Description = "The worker portal credential was rejected by SQL authority.",
        Conditions = "The JWT signature and purpose claim are structurally valid, but SQL authority indicates the session/grant was revoked, invalidated, expired, belongs to a prior generation or restore epoch, or the task left Worker execution mode.",
        Distinctions = "Distinct from Auth.Unauthorized (invalid JWT signature/issuer/audience/expiry) and Auth.Forbidden (valid worker credential using wrong endpoint purpose).",
        DefaultHttpStatus = 401,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CredentialRejected =
        Error.Unauthorized("WorkerPortal.CredentialRejected", "Your worker portal session is no longer valid.");

    [ErrorMetadata(
        Description = "The worker rejoin request was not found.",
        Conditions = "The specified rejoin request ID does not exist under the target care task.",
        Distinctions = "Distinct from CareTask.NotFound (foreign orchard or missing task).",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RequestNotFound =
        Error.NotFound("WorkerPortal.RequestNotFound", "The worker rejoin request was not found.");

    [ErrorMetadata(
        Description = "The rejoin request is no longer pending.",
        Conditions = "Attempting to approve or deny a WorkerRejoinRequest whose state is not Pending.",
        Distinctions = "Distinct from WorkerPortal.RequestExpired (still marked Pending but past ExpiresAt).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RequestNotPending =
        Error.Conflict("WorkerPortal.RequestNotPending", "The rejoin request is no longer in Pending state.");

    [ErrorMetadata(
        Description = "The rejoin request has expired.",
        Conditions = "Attempting to approve or deny a Pending rejoin request after its 15-minute expiration timestamp.",
        Distinctions = "Distinct from WorkerPortal.RequestNotPending (already transitioned out of Pending).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RequestExpired =
        Error.Conflict("WorkerPortal.RequestExpired", "The rejoin request has expired.");

    [ErrorMetadata(
        Description = "The rejoin request has not been approved yet.",
        Conditions = "Worker attempts to redeem a rejoin request that is still Pending.",
        Distinctions = "Distinct from WorkerPortal.RejoinDenied (permanently rejected by owner).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RejoinNotReady =
        Error.Conflict("WorkerPortal.RejoinNotReady", "The rejoin request has not been approved yet.");

    [ErrorMetadata(
        Description = "The rejoin request was denied.",
        Conditions = "Worker attempts to redeem a rejoin request that has been denied by the orchard owner.",
        Distinctions = "Distinct from WorkerPortal.RejoinNotReady (still awaiting owner review).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RejoinDenied =
        Error.Conflict("WorkerPortal.RejoinDenied", "The rejoin request was denied by the orchard owner.");

    [ErrorMetadata(
        Description = "The join or rejoin request intent conflicts with an earlier attempt for the same bootstrap session.",
        Conditions = "Reusing the same WorkerJoin session ID with a different attempt mode (Join vs ExplicitRejoin) or different canonical trimmed name/phone.",
        Distinctions = "Enforces deterministic idempotent replay per WorkerJoin session.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error JoinIntentMismatch =
        Error.Conflict("WorkerPortal.JoinIntentMismatch", "The worker identity details do not match the earlier attempt for this session.");

    [ErrorMetadata(
        Description = "The admission receipt is unavailable for reservation.",
        Conditions = "Owner reserve request specifies an admissionReceiptId that does not exist, expired, belongs to a different task/generation/epoch, or already started/consumed an intent.",
        Distinctions = "Distinct from WorkerPortal.AdmissionSeatBusy (seat occupied by another reservation or active OwnerReserved request).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdmissionReceiptUnavailable =
        Error.Conflict("WorkerPortal.AdmissionReceiptUnavailable", "The specified admission receipt is unavailable for reservation.");

    [ErrorMetadata(
        Description = "The owner-reserved rejoin admission seat is currently occupied.",
        Conditions = "Attempting to reserve seat 1 of the 2+1 rejoin quota while an unexpired reservation or active OwnerReserved rejoin request occupies it.",
        Distinctions = "Distinct from WorkerPortal.AdmissionReceiptUnavailable (receipt validity) and Common.TooManyRequests (public slot saturation).",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdmissionSeatBusy =
        Error.Conflict("WorkerPortal.AdmissionSeatBusy", "The owner-reserved admission seat is currently occupied.");

    [ErrorMetadata(
        Description = "An owner admission reservation requires submitting an explicit rejoin request.",
        Conditions = "A bootstrap session holding an active Owner-reserved hold calls /join instead of /rejoin-requests.",
        Distinctions = "Directs reserved callers to the explicit rejoin endpoint to convert their reserved hold.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AdmissionRequiresExplicitRejoin =
        Error.Conflict("WorkerPortal.AdmissionRequiresExplicitRejoin", "This admission receipt holds an owner reservation and must use the explicit rejoin endpoint.");

    [ErrorMetadata(
        Description = "The requested completion record was not found.",
        Conditions = "The specified history ordinal or current completion record does not exist in the ready projection dataset.",
        Distinctions = "Distinct from CareTask.NotFound (task missing or foreign).",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CompletionRecordNotFound =
        Error.NotFound("WorkerPortal.CompletionRecordNotFound", "The requested completion record was not found.");

    [ErrorMetadata(
        Description = "Worker portal security state authority or key material is unavailable.",
        Conditions = "SQL security authority, restore epoch gate, or Data Protection key material could not be accessed or decrypted.",
        Distinctions = "Fail-closed HTTP 503 with Retry-After: 5.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SecurityStateUnavailable =
        Error.Failure("WorkerPortal.SecurityStateUnavailable", "Worker portal security state is temporarily unavailable.");

    [ErrorMetadata(
        Description = "Distributed rate limit authority is unavailable.",
        Conditions = "Redis rate limiter failed or could not be reached during worker portal request admission.",
        Distinctions = "Fail-closed HTTP 503 with Retry-After: 5.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RateLimitUnavailable =
        Error.Failure("WorkerPortal.RateLimitUnavailable", "Rate limiting service is temporarily unavailable.");

    [ErrorMetadata(
        Description = "SQL application lock coordination is unavailable or timed out.",
        Conditions = "SQL sp_getapplock timed out (-1) or was cancelled while transport remained connected (-2).",
        Distinctions = "Fail-closed HTTP 503 with Retry-After: 5; no blind automatic retry.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CoordinationUnavailable =
        Error.Failure("WorkerPortal.CoordinationUnavailable", "Coordination lock could not be acquired in time. Please retry.");

    [ErrorMetadata(
        Description = "The SQL transaction commit outcome is ambiguous.",
        Conditions = "Transport or server failure occurred during transaction commit after DML execution (CommitUnknown).",
        Distinctions = "HTTP 503 indicating outcome must be reconciled via safe lookup; no blind retry.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CommitAmbiguous =
        Error.Failure("WorkerPortal.CommitAmbiguous", "The transaction commit outcome could not be confirmed.");

    [ErrorMetadata(
        Description = "The completion projection read model is unavailable or inconsistent.",
        Conditions = "Projection head is NotReady/Invalid, revision mismatched, rows missing, or numeric values exceed safe bounds.",
        Distinctions = "HTTP 503 fail-closed guard protecting read model integrity.",
        DefaultHttpStatus = 503,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ProjectionUnavailable =
        Error.Failure("WorkerPortal.ProjectionUnavailable", "Task completion history projection is temporarily unavailable.");
}

public sealed record WorkerPortalRateLimitRejectedError(int RetryAfterSeconds)
    : Error("Common.TooManyRequests", "Too many requests. Please try again later.", ErrorType.Conflict);
