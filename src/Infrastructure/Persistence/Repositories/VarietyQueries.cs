using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class VarietyQueries(ApplicationDbContext context) : IVarietyQueries
{
    private static readonly Expression<Func<Variety, VarietyDto>> Projection = variety => new(
        variety.Id, variety.FruitTypeId, variety.FruitType!.Name,
        EF.Property<string>(variety, LegacyCatalogCodeConfiguration.Code),
        variety.Name, variety.Description, variety.Status, variety.RowVersion);

    public async Task<VarietyDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Varieties.AsNoTracking().Where(f => f.Id == id)
            .Select(Projection).FirstOrDefaultAsync(ct);
    }

    public Task<PaginatedList<VarietyDto>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        CancellationToken ct = default) =>
        GetPageAsync(pageNumber, pageSize, searchTerm, status, fruitTypeId, matchLegacyCode: true, Projection, ct);

    public Task<PaginatedList<VarietyNameOptionDto>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        CancellationToken ct) =>
        GetPageAsync(pageNumber, pageSize, searchTerm, status, fruitTypeId, matchLegacyCode: false,
            v => new VarietyNameOptionDto(v.Id, v.FruitTypeId, v.Name, v.Description, v.Status, v.RowVersion), ct);

    private async Task<PaginatedList<T>> GetPageAsync<T>(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, Guid? fruitTypeId,
        bool matchLegacyCode, Expression<Func<Variety, T>> projection, CancellationToken ct)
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
            query = matchLegacyCode
                ? query.Where(f => EF.Property<string>(f, LegacyCatalogCodeConfiguration.Code).Contains(term) || f.Name.Contains(term))
                : query.Where(f => f.Name.Contains(term));
        }

        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(f => f.Name).ThenBy(f => f.Id)
            .Skip((int)offset).Take(pageSize)
            .Select(projection).ToListAsync(ct);
        return new PaginatedList<T>(items, count, pageNumber, pageSize);
    }
}
