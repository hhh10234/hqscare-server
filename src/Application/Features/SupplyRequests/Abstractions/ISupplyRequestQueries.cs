using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.SupplyRequests;

public interface ISupplyRequestQueries
{
    Task<SupplyRequestDetailResponse?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct);
    Task<PaginatedList<SupplyRequestDetailResponse>> GetPagedAsync(Guid actorId, bool representative,
        SupplyRequestStatus? status, int pageNumber, int pageSize, CancellationToken ct);

    // Reads the committed contract items and catalog names behind supply request items (read side, no entities).
    Task<IReadOnlyDictionary<Guid, SupplyRequestItemCatalogResponse>> GetItemCatalogAsync(
        IReadOnlyCollection<Guid> contractItemIds, CancellationToken ct);
}
