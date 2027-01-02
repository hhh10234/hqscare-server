using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Dashboards.Queries.GetOrchardOperationalIndicator;

internal sealed class GetOrchardOperationalIndicatorQueryHandler(
    IOrchardDashboardQueries orchardDashboardQueries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetOrchardOperationalIndicatorQuery, Result<PaginatedList<OrchardIndicatorItemResponse>>>
{
    public async Task<Result<PaginatedList<OrchardIndicatorItemResponse>>> Handle(
        GetOrchardOperationalIndicatorQuery request, CancellationToken cancellationToken)
    {
        var orchardIds = await orchardDashboardQueries.GetOwnedOrchardIdsAsync(
            currentUser.Id, request.OrchardId, cancellationToken);
        if (orchardIds.Count > 1)
        {
            return Result.Failure<PaginatedList<OrchardIndicatorItemResponse>>(MemberOrchardErrors.SelectionRequired);
        }

        if (orchardIds.Count == 0)
        {
            return Result.Failure<PaginatedList<OrchardIndicatorItemResponse>>(DashboardErrors.OrchardNotFound);
        }

        var todayVn = timeProvider.GetVietnamToday();

        var result = await orchardDashboardQueries.GetIndicatorItemsAsync(
            orchardIds[0],
            request.Indicator,
            todayVn,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        return Result.Success(result);
    }
}
