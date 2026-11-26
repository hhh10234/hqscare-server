namespace HQSCare.Application.Features.SupplyRequests;

public interface ISupplyRequestMutationStore
{
    Task<Guid?> ResolveContractIdAsync(Guid requestId, CancellationToken ct);
    Task StagePublishedRecipientsAsync(Guid requestId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct);
}
