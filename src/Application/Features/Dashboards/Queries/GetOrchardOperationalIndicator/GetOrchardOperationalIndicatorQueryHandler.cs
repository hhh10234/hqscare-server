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
        var orchardId = await orchardDashboardQueries.GetOrchardIdByOwnerAsync(currentUser.Id, cancellationToken);
        if (orchardId is null)
        {
            return Result.Failure<PaginatedList<OrchardIndicatorItemResponse>>(DashboardErrors.OrchardNotFound);
        }

        var todayVn = timeProvider.GetVietnamToday();

        var result = await orchardDashboardQueries.GetIndicatorItemsAsync(
            orchardId.Value,
            request.Indicator,
            todayVn,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        return Result.Success(result);
    }
}
