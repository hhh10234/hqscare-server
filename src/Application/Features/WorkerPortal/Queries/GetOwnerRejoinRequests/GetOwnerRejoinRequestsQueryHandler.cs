using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetOwnerRejoinRequests;

internal sealed class GetOwnerRejoinRequestsQueryHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IWorkerPortalQueries workerPortalQueries,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IWorkerPortalRateLimiter? rateLimiter = null)
    : IRequestHandler<GetOwnerRejoinRequestsQuery, Result<PaginatedList<WorkerRejoinRequestItemDto>>>,
      IRequestHandler<GetOwnerRejoinTaskRowVersionQuery, Result<string>>
{
    public async Task<Result<PaginatedList<WorkerRejoinRequestItemDto>>> Handle(
        GetOwnerRejoinRequestsQuery request,
        CancellationToken cancellationToken)
    {
        var task = await careTaskRepository.GetByIdAsync(request.TaskId, cancellationToken);
        if (task is null)
        {
            return Result.Failure<PaginatedList<WorkerRejoinRequestItemDto>>(CareTaskErrors.NotFound(request.TaskId));
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PaginatedList<WorkerRejoinRequestItemDto>>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (rateLimiter is not null)
        {
            var rateResult = await rateLimiter.CheckAndConsumeOwnerQueueAsync(currentUser.Id, task.Id, cancellationToken);
            if (rateResult.IsFailure)
            {
                return Result.Failure<PaginatedList<WorkerRejoinRequestItemDto>>(rateResult.Error);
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

    public async Task<Result<string>> Handle(
        GetOwnerRejoinTaskRowVersionQuery request,
        CancellationToken cancellationToken)
    {
        var task = await careTaskRepository.GetByIdAsync(request.TaskId, cancellationToken);
        return Result.Success(RowVersionHelper.ToBase64(task?.RowVersion));
    }
}
