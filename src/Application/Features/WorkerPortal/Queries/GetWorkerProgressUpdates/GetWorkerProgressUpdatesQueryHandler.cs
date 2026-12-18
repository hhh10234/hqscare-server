using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerProgressUpdates;

internal sealed class GetWorkerProgressUpdatesQueryHandler(
    IWorkerPortalTaskQueries taskQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetWorkerProgressUpdatesQuery, Result<PaginatedList<WorkerProgressUpdateItemResponse>>>
{
    public async Task<Result<PaginatedList<WorkerProgressUpdateItemResponse>>> Handle(
        GetWorkerProgressUpdatesQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext actor)
        {
            return Result.Failure<PaginatedList<WorkerProgressUpdateItemResponse>>(WorkerPortalErrors.CredentialRejected);
        }

        if (actor.TaskId != request.TaskId)
        {
            return Result.Failure<PaginatedList<WorkerProgressUpdateItemResponse>>(CareTaskErrors.NotFound(request.TaskId));
        }

        return await taskQueries.GetProgressUpdatesAsync(actor, request.PageNumber, request.PageSize, cancellationToken);
    }
}
