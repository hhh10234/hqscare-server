using HQSCare.Application.Features.Dashboards.CooperativeCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Dashboards.CooperativeCoordination.Queries.GetCooperativeCoordinationDashboard;

internal sealed class GetCooperativeCoordinationDashboardQueryHandler(
    ICooperativeDashboardQueries cooperativeDashboardQueries,
    TimeProvider timeProvider)
    : IRequestHandler<GetCooperativeCoordinationDashboardQuery, Result<CooperativeCoordinationDashboardDto>>
{
    public async Task<Result<CooperativeCoordinationDashboardDto>> Handle(
        GetCooperativeCoordinationDashboardQuery request, CancellationToken cancellationToken)
    {
        var vnTime = timeProvider.GetUtcNow().ToOffset(TimeSpan.FromHours(7));
        var todayVn = DateOnly.FromDateTime(vnTime.DateTime);
        var boundedLimit = Math.Clamp(request.BoundedLimit <= 0 ? 5 : request.BoundedLimit, 1, 20);

        var dashboard = await cooperativeDashboardQueries.GetDashboardAsync(
            todayVn, boundedLimit, cancellationToken);

        return Result.Success(dashboard);
    }
}
