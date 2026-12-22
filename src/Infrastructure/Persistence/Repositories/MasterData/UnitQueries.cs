using AutoMapper;
using AutoMapper.QueryableExtensions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Units;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class UnitQueries(ApplicationDbContext context, IMapper mapper) : IUnitQueries
{
    public async Task<UnitResponse?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Units.AsNoTracking().Where(f => f.Id == id)
            .ProjectTo<UnitResponse>(mapper.ConfigurationProvider).FirstOrDefaultAsync(ct);
    }

    public async Task<PaginatedList<UnitResponse>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? inputProductId,
        CancellationToken ct = default) =>
        await GetPageAsync(pageNumber, pageSize, searchTerm, status, inputProductId, includeCodeInSearch: true,
            query => query.ProjectTo<UnitResponse>(mapper.ConfigurationProvider), ct);

    public async Task<PaginatedList<UnitNameOptionResponse>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? inputProductId,
        CancellationToken ct = default) =>
        await GetPageAsync(pageNumber, pageSize, searchTerm, status, inputProductId, includeCodeInSearch: false,
            query => query.ProjectTo<UnitNameOptionResponse>(mapper.ConfigurationProvider), ct);

    private async Task<PaginatedList<T>> GetPageAsync<T>(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? inputProductId,
        bool includeCodeInSearch,
        Func<IQueryable<Domain.Entities.Unit>, IQueryable<T>> project,
        CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.Units.AsNoTracking();
        if (inputProductId.HasValue)
        {
            query = query.Where(unit => unit.InputProductLinks.Any(link => link.InputProductId == inputProductId.Value));
        }

        if (status.HasValue)
        {
            query = query.Where(f => f.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = includeCodeInSearch
                ? query.Where(f => f.Code.Contains(term) || f.Name.Contains(term))
                : query.Where(f => f.Name.Contains(term));
        }

        var count = await query.CountAsync(ct);
        var page = query.OrderBy(f => f.Name).ThenBy(f => f.Id).Skip((int)offset).Take(pageSize);
        var items = await project(page).ToListAsync(ct);
        return new PaginatedList<T>(items, count, pageNumber, pageSize);
    }
}
