namespace HQSCare.Application.Features.SupplyCapacity.Contracts;

// UC-100, quantities in kg. HasUnconvertible: a commitment or lot in a unit without a kg factor was left out.
public sealed record SupplyCapacityResponse(bool HasExpectedYield, bool HasUnconvertible, IReadOnlyList<SupplyCapacityMonthResponse> Months);

// Month is the first day of the month. Committed is what still has to be delivered; Available may be negative when too much is promised.
public sealed record SupplyCapacityMonthResponse(DateOnly Month, decimal ExpectedKg, decimal CommittedKg, decimal DeliveredKg, decimal AvailableKg,
    IReadOnlyList<SupplyCapacityOrchardResponse> Orchards);

public sealed record SupplyCapacityOrchardResponse(Guid MemberOrchardId, string OrchardName, decimal ExpectedKg, decimal CommittedKg, decimal DeliveredKg,
    decimal AvailableKg);
