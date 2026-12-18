using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.Contracts;

namespace HQSCare.Application.Features.Dashboards;

public interface ICooperativeDashboardQueries
{
    Task<CooperativeCoordinationDashboardResponse> GetDashboardAsync(
        DateOnly asOfDate,
        int boundedLimit,
        CancellationToken ct = default);

    Task<PaginatedList<CooperativeIndicatorItemResponse>> GetIndicatorItemsAsync(
        string indicator,
        DateOnly asOfDate,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
