namespace HQSCare.Domain.Entities;

// UC-088 input: an item with Id edits an existing contract item, an item without Id adds one.
public sealed record ContractItemAmendment(Guid? Id, Guid FruitTypeId, Guid? VarietyId, Guid UnitId, string QualityCriteria,
    string? Grade, decimal RequiredQuantity, decimal AgreedUnitPrice, DateOnly DeliveryDeadline, decimal TolerancePercent = 0m);

// Facts about an existing contract item that limit how it may change (H6, MSG-14, MSG-96).
// InUse: the item already has supply request items or supplementary requests.
public sealed record ContractItemUsage(bool InUse, decimal AcceptedQuantity, DateOnly? LatestSupplyDeliveryDeadline);

public sealed record ContractAmendmentChanges(bool HeaderChanged, IReadOnlyList<Guid> ChangedItemIds, IReadOnlyList<Guid> AddedItemIds,
    IReadOnlyList<Guid> RemovedItemIds)
{
    public bool Any => HeaderChanged || ChangedItemIds.Count > 0 || AddedItemIds.Count > 0 || RemovedItemIds.Count > 0;
}
