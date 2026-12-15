using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Services;

internal sealed class SeasonProductionSummaryPublisher(
    ApplicationDbContext context,
    TimeProvider timeProvider)
    : ISeasonProductionSummaryPublisher
{
    public async Task<Result<SeasonProductionSummaryResponse>> PublishAsync(
        Guid cropSeasonId,
        Guid publisherUserId,
        CancellationToken ct = default)
    {
        // 1. Ownership verification
        var season = await context.CropSeasons
            .Include(cs => cs.Zone!)
                .ThenInclude(z => z.MemberOrchard)
            .FirstOrDefaultAsync(cs => cs.Id == cropSeasonId, ct);

        if (season?.Zone?.MemberOrchard?.OwnerId != publisherUserId)
        {
            return Result.Failure<SeasonProductionSummaryResponse>(CropSeasonErrors.NotFound(cropSeasonId));
        }

        // 2. Verify not already published (fast path before checking harvest records)
        var isAlreadyPublished = await context.SeasonProductionSummaries
            .AnyAsync(s => s.CropSeasonId == cropSeasonId, ct);

        if (isAlreadyPublished)
        {
            return Result.Failure<SeasonProductionSummaryResponse>(SeasonProductionSummaryErrors.AlreadyPublished);
        }

        // 3. Verify harvest records exist
        var harvestRecords = await context.HarvestRecords
            .Where(hr => hr.CropSeasonId == cropSeasonId)
            .ToListAsync(ct);

        var totalYield = harvestRecords.Sum(hr => hr.TotalHarvestedQuantity);
        if (harvestRecords.Count == 0 || totalYield <= 0m)
        {
            return Result.Failure<SeasonProductionSummaryResponse>(SeasonProductionSummaryErrors.NoHarvestRecords);
        }

        // 4. Aggregate grade quantities
        var gradeQuantities = await context.HarvestGradeQuantities
            .Include(g => g.HarvestGrade)
            .Where(g => g.HarvestRecord!.CropSeasonId == cropSeasonId)
            .ToListAsync(ct);

        var gradeList = gradeQuantities
            .GroupBy(g => new { g.HarvestGradeId, GradeName = g.HarvestGrade != null ? g.HarvestGrade.GradeName : "Standard" })
            .Select(grp => (grp.Key.HarvestGradeId, grp.Key.GradeName, Quantity: grp.Sum(g => g.Quantity)))
            .ToList();

        var publicationDate = timeProvider.GetVietnamToday();
        var publishedAt = timeProvider.GetUtcNow();

        var summaryResult = SeasonProductionSummary.Create(
            cropSeasonId,
            totalYield,
            publicationDate,
            publishedAt,
            publisherUserId,
            gradeList,
            hasHarvestRecords: true);

        if (summaryResult.IsFailure)
        {
            return Result.Failure<SeasonProductionSummaryResponse>(summaryResult.Error);
        }

        var summary = summaryResult.Value;
        await context.SeasonProductionSummaries.AddAsync(summary, ct);

        // Note: Changes will be committed by UnitOfWorkBehaviour in the MediatR pipeline within the publication transaction scope.

        var gradesDto = summary.SummaryGrades.Select(g => new SeasonProductionSummaryGradeItemResponse(
            g.Id,
            g.HarvestGradeId,
            g.GradeName,
            g.Quantity,
            totalYield > 0m ? Math.Round((g.Quantity / totalYield) * 100m, 2) : 0m))
            .ToList();

        var resultDto = new SeasonProductionSummaryResponse(
            summary.Id,
            season.Id,
            season.SeasonName,
            season.ZoneId,
            season.Zone?.ZoneName ?? string.Empty,
            season.Zone?.MemberOrchardId ?? Guid.Empty,
            season.Zone?.MemberOrchard?.OrchardName ?? string.Empty,
            summary.TotalYield,
            summary.PublicationDate,
            summary.PublishedAt,
            summary.PublishedByUserId,
            summary.IsPublished,
            gradesDto);

        return Result.Success(resultDto);
    }
}
