namespace HQSCare.Application.Common.Interfaces;

public interface IStageLockTransactionManager
{
    Task<IStageLockTransactionScope> BeginStageLockAsync(Guid cropSeasonStageId, CancellationToken ct = default);
    Task<IStageLockTransactionScope> BeginStageAndSeasonLockAsync(Guid cropSeasonStageId, Guid cropSeasonId, CancellationToken ct)
        => BeginStageLockAsync(cropSeasonStageId, ct);
    Task<IStageLockTransactionScope> BeginSeasonLockAsync(Guid cropSeasonId, CancellationToken ct)
        => BeginStageAndSeasonLockAsync(Guid.Empty, cropSeasonId, ct);
}

public interface IStageLockTransactionScope : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}
