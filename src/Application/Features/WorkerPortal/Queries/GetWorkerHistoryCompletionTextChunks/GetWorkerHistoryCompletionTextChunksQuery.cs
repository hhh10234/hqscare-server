using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerHistoryCompletionTextChunks;

public sealed record GetWorkerHistoryCompletionTextChunksQuery(
    Guid TaskId,
    long HistoryOrdinal,
    string? Field,
    string? HistoryRowVersion,
    long PageNumber = 1,
    int PageSize = 20) : IQuery<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>>, IWorkerPortalPaginatedQuery;
