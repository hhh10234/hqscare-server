using HQSCare.Application.Common.Models;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.SupplementaryRequests;

public sealed record SupplementaryRequestDetailDto(Guid Id, Guid ContractItemId, Guid MemberOrchardId,
    decimal AdditionalQuantity, DateOnly RequestDate, DateOnly DeliveryDeadline, SupplementaryRequestStatus Status,
    string ResponseInformation, string? Notes)
{
    // AMENDMENT-v0.8 B3: the orchard's answer.
    public OfferResponseStatus ResponseStatus { get; init; } = OfferResponseStatus.Accepted;
    public DateOnly? ResponseDeadline { get; init; }
    public string? DeclineReason { get; init; }
}

public interface ISupplementaryRequestQueries
{
    Task<SupplementaryRequestDetailDto?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct);
    Task<PaginatedList<SupplementaryRequestDetailDto>> GetPagedAsync(Guid actorId, bool representative, int pageNumber, int pageSize, CancellationToken ct);
}
