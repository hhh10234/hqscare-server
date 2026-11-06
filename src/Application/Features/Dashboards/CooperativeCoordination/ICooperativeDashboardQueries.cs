using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.CooperativeCoordination.DTOs;

namespace HQSCare.Application.Features.Dashboards.CooperativeCoordination;

public interface ICooperativeDashboardQueries
{
    Task<CooperativeCoordinationDashboardDto> GetDashboardAsync(
        DateOnly asOfDate,
        int boundedLimit,
        CancellationToken ct = default);

    Task<PaginatedList<CooperativeIndicatorItemDto>> GetIndicatorItemsAsync(
        string indicator,
        DateOnly asOfDate,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
