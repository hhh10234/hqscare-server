using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IInputProductUnitRepository
{
    Task<Result> LockRootAsync(Guid id, bool byProduct, IReadOnlyCollection<Guid> proposedIds, CancellationToken ct);
    Task<bool> HasLinksAsync(Guid id, bool byProduct, CancellationToken ct);
    Task<IReadOnlyList<InputProductUnit>> LoadAffectedAsync(
        IReadOnlyCollection<Guid> productIds, Guid? unitId, CancellationToken ct);
    Task<Result> CheckPartnersAsync(
        Guid id, IReadOnlyCollection<Guid> ids, bool byProduct, CancellationToken ct);
    Task<bool> ConflictsWithUsageAsync(
        IReadOnlyList<InputProductUnit> before, IReadOnlyList<InputProductUnit> after, CancellationToken ct);
    Task ReplaceAsync(Guid id, bool byProduct, IReadOnlyCollection<Guid> changedIds,
        IReadOnlyCollection<InputProductUnit> replacements, CancellationToken ct);
}
