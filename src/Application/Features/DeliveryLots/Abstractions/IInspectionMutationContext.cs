namespace HQSCare.Application.Features.DeliveryLots;

public interface IInspectionMutationContext
{
    Task<Guid?> ResolveContractAsync(Guid deliveryId, CancellationToken ct);
    Task<Guid?> ResolveCropSeasonAsync(Guid deliveryId, CancellationToken ct);
    Task<Guid?> GetOwnerAsync(Guid orchardId, CancellationToken ct);
}
