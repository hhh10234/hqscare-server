using AutoMapper;
using AutoMapper.QueryableExtensions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class FruitTypeQueries(ApplicationDbContext context, IMapper mapper) : IFruitTypeQueries
{
    public async Task<FruitTypeResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.FruitTypes.AsNoTracking().Where(f => f.Id == id)
            .ProjectTo<FruitTypeResponse>(mapper.ConfigurationProvider).FirstOrDefaultAsync(ct);
    }

    public Task<PaginatedList<FruitTypeResponse>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status,
        CancellationToken ct = default) =>
        GetPageAsync<FruitTypeResponse>(pageNumber, pageSize, searchTerm, status, ct);

    public Task<PaginatedList<FruitTypeNameOptionResponse>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, CancellationToken ct) =>
        GetPageAsync<FruitTypeNameOptionResponse>(pageNumber, pageSize, searchTerm, status, ct);

    private async Task<PaginatedList<T>> GetPageAsync<T>(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.FruitTypes.AsNoTracking();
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
