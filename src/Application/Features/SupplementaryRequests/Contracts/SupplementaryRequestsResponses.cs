using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.SupplementaryRequests.Contracts;

public sealed record SupplementaryBatchItemResponse(Guid Id, Guid MemberOrchardId, decimal AdditionalQuantity);

public sealed record SupplementaryBatchResultResponse(IReadOnlyList<SupplementaryBatchItemResponse> Items);

public sealed record SupplementaryRequestDetailResponse(Guid Id, Guid ContractItemId, Guid MemberOrchardId,
    decimal AdditionalQuantity, DateOnly RequestDate, DateOnly DeliveryDeadline, SupplementaryRequestStatus Status,
    string ResponseInformation, string? Notes);
