using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.SupplementaryRequests.Contracts;

public sealed record SupplementaryBatchItemResponse(Guid Id, Guid MemberOrchardId, decimal AdditionalQuantity);

public sealed record SupplementaryBatchResultResponse(IReadOnlyList<SupplementaryBatchItemResponse> Items);

public sealed record SupplementaryRequestDetailResponse(Guid Id, Guid ContractItemId, Guid MemberOrchardId,
    decimal AdditionalQuantity, DateOnly RequestDate, DateOnly DeliveryDeadline, SupplementaryRequestStatus Status,
    string ResponseInformation, string? Notes)
{
    public Guid OutputContractId { get; init; }
    public byte[] RowVersion { get; init; } = [];
    public DateTimeOffset? ClosedAt { get; init; }
    public bool HasDeliveryLots { get; init; }

    // AMENDMENT-v0.8 B3: the orchard's answer.
    public OfferResponseStatus ResponseStatus { get; init; } = OfferResponseStatus.Accepted;
    public DateOnly? ResponseDeadline { get; init; }
    public string? DeclineReason { get; init; }
}
