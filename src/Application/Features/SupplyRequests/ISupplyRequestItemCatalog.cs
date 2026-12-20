using HQSCare.Application.Features.SupplyRequests.DTOs;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.SupplyRequests;

// Reads the committed contract items and catalog names behind supply request items (read side, no entities).
public interface ISupplyRequestItemCatalog
{
    Task<IReadOnlyDictionary<Guid, SupplyRequestItemCatalogDto>> GetAsync(IReadOnlyCollection<Guid> contractItemIds, CancellationToken ct);
}

public sealed record SupplyRequestItemCatalogDto(Guid FruitTypeId, string FruitTypeName, Guid? VarietyId, string? VarietyName,
    Guid UnitId, string UnitName, string UnitCode, string? Grade);

public static class SupplyRequestItemMapping
{
    public static async Task<SupplyRequestItemDto[]> ToDtosAsync(OrchardSupplyRequest request, ISupplyRequestItemCatalog catalog, CancellationToken ct)
    {
        var entries = await catalog.GetAsync(request.SupplyRequestItems.Select(i => i.ContractItemId).Distinct().ToArray(), ct);
        return request.SupplyRequestItems.Select(i =>
        {
            var c = entries[i.ContractItemId];
            return new SupplyRequestItemDto(i.Id, i.ContractItemId, i.QuantityNeeded, i.QualityCriteria, i.ResponseDeadline, i.DeliveryDeadline, i.MemberPurchasePrice,
                c.FruitTypeId, c.FruitTypeName, c.VarietyId, c.VarietyName, c.UnitId, c.UnitName, c.UnitCode, c.Grade, i.TermsVersion)
            {
                DowngradedMemberPrice = i.DowngradedMemberPrice
            };
        }).ToArray();
    }
}
