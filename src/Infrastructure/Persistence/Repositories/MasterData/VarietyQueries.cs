using AutoMapper;
using AutoMapper.QueryableExtensions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class VarietyQueries(ApplicationDbContext context, IMapper mapper) : IVarietyQueries
{
    public async Task<VarietyResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Varieties.AsNoTracking().Where(f => f.Id == id)
            .ProjectTo<VarietyResponse>(mapper.ConfigurationProvider).FirstOrDefaultAsync(ct);
    }

    public Task<PaginatedList<VarietyResponse>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        CancellationToken ct = default) =>
        GetPageAsync<VarietyResponse>(pageNumber, pageSize, searchTerm, status, fruitTypeId, ct);

    public Task<PaginatedList<VarietyNameOptionResponse>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        CancellationToken ct) =>
        GetPageAsync<VarietyNameOptionResponse>(pageNumber, pageSize, searchTerm, status, fruitTypeId, ct);

    private async Task<PaginatedList<T>> GetPageAsync<T>(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.Varieties.AsNoTracking();
        if (fruitTypeId.HasValue)
        {
            query = query.Where(f => f.FruitTypeId == fruitTypeId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(f => f.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(f => f.Name.Contains(term));
        }

        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(f => f.Name).ThenBy(f => f.Id)
            .Skip((int)offset).Take(pageSize)
            .ProjectTo<T>(mapper.ConfigurationProvider).ToListAsync(ct);
        return new PaginatedList<T>(items, count, pageNumber, pageSize);
    }
}
