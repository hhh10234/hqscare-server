using HQSCare.Application.Features.SeasonProductionSummaries.DTOs;

namespace HQSCare.Application.Features.SeasonProductionSummaries;

public interface ISeasonProductionSummaryQueries
{
    Task<Guid?> GetOrchardOwnerIdByCropSeasonAsync(Guid cropSeasonId, CancellationToken ct = default);

    Task<bool> IsPublishedAsync(Guid cropSeasonId, CancellationToken ct = default);

    Task<SeasonProductionSummaryPreviewDto?> GetPreviewAsync(Guid cropSeasonId, CancellationToken ct = default);

    Task<SeasonProductionSummaryDto?> GetPublishedSummaryAsync(Guid cropSeasonId, CancellationToken ct = default);
}
