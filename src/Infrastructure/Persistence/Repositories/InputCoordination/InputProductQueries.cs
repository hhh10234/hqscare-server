using AutoMapper;
using AutoMapper.QueryableExtensions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InputProductQueries(ApplicationDbContext context, IMapper mapper) : IInputProductQueries
{
    public async Task<InputProductResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InputProducts.AsNoTracking().Where(p => p.Id == id)
            .ProjectTo<InputProductResponse>(mapper.ConfigurationProvider).FirstOrDefaultAsync(ct);
    }

    public async Task<PaginatedList<InputProductResponse>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, string? category, MasterDataStatus? status,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.InputProducts.AsNoTracking();
        if (status.HasValue)
        {
            query = query.Where(p => p.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.Trim();
            query = query.Where(p => p.Category == cat);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(p => p.ProductName.Contains(term)
                || (p.Brand != null && p.Brand.Contains(term))
                || (p.Manufacturer != null && p.Manufacturer.Contains(term))
                || (p.ActiveIngredient != null && p.ActiveIngredient.Contains(term)));
        }

        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(p => p.ProductName).ThenBy(p => p.Manufacturer).ThenBy(p => p.Id)
            .Skip((int)offset).Take(pageSize)
            .ProjectTo<InputProductResponse>(mapper.ConfigurationProvider).ToListAsync(ct);
        return new PaginatedList<InputProductResponse>(items, count, pageNumber, pageSize);
    }
}
