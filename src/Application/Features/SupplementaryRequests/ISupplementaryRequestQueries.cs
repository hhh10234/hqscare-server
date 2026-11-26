using HQSCare.Application.Common.Models;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.SupplementaryRequests;

public sealed record SupplementaryRequestDetailDto(Guid Id, Guid ContractItemId, Guid MemberOrchardId,
    decimal AdditionalQuantity, DateOnly RequestDate, DateOnly DeliveryDeadline, SupplementaryRequestStatus Status,
    string ResponseInformation, string? Notes);

public interface ISupplementaryRequestQueries
{
    Task<SupplementaryRequestDetailDto?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct);
    Task<PaginatedList<SupplementaryRequestDetailDto>> GetPagedAsync(Guid actorId, bool representative, int pageNumber, int pageSize, CancellationToken ct);
}
