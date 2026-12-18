using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.Contracts;

namespace HQSCare.Application.Features.WorkerPortal;

public interface IWorkerPortalQueries
{
    Task<PaginatedList<WorkerRejoinRequestItemResponse>> GetOwnerRejoinRequestsAsync(
        Guid taskId,
        Guid ownerId,
        int pageNumber,
        int pageSize,
        DateTimeOffset utcNow,
        CancellationToken ct = default);
}
