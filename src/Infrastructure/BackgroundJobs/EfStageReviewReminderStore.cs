using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.BackgroundJobs;

internal sealed class EfStageReviewReminderStore(ApplicationDbContext dbContext)
    : IStageReviewReminderStore
{
    public async Task<IReadOnlyList<StageReviewReminderCandidate>> GetCandidateBatchAsync(
        Guid lastProcessedId,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.CropSeasonStages
            .AsNoTracking()
            .Where(st => st.Id.CompareTo(lastProcessedId) > 0
                      && st.Status == CropSeasonStageStatus.Active
                      && st.CropSeason != null
                      && st.CropSeason.Status == CropSeasonStatus.Active
                      && st.CropSeason.Zone != null
                      && st.CropSeason.Zone.MemberOrchard != null
                      && st.CropSeason.Zone.MemberOrchard.Status == OrchardStatus.Active
                      && st.CropSeason.Zone.MemberOrchard.OwnerId != null
                      && st.CropSeason.Zone.MemberOrchard.Owner != null
                      && st.CropSeason.Zone.MemberOrchard.Owner.IsActive
                      && !st.CropSeason.Zone.MemberOrchard.Owner.IsDeleted)
            .OrderBy(st => st.Id)
            .Select(st => new
            {
                st.Id,
                st.StageName,
                st.Status,
                st.ExpectedReviewDate,
                st.CropSeasonId,
                SeasonName = st.CropSeason!.SeasonName,
                SeasonStatus = st.CropSeason.Status,
                ZoneName = (string?)st.CropSeason.Zone!.ZoneName,
                OrchardStatus = st.CropSeason.Zone.MemberOrchard!.Status,
                OwnerId = st.CropSeason.Zone.MemberOrchard.OwnerId,
                OwnerIsActive = st.CropSeason.Zone.MemberOrchard.Owner!.IsActive,
                OwnerIsDeleted = st.CropSeason.Zone.MemberOrchard.Owner.IsDeleted,
                KeepReviews = st.Reviews
                    .Where(r => r.Decision == StageReviewDecision.Keep && r.NextReviewDate != null)
                    .OrderByDescending(r => r.ReviewDate)
                    .ThenByDescending(r => r.NextReviewDate)
                    .ThenByDescending(r => r.Id)
                    .Take(1)
                    .Select(r => new StageReviewSnapshot(r.Id, r.Decision, r.ReviewDate, r.NextReviewDate))
                    .ToList()
            })
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        return rows.Select(r => new StageReviewReminderCandidate(
                r.Id,
                r.StageName,
                r.Status,
                r.ExpectedReviewDate,
                r.CropSeasonId,
                r.SeasonName,
                r.SeasonStatus,
                r.ZoneName,
                r.OrchardStatus,
                r.OwnerId,
                r.OwnerIsActive,
                r.OwnerIsDeleted,
                r.KeepReviews))
            .ToList();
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
        var reviewers = await dbContext.Users.AsNoTracking()
            .Where(u => u.Role == Roles.CooperativeRepresentative && u.IsActive && !u.IsDeleted)
            .Select(u => u.Id).ToListAsync(cancellationToken);
        foreach (var reviewer in reviewers)
        {
            dbContext.Notifications.Add(Notification.Create(reviewer, notification.EventType, notification.Content,
                notification.CreatedAt, notification.ReferenceRecordType, notification.ReferenceRecordId,
                $"{notification.DeduplicationKey}:{reviewer:N}"));
        }
        dbContext.Notifications.Add(notification);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return NotificationPersistenceOutcome.Created;
        }
        catch (DbUpdateException ex) when (EfCareDueReminderStore.IsUniqueDeduplicationConflict(ex))
        {
            dbContext.ChangeTracker.Clear();
            return NotificationPersistenceOutcome.Deduplicated;
        }
    }
}
