using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Units.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Units;

public interface IUnitQueries
{
    Task<UnitDto?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PaginatedList<UnitDto>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status,
        CancellationToken ct = default);

    Task<PaginatedList<UnitNameOptionDto>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status,
        CancellationToken ct = default);
}
