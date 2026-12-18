using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards;

public interface IPlantPositionQueries
{
    Task<Result<RowPreviewSnapshot>> GetRowPreviewSnapshotAsync(
        Guid orchardId,
        Guid zoneId,
        Guid rowId,
        Guid ownerId,
        CancellationToken ct = default);

    Task<Result<PlantPositionListResponse>> GetPositionsListAsync(
        Guid orchardId,
        Guid zoneId,
        Guid rowId,
        Guid ownerId,
        CancellationToken ct = default);
}
