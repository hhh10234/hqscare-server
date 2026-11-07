using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;

namespace HQSCare.Application.Features.VarietyLifecycles;

public interface IVarietyLifecycleQueries
{
    Task<VarietyLifecycleDetailDto?> GetDetailByIdAsync(Guid ownerId, Guid id, CancellationToken ct = default);

    Task<VarietyLifecycleDetailDto?> GetCurrentByVarietyAsync(Guid ownerId, Guid varietyId, CancellationToken ct = default);

    Task<PaginatedList<VarietyLifecycleSummaryDto>> GetPagedSummaryAsync(
        Guid ownerId,
        Guid? varietyId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);

    Task<IReadOnlyList<VarietyLifecycleVersionDto>?> GetVersionsByLifecycleIdAsync(
        Guid ownerId,
        Guid id,
        CancellationToken ct = default);
}
