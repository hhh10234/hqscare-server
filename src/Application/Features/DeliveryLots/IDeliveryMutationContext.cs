using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.DeliveryLots;

public sealed record DeliverySourceContext(CropSeason Season, Zone Zone, OutputContract Contract,
    SupplyRequestItem SupplyItem, ContractItem ContractItem, ContractAllocation? Allocation,
    SupplementaryRequest? Supplementary, HarvestRecord? Harvest, decimal SupplementaryDelivered);

public interface IDeliveryMutationContext
{
    Guid? LockedContractId { get; }
    void PinLockedContract(Guid contractId);
    Task<Result<Guid>> ResolveContractAsync(Guid orchardId, Guid supplyItemId, Guid actorId, CancellationToken ct);
    Task<Result<DeliverySourceContext>> LoadSourceAsync(Guid orchardId, Guid supplyItemId, Guid cropSeasonId,
        Guid zoneId, Guid? harvestId, Guid? supplementaryId, Guid actorId, Guid contractId, CancellationToken ct);
    Task StageDeliveryRecipientsAsync(Guid deliveryId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct);
}
