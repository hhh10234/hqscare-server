using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCompletionHistory;

public sealed record GetWorkerCompletionHistoryQuery(
    Guid TaskId,
    long PageNumber = 1,
    int PageSize = 20,
    string? HistoryRowVersion = null) : IQuery<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>>>, IWorkerPortalPaginatedQuery;
