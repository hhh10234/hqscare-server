namespace HQSCare.Application.Features.SupplyCapacity;

public sealed record CapacitySeason(Guid OrchardId, decimal YieldKg);

// Kg is null when the unit has no kg factor.
public sealed record CapacityCommitment(Guid CommitmentId, decimal? OutstandingKg);

public sealed record CapacityDelivery(decimal? Kg);

public sealed record SupplyCapacityFacts(IReadOnlyList<CapacitySeason> Seasons, IReadOnlyList<CapacityCommitment> Commitments,
    IReadOnlyList<CapacityDelivery> Deliveries);

// Middle of the estimate of one active season and what was already picked from it, without the discarded part.
public sealed record CapacityEstimate(Guid OrchardId, string OrchardName, decimal MiddleKg, decimal HarvestedKg, DateOnly From, DateOnly To);

// What an open contract item still needs from the orchards: not shipped yet and not in stock at the cooperative.
public sealed record CapacityPromise(DateOnly Deadline, decimal? OutstandingKg);

public sealed record CapacityQuota(Guid OrchardId, decimal? OutstandingKg);

public sealed record OrchardWithoutEstimate(Guid OrchardId, string OrchardName);

public sealed record SupplyOutlookFacts(IReadOnlyList<CapacityEstimate> Estimates, IReadOnlyList<CapacityPromise> Promises,
    IReadOnlyList<CapacityQuota> Quotas, IReadOnlyList<OrchardWithoutEstimate> WithoutEstimate);

public interface ISupplyCapacityQueries
{
    // Active seasons with an estimate, the lots delivered from them and the active commitments of one orchard in open contracts for the fruit and,
    // when given, the variety (MSG-132).
    Task<SupplyCapacityFacts> GetFactsAsync(Guid fruitTypeId, Guid? varietyId, Guid orchardId, CancellationToken ct);

    // The whole cooperative. With a variety, contracts that take any variety still count as owed, because they may be served from it.
    Task<SupplyOutlookFacts> GetOutlookFactsAsync(Guid fruitTypeId, Guid? varietyId, CancellationToken ct);
}
