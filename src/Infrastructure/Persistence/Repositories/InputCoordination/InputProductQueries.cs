using AutoMapper;
using AutoMapper.QueryableExtensions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InputProductQueries(ApplicationDbContext context, IMapper mapper) : IInputProductQueries
{
    public async Task<IReadOnlyList<string>> GetCategoriesAsync(CancellationToken ct = default)
    {
        // Binary MIN makes the display spelling deterministic even for concurrent case variants.
        return await Categories()
            .Where(row => row.Name != "")
            .GroupBy(row => row.Name)
            .OrderBy(group => group.Key)
            .Select(group => group.Min(row => EF.Functions.Collate(row.Name, "Latin1_General_100_BIN2"))!)
            .ToListAsync(ct);
    }

    private sealed record CategoryRow(Guid Id, string Name);

    // Mirror the whitespace rules of InputProduct.NormalizeCategory without rewriting legacy rows.
    // Six halvings cover every run in the 50-character Category column. Both queries use this exact key.
    private IQueryable<CategoryRow> Categories()
    {
        const string whitespace = "\t\n\v\f\r\u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005" +
            "\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000";
        var spaces = new string(' ', whitespace.Length);
        return context.Database.SqlQuery<CategoryRow>($"""
            SELECT p.Id, TRIM(REPLACE(REPLACE(REPLACE(x.Name, N'  ', N' '), N'  ', N' '), N'  ', N' '))
                COLLATE Vietnamese_100_CI_AS AS [Name]
            FROM dbo.InputProducts AS p
            CROSS APPLY (VALUES (REPLACE(REPLACE(REPLACE(
                TRANSLATE(p.Category COLLATE Latin1_General_100_BIN2, {whitespace}, {spaces}),
                N'  ', N' '), N'  ', N' '), N'  ', N' '))) AS x([Name])
            """);
    }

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
            var cat = InputProduct.NormalizeCategory(category);
            var matchingIds = Categories().Where(row => row.Name == cat).Select(row => row.Id);
            query = query.Where(p => matchingIds.Contains(p.Id));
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
