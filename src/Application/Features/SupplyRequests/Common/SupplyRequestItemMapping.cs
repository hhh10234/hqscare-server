using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.SupplyRequests.Common;

public static class SupplyRequestItemMapping
{
    public static async Task<SupplyRequestItemResponse[]> ToDtosAsync(
        OrchardSupplyRequest request,
        ISupplyRequestQueries queries,
        CancellationToken ct)
    {
        var entries = await queries.GetItemCatalogAsync(
            request.SupplyRequestItems.Select(i => i.ContractItemId).Distinct().ToArray(),
            ct);
        return request.SupplyRequestItems.Select(i =>
        {
            var c = entries[i.ContractItemId];
            return new SupplyRequestItemResponse(
                i.Id, i.ContractItemId, i.QuantityNeeded, i.QualityCriteria, i.ResponseDeadline, i.DeliveryDeadline, i.MemberPurchasePrice,
                c.FruitTypeId, c.FruitTypeName, c.VarietyId, c.VarietyName, c.UnitId, c.UnitName, c.UnitCode, c.Grade, i.TermsVersion)
            {
                DowngradedMemberPrice = i.DowngradedMemberPrice,
                ServiceFeePerUnit = i.ServiceFeePerUnit
            };
        }).ToArray();
    }
}
