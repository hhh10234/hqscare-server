using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Application.Features.Orchards;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Queries.GetExecutedCareTasks;

internal sealed class GetExecutedCareTasksQueryHandler(
    IOrchardQueries orchardQueries,
    ICareTaskQueries careTaskQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetExecutedCareTasksQuery, Result<PaginatedList<ExecutedCareTaskDto>>>
{
    public async Task<Result<PaginatedList<ExecutedCareTaskDto>>> Handle(
        GetExecutedCareTasksQuery request,
        CancellationToken ct)
    {
        // Labor cost is private to the orchard owner (GBR-63/GBR-102); a missing or foreign orchard returns 404 so existence is not leaked.
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<PaginatedList<ExecutedCareTaskDto>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var page = await careTaskQueries.GetExecutedPagedAsync(
            request.OrchardId,
            request.Status,
            request.LaborCostRecorded,
            request.FromDate,
            request.ToDate,
            request.PageNumber,
            request.PageSize,
            ct);

        return Result.Success(page);
    }
}
