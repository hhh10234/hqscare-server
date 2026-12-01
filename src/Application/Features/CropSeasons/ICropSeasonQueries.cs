using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;

namespace HQSCare.Application.Features.CropSeasons;

public interface ICropSeasonQueries
{
    Task<CropSeasonDetailDto?> GetByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default);
    Task<PaginatedList<CropSeasonSummaryDto>> GetPagedAsync(GetCropSeasonsPagedQuery query, Guid ownerId, CancellationToken ct = default);
    Task<bool> HasActivePlantsInZoneAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default);
    Task<bool> HasUnfinishedTasksForStageAsync(Guid cropSeasonStageId, CancellationToken ct = default) => Task.FromResult(false);
}
