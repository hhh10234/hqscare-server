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
    DateOnly DeliveryDeadline);
