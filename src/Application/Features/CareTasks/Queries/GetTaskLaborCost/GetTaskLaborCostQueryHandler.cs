using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.Orchards;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Queries.GetTaskLaborCost;

internal sealed class GetTaskLaborCostQueryHandler(
    IOrchardQueries orchardQueries,
    ICareTaskQueries careTaskQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetTaskLaborCostQuery, Result<TaskLaborCostResponse>>
{
    public async Task<Result<TaskLaborCostResponse>> Handle(
        GetTaskLaborCostQuery request,
        CancellationToken ct)
    {
        // Labor cost is private to the orchard owner (GBR-63/GBR-102); return 404 when orchard is missing or not owned.
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<TaskLaborCostResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var dto = await careTaskQueries.GetLaborCostAsync(request.OrchardId, request.TaskId, ct);
        return dto is null
            ? Result.Failure<TaskLaborCostResponse>(CareTaskErrors.NotFound(request.TaskId))
            : Result.Success(dto);
    }
}
