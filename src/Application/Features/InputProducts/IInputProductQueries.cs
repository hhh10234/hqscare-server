using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputProducts;

public interface IInputProductQueries
{
    Task<InputProductDto?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PaginatedList<InputProductDto>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, string? category, MasterDataStatus? status,
        CancellationToken ct = default);
}
