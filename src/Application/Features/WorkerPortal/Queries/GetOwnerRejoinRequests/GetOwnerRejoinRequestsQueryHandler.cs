using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetOwnerRejoinRequests;

internal sealed class GetOwnerRejoinRequestsQueryHandler(
    ICareTaskRepository careTaskRepository,
    IOrchardQueries orchardQueries,
    IWorkerPortalQueries workerPortalQueries,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IWorkerPortalRateLimiter? rateLimiter = null)
    : IRequestHandler<GetOwnerRejoinRequestsQuery, Result<PaginatedList<WorkerRejoinRequestItemResponse>>>
{
    public async Task<Result<PaginatedList<WorkerRejoinRequestItemResponse>>> Handle(
        GetOwnerRejoinRequestsQuery request,
        CancellationToken cancellationToken)
    {
        var task = await careTaskRepository.GetByIdAsync(request.TaskId, cancellationToken);
        if (task is null)
        {
            return Result.Failure<PaginatedList<WorkerRejoinRequestItemResponse>>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (!await orchardQueries.OrchardBelongsToOwnerAsync(task.MemberOrchardId, currentUser.Id, cancellationToken))
        {
            return Result.Failure<PaginatedList<WorkerRejoinRequestItemResponse>>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (rateLimiter is not null)
        {
            var rateResult = await rateLimiter.CheckAndConsumeOwnerQueueAsync(currentUser.Id, task.Id, cancellationToken);
            if (rateResult.IsFailure)
            {
                return Result.Failure<PaginatedList<WorkerRejoinRequestItemResponse>>(rateResult.Error);
            }
        }

        var result = await workerPortalQueries.GetOwnerRejoinRequestsAsync(
            task.Id,
            currentUser.Id,
            request.PageNumber,
            request.PageSize,
            timeProvider.GetUtcNow(),
            cancellationToken);

        return Result.Success(result);
    }
}
