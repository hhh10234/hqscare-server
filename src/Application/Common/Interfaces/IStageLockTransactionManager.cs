namespace HQSCare.Application.Common.Interfaces;

public interface IStageLockTransactionManager
{
    Task<IStageLockTransactionScope> BeginStageLockAsync(Guid cropSeasonStageId, CancellationToken ct = default);
}

public interface IStageLockTransactionScope : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}
