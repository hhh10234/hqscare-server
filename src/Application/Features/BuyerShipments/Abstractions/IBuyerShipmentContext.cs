using HQSCare.Application.Features.BuyerShipments.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.BuyerShipments;

// An inspected lot of the contract with what was accepted and what already left for the buyer.
public sealed record ShipmentLotContext(Guid LotId, string LotCode, Guid ContractItemId, decimal Accepted, decimal Shipped, DateOnly DeliveryDate,
    DateTimeOffset? ReceivedAt);

public sealed record ShippedLotOwner(Guid ShipmentLineId, Guid LotId, string LotCode, Guid ContractItemId, string UnitCode, Guid? OwnerId);

public interface IBuyerShipmentContext
{
    // Inspected lots only, so an unknown, cancelled or uninspected lot is simply missing from the result.
    Task<IReadOnlyList<ShipmentLotContext>> GetLotsAsync(Guid contractId, IReadOnlyList<Guid> lotIds, CancellationToken ct);
    Task<bool> CodeExistsAsync(Guid contractId, string shipmentCode, CancellationToken ct);
    Task AddAsync(BuyerShipment shipment, CancellationToken ct);

    // Tracked, with lines and earlier returns; null when the shipment is not part of the contract.
    Task<BuyerShipment?> GetAsync(Guid contractId, Guid shipmentId, CancellationToken ct);
    Task<IReadOnlyList<ShippedLotOwner>> GetLineOwnersAsync(Guid shipmentId, CancellationToken ct);

    Task<ShipmentProposalResponse?> ProposeAsync(Guid contractId, CancellationToken ct);
    Task<IReadOnlyList<BuyerShipmentResponse>?> ListAsync(Guid contractId, CancellationToken ct);
}
