using HQSCare.Application.Features.CropSeasons.Contracts;

namespace HQSCare.Application.Features.CropSeasons;

// FE-02 (GBR-153): what earlier seasons of the same zone and variety gave. Only the owner of the season may see it (GBR-116).
public interface IYieldHistoryQueries
{
    // Null when the season does not exist or belongs to another owner.
    Task<YieldHistoryResponse?> GetAsync(Guid cropSeasonId, Guid ownerId, CancellationToken ct);
}
