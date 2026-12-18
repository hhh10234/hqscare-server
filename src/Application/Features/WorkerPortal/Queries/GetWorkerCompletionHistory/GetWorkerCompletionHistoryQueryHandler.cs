using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCompletionHistory;

internal sealed class GetWorkerCompletionHistoryQueryHandler(
    IWorkerCompletionProjectionQueries projectionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetWorkerCompletionHistoryQuery, Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>>>
{
    public async Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>>> Handle(
        GetWorkerCompletionHistoryQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext actor)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>>(
                WorkerPortalErrors.CredentialRejected);
        }

        if (actor.TaskId != request.TaskId)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>>(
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
