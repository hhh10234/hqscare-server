using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.OutputContracts.Mapping;

public static class OutputContractItemMapping
{
    public static OutputContractItemResponse ToResponse(ContractItem item) => new(item.Id, item.FruitTypeId, item.VarietyId, item.UnitId,
        item.QualityCriteria, item.Grade, item.RequiredQuantity, item.AgreedUnitPrice, item.DeliveryDeadline, item.QuantityDeliveredToBuyer,
        item.TolerancePercent, Tranches(item.QuantityDeliveredToBuyer, item.DeliveryTranches));

    // GBR-155 (D13): the net shipped quantity fills the tranches in order.
    public static IReadOnlyList<DeliveryTrancheResponse> Tranches(decimal netShipped, IEnumerable<ContractDeliveryTranche> tranches)
    {
        var left = netShipped;
        var rows = new List<DeliveryTrancheResponse>();
        foreach (var tranche in tranches.OrderBy(t => t.Sequence))
        {
            var shipped = Math.Clamp(left, 0m, tranche.Quantity);
            left -= shipped;
            rows.Add(new DeliveryTrancheResponse(tranche.Sequence, tranche.Quantity, tranche.Deadline, shipped));
        }
        return rows;
    }
}
