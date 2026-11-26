using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Application.Features.WorkerPortal.Projection;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTargetPlants;

internal sealed class GetWorkerTargetPlantsQueryHandler(
    IWorkerPortalTaskQueries taskQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetWorkerTargetPlantsQuery, Result<PaginatedList<WorkerTargetPlantItemDto>>>
{
    public async Task<Result<PaginatedList<WorkerTargetPlantItemDto>>> Handle(
        GetWorkerTargetPlantsQuery request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext actor)
        {
            return Result.Failure<PaginatedList<WorkerTargetPlantItemDto>>(WorkerPortalErrors.CredentialRejected);
        }

        if (actor.TaskId != request.TaskId)
        {
            return Result.Failure<PaginatedList<WorkerTargetPlantItemDto>>(CareTaskErrors.NotFound(request.TaskId));
        }

        return await taskQueries.GetTargetPlantsAsync(actor, request.PageNumber, request.PageSize, cancellationToken);
    }
}
