using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Application.Features.WorkerPortal.Projection;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerResources;

internal sealed class GetWorkerResourcesQueryHandler(
    IWorkerPortalTaskQueries taskQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetWorkerResourcesQuery, Result<PaginatedList<WorkerResourceItemDto>>>
{
    public async Task<Result<PaginatedList<WorkerResourceItemDto>>> Handle(
        GetWorkerResourcesQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext actor)
        {
            return Result.Failure<PaginatedList<WorkerResourceItemDto>>(WorkerPortalErrors.CredentialRejected);
        }

        if (actor.TaskId != request.TaskId)
        {
            return Result.Failure<PaginatedList<WorkerResourceItemDto>>(CareTaskErrors.NotFound(request.TaskId));
        }

        return await taskQueries.GetResourcesAsync(actor, request.PageNumber, request.PageSize, cancellationToken);
    }
}
