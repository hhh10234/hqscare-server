using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Dashboards.Queries.GetOrchardOperationalDashboard;

internal sealed class GetOrchardOperationalDashboardQueryHandler(
    IOrchardDashboardQueries orchardDashboardQueries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetOrchardOperationalDashboardQuery, Result<OrchardOperationalDashboardResponse>>
{
    public async Task<Result<OrchardOperationalDashboardResponse>> Handle(
        GetOrchardOperationalDashboardQuery request, CancellationToken cancellationToken)
    {
        var orchardIds = await orchardDashboardQueries.GetOwnedOrchardIdsAsync(
            currentUser.Id, request.OrchardId, cancellationToken);
        if (orchardIds.Count > 1)
        {
            return Result.Failure<OrchardOperationalDashboardResponse>(MemberOrchardErrors.SelectionRequired);
        }

        if (orchardIds.Count == 0)
        {
            return Result.Failure<OrchardOperationalDashboardResponse>(DashboardErrors.OrchardNotFound);
        }

        var todayVn = timeProvider.GetVietnamToday();
        var boundedLimit = Math.Clamp(request.BoundedLimit <= 0 ? 5 : request.BoundedLimit, 1, 20);

        var dashboard = await orchardDashboardQueries.GetDashboardAsync(
            orchardIds[0], todayVn, boundedLimit, cancellationToken);

        if (dashboard is null)
        {
            return Result.Failure<OrchardOperationalDashboardResponse>(DashboardErrors.OrchardNotFound);
        }

        return Result.Success(dashboard);
    }
}
