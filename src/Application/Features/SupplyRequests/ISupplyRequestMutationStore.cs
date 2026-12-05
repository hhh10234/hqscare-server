namespace HQSCare.Application.Features.SupplyRequests;

public interface ISupplyRequestMutationStore
{
    Task<Guid?> ResolveContractIdAsync(Guid requestId, CancellationToken ct);
    Task StagePublishedRecipientsAsync(Guid requestId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct);
    Task<IReadOnlySet<Guid>> GetItemIdsWithActiveCommitmentsAsync(Guid requestId, CancellationToken ct);

    // MSG-81: owners notified at publish plus owners with active commitments; message is stored with the job.
    Task StageChangedRecipientsAsync(Guid requestId, Guid actorId, DateTimeOffset occurredAt, string message, CancellationToken ct);
}
