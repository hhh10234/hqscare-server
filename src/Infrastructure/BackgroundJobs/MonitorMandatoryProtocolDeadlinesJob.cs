using System.Data.Common;
using System.Globalization;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.BackgroundJobs;

public interface IMandatoryProtocolComplianceCoordinationLock
{
    ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken);
}

public sealed class RedisMandatoryProtocolComplianceCoordinationLock(
    IServiceProvider serviceProvider,
    IOptions<RedisOptions> redisOptions,
    IOptions<ReminderJobsOptions> jobOptions,
    ILogger<RedisMandatoryProtocolComplianceCoordinationLock> logger)
    : IMandatoryProtocolComplianceCoordinationLock
{
    public const string LockKeySuffix = "lock:protocol:compliance:processor";

    public ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken)
    {
        return RedisReminderLockHelper.TryAcquireAsync(
            serviceProvider,
            redisOptions.Value.KeyPrefix,
            LockKeySuffix,
            jobOptions.Value.LockTtl,
            logger,
            cancellationToken);
    }
}

public interface IMandatoryProtocolComplianceCycleExecutor
{
    Task<ReminderCycleResult> ExecuteCycleAsync(
        Guid lastProcessedId,
        CancellationToken stoppingToken);
}

public sealed class MandatoryProtocolComplianceCycleExecutor(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<ReminderJobsOptions> options,
    ILogger<MandatoryProtocolComplianceCycleExecutor> logger)
    : IMandatoryProtocolComplianceCycleExecutor
{
    private const string _jobName = "MonitorMandatoryProtocolDeadlinesJob";
    public const string OwnerOverdueEventType = "MandatoryCareOverdue";
    public const string CooperativeEscalationEventType = "CooperativeMandatoryCareEscalation";

    public async Task<ReminderCycleResult> ExecuteCycleAsync(
        Guid lastProcessedId,
        CancellationToken stoppingToken)
    {
        var jobOptions = options.Value;
        var startedTimestamp = timeProvider.GetTimestamp();
        var utcNow = timeProvider.GetUtcNow();
        var effectiveRunDate = ReminderScheduleHelper.ResolveEffectiveRunDate(utcNow);

        using var budgetCts = new CancellationTokenSource(jobOptions.MaxCycleRunTime, timeProvider);
        using var cycleCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, budgetCts.Token);

        var cursor = lastProcessedId;
        Guid? lastCompletedId = null;
        var evaluatedCount = 0;
        var createdCount = 0;
        var deduplicatedCount = 0;
        var suppressedCount = 0;
        var skippedCount = 0;
        var failedCount = 0;
        var continuationPending = false;

        try
        {
            IReadOnlyList<Guid> cooperativeRepIds;
            await using (var repScope = scopeFactory.CreateAsyncScope())
            {
                var repDb = repScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                cooperativeRepIds = await repDb.Users
                    .AsNoTracking()
                    .Where(u => u.Role == Roles.CooperativeRepresentative && u.IsActive && !u.IsDeleted)
                    .OrderBy(u => u.Id)
                    .Select(u => u.Id)
                    .ToListAsync(cycleCts.Token);
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                if (budgetCts.IsCancellationRequested)
                {
                    continuationPending = true;
                    cursor = lastCompletedId ?? cursor;
                    break;
                }

                List<OverdueMandatoryCareCandidate> batch;
                await using (var readScope = scopeFactory.CreateAsyncScope())
                {
                    var dbContext = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    batch = await dbContext.ExpectedCares
                        .AsNoTracking()
                        .Where(e => e.Id.CompareTo(cursor) > 0
                                 && e.EnforcementLevel == CareEnforcementLevel.Mandatory
                                 && e.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                                 && e.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                                 && e.DueWindowEnd < effectiveRunDate
                                 && e.CropSeasonStage != null
                                 && e.CropSeasonStage.Status == CropSeasonStageStatus.Active
                                 && e.CropSeasonStage.CropSeason != null
                                 && e.CropSeasonStage.CropSeason.Status == CropSeasonStatus.Active
                                 && e.CropSeasonStage.CropSeason.Zone != null
                                 && e.CropSeasonStage.CropSeason.Zone.MemberOrchard != null
                                 && e.CropSeasonStage.CropSeason.Zone.MemberOrchard.Status == OrchardStatus.Active
                                 && e.CropSeasonStage.CropSeason.Zone.MemberOrchard.OwnerId != null
                                 && e.CropSeasonStage.CropSeason.Zone.MemberOrchard.Owner != null
                                 && e.CropSeasonStage.CropSeason.Zone.MemberOrchard.Owner!.IsActive
                                 && !e.CropSeasonStage.CropSeason.Zone.MemberOrchard.Owner!.IsDeleted)
                        .OrderBy(e => e.Id)
                        .Select(e => new OverdueMandatoryCareCandidate(
                            e.Id,
                            e.DueWindowEnd,
                            e.CareAction != null ? e.CareAction.CareType : "Mandatory care",
                            e.CareAction != null ? e.CareAction.VietGapCriterionCode : null,
                            e.CropSeasonStage!.CropSeasonId,
                            e.CropSeasonStage.CropSeason!.SeasonName,
                            e.CropSeasonStage.CropSeason.Zone!.MemberOrchardId,
                            e.CropSeasonStage.CropSeason.Zone.MemberOrchard!.OrchardName,
                            e.CropSeasonStage.CropSeason.Zone.MemberOrchard.OwnerId!.Value))
                        .Take(jobOptions.BatchSize)
                        .ToListAsync(cycleCts.Token);
                }

                if (batch.Count == 0)
                {
                    cursor = Guid.Empty;
                    continuationPending = false;
                    break;
                }

                var yieldedInBatch = false;
                for (var i = 0; i < batch.Count; i++)
                {
                    if (stoppingToken.IsCancellationRequested || budgetCts.IsCancellationRequested)
                    {
                        continuationPending = true;
                        cursor = lastCompletedId ?? cursor;
                        yieldedInBatch = true;
                        break;
                    }

                    if (evaluatedCount >= jobOptions.MaxNotificationsPerCycle)
                    {
                        continuationPending = true;
                        cursor = lastCompletedId ?? cursor;
                        yieldedInBatch = true;
                        break;
                    }

                    var candidate = batch[i];
                    evaluatedCount++;

                    await using var writeScope = scopeFactory.CreateAsyncScope();
                    var writeDb = writeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    var candidateFailed = false;
                    foreach (var notification in CreateNotifications(candidate, cooperativeRepIds, utcNow))
                    {
                        try
                        {
                            var outcome = await PersistWithRetryAsync(writeDb, notification, cycleCts.Token);
                            if (outcome == NotificationPersistenceOutcome.Created)
                            {
                                createdCount++;
                            }
                            else
                            {
                                deduplicatedCount++;
                            }
                        }
                        catch (Exception ex) when (ex is DbUpdateException or DbException)
                        {
                            candidateFailed = true;
                            logger.LogError(
                                "Failed to dispatch mandatory protocol notification in {JobName}. ExpectedCareId={ExpectedCareId} ErrorCode={ErrorCode}",
                                _jobName,
                                candidate.ExpectedCareId,
                                ReminderErrorClassifier.MapToSafeErrorCode(ex));
                        }
                    }

                    if (candidateFailed)
                    {
                        failedCount++;
                    }

                    // Every recipient was attempted. Unwritten keys can be retried by the next sweep or after a restart.
                    lastCompletedId = candidate.ExpectedCareId;
                }

                if (yieldedInBatch)
                {
                    break;
                }

                if (evaluatedCount >= jobOptions.MaxNotificationsPerCycle && batch.Count >= jobOptions.BatchSize)
                {
                    continuationPending = true;
                    cursor = lastCompletedId ?? cursor;
                    break;
                }

                if (batch.Count < jobOptions.BatchSize)
                {
                    cursor = Guid.Empty;
                    continuationPending = false;
                    break;
                }

                cursor = batch[^1].ExpectedCareId;
                lastCompletedId = cursor;
            }
        }
        catch (OperationCanceledException) when (budgetCts.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
        {
            continuationPending = true;
            cursor = lastCompletedId ?? cursor;
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Cycle budget elapsed for {JobName}; yielding cleanly at cursor {CursorId}",
                    _jobName,
                    cursor);
            }
        }

        var elapsedMs = timeProvider.GetElapsedTime(startedTimestamp).TotalMilliseconds;
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Completed cycle for {JobName}. EffectiveRunDate={EffectiveRunDate} EvaluatedCount={EvaluatedCount} CreatedCount={CreatedCount} DeduplicatedCount={DeduplicatedCount} SuppressedCount={SuppressedCount} SkippedCount={SkippedCount} FailedCount={FailedCount} ElapsedMs={ElapsedMs}",
                _jobName,
                effectiveRunDate,
                evaluatedCount,
                createdCount,
                deduplicatedCount,
                suppressedCount,
                skippedCount,
                failedCount,
                elapsedMs);
        }

        return new ReminderCycleResult(
            cursor,
            continuationPending,
            evaluatedCount,
            createdCount,
            deduplicatedCount,
            suppressedCount,
            skippedCount,
            failedCount);
    }

    public static string BuildOwnerOverdueDeduplicationKey(Guid expectedCareId, DateOnly dueWindowEnd)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"JOB05:OwnerOverdue:{expectedCareId:N}:{dueWindowEnd:yyyy-MM-dd}");
    }

    public static string BuildCooperativeEscalationDeduplicationKey(
        Guid representativeUserId,
        Guid expectedCareId,
        DateOnly dueWindowEnd)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"JOB05:CoopOverdue:{representativeUserId:N}:{expectedCareId:N}:{dueWindowEnd:yyyy-MM-dd}");
    }

    private async Task<NotificationPersistenceOutcome> PersistWithRetryAsync(
        ApplicationDbContext context, Notification notification, CancellationToken ct)
    {
        try
        {
            return await TryPersistNotificationAsync(context, notification, ct);
        }
        catch (Exception ex) when (ex is DbUpdateException or DbException)
        {
            context.ChangeTracker.Clear();
            await using var retryScope = scopeFactory.CreateAsyncScope();
            var retryDb = retryScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            return await TryPersistNotificationAsync(retryDb, notification, ct);
        }
    }

    private static IEnumerable<Notification> CreateNotifications(
        OverdueMandatoryCareCandidate candidate, IReadOnlyList<Guid> cooperativeRepIds, DateTimeOffset utcNow)
    {
        yield return Notification.Create(
            userId: candidate.OwnerUserId,
            eventType: OwnerOverdueEventType,
            content: FormatOwnerOverdueContent(candidate),
            createdAt: utcNow,
            referenceRecordType: RecordTypeWhitelist.ExpectedCare,
            referenceRecordId: candidate.ExpectedCareId,
            deduplicationKey: BuildOwnerOverdueDeduplicationKey(candidate.ExpectedCareId, candidate.DueWindowEnd));

        var escalationContent = FormatCooperativeEscalationContent(candidate);
        foreach (var repId in cooperativeRepIds)
        {
            yield return Notification.Create(
                userId: repId,
                eventType: CooperativeEscalationEventType,
                content: escalationContent,
                createdAt: utcNow,
                referenceRecordType: null,
                referenceRecordId: candidate.ExpectedCareId,
                deduplicationKey: BuildCooperativeEscalationDeduplicationKey(repId, candidate.ExpectedCareId, candidate.DueWindowEnd));
        }
    }

    private static async Task<NotificationPersistenceOutcome> TryPersistNotificationAsync(
        ApplicationDbContext dbContext,
        Notification notification,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(notification.DeduplicationKey))
        {
            var exists = await dbContext.Notifications
                .AsNoTracking()
                .AnyAsync(n => n.DeduplicationKey == notification.DeduplicationKey, cancellationToken);

            if (exists)
            {
                return NotificationPersistenceOutcome.Deduplicated;
            }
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

    private static string FormatOwnerOverdueContent(OverdueMandatoryCareCandidate candidate)
    {
        var criterionClause = string.IsNullOrWhiteSpace(candidate.VietGapCriterionCode)
            ? string.Empty
            : $" [{candidate.VietGapCriterionCode}]";
        var content = string.Create(
            CultureInfo.InvariantCulture,
            $"Mandatory VietGAP care overdue: '{candidate.CareType}'{criterionClause} in season '{candidate.SeasonName}' (orchard '{candidate.OrchardName}') passed its due window on {candidate.DueWindowEnd:yyyy-MM-dd}. Please verify task execution or submit a protocol exception request.");
        return TruncateContent(content);
    }

    private static string FormatCooperativeEscalationContent(OverdueMandatoryCareCandidate candidate)
    {
        var criterionClause = string.IsNullOrWhiteSpace(candidate.VietGapCriterionCode)
            ? string.Empty
            : $" [{candidate.VietGapCriterionCode}]";
        var content = string.Create(
            CultureInfo.InvariantCulture,
            $"Protocol compliance escalation: Orchard '{candidate.OrchardName}' has an overdue mandatory VietGAP task '{candidate.CareType}'{criterionClause} for season '{candidate.SeasonName}' (due window ended {candidate.DueWindowEnd:yyyy-MM-dd}).");
        return TruncateContent(content);
    }

    private static string TruncateContent(string value)
    {
        if (value.Length <= Notification.MaxContentLength)
        {
            return value;
        }

        return string.Concat(value.AsSpan(0, Notification.MaxContentLength - 3).TrimEnd().ToString(), "...");
    }

    private sealed record OverdueMandatoryCareCandidate(
        Guid ExpectedCareId,
        DateOnly DueWindowEnd,
        string CareType,
        string? VietGapCriterionCode,
        Guid CropSeasonId,
        string SeasonName,
        Guid MemberOrchardId,
        string OrchardName,
        Guid OwnerUserId);
}

public sealed class MonitorMandatoryProtocolDeadlinesJob(
    IServiceScopeFactory scopeFactory,
    IMandatoryProtocolComplianceCoordinationLock coordinationLock,
    TimeProvider timeProvider,
    IOptions<ReminderJobsOptions> options,
    ILogger<MonitorMandatoryProtocolDeadlinesJob> logger,
    Func<bool>? isDocumentGenerationRun = null)
    : BackgroundService
{
    public const string LockKeySuffix = RedisMandatoryProtocolComplianceCoordinationLock.LockKeySuffix;

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        ReminderHostedLoop.RunAsync(
            scopeFactory,
            coordinationLock.TryAcquireAsync,
            static (services, cursor, cancellationToken) => services.GetRequiredService<IMandatoryProtocolComplianceCycleExecutor>()
                .ExecuteCycleAsync(cursor, cancellationToken),
            timeProvider,
            options,
            isDocumentGenerationRun,
            errorCode => logger.LogError("MonitorMandatoryProtocolDeadlinesJob cycle failed. ErrorCode={ErrorCode}", errorCode),
            stoppingToken);
}
