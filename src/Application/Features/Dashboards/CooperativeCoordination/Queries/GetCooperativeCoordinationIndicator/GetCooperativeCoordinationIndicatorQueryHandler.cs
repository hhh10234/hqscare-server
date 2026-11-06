using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.CooperativeCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Dashboards.CooperativeCoordination.Queries.GetCooperativeCoordinationIndicator;

internal sealed class GetCooperativeCoordinationIndicatorQueryHandler(
    ICooperativeDashboardQueries cooperativeDashboardQueries,
    TimeProvider timeProvider)
    : IRequestHandler<GetCooperativeCoordinationIndicatorQuery, Result<PaginatedList<CooperativeIndicatorItemDto>>>
{
    public async Task<Result<PaginatedList<CooperativeIndicatorItemDto>>> Handle(
        GetCooperativeCoordinationIndicatorQuery request, CancellationToken cancellationToken)
    {
        var vnTime = timeProvider.GetUtcNow().ToOffset(TimeSpan.FromHours(7));
        var todayVn = DateOnly.FromDateTime(vnTime.DateTime);

        var result = await cooperativeDashboardQueries.GetIndicatorItemsAsync(
            request.Indicator,
            todayVn,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        return Result.Success(result);
    }
}
