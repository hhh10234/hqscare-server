using AutoMapper;
using AutoMapper.QueryableExtensions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts;
using HQSCare.Application.Features.InputProducts.DTOs;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InputProductQueries(ApplicationDbContext context, IMapper mapper) : IInputProductQueries
{
    public async Task<InputProductDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InputProducts.AsNoTracking().Where(p => p.Id == id)
            .ProjectTo<InputProductDto>(mapper.ConfigurationProvider).FirstOrDefaultAsync(ct);
    }

    public async Task<PaginatedList<InputProductDto>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status,
        string? category, CancellationToken ct = default)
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
            var categoryFilter = category.Trim();
            query = query.Where(p => p.Category == categoryFilter);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(p => p.ProductName.Contains(term));
        }

        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(p => p.ProductName).ThenBy(p => p.Id)
            .Skip((int)offset).Take(pageSize)
            .ProjectTo<InputProductDto>(mapper.ConfigurationProvider).ToListAsync(ct);
        return new PaginatedList<InputProductDto>(items, count, pageNumber, pageSize);
    }
}
