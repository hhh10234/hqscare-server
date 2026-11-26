using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Interfaces;

public enum WorkerPortalLockResourceKind
{
    GlobalStorageVolumeAccounting = 1,
    CareTaskPhotoUpload = 2,
    CareTaskSecurity = 3,
    WorkerRegistry = 4,
    CareTaskCompletionDataset = 5
}

public sealed record WorkerPortalLockRequest(WorkerPortalLockResourceKind Kind, Guid ResourceId);

public interface IWorkerPortalTransactionSession : IAsyncDisposable
{
    bool IsTransportConnected { get; }

    Task<int> AcquireAppLockAsync(string resourceName, int timeoutMilliseconds, CancellationToken ct = default);

    Task CommitAsync(CancellationToken ct = default);

    Task RollbackAsync(CancellationToken ct = default);
}

public interface IWorkerPortalTransactionFactory
{
    Task<IWorkerPortalTransactionSession> BeginTransactionAsync(CancellationToken ct = default);
}

public interface IWorkerPortalCoordinator
{
    Task<Result<T>> ExecuteAsync<T>(
        IReadOnlyList<WorkerPortalLockRequest> locks,
        Func<CancellationToken, Task<Result<T>>> action,
        CancellationToken ct = default);
}

public interface IWorkerInvitationProtector
{
    string GenerateRawToken();

    string HashToken(string rawToken);

    string ProtectToken(Guid taskId, int generation, string rawToken);

    string? UnprotectToken(Guid taskId, int generation, string protectedToken);

    string BuildInvitationUrl(string rawToken);
}

public sealed record WorkerIssuedToken(
    string AccessToken,
    DateTimeOffset ExpiresAt,
    string Kid,
    Guid Jti);

public interface IWorkerTokenIssuer
{
    WorkerIssuedToken IssueWorkerJoinToken(Guid sessionId, Guid taskId, int generation, string restoreEpoch);

    WorkerIssuedToken IssueWorkerRecoveryToken(Guid sessionId, Guid requestId, Guid taskId, int generation, string restoreEpoch);

    WorkerIssuedToken IssueWorkerTaskToken(Guid workerId, Guid sessionId, Guid taskId, int generation, string restoreEpoch);

    WorkerIssuedToken MaterializeWorkerRecoveryToken(
        Guid sessionId,
        Guid requestId,
        Guid taskId,
        int generation,
        string restoreEpoch,
        string kid,
        Guid jti,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt) => IssueWorkerRecoveryToken(sessionId, requestId, taskId, generation, restoreEpoch);

    WorkerIssuedToken MaterializeWorkerTaskToken(
        Guid workerId,
        Guid sessionId,
        Guid taskId,
        int generation,
        string restoreEpoch,
        string kid,
        Guid jti,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt) => IssueWorkerTaskToken(workerId, sessionId, taskId, generation, restoreEpoch);
}

public interface IWorkerPiiRetentionStore
{
    Task<int> RedactExpiredJoinIntentsBatchAsync(DateTimeOffset utcNow, CancellationToken ct = default);

    Task<int> RedactExpiredRecoveryCopiesBatchAsync(DateTimeOffset utcNow, CancellationToken ct = default);

    Task<bool> HasPendingRedactionsAsync(DateTimeOffset utcNow, CancellationToken ct = default);

    Task<string> RotateRestoreEpochAndPurgePreRestoreAsync(string newRestoreEpoch, DateTimeOffset utcNow, CancellationToken ct = default);
}

public interface IWorkerPortalRateLimiter
{
    Task<Result> CheckAndConsumeCoarseIngressAsync(string clientIp, CancellationToken ct = default);

    Task<Result> CheckAndConsumeBootstrapAsync(string clientIp, string tokenDigest, CancellationToken ct = default);

    Task<Result> CheckAndConsumeJoinOrRejoinAsync(string clientIp, Guid bootstrapSid, Guid taskId, CancellationToken ct = default);

    Task<Result> CheckAndConsumeRecoveryPollAsync(Guid recoverySid, Guid taskId, CancellationToken ct = default);

    Task<Result> CheckAndConsumeRecoveryRedeemAsync(Guid recoverySid, Guid taskId, CancellationToken ct = default);

    Task<Result> CheckAndConsumeOwnerQueueAsync(Guid ownerUserId, Guid taskId, CancellationToken ct = default);

    Task<Result> CheckAndConsumeOwnerRejoinMutationAsync(Guid ownerUserId, Guid taskId, CancellationToken ct = default);

    Task<Result> CheckAndConsumeWorkerReadAsync(Guid workerTaskSid, Guid taskId, CancellationToken ct = default)
        => Task.FromResult(Result.Success());

    Task<Result> CheckAndConsumeWorkerProgressOrCompleteAsync(Guid workerTaskSid, Guid taskId, CancellationToken ct = default)
        => Task.FromResult(Result.Success());

    Task<Result> CheckAndConsumeWorkerPhotoUploadStartAsync(Guid workerTaskSid, Guid taskId, CancellationToken ct = default)
        => Task.FromResult(Result.Success());

    Task<Result> CheckAndConsumeWorkerPhotoDownloadStartAsync(Guid workerTaskSid, Guid taskId, CancellationToken ct = default)
        => Task.FromResult(Result.Success());

    Task<Result<IAsyncDisposable>> TryAcquireWorkerPhotoReadLeaseAsync(Guid workerTaskSid, Guid taskId, CancellationToken ct = default)
        => Task.FromResult(Result.Success<IAsyncDisposable>(NoOpAsyncDisposable.Instance));

    private sealed class NoOpAsyncDisposable : IAsyncDisposable
    {
        public static readonly NoOpAsyncDisposable Instance = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

public interface IWorkerPortalDeferredEffectsBuffer
{
    void EnqueuePostCommitCallback(Func<CancellationToken, Task> callback);

    IReadOnlyList<Func<CancellationToken, Task>> Drain();

    void Clear();
}
