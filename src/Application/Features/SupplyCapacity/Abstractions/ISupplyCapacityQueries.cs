namespace HQSCare.Application.Features.SupplyCapacity;

public sealed record CapacitySeason(Guid OrchardId, decimal YieldKg, DateOnly From, DateOnly To);

// Kg is null when the unit has no kg factor.
public sealed record CapacityCommitment(Guid OrchardId, Guid CommitmentId, DateOnly DeliveryDeadline, decimal? OutstandingKg);

public sealed record CapacityDelivery(Guid OrchardId, DateOnly DeliveryDate, decimal? Kg);

public sealed record SupplyCapacityFacts(IReadOnlyDictionary<Guid, string> OrchardNames, IReadOnlyList<CapacitySeason> Seasons,
    IReadOnlyList<CapacityCommitment> Commitments, IReadOnlyList<CapacityDelivery> Deliveries);

public interface ISupplyCapacityQueries
{
    // Active seasons with an expected yield, the lots delivered from them, and active commitments in open contracts for the fruit and,
    // when given, the variety. Limited to one orchard for the commitment check (MSG-132).
    Task<SupplyCapacityFacts> GetFactsAsync(Guid fruitTypeId, Guid? varietyId, Guid? orchardId, CancellationToken ct);
}
