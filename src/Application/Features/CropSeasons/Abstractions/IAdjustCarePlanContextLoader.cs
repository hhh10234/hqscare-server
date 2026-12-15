using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.CropSeasons.Common;

namespace HQSCare.Application.Features.CropSeasons;

/// <summary>
/// Write-context port for UC-049 care plan adjustment.
/// Infrastructure adapters implementing this port must guarantee:
/// 1. Ownership isolation in SQL (<c>season.Zone.MemberOrchard.OwnerId == ownerId</c>) before loading private anchors or history.
/// 2. Server-side ordering for <c>LatestVerifiedAtUtc</c> scoped strictly to the active stage, expected care, care action, and <c>Verified</c> status.
/// 3. Bounded pending load (<c>Take(maxPendingToLoad)</c>, default 51) ordered by <c>(EffectiveDate ASC, Id ASC)</c> plus server-side summary checks for duplicate, applied, and failed predecessors.
/// 4. Tracking the parent <see cref="CropSeason"/> with <c>originalRowVersion</c> and marking it modified on commit so SQL concurrency tokens detect concurrent writes.
/// </summary>
public interface IAdjustCarePlanContextLoader
{
    public const int BoundedPendingTakeLimit = 51;

    Task<Result<AdjustCarePlanContext>> LoadForAdjustmentAsync(
        Guid cropSeasonId,
        Guid ownerId,
        Guid careActionId,
        DateOnly effectiveDate,
        byte[] originalRowVersion,
        int maxPendingToLoad = BoundedPendingTakeLimit,
        CancellationToken ct = default);

    void MarkParentModified(CropSeason season);
}
