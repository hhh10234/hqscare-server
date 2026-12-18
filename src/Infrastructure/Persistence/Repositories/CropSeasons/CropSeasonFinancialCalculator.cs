using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

// Figures are raw (unrounded) so every caller keeps its own presentation rules (UC-085 returns them as is).
internal sealed record CropSeasonFinancialFigures(
    decimal RecordedRevenue,
    int RevenueTransactionCount,
    decimal VerifiedConsumableCost,
    bool HasUnknownConsumableCost,
    decimal RecordedLaborCost,
    int UnrecordedLaborTaskCount,
    decimal DirectExpenses,
    bool HasInconsistentAttribution)
{
    public bool HasUnrecordedLaborCost => UnrecordedLaborTaskCount > 0;

    public decimal? EstimatedOperationalCost => HasUnknownConsumableCost || HasInconsistentAttribution
        ? null
        : VerifiedConsumableCost + RecordedLaborCost + DirectExpenses;

    public decimal? EstimatedMargin => EstimatedOperationalCost is { } cost ? RecordedRevenue - cost : null;
}

// Single source of the season operational-cost estimate (UC-085, UC-082, later UC-081) so the screens never disagree.
internal sealed class CropSeasonFinancialCalculator(ApplicationDbContext context)
{
    public async Task<IReadOnlyDictionary<Guid, CropSeasonFinancialFigures>> CalculateAsync(
        Guid memberOrchardId,
        IReadOnlyCollection<Guid> cropSeasonIds,
        CancellationToken ct = default)
    {
        if (cropSeasonIds.Count == 0)
        {
            return new Dictionary<Guid, CropSeasonFinancialFigures>();
        }

        var seasonIds = cropSeasonIds.Distinct().ToList();

        var revenue = await context.RevenueTransactions.AsNoTracking()
            .Where(rt => seasonIds.Contains(rt.CropSeasonId))
            .GroupBy(rt => rt.CropSeasonId)
            .Select(g => new
            {
                CropSeasonId = g.Key,
                Amount = g.Sum(rt => rt.Amount),
                Count = g.Count()
            })
            .ToDictionaryAsync(x => x.CropSeasonId, ct);

        var resources = await context.TaskResources.AsNoTracking()
            .Where(tr => tr.CareTask!.CropSeasonId != null
                         && seasonIds.Contains(tr.CareTask.CropSeasonId.Value)
                         && tr.CareTask.Status == CareTaskStatus.Verified
                         && tr.ActualQuantityUsed > 0)
            .Select(tr => new
            {
                CropSeasonId = tr.CareTask!.CropSeasonId!.Value,
                tr.ActualQuantityUsed,
                tr.CostBasisAtPosting
            })
            .ToListAsync(ct);

        var labor = await context.CareTasks.AsNoTracking()
            .Where(t => t.CropSeasonId != null
                        && seasonIds.Contains(t.CropSeasonId.Value)
                        && (t.Status == CareTaskStatus.Completed || t.Status == CareTaskStatus.Verified))
            .Select(t => new
            {
                CropSeasonId = t.CropSeasonId!.Value,
                t.TotalLaborCost
            })
            .ToListAsync(ct);

        var orchardExpenses = await context.OperationalExpenses.AsNoTracking()
            .Include(oe => oe.RelatedCareTask)
            .Where(oe => oe.MemberOrchardId == memberOrchardId)
            .ToListAsync(ct);

        var result = new Dictionary<Guid, CropSeasonFinancialFigures>(seasonIds.Count);

        foreach (var seasonId in seasonIds)
        {
            revenue.TryGetValue(seasonId, out var rev);
            var recordedRevenue = rev?.Amount ?? 0m;
            var revenueTransactionCount = rev?.Count ?? 0;

            var seasonResources = resources.Where(r => r.CropSeasonId == seasonId).ToList();
            bool hasUnknownCost = seasonResources.Any(r => r.CostBasisAtPosting == null);
            decimal verifiedConsumableCost = seasonResources
                .Where(r => r.CostBasisAtPosting != null)
                .Sum(r => (r.ActualQuantityUsed ?? 0m) * r.CostBasisAtPosting!.Value);

            var seasonLabor = labor.Where(t => t.CropSeasonId == seasonId).ToList();
            int unrecordedLaborCount = seasonLabor.Count(t => t.TotalLaborCost == null);
            decimal recordedLaborCost = seasonLabor.Where(t => t.TotalLaborCost != null).Sum(t => t.TotalLaborCost!.Value);

            bool hasInconsistentAttribution = false;
            decimal directExpenses = 0m;

            foreach (var oe in orchardExpenses)
            {
                var explicitSeasonId = oe.RelatedCropSeasonId;
                var taskSeasonId = oe.RelatedCareTask?.CropSeasonId;

                if (explicitSeasonId != null && taskSeasonId != null && explicitSeasonId != taskSeasonId)
                {
                    if (explicitSeasonId == seasonId || taskSeasonId == seasonId)
                    {
                        hasInconsistentAttribution = true;
                    }
                    continue;
                }

                var resolvedSeasonId = explicitSeasonId ?? taskSeasonId;
                if (resolvedSeasonId == seasonId)
                {
                    directExpenses += oe.Amount;
                }
            }

            result[seasonId] = new CropSeasonFinancialFigures(
                recordedRevenue,
                revenueTransactionCount,
                verifiedConsumableCost,
                hasUnknownCost,
                recordedLaborCost,
                unrecordedLaborCount,
                directExpenses,
                hasInconsistentAttribution);
        }

        return result;
    }
}
