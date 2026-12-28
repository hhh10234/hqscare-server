using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.DeliveryLots;

public interface IInspectionMutationContext
{
    Task<Guid?> ResolveContractAsync(Guid deliveryId, CancellationToken ct);
    Task<Guid?> ResolveCropSeasonAsync(Guid deliveryId, CancellationToken ct);
    Task<Guid?> GetOwnerAsync(Guid orchardId, CancellationToken ct);

    // Everything already shipped to the buyer from this lot; goods the buyer returned still count as shipped.
    Task<decimal> GetShippedQuantityAsync(Guid deliveryId, CancellationToken ct);

    // GBR-133: a weighing above the quantity counted so far must still fit the harvest the lot comes from.
    Task<Result> CheckWeighingAgainstHarvestAsync(DeliveryLot lot, decimal previousQuantity, CancellationToken ct);
}
