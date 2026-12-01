using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Application.Features.WorkerPortal.Projection;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerHistoryCompletionTextChunks;

public sealed record GetWorkerHistoryCompletionTextChunksQuery(
    Guid TaskId,
    long HistoryOrdinal,
    string? Field,
    string? HistoryRowVersion,
    long PageNumber = 1,
    int PageSize = 20) : IQuery<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>>;
