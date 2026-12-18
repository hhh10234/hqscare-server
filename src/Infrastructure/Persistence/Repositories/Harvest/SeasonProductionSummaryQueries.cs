using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class SeasonProductionSummaryQueries(ApplicationDbContext context) : ISeasonProductionSummaryQueries
{
    public async Task<Guid?> GetOrchardOwnerIdByCropSeasonAsync(Guid cropSeasonId, CancellationToken ct = default)
    {
        return await context.CropSeasons.AsNoTracking()
            .Where(cs => cs.Id == cropSeasonId)
            .Select(cs => (Guid?)cs.Zone!.MemberOrchard!.OwnerId)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<bool> IsPublishedAsync(Guid cropSeasonId, CancellationToken ct = default)
    {
        return await context.SeasonProductionSummaries.AsNoTracking()
            .AnyAsync(s => s.CropSeasonId == cropSeasonId && s.IsPublished, ct);
    }

    public async Task<SeasonProductionSummaryPreviewResponse?> GetPreviewAsync(Guid cropSeasonId, CancellationToken ct = default)
    {
        var season = await context.CropSeasons.AsNoTracking()
            .Include(cs => cs.Zone!)
                .ThenInclude(z => z.MemberOrchard)
            .FirstOrDefaultAsync(cs => cs.Id == cropSeasonId, ct);

        if (season is null)
        {
            return null;
        }

        var harvestRecords = await context.HarvestRecords.AsNoTracking()
            .Where(hr => hr.CropSeasonId == cropSeasonId)
            .ToListAsync(ct);

        var totalYield = harvestRecords.Sum(hr => hr.TotalHarvestedQuantity);

        var gradeQuantities = await context.HarvestGradeQuantities.AsNoTracking()
            .Include(g => g.HarvestGrade)
            .Where(g => g.HarvestRecord!.CropSeasonId == cropSeasonId)
            .ToListAsync(ct);

        var summaryGrades = gradeQuantities
            .GroupBy(g => new { g.HarvestGradeId, GradeName = g.HarvestGrade != null ? g.HarvestGrade.GradeName : "Standard" })
            .Select(grp =>
            {
                var qty = grp.Sum(g => g.Quantity);
                var pct = totalYield > 0m ? Math.Round((qty / totalYield) * 100m, 2) : 0m;
                return new SeasonProductionSummaryPreviewGradeResponse(grp.Key.HarvestGradeId, grp.Key.GradeName, qty, pct);
            })
            .ToList();

        return new SeasonProductionSummaryPreviewResponse(
            season.Id,
            season.SeasonName,
            season.ZoneId,
            season.Zone?.ZoneName ?? string.Empty,
            season.Zone?.MemberOrchardId ?? Guid.Empty,
            season.Zone?.MemberOrchard?.OrchardName ?? string.Empty,
            totalYield,
            harvestRecords.Count,
            summaryGrades);
    }

    public async Task<SeasonProductionSummaryResponse?> GetPublishedSummaryAsync(Guid cropSeasonId, CancellationToken ct = default)
    {
        var summary = await context.SeasonProductionSummaries.AsNoTracking()
            .Include(s => s.CropSeason!)
                .ThenInclude(cs => cs.Zone!)
                    .ThenInclude(z => z.MemberOrchard)
            .Include(s => s.SummaryGrades)
                .ThenInclude(sg => sg.HarvestGrade)
            .FirstOrDefaultAsync(s => s.CropSeasonId == cropSeasonId && s.IsPublished, ct);

        if (summary is null)
        {
            return null;
        }

        var totalYield = summary.TotalYield;
        var grades = summary.SummaryGrades.Select(g => new SeasonProductionSummaryGradeItemResponse(
            g.Id,
            g.HarvestGradeId,
            g.GradeName,
            g.Quantity,
            totalYield > 0m ? Math.Round((g.Quantity / totalYield) * 100m, 2) : 0m))
            .ToList();

        return new SeasonProductionSummaryResponse(
            summary.Id,
            summary.CropSeasonId,
            summary.CropSeason?.SeasonName ?? string.Empty,
            summary.CropSeason?.ZoneId ?? Guid.Empty,
            summary.CropSeason?.Zone?.ZoneName ?? string.Empty,
            summary.CropSeason?.Zone?.MemberOrchardId ?? Guid.Empty,
            summary.CropSeason?.Zone?.MemberOrchard?.OrchardName ?? string.Empty,
            summary.TotalYield,
            summary.PublicationDate,
            summary.PublishedAt,
            summary.PublishedByUserId,
            summary.IsPublished,
            grades);
    }
}
