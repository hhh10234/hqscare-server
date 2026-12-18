using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTaskDetail;

internal sealed class GetWorkerTaskDetailQueryHandler(
    IWorkerPortalTaskQueries taskQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetWorkerTaskDetailQuery, Result<WorkerTaskDetailResponse>>
{
    public async Task<Result<WorkerTaskDetailResponse>> Handle(
        GetWorkerTaskDetailQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext actor)
        {
            return Result.Failure<WorkerTaskDetailResponse>(WorkerPortalErrors.CredentialRejected);
        }

        if (actor.TaskId != request.TaskId)
        {
            return Result.Failure<WorkerTaskDetailResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        return await taskQueries.GetTaskDetailAsync(actor, cancellationToken);
    }
}
