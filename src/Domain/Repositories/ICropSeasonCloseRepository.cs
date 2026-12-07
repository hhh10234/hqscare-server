using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface ICropSeasonCloseRepository
{
    Task<(byte[] RowVersion, Guid? ActiveStageId)?> GetClosePrecheckAsync(
        Guid id, Guid ownerId, CancellationToken ct = default);

    Task<(CropSeason? Season, Guid OrchardId, bool HasUnfinishedTasks)> GetForCloseAsync(
        Guid id, Guid ownerId, DateOnly endDate, byte[] originalRowVersion, CancellationToken ct = default);
}
