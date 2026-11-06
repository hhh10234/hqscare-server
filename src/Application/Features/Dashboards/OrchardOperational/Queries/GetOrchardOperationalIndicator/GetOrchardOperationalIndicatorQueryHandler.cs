using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.OrchardOperational.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Dashboards.OrchardOperational.Queries.GetOrchardOperationalIndicator;

internal sealed class GetOrchardOperationalIndicatorQueryHandler(
    IOrchardDashboardQueries orchardDashboardQueries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<GetOrchardOperationalIndicatorQuery, Result<PaginatedList<OrchardIndicatorItemDto>>>
{
    public async Task<Result<PaginatedList<OrchardIndicatorItemDto>>> Handle(
        GetOrchardOperationalIndicatorQuery request, CancellationToken cancellationToken)
    {
        var orchardId = await orchardDashboardQueries.GetOrchardIdByOwnerAsync(currentUser.Id, cancellationToken);
        if (orchardId is null)
        {
            return Result.Failure<PaginatedList<OrchardIndicatorItemDto>>(DashboardErrors.OrchardNotFound);
        }

        var vnTime = timeProvider.GetUtcNow().ToOffset(TimeSpan.FromHours(7));
        var todayVn = DateOnly.FromDateTime(vnTime.DateTime);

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
