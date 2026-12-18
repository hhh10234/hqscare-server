using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerHistoryCompletionTextChunks;

internal sealed class GetWorkerHistoryCompletionTextChunksQueryHandler(
    IWorkerCompletionProjectionQueries projectionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetWorkerHistoryCompletionTextChunksQuery, Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>>
{
    public async Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>> Handle(
        GetWorkerHistoryCompletionTextChunksQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext actor)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>(
                WorkerPortalErrors.CredentialRejected);
        }

        if (actor.TaskId != request.TaskId)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>(
                CareTaskErrors.NotFound(request.TaskId));
        }

        return await projectionQueries.GetHistoryCompletionTextChunksAsync(
            actor,
            request.HistoryOrdinal,
            request.Field!,
            request.PageNumber,
            request.PageSize,
            request.HistoryRowVersion!,
            cancellationToken);
    }
}
