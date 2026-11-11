using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTasksPaged;

internal sealed class GetCareTasksPagedQueryHandler(
    IMemberOrchardRepository memberOrchardRepository,
    ICareTaskQueries careTaskQueries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetCareTasksPagedQuery, Result<PaginatedList<CareTaskSummaryDto>>>
{
    public async Task<Result<PaginatedList<CareTaskSummaryDto>>> Handle(
        GetCareTasksPagedQuery request,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.MemberOrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PaginatedList<CareTaskSummaryDto>>(MemberOrchardErrors.NotFound(request.MemberOrchardId));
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
