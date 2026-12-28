namespace HQSCare.Application.Features.DeliveryLots;

public interface IInspectionMutationContext
{
    Task<Guid?> ResolveContractAsync(Guid deliveryId, CancellationToken ct);
    Task<Guid?> ResolveCropSeasonAsync(Guid deliveryId, CancellationToken ct);
    Task<Guid?> GetOwnerAsync(Guid orchardId, CancellationToken ct);

    // Everything already shipped to the buyer from this lot; goods the buyer returned still count as shipped.
    Task<decimal> GetShippedQuantityAsync(Guid deliveryId, CancellationToken ct);
}
