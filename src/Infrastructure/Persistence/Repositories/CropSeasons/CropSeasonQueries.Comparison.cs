using HQSCare.Application.Features.CropSeasons.Contracts;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class CropSeasonQueries
{
    public async Task<Guid?> GetOrchardOwnerIdByZoneAsync(Guid zoneId, CancellationToken ct = default)
    {
        return await context.Zones.AsNoTracking()
            .Where(z => z.Id == zoneId)
            .Select(z => (Guid?)z.MemberOrchard!.OwnerId)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> GetSeasonIdsBelongingToZoneAsync(
        Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default)
    {
        return await context.CropSeasons.AsNoTracking()
            .Where(cs => cs.ZoneId == zoneId && seasonIds.Contains(cs.Id))
            .Select(cs => cs.Id)
            .ToListAsync(ct);
    }

    public async Task<CropSeasonComparisonResponse?> CompareSeasonsAsync(
        Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default)
    {
        var zone = await context.Zones.AsNoTracking()
            .Include(z => z.MemberOrchard)
            .FirstOrDefaultAsync(z => z.Id == zoneId, ct);

        if (zone is null)
        {
            return null;
        }

        var seasons = await context.CropSeasons.AsNoTracking()
            .Include(cs => cs.Variety)
            .Where(cs => cs.ZoneId == zoneId && seasonIds.Contains(cs.Id))
            .ToListAsync(ct);

        var financials = await financialCalculator.CalculateAsync(zone.MemberOrchardId, seasonIds, ct);

        var seasonComparisonItems = new List<CropSeasonComparisonItemResponse>();

        foreach (var seasonId in seasonIds)
        {
            var season = seasons.FirstOrDefault(s => s.Id == seasonId);
            if (season is null)
            {
                return null;
            }

            // 1. Yield & Grade distribution
            var harvestRecords = await context.HarvestRecords.AsNoTracking()
                .Where(hr => hr.CropSeasonId == season.Id)
                .ToListAsync(ct);

            var totalActualYield = harvestRecords.Sum(hr => hr.TotalHarvestedQuantity);

            var gradeQuantities = await context.HarvestGradeQuantities.AsNoTracking()
                .Include(hgq => hgq.HarvestGrade)
                .Where(hgq => hgq.HarvestRecord!.CropSeasonId == season.Id)
                .ToListAsync(ct);

            var gradeGroups = gradeQuantities
                .GroupBy(g => new { g.HarvestGradeId, GradeName = g.HarvestGrade != null ? g.HarvestGrade.GradeName : "Unknown" })
                .Select(grp => new
                {
                    grp.Key.HarvestGradeId,
                    grp.Key.GradeName,
                    TotalKg = grp.Sum(g => g.Quantity)
                })
                .ToList();

            var gradeDistributions = gradeGroups.OrderBy(g => g.HarvestGradeId).Select(g => new CropSeasonGradeDistributionResponse(
                g.HarvestGradeId,
                g.GradeName,
                g.TotalKg,
                totalActualYield > 0 ? Math.Round((g.TotalKg / totalActualYield) * 100m, 2) : 0m))
                .ToList();

            var yieldMetrics = new CropSeasonYieldComparisonResponse(
                totalActualYield,
                gradeDistributions);

            var figures = financials[season.Id];

            var financialMetrics = new CropSeasonFinancialComparisonResponse(
                figures.RecordedRevenue,
                figures.VerifiedConsumableCost,
                figures.HasUnknownConsumableCost,
                figures.RecordedLaborCost,
                figures.UnrecordedLaborTaskCount,
                figures.HasUnrecordedLaborCost,
                figures.DirectExpenses,
                figures.EstimatedOperationalCost,
                figures.EstimatedMargin,
                "NotAttributed",
                null,
                figures.HasInconsistentAttribution ? "InconsistentAttribution" : "Attributed",
                figures.HasInconsistentAttribution);

            seasonComparisonItems.Add(new CropSeasonComparisonItemResponse(
                season.Id,
                season.SeasonName,
                season.StartDate,
                season.EndDate,
                season.Status.ToString(),
                season.Variety?.Name ?? "Standard",
                yieldMetrics,
                financialMetrics));
        }

        return new CropSeasonComparisonResponse(
            zone.Id,
            zone.ZoneName,
            zone.MemberOrchardId,
            zone.MemberOrchard?.OrchardName ?? string.Empty,
            seasonComparisonItems);
    }
}
