using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Units;

public interface IUnitQueries
{
    Task<UnitResponse?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PaginatedList<UnitResponse>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? inputProductId,
        CancellationToken ct = default);

    Task<PaginatedList<UnitNameOptionResponse>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? inputProductId,
        CancellationToken ct = default);
}
