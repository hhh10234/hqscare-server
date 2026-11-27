using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CropSeasonResultQueries(ApplicationDbContext context, CropSeasonFinancialCalculator financialCalculator)
    : ICropSeasonResultQueries
{
    public async Task<CropSeasonProductionResultsDto?> GetResultsAsync(Guid cropSeasonId, DateOnly asOfDate, CancellationToken ct = default)
    {
        var season = await context.CropSeasons.AsNoTracking()
            .Where(cs => cs.Id == cropSeasonId)
            .Select(cs => new
            {
                cs.Id,
                cs.SeasonName,
                cs.ZoneId,
                ZoneName = cs.Zone!.ZoneName,
                MemberOrchardId = cs.Zone.MemberOrchardId,
                cs.VarietyId,
                VarietyName = cs.Variety!.Name,
                cs.Status,
                cs.StartDate,
                cs.EndDate
            })
            .FirstOrDefaultAsync(ct);

        if (season is null)
        {
            return null;
        }

        var yieldTotals = await context.HarvestRecords.AsNoTracking()
            .Where(hr => hr.CropSeasonId == cropSeasonId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Count = g.Count(),
                TotalKg = g.Sum(hr => hr.TotalHarvestedQuantity),
                DiscardedKg = g.Sum(hr => hr.EstimatedDiscardedQuantity ?? 0m)
            })
            .FirstOrDefaultAsync(ct);

        var harvestRecordCount = yieldTotals?.Count ?? 0;
        var totalYieldKg = yieldTotals?.TotalKg ?? 0m;
        var discardedKg = yieldTotals?.DiscardedKg ?? 0m;

        var gradeRows = await context.HarvestGradeQuantities.AsNoTracking()
            .Where(q => q.HarvestRecord!.CropSeasonId == cropSeasonId)
            .GroupBy(q => new
            {
                q.HarvestGradeId,
                q.HarvestGrade!.GradeName,
                q.HarvestGrade.GradeOrder,
                q.HarvestGrade.Status
            })
            .Select(g => new
            {
                g.Key.HarvestGradeId,
                g.Key.GradeName,
                g.Key.GradeOrder,
                g.Key.Status,
                QuantityKg = g.Sum(q => q.Quantity)
            })
            .OrderBy(x => x.GradeOrder)
            .ThenBy(x => x.GradeName)
            .ThenBy(x => x.HarvestGradeId)
            .ToListAsync(ct);

        var gradedKg = gradeRows.Sum(x => x.QuantityKg);
        var grades = gradeRows.Select(x => new CropSeasonGradeYieldDto(
            x.HarvestGradeId,
            x.GradeName,
            x.GradeOrder,
            x.Status,
            x.QuantityKg,
            totalYieldKg > 0m ? Math.Round((x.QuantityKg / totalYieldKg) * 100m, 2) : 0m))
            .ToList();
        var ungradedKg = totalYieldKg - gradedKg - discardedKg;

        var figures = (await financialCalculator.CalculateAsync(season.MemberOrchardId, [season.Id], ct))[season.Id];

        // only material cost can carry more than two decimals; the displayed figures must add up (ADR-019).
        var consumableCost = Math.Round(figures.VerifiedConsumableCost, 2, MidpointRounding.ToEven);
        decimal? estimatedOperationalCost = figures.EstimatedOperationalCost is null
            ? null
            : consumableCost + figures.RecordedLaborCost + figures.DirectExpenses;
        decimal? estimatedMargin = estimatedOperationalCost is { } cost ? figures.RecordedRevenue - cost : null;

        var financials = new CropSeasonFinancialResultsDto(
            figures.RecordedRevenue,
            figures.RevenueTransactionCount,
            consumableCost,
            figures.HasUnknownConsumableCost,
            figures.RecordedLaborCost,
            figures.UnrecordedLaborTaskCount,
            figures.HasUnrecordedLaborCost,
            figures.DirectExpenses,
            figures.HasInconsistentAttribution,
            estimatedOperationalCost,
            estimatedMargin);

        var isClosed = season.Status == CropSeasonStatus.Closed;
        var periodFrom = season.StartDate;
        var periodTo = isClosed && season.EndDate is { } endDate ? endDate : asOfDate;

        ToolPurchaseSpendingDto toolSpending;
        if (periodTo < periodFrom)
        {
            toolSpending = new ToolPurchaseSpendingDto(periodFrom, periodTo, 0, 0m, false);
        }
        else
        {
            var fromUtc = VietnamTime.GetStartOfVietnamDay(periodFrom);
            var toUtcExclusive = VietnamTime.GetStartOfVietnamDay(periodTo.AddDays(1));

            var toolPurchaseResult = await context.InventoryMovements.AsNoTracking()
                .Where(m => m.InventoryItem!.MemberOrchardId == season.MemberOrchardId
                            && m.MovementType == MovementType.ToolPurchase
                            && m.MovementDate >= fromUtc && m.MovementDate < toUtcExclusive)
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Count = g.Count(),
                    Known = g.Sum(m => m.Amount ?? 0m),
                    Unknown = g.Count(m => m.Amount == null)
                })
                .FirstOrDefaultAsync(ct);

            int count = toolPurchaseResult?.Count ?? 0;
            bool hasUnknown = (toolPurchaseResult?.Unknown ?? 0) > 0;
            decimal? amount = hasUnknown ? null : (toolPurchaseResult?.Known ?? 0m);

            // tools serve the whole orchard across seasons, so spending is the orchard's purchases in the season period, shown separately.
            toolSpending = new ToolPurchaseSpendingDto(periodFrom, periodTo, count, amount, hasUnknown);
        }

        return new CropSeasonProductionResultsDto(
            season.Id,
            season.SeasonName,
            season.ZoneId,
            season.ZoneName,
            season.VarietyId,
            season.VarietyName,
            season.Status,
            season.StartDate,
            season.EndDate,
            asOfDate,
            IsProvisional: !isClosed,
            HasHarvest: harvestRecordCount > 0,
            new CropSeasonYieldResultsDto(
                harvestRecordCount,
                totalYieldKg,
                gradedKg,
                discardedKg,
                ungradedKg,
                grades),
            financials,
            toolSpending);
    }
}
