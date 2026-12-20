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
    DateOnly DeliveryDeadline);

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
    bool IsOverdue);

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
    DateOnly DeliveryDeadline);
