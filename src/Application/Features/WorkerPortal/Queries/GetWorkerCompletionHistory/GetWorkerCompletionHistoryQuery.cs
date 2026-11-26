using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Application.Features.WorkerPortal.Projection;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCompletionHistory;

public sealed record GetWorkerCompletionHistoryQuery(
    Guid TaskId,
    long PageNumber = 1,
    int PageSize = 20,
    string? HistoryRowVersion = null) : IQuery<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>>>>;
