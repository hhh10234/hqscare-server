using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Fulfillment.DTOs;

public sealed record FulfillmentItemSummaryDto(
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

public sealed record FulfillmentSummaryDto(
    Guid ContractId,
    OutputContractStatus Status,
    byte[] RowVersion,
    IReadOnlyList<FulfillmentItemSummaryDto> Items);
