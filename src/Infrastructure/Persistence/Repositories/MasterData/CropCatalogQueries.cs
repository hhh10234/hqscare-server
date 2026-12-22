using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropCatalog;
using HQSCare.Application.Features.CropCatalog.Contracts;
using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CropCatalogQueries(ApplicationDbContext context) : ICropCatalogQueries
{
    public async Task<PaginatedList<CropCatalogFruitTypeResponse>> GetFruitTypesAsync(
        int pageNumber, int pageSize, Guid? fruitTypeId, CropCatalogFilter filter, CancellationToken ct)
    {
        var types = context.FruitTypes.AsNoTracking();
        if (fruitTypeId is { } id)
        {
            types = types.Where(type => type.Id == id);
        }

        var matchingTypes = FilterTypes(types, filter);
        var matchingVarieties = FilterVarieties(context.Varieties, filter);

        var eligibleTypes = filter.Scope switch
        {
            CropCatalogFilterScope.FruitType => matchingTypes,
            CropCatalogFilterScope.Variety => types.Where(type =>
                matchingVarieties.Any(variety => variety.FruitTypeId == type.Id)),
            _ => types.Where(type => matchingTypes.Any(match => match.Id == type.Id)
                || matchingVarieties.Any(variety => variety.FruitTypeId == type.Id))
        };

        var hasVarietySearch = filter.SearchTerm is not null && filter.Scope != CropCatalogFilterScope.FruitType;
        var count = await eligibleTypes.CountAsync(ct);
        var items = await eligibleTypes.OrderBy(type => type.Name).ThenBy(type => type.Id)
            .Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(type => new CropCatalogFruitTypeResponse(
                type.Id, type.Name, type.Status,
                context.Varieties.Count(variety => variety.FruitTypeId == type.Id),
                hasVarietySearch && matchingVarieties.Any(variety => variety.FruitTypeId == type.Id)))
            .ToListAsync(ct);

        return new PaginatedList<CropCatalogFruitTypeResponse>(items, count, pageNumber, pageSize);
    }

    public async Task<IReadOnlyList<CropCatalogVarietyResponse>> GetVarietiesAsync(
        Guid fruitTypeId, CropCatalogFilter filter, CropCatalogPosition? after, int limit, CancellationToken ct)
    {
        var group = context.Varieties.AsNoTracking().Where(variety => variety.FruitTypeId == fruitTypeId);
        var matchingParent = FilterTypes(context.FruitTypes, filter).Where(type => type.Id == fruitTypeId);

        var eligibleVarieties = filter.Scope switch
        {
            CropCatalogFilterScope.FruitType => group.Where(variety => matchingParent.Any()),
            CropCatalogFilterScope.Variety => FilterVarieties(group, filter),
            _ => group.Where(variety =>
                (filter.Status == null || variety.Status == filter.Status)
                && (filter.SearchTerm == null || variety.Name.Contains(filter.SearchTerm) || matchingParent.Any()))
        };

        if (after is not null)
        {
            eligibleVarieties = eligibleVarieties.Where(variety =>
                variety.Name.CompareTo(after.Name) > 0
                || (variety.Name == after.Name && variety.Id.CompareTo(after.Id) > 0));
        }

        return await eligibleVarieties.OrderBy(variety => variety.Name).ThenBy(variety => variety.Id)
            .Take(limit)
            .Select(variety => new CropCatalogVarietyResponse(variety.Id, variety.FruitTypeId, variety.Name, variety.Status))
            .ToListAsync(ct);
    }

    private static IQueryable<FruitType> FilterTypes(IQueryable<FruitType> types, CropCatalogFilter filter) =>
        types.Where(type => (filter.Status == null || type.Status == filter.Status)
            && (filter.SearchTerm == null || type.Name.Contains(filter.SearchTerm)));

    private static IQueryable<Variety> FilterVarieties(IQueryable<Variety> varieties, CropCatalogFilter filter) =>
        varieties.Where(variety => (filter.Status == null || variety.Status == filter.Status)
            && (filter.SearchTerm == null || variety.Name.Contains(filter.SearchTerm)));
}
