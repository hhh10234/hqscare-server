using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Fulfillment.DTOs;

public sealed record ContractFulfillmentContributionDto(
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
}
