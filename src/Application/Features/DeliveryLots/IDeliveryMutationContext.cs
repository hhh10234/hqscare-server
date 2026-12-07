using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.DeliveryLots;

public sealed record DeliverySourceContext(CropSeason Season, Zone Zone, OutputContract Contract,
    SupplyRequestItem SupplyItem, ContractItem ContractItem, ContractAllocation? Allocation,
    SupplementaryRequest? Supplementary, HarvestRecord? Harvest, decimal SupplementaryDelivered, decimal OrchardDelivered);

// Lot being edited or cancelled by its owner, with the totals of the other lots it is checked against.
public sealed record DeliveryLotEditContext(DeliveryLot Lot, OutputContract Contract, ContractAllocation? Allocation,
    SupplementaryRequest? Supplementary, decimal SupplementaryDeliveredByOthers, decimal OrchardDeliveredByOthers);

public interface IDeliveryMutationContext
{
    Guid? LockedContractId { get; }
    void PinLockedContract(Guid contractId);
    Task<Result<Guid>> ResolveContractAsync(Guid orchardId, Guid supplyItemId, Guid actorId, CancellationToken ct);
    Task<Result<DeliverySourceContext>> LoadSourceAsync(Guid orchardId, Guid supplyItemId, Guid cropSeasonId,
        Guid zoneId, Guid? harvestId, Guid? supplementaryId, Guid actorId, Guid contractId, CancellationToken ct);
    Task StageDeliveryRecipientsAsync(Guid deliveryId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct);
    Task<Result<DeliveryLotEditContext>> LoadLotAsync(Guid deliveryLotId, Guid actorId, CancellationToken ct);
    Task StageDeliveryChangedRecipientsAsync(Guid deliveryId, Guid actorId, DateTimeOffset occurredAt, string message, CancellationToken ct);
}
