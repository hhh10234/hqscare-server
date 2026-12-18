using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Dashboards.Queries.GetCooperativeCoordinationDashboard;

internal sealed class GetCooperativeCoordinationDashboardQueryHandler(
    ICooperativeDashboardQueries cooperativeDashboardQueries,
    TimeProvider timeProvider)
    : IRequestHandler<GetCooperativeCoordinationDashboardQuery, Result<CooperativeCoordinationDashboardResponse>>
{
    public async Task<Result<CooperativeCoordinationDashboardResponse>> Handle(
        GetCooperativeCoordinationDashboardQuery request, CancellationToken cancellationToken)
    {
        var todayVn = timeProvider.GetVietnamToday();
        var boundedLimit = Math.Clamp(request.BoundedLimit <= 0 ? 5 : request.BoundedLimit, 1, 20);

        var dashboard = await cooperativeDashboardQueries.GetDashboardAsync(
            todayVn, boundedLimit, cancellationToken);

        return Result.Success(dashboard);
    }
}
