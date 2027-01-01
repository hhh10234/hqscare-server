using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Common;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class YieldHistoryQueries(ApplicationDbContext db) : IYieldHistoryQueries
{
    public async Task<YieldHistoryResponse?> GetAsync(Guid cropSeasonId, Guid ownerId, CancellationToken ct)
    {
        var season = await db.CropSeasons.AsNoTracking().Where(s => s.Id == cropSeasonId && s.Zone!.MemberOrchard!.OwnerId == ownerId)
            .Select(s => new { s.ZoneId, s.VarietyId, s.StartDate }).SingleOrDefaultAsync(ct);
        if (season is null)
        {
            return null;
        }
        var previous = await db.HarvestRecords.AsNoTracking()
            .Where(h => h.CropSeasonId != cropSeasonId && h.CropSeason!.ZoneId == season.ZoneId && h.CropSeason.VarietyId == season.VarietyId &&
                h.CropSeason.Status == CropSeasonStatus.Closed)
            .GroupBy(h => new { h.CropSeasonId, h.CropSeason!.SeasonName })
            .Select(g => new
            {
                g.Key.CropSeasonId, g.Key.SeasonName, Kg = g.Sum(h => h.TotalHarvestedQuantity - (h.EstimatedDiscardedQuantity ?? 0m)),
                From = g.Min(h => h.HarvestDate), To = g.Max(h => h.HarvestDate)
            })
            .Where(s => s.Kg > 0m).OrderByDescending(s => s.To).ThenByDescending(s => s.CropSeasonId).Take(YieldHistory.MaxSeasons).ToListAsync(ct);
        return YieldHistory.Build(season.StartDate,
            previous.Select(s => new PreviousSeasonYieldResponse(s.CropSeasonId, s.SeasonName, s.Kg, s.From, s.To)).ToArray());
    }
}
