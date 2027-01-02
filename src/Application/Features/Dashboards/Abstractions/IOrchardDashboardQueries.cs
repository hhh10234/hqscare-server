using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.Contracts;

namespace HQSCare.Application.Features.Dashboards;

public interface IOrchardDashboardQueries
{
    Task<IReadOnlyList<Guid>> GetOwnedOrchardIdsAsync(
        Guid ownerId, Guid? orchardId, CancellationToken ct = default);

    Task<OrchardOperationalDashboardResponse?> GetDashboardAsync(
        Guid orchardId,
        DateOnly asOfDate,
        int boundedLimit,
        CancellationToken ct = default);

    Task<PaginatedList<OrchardIndicatorItemResponse>> GetIndicatorItemsAsync(
        Guid orchardId,
        string indicator,
        DateOnly asOfDate,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
