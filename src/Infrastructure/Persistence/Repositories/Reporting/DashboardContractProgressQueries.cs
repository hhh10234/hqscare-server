using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal static class DashboardContractProgressQueries
{
    // Bounded previews retain item identity; the existing fulfillment summary exposes every item.
    public static async Task<Dictionary<Guid, ContractProgressResponse>> LoadAsync(
        ApplicationDbContext context, IReadOnlyCollection<Guid> contractIds, CancellationToken ct)
    {
        var rows = await context.OutputContracts.AsNoTracking()
            .Where(contract => contractIds.Contains(contract.Id))
            .Select(contract => new
            {
                contract.Id,
                TotalItemsCount = contract.ContractItems.Count,
                FulfilledItemsCount = contract.ContractItems.Count(item => item.RequiredQuantity <=
                    (item.SupplyRequestItems.SelectMany(request => request.DeliveryLots)
                        .Where(lot => lot.Status == DeliveryLotStatus.Inspected)
                        .Sum(lot => lot.AcceptedQuantity) ?? 0m)),
                Items = contract.ContractItems.OrderBy(item => item.Id).Take(20)
                    .Select(item => new
                    {
                        item.Id, item.FruitTypeId, item.VarietyId, item.QualityCriteria,
                        item.UnitId,
                        UnitName = item.Unit != null ? item.Unit.Name : string.Empty,
                        item.RequiredQuantity,
                        AcceptedQuantity = item.SupplyRequestItems.SelectMany(request => request.DeliveryLots)
                            .Where(lot => lot.Status == DeliveryLotStatus.Inspected)
                            .Sum(lot => lot.AcceptedQuantity) ?? 0m,
                        item.DeliveryDeadline
                    }).ToList()
            }).ToListAsync(ct);

        return rows.ToDictionary(row => row.Id, row => new ContractProgressResponse(
            row.TotalItemsCount, row.FulfilledItemsCount,
            row.Items.Select(item => new ContractItemProgressResponse(
                item.Id, item.FruitTypeId, item.VarietyId, item.QualityCriteria,
                item.UnitId, item.UnitName, item.RequiredQuantity, item.AcceptedQuantity,
                Math.Max(item.RequiredQuantity - item.AcceptedQuantity, 0m), item.DeliveryDeadline)).ToList()));
    }
}
