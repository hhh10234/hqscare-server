using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Fulfillment.Contracts;

public sealed record ContractFulfillmentContributionResponse(
    Guid ContractItemId,
    Guid MemberOrchardId,
    string OrchardName,
    Guid UnitId,
    decimal TotalCommitted,
    decimal TotalAllocated,
    decimal TotalDelivered,
    decimal TotalAccepted,
    decimal TotalRejected,
    decimal PendingInspectionQuantity,
    DateOnly DeliveryDeadline)
{
    // AMENDMENT-v0.8 B2: the orchard's answer to its allocation (latest allocation of the item).
    public decimal AcceptedAllocation { get; init; }
    public OfferResponseStatus? AllocationResponseStatus { get; init; }
    public DateOnly? AllocationResponseDeadline { get; init; }
    public string? AllocationDeclineReason { get; init; }

    // AMENDMENT-v0.9 §8 B8: weighed quantity, shrinkage of the weighed lots, and what the buyer got and returned from this orchard.
    public decimal TotalReceived { get; init; }
    public decimal TotalShrinkage { get; init; }
    public decimal TotalShipped { get; init; }
    public decimal TotalReturned { get; init; }
}

public sealed record FulfillmentItemSummaryResponse(
    Guid ContractItemId,
    Guid UnitId,
    decimal RequiredQuantity,
    decimal TotalCommitted,
    decimal TotalAllocated,
    decimal TotalDelivered,
    decimal TotalAccepted,
    decimal TotalRejected,
    decimal PendingInspectionQuantity,
    decimal RemainingQuantity,
    DateOnly DeliveryDeadline,
    bool IsOverdue)
{
    // AMENDMENT-v0.9 §8 B8 (UC-032).
    public decimal TolerancePercent { get; init; }
    public decimal TotalReceived { get; init; }
    public decimal TotalShrinkage { get; init; }
    public decimal TotalShipped { get; init; }
    public decimal TotalReturned { get; init; }
}

public sealed record FulfillmentSummaryResponse(
    Guid ContractId,
    OutputContractStatus Status,
    byte[] RowVersion,
    IReadOnlyList<FulfillmentItemSummaryResponse> Items);

public sealed record OrchardSupplyContributionResponse(
    Guid ContractId,
    Guid ContractItemId,
    Guid UnitId,
    decimal TotalCommitted,
    decimal TotalAllocated,
    decimal TotalDelivered,
    decimal TotalAccepted,
    decimal TotalRejected,
    decimal PendingInspectionQuantity,
    DateOnly DeliveryDeadline)
{
    // AMENDMENT-v0.9 §8 B8.
    public decimal TotalReceived { get; init; }
    public decimal TotalShrinkage { get; init; }
    public decimal TotalShipped { get; init; }
    public decimal TotalReturned { get; init; }
}
