using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletionPhotos;

internal sealed class GetWorkerCurrentCompletionPhotosQueryHandler(
    IWorkerCompletionProjectionQueries projectionQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetWorkerCurrentCompletionPhotosQuery, Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>>
{
    public async Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>> Handle(
        GetWorkerCurrentCompletionPhotosQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext actor)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>(
                WorkerPortalErrors.CredentialRejected);
        }

        if (actor.TaskId != request.TaskId)
        {
            return Result.Failure<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>(
                CareTaskErrors.NotFound(request.TaskId));
        }

        return await projectionQueries.GetCurrentCompletionPhotosAsync(
            actor,
            request.PageNumber,
            request.PageSize,
            request.HistoryRowVersion!,
            cancellationToken);
    }
}
