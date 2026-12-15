using HQSCare.Application.Features.OperationalCostSummaries.Contracts;
using HQSCare.Application.Features.OperationalCostSummaries.Common;

namespace HQSCare.Application.Features.OperationalCostSummaries;

public interface IOperationalCostSummaryQueries
{
    /// <summary>True when the care task exists and belongs to the orchard.</summary>
    Task<bool> CareTaskBelongsToOrchardAsync(Guid orchardId, Guid careTaskId, CancellationToken ct = default);

    /// <summary>True when the crop season exists and its zone belongs to the orchard.</summary>
    Task<bool> CropSeasonBelongsToOrchardAsync(Guid orchardId, Guid cropSeasonId, CancellationToken ct = default);

    Task<OperationalCostSummaryResponse> GetAsync(
        Guid orchardId,
        CostSummaryScope scope,
        DateOnly fromDate,
        DateOnly toDate,
        Guid? targetId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
