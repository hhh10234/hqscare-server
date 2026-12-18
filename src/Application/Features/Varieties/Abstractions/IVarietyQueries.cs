using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Varieties;

public interface IVarietyQueries
{
    Task<VarietyResponse?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PaginatedList<VarietyResponse>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        CancellationToken ct = default);

    Task<PaginatedList<VarietyNameOptionResponse>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        CancellationToken ct);
}
