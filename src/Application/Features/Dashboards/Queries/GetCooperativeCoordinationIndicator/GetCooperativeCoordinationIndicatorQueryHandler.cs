using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Dashboards.Queries.GetCooperativeCoordinationIndicator;

internal sealed class GetCooperativeCoordinationIndicatorQueryHandler(
    ICooperativeDashboardQueries cooperativeDashboardQueries,
    TimeProvider timeProvider)
    : IRequestHandler<GetCooperativeCoordinationIndicatorQuery, Result<PaginatedList<CooperativeIndicatorItemResponse>>>
{
    public async Task<Result<PaginatedList<CooperativeIndicatorItemResponse>>> Handle(
        GetCooperativeCoordinationIndicatorQuery request, CancellationToken cancellationToken)
    {
        var todayVn = timeProvider.GetVietnamToday();

        var result = await cooperativeDashboardQueries.GetIndicatorItemsAsync(
            request.Indicator,
            todayVn,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        return Result.Success(result);
    }
}
