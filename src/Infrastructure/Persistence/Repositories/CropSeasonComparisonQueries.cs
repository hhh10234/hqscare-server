using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CropSeasonComparisonQueries(ApplicationDbContext context) : ICropSeasonComparisonQueries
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

    public async Task<CropSeasonComparisonDto?> CompareSeasonsAsync(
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

        var seasonComparisonItems = new List<CropSeasonComparisonItemDto>();

        // Load all expenses for the member orchard to enforce same-orchard scoping (R4 / SPEC §9.1)
        var orchardExpenses = await context.OperationalExpenses.AsNoTracking()
            .Include(oe => oe.RelatedCareTask)
            .Where(oe => oe.MemberOrchardId == zone.MemberOrchardId)
            .ToListAsync(ct);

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

            var gradeDistributions = gradeGroups.Select(g => new CropSeasonGradeDistributionDto(
                g.HarvestGradeId,
                g.GradeName,
                g.TotalKg,
                totalActualYield > 0 ? Math.Round((g.TotalKg / totalActualYield) * 100m, 2) : 0m))
                .ToList();

            decimal gradeAKg = gradeGroups.Where(g => g.GradeName.Contains('A', StringComparison.OrdinalIgnoreCase)).Sum(g => g.TotalKg);
            decimal gradeBKg = gradeGroups.Where(g => g.GradeName.Contains('B', StringComparison.OrdinalIgnoreCase)).Sum(g => g.TotalKg);
            decimal gradeCKg = gradeGroups.Where(g => g.GradeName.Contains('C', StringComparison.OrdinalIgnoreCase)).Sum(g => g.TotalKg);
            decimal rejectedKg = gradeGroups.Where(g => g.GradeName.Contains("Reject", StringComparison.OrdinalIgnoreCase)).Sum(g => g.TotalKg);

            var yieldMetrics = new CropSeasonYieldComparisonDto(
                totalActualYield,
                gradeAKg,
                gradeBKg,
                gradeCKg,
                rejectedKg,
                gradeDistributions);

            // 2. Financial Metrics
            var revenue = await context.RevenueTransactions.AsNoTracking()
                .Where(rt => rt.CropSeasonId == season.Id)
                .SumAsync(rt => (decimal?)rt.Amount, ct) ?? 0m;

            var verifiedResources = await context.TaskResources.AsNoTracking()
                .Where(tr => tr.CareTask!.CropSeasonId == season.Id
                             && tr.CareTask.Status == CareTaskStatus.Verified
                             && tr.ActualQuantityUsed > 0)
                .Select(tr => new { tr.ActualQuantityUsed, tr.CostBasisAtPosting })
                .ToListAsync(ct);

            bool hasUnknownCost = verifiedResources.Any(r => r.CostBasisAtPosting == null);
            decimal verifiedConsumableCost = verifiedResources
                .Where(r => r.CostBasisAtPosting != null)
                .Sum(r => (r.ActualQuantityUsed ?? 0m) * r.CostBasisAtPosting!.Value);

            var laborTasks = await context.CareTasks.AsNoTracking()
                .Where(ct => ct.CropSeasonId == season.Id
                             && (ct.Status == CareTaskStatus.Completed || ct.Status == CareTaskStatus.Verified))
                .Select(ct => ct.TotalLaborCost)
                .ToListAsync(ct);

            int unrecordedLaborCount = laborTasks.Count(cost => cost == null);
            bool hasUnrecordedLabor = unrecordedLaborCount > 0;
            decimal recordedLaborCost = laborTasks.Where(cost => cost != null).Sum(cost => cost!.Value);

            // Contradictory expense attribution check (R4 / SPEC §9.1)
            bool hasInconsistentAttribution = false;
            decimal directExpenses = 0m;

            foreach (var oe in orchardExpenses)
            {
                var explicitSeasonId = oe.RelatedCropSeasonId;
                var taskSeasonId = oe.RelatedCareTask?.CropSeasonId;

                if (explicitSeasonId != null && taskSeasonId != null && explicitSeasonId != taskSeasonId)
                {
                    if (explicitSeasonId == season.Id || taskSeasonId == season.Id)
                    {
                        hasInconsistentAttribution = true;
                    }
                    continue;
                }

                var resolvedSeasonId = explicitSeasonId ?? taskSeasonId;
                if (resolvedSeasonId == season.Id)
                {
                    directExpenses += oe.Amount;
                }
            }

            var costAttributionStatus = hasInconsistentAttribution ? "InconsistentAttribution" : "Attributed";

            decimal? estimatedOpCost = (hasUnknownCost || hasInconsistentAttribution)
                ? null
                : (verifiedConsumableCost + recordedLaborCost + directExpenses);

            decimal? estimatedMargin = estimatedOpCost.HasValue
                ? (revenue - estimatedOpCost.Value)
                : null;

            var financialMetrics = new CropSeasonFinancialComparisonDto(
                revenue,
                verifiedConsumableCost,
                hasUnknownCost,
                recordedLaborCost,
                unrecordedLaborCount,
                hasUnrecordedLabor,
                directExpenses,
                estimatedOpCost,
                estimatedMargin,
                "NotAttributed",
                null,
                costAttributionStatus,
                hasInconsistentAttribution);

            seasonComparisonItems.Add(new CropSeasonComparisonItemDto(
                season.Id,
                season.SeasonName,
                season.StartDate,
                season.EndDate,
                season.Status.ToString(),
                season.Variety?.Name ?? "Standard",
                yieldMetrics,
                financialMetrics));
        }

        return new CropSeasonComparisonDto(
            zone.Id,
            zone.ZoneName,
            zone.MemberOrchardId,
            zone.MemberOrchard?.OrchardName ?? string.Empty,
            seasonComparisonItems);
    }
}
