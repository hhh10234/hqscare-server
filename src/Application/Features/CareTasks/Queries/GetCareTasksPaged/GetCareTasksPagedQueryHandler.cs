using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTasksPaged;

internal sealed class GetCareTasksPagedQueryHandler(
    IOrchardQueries orchardQueries,
    ICareTaskQueries careTaskQueries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetCareTasksPagedQuery, Result<PaginatedList<CareTaskSummaryResponse>>>
{
    public async Task<Result<PaginatedList<CareTaskSummaryResponse>>> Handle(
        GetCareTasksPagedQuery request,
        CancellationToken ct)
    {
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.MemberOrchardId, currentUser.Id, ct))
        {
            return Result.Failure<PaginatedList<CareTaskSummaryResponse>>(MemberOrchardErrors.NotFound(request.MemberOrchardId));
        }

        var todayInVietnam = timeProvider.GetVietnamToday();

        var result = await careTaskQueries.GetPagedAsync(
            request.MemberOrchardId,
            request.PageNumber,
            request.PageSize,
            request.Status,
            request.TaskType,
            request.ZoneId,
            request.CropSeasonId,
            request.FromDate,
            request.ToDate,
            request.IsOverdueOnly,
            todayInVietnam,
            ct);

        return Result.Success(result);
    }
}
