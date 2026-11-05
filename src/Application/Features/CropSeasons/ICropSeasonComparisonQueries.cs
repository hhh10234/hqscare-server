using HQSCare.Application.Features.CropSeasons.DTOs;

namespace HQSCare.Application.Features.CropSeasons;

public interface ICropSeasonComparisonQueries
{
    Task<Guid?> GetOrchardOwnerIdByZoneAsync(Guid zoneId, CancellationToken ct = default);

    Task<IReadOnlyList<Guid>> GetSeasonIdsBelongingToZoneAsync(
        Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default);

    Task<CropSeasonComparisonDto?> CompareSeasonsAsync(
        Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default);
}
