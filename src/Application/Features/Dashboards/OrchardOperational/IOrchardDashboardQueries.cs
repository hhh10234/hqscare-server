using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.OrchardOperational.DTOs;

namespace HQSCare.Application.Features.Dashboards.OrchardOperational;

public interface IOrchardDashboardQueries
{
    Task<Guid?> GetOrchardIdByOwnerAsync(Guid ownerId, CancellationToken ct = default);

    Task<OrchardOperationalDashboardDto?> GetDashboardAsync(
        Guid orchardId,
        DateOnly asOfDate,
        int boundedLimit,
        CancellationToken ct = default);

    Task<PaginatedList<OrchardIndicatorItemDto>> GetIndicatorItemsAsync(
        Guid orchardId,
        string indicator,
        DateOnly asOfDate,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
