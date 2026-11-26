using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Application.Features.WorkerPortal.Projection;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTaskDetail;

internal sealed class GetWorkerTaskDetailQueryHandler(
    IWorkerPortalTaskQueries taskQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetWorkerTaskDetailQuery, Result<WorkerTaskDetailDto>>
{
    public async Task<Result<WorkerTaskDetailDto>> Handle(
        GetWorkerTaskDetailQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext actor)
        {
            return Result.Failure<WorkerTaskDetailDto>(WorkerPortalErrors.CredentialRejected);
        }

        if (actor.TaskId != request.TaskId)
        {
            return Result.Failure<WorkerTaskDetailDto>(CareTaskErrors.NotFound(request.TaskId));
        }

        return await taskQueries.GetTaskDetailAsync(actor, cancellationToken);
    }
}
