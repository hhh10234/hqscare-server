using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputProducts;

public interface IInputProductQueries
{
    Task<IReadOnlyList<string>> GetCategoriesAsync(CancellationToken ct = default);
    Task<InputProductResponse?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<PaginatedList<InputProductResponse>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, string? category, MasterDataStatus? status,
        CancellationToken ct = default);
}
