namespace HQSCare.Application.Features.Fulfillment.DTOs;

public sealed record OrchardSupplyContributionDto(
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
