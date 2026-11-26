using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Application.Features.WorkerPortal.Projection;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCompletionHistory;

internal sealed class GetWorkerCompletionHistoryQueryHandler(
    IWorkerCompletionProjectionQueries projectionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetWorkerCompletionHistoryQuery, Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>>>>
{
    public async Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>>>> Handle(
        GetWorkerCompletionHistoryQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext actor)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>>>(
                WorkerPortalErrors.CredentialRejected);
        }

        if (actor.TaskId != request.TaskId)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>>>(
                CareTaskErrors.NotFound(request.TaskId));
        }

        return await projectionQueries.GetCompletionHistoryAsync(
            actor,
            request.PageNumber,
            request.PageSize,
            request.HistoryRowVersion,
            cancellationToken);
    }
}
