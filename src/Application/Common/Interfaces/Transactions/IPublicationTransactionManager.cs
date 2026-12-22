namespace HQSCare.Application.Common.Interfaces;

public interface IPublicationTransactionManager
{
    Task<IPublicationTransactionScope> BeginPublicationScopeAsync(Guid cropSeasonId, CancellationToken ct = default);
    Task<IPublicationTransactionScope> BeginPhiScopeAsync(Guid cropSeasonId, CancellationToken ct = default);
    Task<IPublicationTransactionScope> BeginProtocolProductsScopeAsync(IReadOnlyList<Guid> inputProductIds, CancellationToken ct);
}

public interface IPublicationTransactionScope : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}
