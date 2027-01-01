namespace HQSCare.Application.Features.SupplyCapacity.Contracts;

// UC-100, quantities in kg. Every month is cumulative: what the orchards can give by its end, what is owed to buyers by then, and what can still be
// promised without breaking a later contract. Available may be negative when too much is promised.
public sealed record SupplyCapacityResponse(decimal OverdueKg, bool HasUnconvertible, IReadOnlyList<SupplyCapacityMonthResponse> Months,
    SupplyCapacityByDeadlineResponse? ByDeadline, IReadOnlyList<SupplyCapacityOrchardResponse> Orchards,
    IReadOnlyList<OrchardWithoutEstimateResponse> OrchardsWithoutEstimate);

public sealed record SupplyCapacityMonthResponse(DateOnly Month, decimal SupplyLowKg, decimal SupplyHighKg, decimal PromisedKg, decimal AvailableLowKg,
    decimal AvailableHighKg);

public sealed record SupplyCapacityByDeadlineResponse(DateOnly DeliverBy, decimal AvailableLowKg, decimal AvailableHighKg);

// Accepted is what the orchard agreed to deliver and has not delivered yet.
public sealed record SupplyCapacityOrchardResponse(Guid MemberOrchardId, string OrchardName, DateOnly HarvestFrom, DateOnly HarvestTo, decimal SupplyLowKg,
    decimal SupplyHighKg, decimal AcceptedKg, decimal FreeLowKg, decimal FreeHighKg);

public sealed record OrchardWithoutEstimateResponse(Guid MemberOrchardId, string OrchardName);
