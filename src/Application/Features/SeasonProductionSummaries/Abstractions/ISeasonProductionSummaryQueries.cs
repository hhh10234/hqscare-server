using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;

namespace HQSCare.Application.Features.SeasonProductionSummaries;

public interface ISeasonProductionSummaryQueries
{
    Task<Guid?> GetOrchardOwnerIdByCropSeasonAsync(Guid cropSeasonId, CancellationToken ct = default);

    Task<bool> IsPublishedAsync(Guid cropSeasonId, CancellationToken ct = default);

    Task<SeasonProductionSummaryPreviewResponse?> GetPreviewAsync(Guid cropSeasonId, CancellationToken ct = default);

    Task<SeasonProductionSummaryResponse?> GetPublishedSummaryAsync(Guid cropSeasonId, CancellationToken ct = default);
}
