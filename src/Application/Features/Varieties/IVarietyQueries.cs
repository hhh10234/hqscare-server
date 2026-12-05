using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Varieties;

public interface IVarietyQueries
{
    Task<VarietyDto?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PaginatedList<VarietyDto>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        CancellationToken ct = default);

    Task<PaginatedList<VarietyNameOptionDto>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        CancellationToken ct);
}
