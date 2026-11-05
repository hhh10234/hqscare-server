using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Dashboards.OrchardOperational.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Dashboards.OrchardOperational.Queries.GetOrchardOperationalDashboard;

internal sealed class GetOrchardOperationalDashboardQueryHandler(
    IOrchardDashboardQueries orchardDashboardQueries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetOrchardOperationalDashboardQuery, Result<OrchardOperationalDashboardDto>>
{
    public async Task<Result<OrchardOperationalDashboardDto>> Handle(
        GetOrchardOperationalDashboardQuery request, CancellationToken cancellationToken)
    {
        var orchardId = await orchardDashboardQueries.GetOrchardIdByOwnerAsync(currentUser.Id, cancellationToken);
        if (orchardId is null)
        {
            return Result.Failure<OrchardOperationalDashboardDto>(DashboardErrors.OrchardNotFound);
        }

        var vnTime = timeProvider.GetUtcNow().ToOffset(TimeSpan.FromHours(7));
        var todayVn = DateOnly.FromDateTime(vnTime.DateTime);
        var boundedLimit = Math.Clamp(request.BoundedLimit <= 0 ? 5 : request.BoundedLimit, 1, 20);

        var dashboard = await orchardDashboardQueries.GetDashboardAsync(
            orchardId.Value, todayVn, boundedLimit, cancellationToken);

        if (dashboard is null)
        {
            return Result.Failure<OrchardOperationalDashboardDto>(DashboardErrors.OrchardNotFound);
        }

        return Result.Success(dashboard);
    }
}
