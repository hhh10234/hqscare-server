namespace HQSCare.Application.Common.Interfaces;

public interface ISpatialTransactionManager
{
    Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default);
}

public interface ISpatialTransactionScope : IAsyncDisposable
{
    bool IsAcquired { get; }
    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}
