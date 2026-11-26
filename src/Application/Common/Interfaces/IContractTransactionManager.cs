using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Interfaces;

public interface IContractTransactionManager
{
    Task<Result<IContractTransactionScope>> BeginAsync(Guid outputContractId, CancellationToken ct = default);
}

public interface IContractTransactionScope : IAsyncDisposable
{
    bool IsCommitted { get; }
    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}
