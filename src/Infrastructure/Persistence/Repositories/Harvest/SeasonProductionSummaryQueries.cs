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

        return new SeasonProductionSummaryPreviewResponse(
            season.Id,
            season.SeasonName,
            season.ZoneId,
            season.Zone?.ZoneName ?? string.Empty,
            season.Zone?.MemberOrchardId ?? Guid.Empty,
            season.Zone?.MemberOrchard?.OrchardName ?? string.Empty,
            totalYield,
            harvestRecords.Count);
    }

    public async Task<SeasonProductionSummaryResponse?> GetPublishedSummaryAsync(Guid cropSeasonId, CancellationToken ct = default)
    {
        var summary = await context.SeasonProductionSummaries.AsNoTracking()
            .Include(s => s.CropSeason!)
                .ThenInclude(cs => cs.Zone!)
                    .ThenInclude(z => z.MemberOrchard)
            .FirstOrDefaultAsync(s => s.CropSeasonId == cropSeasonId && s.IsPublished, ct);

        if (summary is null)
        {
            return null;
        }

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
            summary.IsPublished);
    }
}
