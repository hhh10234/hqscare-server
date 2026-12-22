using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.FruitTypes;

public interface IFruitTypeQueries
{
    Task<FruitTypeResponse?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PaginatedList<FruitTypeResponse>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status,
        CancellationToken ct = default);

    Task<PaginatedList<FruitTypeNameOptionResponse>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, CancellationToken ct);
}
