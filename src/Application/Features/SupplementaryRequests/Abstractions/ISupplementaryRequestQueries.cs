using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.SupplementaryRequests.Contracts;

namespace HQSCare.Application.Features.SupplementaryRequests;

public interface ISupplementaryRequestQueries
{
    Task<SupplementaryRequestDetailResponse?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct);
    Task<PaginatedList<SupplementaryRequestDetailResponse>> GetPagedAsync(Guid actorId, bool representative, int pageNumber, int pageSize, CancellationToken ct);
}
