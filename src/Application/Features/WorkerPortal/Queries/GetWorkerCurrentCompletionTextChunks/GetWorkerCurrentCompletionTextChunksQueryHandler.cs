using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Application.Features.WorkerPortal.Projection;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletionTextChunks;

internal sealed class GetWorkerCurrentCompletionTextChunksQueryHandler(
    IWorkerCompletionProjectionQueries projectionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetWorkerCurrentCompletionTextChunksQuery, Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>>
{
    public async Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>> Handle(
        GetWorkerCurrentCompletionTextChunksQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext actor)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>(
                WorkerPortalErrors.CredentialRejected);
        }

        if (actor.TaskId != request.TaskId)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>(
                CareTaskErrors.NotFound(request.TaskId));
        }

        return await projectionQueries.GetCurrentCompletionTextChunksAsync(
            actor,
            request.Field!,
            request.PageNumber,
            request.PageSize,
            request.HistoryRowVersion!,
            cancellationToken);
    }
}
