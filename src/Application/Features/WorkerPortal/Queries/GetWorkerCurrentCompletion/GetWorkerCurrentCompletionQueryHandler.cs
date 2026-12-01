using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Application.Features.WorkerPortal.Projection;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletion;

internal sealed class GetWorkerCurrentCompletionQueryHandler(
    IWorkerCompletionProjectionQueries projectionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetWorkerCurrentCompletionQuery, Result<WorkerCompletionReadResult<WorkerCurrentCompletionDto?>>>
{
    public async Task<Result<WorkerCompletionReadResult<WorkerCurrentCompletionDto?>>> Handle(
        GetWorkerCurrentCompletionQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext actor)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerCurrentCompletionDto?>>(
                WorkerPortalErrors.CredentialRejected);
        }

        if (actor.TaskId != request.TaskId)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerCurrentCompletionDto?>>(
                CareTaskErrors.NotFound(request.TaskId));
        }

        return await projectionQueries.GetCurrentCompletionAsync(actor, cancellationToken);
    }
}
