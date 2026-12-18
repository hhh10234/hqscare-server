using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerResources;

public sealed record GetWorkerResourcesQuery(
    Guid TaskId,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<Result<PaginatedList<WorkerResourceItemResponse>>>, IWindowedPaginatedQuery;
