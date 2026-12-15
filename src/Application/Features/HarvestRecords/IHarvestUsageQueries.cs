namespace HQSCare.Application.Features.HarvestRecords;

// AMENDMENT-v0.6 §4–5: kilograms of a harvest record used by non-cancelled delivery lots in any contract. Lots of items whose unit is
// not KG, TA or TAN (created before the rule) are not counted. Read it after the crop season lock so the figure stays current.
public interface IHarvestUsageQueries
{
    Task<decimal> GetUsedKgAsync(Guid harvestRecordId, Guid? excludingLotId, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, decimal>> GetUsedKgAsync(IReadOnlyCollection<Guid> harvestRecordIds, CancellationToken ct);
}
