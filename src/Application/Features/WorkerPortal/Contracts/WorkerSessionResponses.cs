namespace HQSCare.Application.Features.WorkerPortal.Contracts;

public sealed record WorkerBootstrapResponse(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAt,
    string AdmissionReceiptId);

public sealed record WorkerJoinSessionResponse(
    Guid TaskId,
    Guid WorkerId,
    Guid ParticipantId,
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAt);

public sealed record WorkerRecoveryReceiptResponse(
    Guid RequestId,
    string Status,
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAt,
    string PollUrl);

public enum WorkerJoinOutcomeKind
{
    Created = 1,
    ReplayedSession = 2,
    RecoveryPending = 3
}

public sealed record JoinWorkerTaskResult(
    WorkerJoinOutcomeKind Kind,
    WorkerJoinSessionResponse? Session,
    WorkerRecoveryReceiptResponse? RecoveryReceipt);

public sealed record RedeemWorkerRecoveryResult(
    bool IsReplay,
    WorkerJoinSessionResponse Session);
