using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants;

public interface IPlantQueries
{
    Task<PlantOpenTasksSnapshotDto> GetOpenTasksSnapshotAsync(Guid plantId, CancellationToken ct = default);
    Task<MasterDataStatus?> GetVarietyStatusAsync(Guid varietyId, CancellationToken ct = default);

    // Null when the plant does not exist or is not in an orchard owned by ownerId, so callers cannot tell the two apart.
    Task<PlantDetailDto?> GetDetailAsync(Guid ownerId, Guid plantId, CancellationToken ct = default);

    Task<PlantPositionHistoryDto?> GetPositionHistoryAsync(Guid ownerId, Guid positionId, CancellationToken ct = default);

    Task<long> GetCandidatePositionCountByRowIdAsync(Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default);
    Task<long> GetTotalPositionCountByRowIdAsync(Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default);
    Task<IReadOnlyList<RowCandidatePositionsProjectionDto>> GetRowCandidatePositionsProjectionAsync(
        Guid orchardId, Guid zoneId, Guid rowId, int limit = 501, CancellationToken ct = default);
    Task<IReadOnlyList<PlantPositionSummaryDto>> GetPositionsInOrchardAsync(
        Guid orchardId, IReadOnlyList<Guid> positionIds, CancellationToken ct = default);
    Task<IReadOnlyList<PositionPlantClassificationDto>> GetPositionClassificationAsync(
        Guid orchardId, IReadOnlyList<Guid> positionIds, CancellationToken ct = default);
}
