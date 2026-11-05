namespace HQSCare.Application.Common.Interfaces;

public interface IPublicationTransactionManager
{
    Task<IPublicationTransactionScope> BeginPublicationScopeAsync(Guid cropSeasonId, CancellationToken ct = default);
}

public interface IPublicationTransactionScope : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
    Task RollbackAsync(CancellationToken ct = default);
}
