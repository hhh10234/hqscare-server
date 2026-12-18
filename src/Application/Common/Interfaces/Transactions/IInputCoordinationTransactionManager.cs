using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Interfaces;

public interface IInputCoordinationTransactionManager
{
    Task<Result<IInputCoordinationTransactionScope>> BeginAsync(Guid? campaignId, Guid? handoverId, CancellationToken ct);
}

public interface IInputCoordinationTransactionScope : IAsyncDisposable
{
    Task<Result> CommitAsync(CancellationToken ct);
    Task RollbackAsync(CancellationToken ct);
}
