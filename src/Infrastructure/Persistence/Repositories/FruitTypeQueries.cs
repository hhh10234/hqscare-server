using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Features.FruitTypes.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class FruitTypeQueries(ApplicationDbContext context) : IFruitTypeQueries
{
    private static readonly Expression<Func<FruitType, FruitTypeDto>> Projection = f => new FruitTypeDto(
        f.Id, EF.Property<string>(f, LegacyCatalogCodeConfiguration.Code), f.Name, f.Description, f.Status, f.RowVersion);

    public async Task<FruitTypeDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.FruitTypes.AsNoTracking().Where(f => f.Id == id)
            .Select(Projection).FirstOrDefaultAsync(ct);
    }

    public Task<PaginatedList<FruitTypeDto>> GetPagedListAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status,
        CancellationToken ct = default) =>
        GetPageAsync(pageNumber, pageSize, searchTerm, status, matchLegacyCode: true, Projection, ct);

    public Task<PaginatedList<FruitTypeNameOptionDto>> GetNameOptionsAsync(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, CancellationToken ct) =>
        GetPageAsync(pageNumber, pageSize, searchTerm, status, matchLegacyCode: false,
            f => new FruitTypeNameOptionDto(f.Id, f.Name, f.Description, f.Status, f.RowVersion), ct);

    private async Task<PaginatedList<T>> GetPageAsync<T>(
        int pageNumber, int pageSize, string? searchTerm, MasterDataStatus? status, bool matchLegacyCode,
        Expression<Func<FruitType, T>> projection, CancellationToken ct)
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
