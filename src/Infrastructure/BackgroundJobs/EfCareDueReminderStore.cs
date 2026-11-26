using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.BackgroundJobs;

internal sealed class EfCareDueReminderStore(
    ApplicationDbContext dbContext,
    TimeProvider timeProvider,
    IOptions<ReminderJobsOptions> options)
    : ICareDueReminderStore
{
    public async Task<IReadOnlyList<CareDueReminderCandidate>> GetCandidateBatchAsync(
        Guid lastProcessedId,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var effectiveRunDate = ReminderScheduleHelper.ResolveEffectiveRunDate(timeProvider.GetUtcNow());
        var (windowStart, windowEnd) = ReminderScheduleHelper.GetCareDueWindow(
            effectiveRunDate,
            options.Value.MaxCatchUpDays);

        var rows = await dbContext.ExpectedCares
            .AsNoTracking()
            .Where(e => e.Id.CompareTo(lastProcessedId) > 0
                     && e.ExpectedDate >= windowStart
                     && e.ExpectedDate <= windowEnd
                     && e.CareAction != null
                     && e.CropSeasonStage != null
                     && e.CropSeasonStage.Status == CropSeasonStageStatus.Active
                     && e.CropSeasonStage.CropSeason != null
                     && e.CropSeasonStage.CropSeason.Status == CropSeasonStatus.Active
                     && e.CropSeasonStage.CropSeason.Zone != null
                     && e.CropSeasonStage.CropSeason.Zone.MemberOrchard != null
                     && e.CropSeasonStage.CropSeason.Zone.MemberOrchard.Status == OrchardStatus.Active
                     && e.CropSeasonStage.CropSeason.Zone.MemberOrchard.OwnerId != null
                     && e.CropSeasonStage.CropSeason.Zone.MemberOrchard.Owner != null
                     && e.CropSeasonStage!.CropSeason!.Zone!.MemberOrchard!.Owner!.IsActive
                     && !e.CropSeasonStage!.CropSeason!.Zone!.MemberOrchard!.Owner!.IsDeleted)
            .OrderBy(e => e.Id)
            .Select(e => new
            {
                e.Id,
                e.ExpectedDate,
                CareType = e.CareAction!.CareType,
                Recurrence = e.CareAction.Recurrence,
                e.CropSeasonStageId,
                StageStatus = e.CropSeasonStage!.Status,
                CropSeasonId = e.CropSeasonStage.CropSeasonId,
                SeasonName = e.CropSeasonStage.CropSeason!.SeasonName,
                SeasonStatus = e.CropSeasonStage.CropSeason.Status,
                ZoneName = (string?)e.CropSeasonStage.CropSeason.Zone!.ZoneName,
                OrchardStatus = e.CropSeasonStage.CropSeason.Zone.MemberOrchard!.Status,
                OwnerId = e.CropSeasonStage.CropSeason.Zone.MemberOrchard.OwnerId,
                OwnerIsActive = e.CropSeasonStage.CropSeason.Zone.MemberOrchard.Owner!.IsActive,
                OwnerIsDeleted = e.CropSeasonStage.CropSeason.Zone.MemberOrchard.Owner!.IsDeleted,
                e.CareActionId
            })
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return [];
        }

        var expectedCareIds = rows.Select(r => r.Id).ToList();
        var linkedTaskRows = await dbContext.CareTasks
            .AsNoTracking()
            .Where(t => t.ExpectedCareId != null && expectedCareIds.Contains(t.ExpectedCareId.Value))
            .Select(t => new LinkedCareTaskSnapshot(
                t.Id,
                t.ExpectedCareId,
                t.Status,
                t.VerifiedAt))
            .ToListAsync(cancellationToken);

        var tasksByExpectedCareId = linkedTaskRows
            .Where(t => t.ExpectedCareId.HasValue)
            .GroupBy(t => t.ExpectedCareId!.Value)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<LinkedCareTaskSnapshot>)g.ToList());

        var oneTimeSeasonIds = rows
            .Where(r => r.Recurrence == CareActionRecurrence.OneTime)
            .Select(r => r.CropSeasonId)
            .Distinct()
            .ToList();

        var adjustmentsBySeasonId = await LoadAppliedOneTimeAdjustmentsAsync(oneTimeSeasonIds, cancellationToken);

        var candidates = new List<CareDueReminderCandidate>(rows.Count);
        foreach (var row in rows)
        {
            var tasks = tasksByExpectedCareId.TryGetValue(row.Id, out var matchedTasks)
                ? matchedTasks
                : [];
            var adjustments = adjustmentsBySeasonId.TryGetValue(row.CropSeasonId, out var matchedAdjustments)
                ? matchedAdjustments
                : [];

            candidates.Add(new CareDueReminderCandidate(
                row.Id,
                row.ExpectedDate,
                row.CareType,
                row.Recurrence,
                row.CropSeasonStageId,
                row.StageStatus,
                row.CropSeasonId,
                row.SeasonName,
                row.SeasonStatus,
                row.ZoneName,
                row.OrchardStatus,
                row.OwnerId,
                row.OwnerIsActive,
                row.OwnerIsDeleted,
                row.CareActionId,
                tasks,
                adjustments));
        }

        return candidates;
    }

    public Task<bool> ExistsByDeduplicationKeyAsync(string deduplicationKey, CancellationToken cancellationToken)
    {
        return dbContext.Notifications
            .AsNoTracking()
            .AnyAsync(n => n.DeduplicationKey == deduplicationKey, cancellationToken);
    }

    public async Task<NotificationPersistenceOutcome> SaveNotificationAsync(
        Notification notification,
        CancellationToken cancellationToken)
    {
        dbContext.Notifications.Add(notification);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return NotificationPersistenceOutcome.Created;
        }
        catch (DbUpdateException ex) when (IsUniqueDeduplicationConflict(ex))
        {
            dbContext.ChangeTracker.Clear();
            return NotificationPersistenceOutcome.Deduplicated;
        }
    }

    private async Task<Dictionary<Guid, IReadOnlyList<AppliedOneTimeAdjustmentSnapshot>>> LoadAppliedOneTimeAdjustmentsAsync(
        List<Guid> oneTimeSeasonIds,
        CancellationToken cancellationToken)
    {
        if (oneTimeSeasonIds.Count == 0)
        {
            return [];
        }

        // Support both baseline develop schema and UC-049 CarePlanAdjustment schema cleanly without hard compile coupling.
        var adjustmentType = dbContext.Model.FindEntityType(typeof(CarePlanAdjustment));
        var statusProp = adjustmentType?.FindProperty("Status")?.PropertyInfo;
        var targetStageProp = adjustmentType?.FindProperty("TargetCropSeasonStageId")?.PropertyInfo;
        var newOneTimeDateProp = adjustmentType?.FindProperty("NewOneTimeDate")?.PropertyInfo;
        var appliedAtProp = adjustmentType?.FindProperty("AppliedAt")?.PropertyInfo;

        if (statusProp is null || targetStageProp is null || newOneTimeDateProp is null || appliedAtProp is null)
        {
            return [];
        }

        var adjustments = await dbContext.CarePlanAdjustments
            .AsNoTracking()
            .Where(a => a.SeasonalCarePlan != null && oneTimeSeasonIds.Contains(a.SeasonalCarePlan.CropSeasonId))
            .Select(a => new
            {
                Adjustment = a,
                CropSeasonId = a.SeasonalCarePlan!.CropSeasonId
            })
            .ToListAsync(cancellationToken);

        var grouped = new Dictionary<Guid, List<AppliedOneTimeAdjustmentSnapshot>>();
        foreach (var entry in adjustments)
        {
            var isApplied = string.Equals(statusProp.GetValue(entry.Adjustment)?.ToString(), "Applied", StringComparison.Ordinal);
            var targetStageId = (Guid?)targetStageProp.GetValue(entry.Adjustment);
            var newOneTimeDate = (DateOnly?)newOneTimeDateProp.GetValue(entry.Adjustment);
            var appliedAt = (DateTimeOffset?)appliedAtProp.GetValue(entry.Adjustment);

            if (!isApplied || newOneTimeDate is null || appliedAt is null)
            {
                continue;
            }

            if (!grouped.TryGetValue(entry.CropSeasonId, out var list))
            {
                list = [];
                grouped[entry.CropSeasonId] = list;
            }

            list.Add(new AppliedOneTimeAdjustmentSnapshot(
                entry.Adjustment.Id,
                targetStageId,
                entry.Adjustment.CareActionId,
                IsApplied: true,
                newOneTimeDate,
                appliedAt));
        }

        return grouped.ToDictionary(kvp => kvp.Key, kvp => (IReadOnlyList<AppliedOneTimeAdjustmentSnapshot>)kvp.Value);
    }

    internal static bool IsUniqueDeduplicationConflict(DbUpdateException ex)
    {
        return ex.InnerException is SqlException { Number: 2601 or 2627 } sqlEx
            && sqlEx.Message.Contains("UQ_Notifications_DeduplicationKey", StringComparison.Ordinal);
    }
}
