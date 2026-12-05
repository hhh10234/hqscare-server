using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.FruitTypes;

public interface IFruitTypeQueries
{
    Task<FruitTypeDto?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PaginatedList<FruitTypeDto>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status,
        CancellationToken ct = default);

    Task<PaginatedList<FruitTypeNameOptionDto>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, CancellationToken ct);
}
