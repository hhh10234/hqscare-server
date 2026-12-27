namespace HQSCare.Application.Common.Interfaces;

public interface IPublicationTransactionManager
{
    Task<IPublicationTransactionScope> BeginPublicationScopeAsync(Guid cropSeasonId, CancellationToken ct = default);
    Task<IPublicationTransactionScope> BeginPhiScopeAsync(Guid cropSeasonId, CancellationToken ct = default);
    Task<IPublicationTransactionScope> BeginCarePlanScopeAsync(Guid cropSeasonId, CancellationToken ct);
    Task<IPublicationTransactionScope> BeginProtocolProductsScopeAsync(IReadOnlyList<Guid> inputProductIds, CancellationToken ct);
    Task LockProtocolVarietyAsync(Guid? varietyId, Guid? lifecycleId, CancellationToken ct);
}

public interface IPublicationTransactionScope : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}
