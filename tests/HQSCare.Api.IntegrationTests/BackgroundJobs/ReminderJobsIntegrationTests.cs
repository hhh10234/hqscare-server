using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Auth.Contracts;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Notifications.Contracts;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using Serilog.Core;
using Serilog.Events;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.BackgroundJobs;

[TestFixture]
public sealed class ReminderJobsIntegrationTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly TimeZoneInfo _vietnamTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");

    private sealed record SeededSeasonContext(
        MemberOrchard Orchard,
        Zone Zone,
        CropSeason Season,
        CropSeasonStage ActiveStage,
        IReadOnlyList<ExpectedCare> ExpectedCares,
        IReadOnlyList<CareAction> CareActions);

    // IT-RMJ-001: JOB-02 E2E SQL persistence creates CareDueReminder notification without CareTasks or ChangeHistories
    [Test]
    public async Task CareDueJob_WithEligibleExpectedCareDueTomorrow_PersistsNotificationWithoutTasksOrAuditHistory()
    {
        var todayVn = new DateOnly(2026, 11, 25);
        var expectedDate = todayVn.AddDays(1);
        var utcRun = ToVietnamUtc(todayVn, 5, 0, 0);
        var timeProvider = new FakeTimeProvider(utcRun);

        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);

            Guid expectedCareId;
            Guid seasonId;
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    owner.UserId,
                    startDate: todayVn.AddDays(-20),
                    expectedReviewDate: todayVn.AddDays(10),
                    careActions: [("Drip Irrigation", CareActionRecurrence.Recurring, 7, null)],
                    expectedCareDatesOverride: [expectedDate]);

                expectedCareId = context.ExpectedCares[0].Id;
                seasonId = context.Season.Id;
                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(seasonId);
            }

            await using (var jobScope = factory.Services.CreateAsyncScope())
            {
                var executor = jobScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>();
                var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
                Assert.That(result.CreatedCount, Is.GreaterThanOrEqualTo(1));
            }

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var notifications = await verifyDb.Notifications
                .AsNoTracking()
                .Where(n => n.UserId == owner.UserId && n.ReferenceRecordId == expectedCareId)
                .ToListAsync();

            var careTasksCount = await verifyDb.CareTasks
                .AsNoTracking()
                .CountAsync(t => t.CropSeasonId == seasonId);

            var changeHistoryCount = await verifyDb.ChangeHistories
                .AsNoTracking()
                .CountAsync(h => h.EntityId == expectedCareId || (notifications.Count > 0 && h.EntityId == notifications[0].Id));

            Assert.Multiple(() =>
            {
                Assert.That(notifications, Has.Count.EqualTo(1));
                var notification = notifications[0];
                Assert.That(notification.UserId, Is.EqualTo(owner.UserId));
                Assert.That(notification.EventType, Is.EqualTo(ReminderNotificationFormatter.CareDueEventType));
                Assert.That(notification.ReferenceRecordType, Is.EqualTo(RecordTypeWhitelist.ExpectedCare));
                Assert.That(notification.ReferenceRecordId, Is.EqualTo(expectedCareId));
                Assert.That(notification.IsRead, Is.False);
                Assert.That(notification.CreatedAt, Is.EqualTo(utcRun));
                Assert.That(
                    notification.DeduplicationKey,
                    Is.EqualTo(ReminderNotificationFormatter.BuildCareDueDeduplicationKey(expectedCareId, expectedDate)));
                Assert.That(careTasksCount, Is.EqualTo(0));
                Assert.That(changeHistoryCount, Is.EqualTo(0));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-002: JOB-03 E2E SQL persistence creates StageReviewReminder while keeping stage Active
    [Test]
    public async Task StageReviewJob_WithDueActiveStage_PersistsNotificationAndKeepsStageActive()
    {
        var todayVn = new DateOnly(2026, 11, 25);
        var utcRun = ToVietnamUtc(todayVn, 5, 0, 0);
        var timeProvider = new FakeTimeProvider(utcRun);

        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);

            Guid stageId;
            Guid seasonId;
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    owner.UserId,
                    startDate: todayVn.AddDays(-20),
                    expectedReviewDate: todayVn,
                    seasonalStageName: "Flowering",
                    careActions: [("Canopy Check", CareActionRecurrence.OneTime, null, "Initial")],
                    expectedCareDatesOverride: [todayVn.AddDays(-10)]);

                stageId = context.ActiveStage.Id;
                seasonId = context.Season.Id;
                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(seasonId);
            }

            await using (var jobScope = factory.Services.CreateAsyncScope())
            {
                var executor = jobScope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>();
                var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
                Assert.That(result.CreatedCount, Is.GreaterThanOrEqualTo(1));
            }

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var notifications = await verifyDb.Notifications
                .AsNoTracking()
                .Where(n => n.UserId == owner.UserId && n.ReferenceRecordId == seasonId)
                .ToListAsync();

            var reloadedStage = await verifyDb.CropSeasonStages
                .AsNoTracking()
                .SingleAsync(s => s.Id == stageId);

            var stageReviewCount = await verifyDb.StageReviews
                .AsNoTracking()
                .CountAsync(r => r.CropSeasonStageId == stageId);

            var changeHistoryCount = await verifyDb.ChangeHistories
                .AsNoTracking()
                .CountAsync(h => h.EntityId == stageId || h.EntityId == seasonId);

            Assert.Multiple(() =>
            {
                Assert.That(notifications, Has.Count.EqualTo(1));
                var notification = notifications[0];
                Assert.That(notification.UserId, Is.EqualTo(owner.UserId));
                Assert.That(notification.EventType, Is.EqualTo(ReminderNotificationFormatter.StageReviewEventType));
                Assert.That(notification.ReferenceRecordType, Is.EqualTo(RecordTypeWhitelist.CropSeason));
                Assert.That(notification.ReferenceRecordId, Is.EqualTo(seasonId));
                Assert.That(notification.Content, Does.Contain("Flowering"));
                Assert.That(notification.Content, Does.Contain("25/11/2026"));
                Assert.That(
                    notification.DeduplicationKey,
                    Is.EqualTo(ReminderNotificationFormatter.BuildStageReviewDeduplicationKey(stageId, todayVn)));
                Assert.That(reloadedStage.Status, Is.EqualTo(CropSeasonStageStatus.Active));
                Assert.That(stageReviewCount, Is.EqualTo(0));
                Assert.That(changeHistoryCount, Is.EqualTo(0));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-003: Vietnam UTC+7 05:00:00 daily boundary (21:59Z vs 22:00Z)
    [Test]
    public async Task ReminderJobs_Across2159UtcAnd2200UtcVietnamBoundary_ReleaseOnlyAt0500Vietnam()
    {
        var timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 11, 24, 21, 59, 0, TimeSpan.Zero));
        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);

            Guid expectedCareId;
            Guid stageId;
            Guid seasonId;
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    owner.UserId,
                    startDate: new DateOnly(2026, 11, 1),
                    expectedReviewDate: new DateOnly(2026, 11, 25),
                    careActions: [("Watering", CareActionRecurrence.OneTime, null, "Stage")],
                    expectedCareDatesOverride: [new DateOnly(2026, 11, 26)]);

                expectedCareId = context.ExpectedCares[0].Id;
                stageId = context.ActiveStage.Id;
                seasonId = context.Season.Id;
                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(seasonId);
            }

            // Pre-05:00 Vietnam (21:59Z) -> effectiveRunDate = 2026-11-24 -> neither 2026-11-26 care nor 2026-11-25 review is emitted
            await using (var preScope = factory.Services.CreateAsyncScope())
            {
                await preScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
                await preScope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using (var preCheckScope = factory.Services.CreateAsyncScope())
            {
                var verifyDb = preCheckScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var countBefore = await verifyDb.Notifications.CountAsync(n => n.UserId == owner.UserId);
                Assert.That(countBefore, Is.EqualTo(0));
            }

            // Advance to 22:00:00Z (05:00:00 UTC+7 on 2026-11-25) -> both emit cleanly
            timeProvider.SetUtcNow(new DateTimeOffset(2026, 11, 24, 22, 0, 0, TimeSpan.Zero));
            await using (var postScope = factory.Services.CreateAsyncScope())
            {
                await postScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
                await postScope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using var verifyAfterScope = factory.Services.CreateAsyncScope();
            var afterDb = verifyAfterScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var afterNotifications = await afterDb.Notifications
                .AsNoTracking()
                .Where(n => n.UserId == owner.UserId)
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(afterNotifications, Has.Count.EqualTo(2));
                Assert.That(afterNotifications.Any(n =>
                    n.EventType == ReminderNotificationFormatter.CareDueEventType &&
                    n.ReferenceRecordId == expectedCareId &&
                    n.DeduplicationKey == ReminderNotificationFormatter.BuildCareDueDeduplicationKey(expectedCareId, new DateOnly(2026, 11, 26))), Is.True);
                Assert.That(afterNotifications.Any(n =>
                    n.EventType == ReminderNotificationFormatter.StageReviewEventType &&
                    n.ReferenceRecordId == seasonId &&
                    n.DeduplicationKey == ReminderNotificationFormatter.BuildStageReviewDeduplicationKey(stageId, new DateOnly(2026, 11, 25))), Is.True);
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-004: Downtime catch-up (MaxCatchUpDays = 7) and repeat-run idempotence without duplicates
    [Test]
    public async Task ReminderJobs_OnLateCatchUpStartupAndRepeatRuns_EmitOnceWithoutDuplicates()
    {
        var timeProvider = new FakeTimeProvider(ToVietnamUtc(new DateOnly(2026, 11, 25), 14, 0, 0));
        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);

            Guid expectedCareId;
            Guid stageId;
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    owner.UserId,
                    startDate: new DateOnly(2026, 11, 1),
                    expectedReviewDate: new DateOnly(2026, 11, 23),
                    careActions: [("Fungicide", CareActionRecurrence.OneTime, null, "Mid")],
                    expectedCareDatesOverride: [new DateOnly(2026, 11, 25)]);

                expectedCareId = context.ExpectedCares[0].Id;
                stageId = context.ActiveStage.Id;
                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(context.Season.Id);
            }

            // Catch-up run at 2026-11-25 14:00+07:00
            await using (var catchUpScope = factory.Services.CreateAsyncScope())
            {
                await catchUpScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
                await catchUpScope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            // Repeat runs twice same day and once next day 05:00+07:00
            for (var run = 0; run < 2; run++)
            {
                await using var repeatScope = factory.Services.CreateAsyncScope();
                await repeatScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
                await repeatScope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            timeProvider.SetUtcNow(ToVietnamUtc(new DateOnly(2026, 11, 26), 5, 0, 0));
            await using (var nextDayScope = factory.Services.CreateAsyncScope())
            {
                await nextDayScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
                await nextDayScope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notifications = await verifyDb.Notifications
                .AsNoTracking()
                .Where(n => n.UserId == owner.UserId)
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(notifications, Has.Count.EqualTo(2));
                Assert.That(notifications.Single(n => n.EventType == ReminderNotificationFormatter.CareDueEventType).DeduplicationKey,
                    Is.EqualTo(ReminderNotificationFormatter.BuildCareDueDeduplicationKey(expectedCareId, new DateOnly(2026, 11, 25))));
                Assert.That(notifications.Single(n => n.EventType == ReminderNotificationFormatter.StageReviewEventType).DeduplicationKey,
                    Is.EqualTo(ReminderNotificationFormatter.BuildStageReviewDeduplicationKey(stageId, new DateOnly(2026, 11, 23))));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-005: SQL CareTask suppression across Scheduled, InProgress, Completed, Cancelled (GBR-61), and unlinked task
    [Test]
    public async Task CareDueJob_SqlCareTaskSuppressionMatrix_EmitsOnlyForCancelledAndUnlinked()
    {
        var todayVn = new DateOnly(2026, 11, 25);
        var dueDate = todayVn.AddDays(1);
        var utcRun = ToVietnamUtc(todayVn, 5, 0, 0);
        var timeProvider = new FakeTimeProvider(utcRun);

        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);

            IReadOnlyList<ExpectedCare> expectedCares;
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    owner.UserId,
                    startDate: todayVn.AddDays(-15),
                    expectedReviewDate: todayVn.AddDays(15),
                    careActions:
                    [
                        ("Action 1 Scheduled", CareActionRecurrence.OneTime, null, "M1"),
                        ("Action 2 InProgress", CareActionRecurrence.OneTime, null, "M2"),
                        ("Action 3 Completed", CareActionRecurrence.OneTime, null, "M3"),
                        ("Action 4 Cancelled", CareActionRecurrence.OneTime, null, "M4"),
                        ("Action 5 Unlinked", CareActionRecurrence.OneTime, null, "M5")
                    ],
                    expectedCareDatesOverride: [dueDate, dueDate, dueDate, dueDate, dueDate]);

                expectedCares = context.ExpectedCares;
                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(context.Season.Id);

                var scheduledTask = CareTask.CreateRoutine(
                    context.Orchard.Id,
                    context.Season.Id,
                    context.ActiveStage.Id,
                    CareTaskTargetScope.Zone,
                    dueDate,
                    expectedCareId: expectedCares[0].Id,
                    expectedCare: expectedCares[0],
                    cropSeason: context.Season,
                    cropSeasonStage: context.ActiveStage,
                    targetZoneId: context.Zone.Id,
                    targetZone: context.Zone).Value;

                var inProgressTask = CareTask.CreateRoutine(
                    context.Orchard.Id,
                    context.Season.Id,
                    context.ActiveStage.Id,
                    CareTaskTargetScope.Zone,
                    dueDate,
                    expectedCareId: expectedCares[1].Id,
                    expectedCare: expectedCares[1],
                    cropSeason: context.Season,
                    cropSeasonStage: context.ActiveStage,
                    targetZoneId: context.Zone.Id,
                    targetZone: context.Zone).Value;
                inProgressTask.Start(utcRun.AddHours(-2));

                var completedTask = CareTask.CreateRoutine(
                    context.Orchard.Id,
                    context.Season.Id,
                    context.ActiveStage.Id,
                    CareTaskTargetScope.Zone,
                    dueDate,
                    expectedCareId: expectedCares[2].Id,
                    expectedCare: expectedCares[2],
                    cropSeason: context.Season,
                    cropSeasonStage: context.ActiveStage,
                    targetZoneId: context.Zone.Id,
                    targetZone: context.Zone).Value;
                completedTask.Start(utcRun.AddHours(-3));
                completedTask.ReportCompletion(utcRun.AddHours(-1), [Guid.NewGuid()], "Done awaiting verification");

                var cancelledTask = CareTask.CreateRoutine(
                    context.Orchard.Id,
                    context.Season.Id,
                    context.ActiveStage.Id,
                    CareTaskTargetScope.Zone,
                    dueDate,
                    expectedCareId: expectedCares[3].Id,
                    expectedCare: expectedCares[3],
                    cropSeason: context.Season,
                    cropSeasonStage: context.ActiveStage,
                    targetZoneId: context.Zone.Id,
                    targetZone: context.Zone).Value;
                cancelledTask.Cancel("Weather delay", utcRun.AddHours(-1));

                var standaloneUnlinkedTask = CareTask.CreateRoutine(
                    context.Orchard.Id,
                    context.Season.Id,
                    context.ActiveStage.Id,
                    CareTaskTargetScope.Zone,
                    dueDate,
                    expectedCareId: null,
                    cropSeason: context.Season,
                    cropSeasonStage: context.ActiveStage,
                    targetZoneId: context.Zone.Id,
                    targetZone: context.Zone).Value;

                await db.CareTasks.AddRangeAsync(scheduledTask, inProgressTask, completedTask, cancelledTask, standaloneUnlinkedTask);
                await db.SaveChangesAsync();
            }

            await using (var jobScope = factory.Services.CreateAsyncScope())
            {
                await jobScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notifications = await verifyDb.Notifications
                .AsNoTracking()
                .Where(n => n.UserId == owner.UserId && n.EventType == ReminderNotificationFormatter.CareDueEventType)
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(notifications, Has.Count.EqualTo(2));
                Assert.That(
                    notifications.Select(n => n.ReferenceRecordId),
                    Is.EquivalentTo(new Guid?[] { expectedCares[3].Id, expectedCares[4].Id }));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-006: Sequential dependency on Issue #50 (UC-058 VerifyCareTask synchronous ExpectedCare.ExpectedDate rollover, OD-1)
    [Test]
    [Category("SequentialIssue50Rollover")]
    public async Task CareDueJob_OneTimeVerifiedSuppressionAndRecurringVerifyRollover_NotifiesNextRecurringCycle()
    {
        var initialDate = new DateOnly(2026, 11, 26);
        var verifyDay = initialDate.AddDays(-1); // 2026-11-25
        var timeProvider = new FakeTimeProvider(ToVietnamUtc(verifyDay, 5, 0, 0));

        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

            Guid orchardId;
            Guid seasonId;
            Guid activeStageId;
            Guid zoneId;
            Guid oneTimeExpectedCareId;
            Guid recurringExpectedCareId;
            Guid recurringTaskId;
            byte[] recurringTaskRowVersion;

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    owner.UserId,
                    startDate: initialDate.AddDays(-15),
                    expectedReviewDate: initialDate.AddDays(20),
                    careActions:
                    [
                        ("OneTime Basal", CareActionRecurrence.OneTime, null, "Basal"),
                        ("Recurring Spray", CareActionRecurrence.Recurring, 7, null)
                    ],
                    expectedCareDatesOverride: [initialDate, initialDate]);

                orchardId = context.Orchard.Id;
                seasonId = context.Season.Id;
                activeStageId = context.ActiveStage.Id;
                zoneId = context.Zone.Id;
                oneTimeExpectedCareId = context.ExpectedCares[0].Id;
                recurringExpectedCareId = context.ExpectedCares[1].Id;
                seededOrchardIds.Add(orchardId);
                seededSeasonIds.Add(seasonId);

                context.ExpectedCares[0].UpdateDate(verifyDay);
                var earlyTaskResult = CareTask.CreateRoutine(
                    orchardId,
                    seasonId,
                    activeStageId,
                    CareTaskTargetScope.Zone,
                    verifyDay,
                    expectedCareId: oneTimeExpectedCareId,
                    expectedCare: context.ExpectedCares[0],
                    cropSeason: context.Season,
                    cropSeasonStage: context.ActiveStage,
                    targetZoneId: zoneId,
                    targetZone: context.Zone);
                Assert.That(earlyTaskResult.IsSuccess, Is.True, earlyTaskResult.Error.Code);
                var earlyVerifiedOneTimeTask = earlyTaskResult.Value;
                var verifiedTimestamp = ToVietnamUtc(verifyDay, 3, 0, 0);
                earlyVerifiedOneTimeTask.Start(verifiedTimestamp.AddHours(-1));
                earlyVerifiedOneTimeTask.ReportCompletion(verifiedTimestamp.AddMinutes(-10), [Guid.NewGuid()], "Early one-time done");
                earlyVerifiedOneTimeTask.Verify(owner.UserId, owner.UserId, verifiedTimestamp, actualVerifiedDate: verifyDay);
                context.ExpectedCares[0].UpdateDate(initialDate);

                await db.CareTasks.AddAsync(earlyVerifiedOneTimeTask);
                await db.SaveChangesAsync();
            }

            // Step 2: Run JOB-02 before scheduling/verifying recurringTask -> OneTime suppressed, Recurring notifies initialDate
            await using (var initialRunScope = factory.Services.CreateAsyncScope())
            {
                await initialRunScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            // Schedule, start, and complete recurring task so owner can call UC-058 Verify endpoint
            await using (var completeScope = factory.Services.CreateAsyncScope())
            {
                var db = completeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var season = await db.CropSeasons.SingleAsync(s => s.Id == seasonId);
                var activeStage = await db.CropSeasonStages.SingleAsync(st => st.Id == activeStageId);
                var zone = await db.Zones.SingleAsync(z => z.Id == zoneId);
                var recurringExpectedCare = await db.ExpectedCares.SingleAsync(e => e.Id == recurringExpectedCareId);

                recurringExpectedCare.UpdateDate(verifyDay);
                var recurringTaskResult = CareTask.CreateRoutine(
                    orchardId,
                    seasonId,
                    activeStageId,
                    CareTaskTargetScope.Zone,
                    verifyDay,
                    expectedCareId: recurringExpectedCareId,
                    expectedCare: recurringExpectedCare,
                    cropSeason: season,
                    cropSeasonStage: activeStage,
                    targetZoneId: zoneId,
                    targetZone: zone,
                    cycleIntervalDays: 7);
                Assert.That(recurringTaskResult.IsSuccess, Is.True, recurringTaskResult.Error.Code);
                var recurringTaskToVerify = recurringTaskResult.Value;
                recurringTaskToVerify.Start(ToVietnamUtc(verifyDay, 6, 0, 0));
                recurringTaskToVerify.ReportCompletion(ToVietnamUtc(verifyDay, 7, 0, 0), [Guid.NewGuid()], "Cycle 1 executed");
                recurringExpectedCare.UpdateDate(initialDate);
                await db.CareTasks.AddAsync(recurringTaskToVerify);
                await db.SaveChangesAsync();
                recurringTaskId = recurringTaskToVerify.Id;
                recurringTaskRowVersion = recurringTaskToVerify.RowVersion;
            }

            // Step 3: Call POST /api/care-tasks/{id}/verify -> VerifyCareTaskCommandHandler updates ExpectedCare.ExpectedDate = nextCycleDate
            var verifyResponse = await client.PostAsJsonAsync(
                $"/api/care-tasks/{recurringTaskId}/verify",
                new
                {
                    resourceVerifications = Array.Empty<object>(),
                    actualVerifiedDate = verifyDay,
                    totalLaborCost = (decimal?)null,
                    rowVersion = Convert.ToBase64String(recurringTaskRowVersion)
                });

            Assert.That(verifyResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            var expectedNextCycleDate = verifyDay.AddDays(7);
            await using (var checkRolloverScope = factory.Services.CreateAsyncScope())
            {
                var db = checkRolloverScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var rolledExpectedCare = await db.ExpectedCares.AsNoTracking().SingleAsync(e => e.Id == recurringExpectedCareId);
                Assert.That(rolledExpectedCare.ExpectedDate, Is.EqualTo(expectedNextCycleDate));
            }

            // Step 4: Advance clock to nextCycleDate.AddDays(-1) 05:00+07:00 and run JOB-02 again
            timeProvider.SetUtcNow(ToVietnamUtc(expectedNextCycleDate.AddDays(-1), 5, 0, 0));
            await using (var nextCycleScope = factory.Services.CreateAsyncScope())
            {
                await nextCycleScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using var verifyFinalScope = factory.Services.CreateAsyncScope();
            var finalDb = verifyFinalScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var oneTimeCount = await finalDb.Notifications.CountAsync(n => n.ReferenceRecordId == oneTimeExpectedCareId);
            var recurringNotifications = await finalDb.Notifications
                .AsNoTracking()
                .Where(n => n.ReferenceRecordId == recurringExpectedCareId)
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(oneTimeCount, Is.EqualTo(0));
                Assert.That(recurringNotifications, Has.Count.EqualTo(2));
                Assert.That(recurringNotifications.Select(n => n.DeduplicationKey), Is.EquivalentTo([
                    ReminderNotificationFormatter.BuildCareDueDeduplicationKey(recurringExpectedCareId, initialDate),
                    ReminderNotificationFormatter.BuildCareDueDeduplicationKey(recurringExpectedCareId, expectedNextCycleDate)
                ]));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-007: Re-notification after UC-049 AdjustCarePlan reuses the same ExpectedCare.Id with a new ExpectedDate
    [Test]
    public async Task CareDueJob_AfterAdjustCarePlanUpdatesExpectedDateOnSameId_EmitsNewNotification()
    {
        var initialDate = new DateOnly(2026, 11, 25);
        var lastVerifiedDate = initialDate.AddDays(-7); // 2026-11-18
        var adjustedDate = lastVerifiedDate.AddDays(11); // 2026-11-29 (> initialDate.AddDays(2))
        var timeProvider = new FakeTimeProvider(ToVietnamUtc(initialDate.AddDays(-1), 5, 0, 0));

        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);

            Guid seasonId;
            Guid careActionId;
            Guid expectedCareId;

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    owner.UserId,
                    startDate: initialDate.AddDays(-20),
                    expectedReviewDate: initialDate.AddDays(30),
                    careActions: [("Recurring Fertilize", CareActionRecurrence.Recurring, 7, null)],
                    expectedCareDatesOverride: [initialDate]);

                seasonId = context.Season.Id;
                careActionId = context.CareActions[0].Id;
                expectedCareId = context.ExpectedCares[0].Id;
                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(seasonId);

                // Seed prior verified task so UC-049 interval adjustment recalculates NextDate = lastVerifiedDate + 11 = 2026-11-29
                context.ExpectedCares[0].UpdateDate(lastVerifiedDate);
                var priorTaskResult = CareTask.CreateRoutine(
                    context.Orchard.Id,
                    seasonId,
                    context.ActiveStage.Id,
                    CareTaskTargetScope.Zone,
                    lastVerifiedDate,
                    expectedCareId: expectedCareId,
                    expectedCare: context.ExpectedCares[0],
                    cropSeason: context.Season,
                    cropSeasonStage: context.ActiveStage,
                    targetZoneId: context.Zone.Id,
                    targetZone: context.Zone,
                    cycleIntervalDays: 7);
                Assert.That(priorTaskResult.IsSuccess, Is.True, priorTaskResult.Error.Code);
                var priorTask = priorTaskResult.Value;
                var verifiedUtc = ToVietnamUtc(lastVerifiedDate, 10, 0, 0);
                priorTask.Start(verifiedUtc.AddHours(-2));
                priorTask.ReportCompletion(verifiedUtc.AddMinutes(-15), [Guid.NewGuid()], "Cycle 0 completed");
                priorTask.Verify(owner.UserId, owner.UserId, verifiedUtc, actualVerifiedDate: lastVerifiedDate);
                context.ExpectedCares[0].UpdateDate(initialDate);

                db.CareTasks.Add(priorTask);
                await db.SaveChangesAsync();
            }

            // Step 1: Notify initialDate on 2026-11-24
            await using (var initialRunScope = factory.Services.CreateAsyncScope())
            {
                await initialRunScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            // Step 2: Advance to initialDate and apply UC-049 adjustment on same ExpectedCare.Id
            timeProvider.SetUtcNow(ToVietnamUtc(initialDate, 8, 0, 0));
            await using (var adjustScope = factory.Services.CreateAsyncScope())
            {
                var db = adjustScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var season = await db.CropSeasons
                    .Include(s => s.BaselineLifecycle!)
                    .ThenInclude(bl => bl.Stages)
                    .ThenInclude(ls => ls.SeasonalStages)
                    .ThenInclude(ss => ss.CareActions)
                    .Include(s => s.CarePlan!)
                    .ThenInclude(cp => cp.Adjustments)
                    .Include(s => s.Stages)
                    .ThenInclude(st => st.ExpectedCares)
                    .ThenInclude(ec => ec.CareAction)
                    .SingleAsync(s => s.Id == seasonId);

                var adjResult = season.AdjustCarePlan(
                    careActionId,
                    "Recurring 7 days",
                    "Extend cycle interval to 11 days",
                    "Prolonged rain delays fertilization",
                    effectiveDate: initialDate,
                    newCycleIntervalDays: 11,
                    lastTaskVerifiedDate: lastVerifiedDate,
                    asOfDate: initialDate);

                Assert.That(adjResult.IsSuccess, Is.True);
                db.Entry(adjResult.Value).State = EntityState.Added;
                await db.SaveChangesAsync();
            }

            // Step 3: Advance to adjustedDate - 1 and run JOB-02
            timeProvider.SetUtcNow(ToVietnamUtc(adjustedDate.AddDays(-1), 5, 0, 0));
            await using (var adjustedRunScope = factory.Services.CreateAsyncScope())
            {
                await adjustedRunScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notifications = await verifyDb.Notifications
                .AsNoTracking()
                .Where(n => n.ReferenceRecordId == expectedCareId)
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(notifications, Has.Count.EqualTo(2));
                Assert.That(notifications.Select(n => n.DeduplicationKey), Is.EquivalentTo([
                    ReminderNotificationFormatter.BuildCareDueDeduplicationKey(expectedCareId, initialDate),
                    ReminderNotificationFormatter.BuildCareDueDeduplicationKey(expectedCareId, adjustedDate)
                ]));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-008: JOB-03 suppression and fresh re-notification across UC-050 StageReviewDecision.Keep
    [Test]
    public async Task StageReviewJob_AcrossKeepDecision_SuppressesStaleDateAndNotifiesAtNextReviewDate()
    {
        var initialDate = new DateOnly(2026, 11, 25);
        var nextCycleDate = initialDate.AddDays(10);
        var timeProvider = new FakeTimeProvider(ToVietnamUtc(initialDate, 5, 0, 0));

        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);

            Guid seasonId;
            Guid stageId;
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    owner.UserId,
                    startDate: initialDate.AddDays(-20),
                    expectedReviewDate: initialDate,
                    careActions: [("Canopy Care", CareActionRecurrence.OneTime, null, "Initial")],
                    expectedCareDatesOverride: [initialDate.AddDays(20)]);

                seasonId = context.Season.Id;
                stageId = context.ActiveStage.Id;
                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(seasonId);
            }

            // Step 1: Notify initialDate
            await using (var firstRunScope = factory.Services.CreateAsyncScope())
            {
                await firstRunScope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            // Step 2: Record UC-050 Keep review with NextReviewDate = initialDate + 10 while ExpectedReviewDate stays initialDate
            await using (var keepScope = factory.Services.CreateAsyncScope())
            {
                var db = keepScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var season = await db.CropSeasons
                    .Include(s => s.Stages)
                    .ThenInclude(st => st.Reviews)
                    .SingleAsync(s => s.Id == seasonId);

                var reviewResult = season.ReviewStageTransition(
                    stageId,
                    initialDate,
                    "Flowers need extra days before transition.",
                    StageReviewDecision.Keep,
                    "Extend flowering review window",
                    nextCycleDate,
                    allTasksFinishedOrCancelled: true);

                Assert.That(reviewResult.IsSuccess, Is.True);
                db.Entry(reviewResult.Value).State = EntityState.Added;
                await db.SaveChangesAsync();
            }

            // Step 3: Run on initialDate + 3 -> 0 new notifications (does not regress to old ExpectedReviewDate)
            timeProvider.SetUtcNow(ToVietnamUtc(initialDate.AddDays(3), 5, 0, 0));
            await using (var midRunScope = factory.Services.CreateAsyncScope())
            {
                await midRunScope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using (var midVerifyScope = factory.Services.CreateAsyncScope())
            {
                var verifyDb = midVerifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var countMid = await verifyDb.Notifications.CountAsync(n => n.UserId == owner.UserId && n.ReferenceRecordId == seasonId);
                Assert.That(countMid, Is.EqualTo(1));
            }

            // Step 4: Advance to nextCycleDate -> emits second notification keyed to nextCycleDate
            timeProvider.SetUtcNow(ToVietnamUtc(nextCycleDate, 5, 0, 0));
            await using (var nextRunScope = factory.Services.CreateAsyncScope())
            {
                await nextRunScope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using var verifyFinalScope = factory.Services.CreateAsyncScope();
            var finalDb = verifyFinalScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notifications = await finalDb.Notifications
                .AsNoTracking()
                .Where(n => n.UserId == owner.UserId && n.ReferenceRecordId == seasonId)
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(notifications, Has.Count.EqualTo(2));
                Assert.That(notifications.Select(n => n.DeduplicationKey), Is.EquivalentTo([
                    ReminderNotificationFormatter.BuildStageReviewDeduplicationKey(stageId, initialDate),
                    ReminderNotificationFormatter.BuildStageReviewDeduplicationKey(stageId, nextCycleDate)
                ]));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-009: SQL eligibility exclusions for inactive orchard, deactivated/deleted owner, closed season, NotStarted/Closed stage
    [Test]
    public async Task ReminderJobs_SqlEligibilityExclusions_EmitZeroNotificationsAcrossAllIneligibleDatasets()
    {
        var todayVn = new DateOnly(2026, 11, 25);
        var utcRun = ToVietnamUtc(todayVn, 5, 0, 0);
        var timeProvider = new FakeTimeProvider(utcRun);

        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var activeOwner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(activeOwner.UserId);

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                // (1) Inactive orchard
                var inactiveOrchardCtx = await SeedSeasonGraphAsync(
                    db,
                    activeOwner.UserId,
                    startDate: todayVn.AddDays(-15),
                    expectedReviewDate: todayVn,
                    careActions: [("Action 1", CareActionRecurrence.OneTime, null, "M1")],
                    expectedCareDatesOverride: [todayVn.AddDays(1)]);
                inactiveOrchardCtx.Orchard.Deactivate("Closed test orchard");
                seededOrchardIds.Add(inactiveOrchardCtx.Orchard.Id);
                seededSeasonIds.Add(inactiveOrchardCtx.Season.Id);

                // (2) Deactivated owner (GBR-08)
                var deactivatedOwner = User.Create(
                    $"deact_{Guid.NewGuid():N}"[..20],
                    $"deact_{Guid.NewGuid():N}@test.local",
                    "HashedPass!123",
                    "Deactivated Owner");
                deactivatedOwner.Deactivate(utcRun.AddDays(-1));
                db.Users.Add(deactivatedOwner);
                await db.SaveChangesAsync();
                seededOwnerIds.Add(deactivatedOwner.Id);

                var deactivatedOwnerCtx = await SeedSeasonGraphAsync(
                    db,
                    deactivatedOwner.Id,
                    startDate: todayVn.AddDays(-15),
                    expectedReviewDate: todayVn,
                    careActions: [("Action 2", CareActionRecurrence.OneTime, null, "M2")],
                    expectedCareDatesOverride: [todayVn.AddDays(1)]);
                seededOrchardIds.Add(deactivatedOwnerCtx.Orchard.Id);
                seededSeasonIds.Add(deactivatedOwnerCtx.Season.Id);

                // (3) Soft-deleted owner (GBR-11)
                var deletedOwner = User.Create(
                    $"del_{Guid.NewGuid():N}"[..20],
                    $"del_{Guid.NewGuid():N}@test.local",
                    "HashedPass!123",
                    "Deleted Owner");
                deletedOwner.SoftDelete(activeOwner.UserId, utcRun.AddDays(-1));
                db.Users.Add(deletedOwner);
                await db.SaveChangesAsync();
                seededOwnerIds.Add(deletedOwner.Id);

                var deletedOwnerCtx = await SeedSeasonGraphAsync(
                    db,
                    deletedOwner.Id,
                    startDate: todayVn.AddDays(-15),
                    expectedReviewDate: todayVn,
                    careActions: [("Action 3", CareActionRecurrence.OneTime, null, "M3")],
                    expectedCareDatesOverride: [todayVn.AddDays(1)]);
                seededOrchardIds.Add(deletedOwnerCtx.Orchard.Id);
                seededSeasonIds.Add(deletedOwnerCtx.Season.Id);

                // (4) Closed crop season
                var closedSeasonOwner = User.Create(
                    $"cls_{Guid.NewGuid():N}"[..20],
                    $"cls_{Guid.NewGuid():N}@test.local",
                    "HashedPass!123",
                    "Closed Season Owner");
                db.Users.Add(closedSeasonOwner);
                await db.SaveChangesAsync();
                seededOwnerIds.Add(closedSeasonOwner.Id);

                var closedSeasonCtx = await SeedSeasonGraphAsync(
                    db,
                    closedSeasonOwner.Id,
                    startDate: todayVn.AddDays(-20),
                    expectedReviewDate: todayVn,
                    careActions: [("Action 4", CareActionRecurrence.OneTime, null, "M4")],
                    expectedCareDatesOverride: [todayVn.AddDays(1)]);
                closedSeasonCtx.Season.CloseSeason(todayVn.AddDays(-1), allTasksFinishedOrCancelled: true);
                seededOrchardIds.Add(closedSeasonCtx.Orchard.Id);
                seededSeasonIds.Add(closedSeasonCtx.Season.Id);

                // (5) Non-active stages: second NotStarted stage + Closed stage
                var stageStatusesOwner = User.Create(
                    $"stg_{Guid.NewGuid():N}"[..20],
                    $"stg_{Guid.NewGuid():N}@test.local",
                    "HashedPass!123",
                    "Stage Statuses Owner");
                db.Users.Add(stageStatusesOwner);
                await db.SaveChangesAsync();
                seededOwnerIds.Add(stageStatusesOwner.Id);

                var stageStatusesCtx = await SeedSeasonGraphAsync(
                    db,
                    stageStatusesOwner.Id,
                    startDate: todayVn.AddDays(-20),
                    expectedReviewDate: todayVn,
                    careActions: [("Action 5", CareActionRecurrence.OneTime, null, "M5")],
                    expectedCareDatesOverride: [todayVn.AddDays(1)],
                    includeSecondNotStartedStage: true,
                    secondStageReviewDate: todayVn,
                    secondStageCareDate: todayVn.AddDays(1));
                db.Entry(stageStatusesCtx.ActiveStage).Property(s => s.Status).CurrentValue = CropSeasonStageStatus.Closed;
                seededOrchardIds.Add(stageStatusesCtx.Orchard.Id);
                seededSeasonIds.Add(stageStatusesCtx.Season.Id);

                await db.SaveChangesAsync();
            }

            await using (var jobScope = factory.Services.CreateAsyncScope())
            {
                await jobScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
                await jobScope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var leakedNotifications = await verifyDb.Notifications
                .AsNoTracking()
                .Where(n => seededOwnerIds.Contains(n.UserId))
                .ToListAsync();

            Assert.That(leakedNotifications, Is.Empty);
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-010: Concurrent multi-worker execution and SQL UQ_Notifications_DeduplicationKey (2601/2627) race protection
    [Test]
    public async Task CareDueJob_ConcurrentWorkersWithInsertBarrier_HandleUniqueConflictIdempotentlyAndPersistOncePerItem()
    {
        var isolatedDate = new DateOnly(2045, 6, 15);
        var dueDate = isolatedDate.AddDays(1);
        var timeProvider = new FakeTimeProvider(ToVietnamUtc(isolatedDate, 5, 0, 0));

        using var barrier = new Barrier(2);
        var interceptor = new InsertRaceBarrierInterceptor(barrier);

        using var baseFactory = CreateTimeAwareFactory(timeProvider);
        using var factory = baseFactory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(interceptor);
                services.RemoveAll<ICareDueReminderCoordinationLock>();
                services.AddSingleton<ICareDueReminderCoordinationLock>(new FallbackCareDueLock());
            }));

        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, baseFactory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);

            Guid item1Id;
            Guid item2Id;
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    owner.UserId,
                    startDate: isolatedDate.AddDays(-10),
                    expectedReviewDate: isolatedDate.AddDays(15),
                    careActions:
                    [
                        ("Race Item 1", CareActionRecurrence.OneTime, null, "R1"),
                        ("Race Item 2", CareActionRecurrence.OneTime, null, "R2")
                    ],
                    expectedCareDatesOverride: [dueDate, dueDate]);

                item1Id = context.ExpectedCares[0].Id;
                item2Id = context.ExpectedCares[1].Id;
                interceptor.TargetDeduplicationKey = ReminderNotificationFormatter.BuildCareDueDeduplicationKey(item1Id, dueDate);

                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(context.Season.Id);
            }

            async Task<ReminderCycleResult> RunWorkerAsync()
            {
                var lockService = factory.Services.GetRequiredService<ICareDueReminderCoordinationLock>();
                await using var lease = await lockService.TryAcquireAsync(CancellationToken.None);
                Assert.That(lease.ShouldProceed, Is.True);

                await using var scope = factory.Services.CreateAsyncScope();
                var executor = scope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>();
                return await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            var results = await Task.WhenAll(RunWorkerAsync(), RunWorkerAsync());

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notifications = await verifyDb.Notifications
                .AsNoTracking()
                .Where(n => n.UserId == owner.UserId)
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(interceptor.SynchronizedInsertCount, Is.EqualTo(2));
                Assert.That(results.Sum(r => r.FailedCount), Is.EqualTo(0));
                Assert.That(notifications, Has.Count.EqualTo(2));
                Assert.That(notifications.Select(n => n.ReferenceRecordId), Is.EquivalentTo(new Guid?[] { item1Id, item2Id }));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-011: E2E UC-086 list & open compatibility for JOB-02 (ExpectedCare)
    [Test]
    public async Task NotificationsApi_OpenCareDueReminder_ReturnsAvailableExpectedCareAndIsIdempotent()
    {
        var todayVn = new DateOnly(2026, 11, 25);
        var expectedDate = todayVn.AddDays(1);
        var timeProvider = new FakeTimeProvider(ToVietnamUtc(todayVn, 5, 0, 0));

        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

            Guid expectedCareId;
            Guid seasonId;
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    owner.UserId,
                    startDate: todayVn.AddDays(-15),
                    expectedReviewDate: todayVn.AddDays(10),
                    seasonalStageName: "Vegetative",
                    careActions: [("Top Dressing", CareActionRecurrence.OneTime, null, "Basal")],
                    expectedCareDatesOverride: [expectedDate]);

                expectedCareId = context.ExpectedCares[0].Id;
                seasonId = context.Season.Id;
                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(seasonId);
            }

            await using (var jobScope = factory.Services.CreateAsyncScope())
            {
                await jobScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            var listResponse = await client.GetAsync("/api/notifications?isRead=false");
            Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            var page = await listResponse.Content.ReadFromJsonAsync<PaginatedList<NotificationResponse>>(TestJsonOptions.CaseInsensitive);
            var item = page!.Items.Single(n => n.ReferenceRecordId == expectedCareId);

            Assert.Multiple(() =>
            {
                Assert.That(item.EventType, Is.EqualTo(ReminderNotificationFormatter.CareDueEventType));
                Assert.That(item.ReferenceRecordType, Is.EqualTo(RecordTypeWhitelist.ExpectedCare));
                Assert.That(item.IsRead, Is.False);
            });

            var openResponse = await client.PostAsync($"/api/notifications/{item.Id}/open", null);
            Assert.That(openResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            var openResult = await openResponse.Content.ReadFromJsonAsync<OpenNotificationResultResponse>(TestJsonOptions.CaseInsensitive);

            Assert.Multiple(() =>
            {
                Assert.That(openResult, Is.Not.Null);
                Assert.That(openResult!.IsRead, Is.True);
                Assert.That(openResult.TargetAvailability, Is.EqualTo("Available"));
                Assert.That(openResult.Target, Is.Not.Null);
                Assert.That(openResult.Target!.RecordType, Is.EqualTo(RecordTypeWhitelist.ExpectedCare));
                Assert.That(openResult.Target.Status, Is.EqualTo("Pending"));
                Assert.That(openResult.Target.ExpectedCare, Is.Not.Null);
                Assert.That(openResult.Target.ExpectedCare!.CareType, Is.EqualTo("Top Dressing"));
                Assert.That(openResult.Target.ExpectedCare.ExpectedDate, Is.EqualTo(expectedDate));
                Assert.That(openResult.Target.ExpectedCare.StageName, Is.EqualTo("Vegetative"));
                Assert.That(openResult.Target.ExpectedCare.CropSeasonId, Is.EqualTo(seasonId));
            });

            var repeatOpenResponse = await client.PostAsync($"/api/notifications/{item.Id}/open", null);
            Assert.That(repeatOpenResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var repeatResult = await repeatOpenResponse.Content.ReadFromJsonAsync<OpenNotificationResultResponse>(TestJsonOptions.CaseInsensitive);
            Assert.That(repeatResult!.IsRead, Is.True);
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-012: E2E UC-086 list & open compatibility for JOB-03 (CropSeason)
    [Test]
    public async Task NotificationsApi_OpenStageReviewReminder_ReturnsAvailableCropSeasonWithoutUnsupportedType()
    {
        var todayVn = new DateOnly(2026, 11, 25);
        var timeProvider = new FakeTimeProvider(ToVietnamUtc(todayVn, 5, 0, 0));

        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

            Guid seasonId;
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    owner.UserId,
                    startDate: todayVn.AddDays(-20),
                    expectedReviewDate: todayVn,
                    seasonalStageName: "Flowering",
                    careActions: [("Observation", CareActionRecurrence.OneTime, null, "Check")],
                    expectedCareDatesOverride: [todayVn.AddDays(-5)]);

                seasonId = context.Season.Id;
                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(seasonId);
            }

            await using (var jobScope = factory.Services.CreateAsyncScope())
            {
                await jobScope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            var listResponse = await client.GetAsync("/api/notifications");
            Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            var page = await listResponse.Content.ReadFromJsonAsync<PaginatedList<NotificationResponse>>(TestJsonOptions.CaseInsensitive);
            var item = page!.Items.Single(n => n.ReferenceRecordId == seasonId);

            Assert.Multiple(() =>
            {
                Assert.That(item.EventType, Is.EqualTo(ReminderNotificationFormatter.StageReviewEventType));
                Assert.That(item.ReferenceRecordType, Is.EqualTo(RecordTypeWhitelist.CropSeason));
                Assert.That(item.Content, Does.Contain("Flowering"));
                Assert.That(item.Content, Does.Contain("25/11/2026"));
            });

            var openResponse = await client.PostAsync($"/api/notifications/{item.Id}/open", null);
            Assert.That(openResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            var openResult = await openResponse.Content.ReadFromJsonAsync<OpenNotificationResultResponse>(TestJsonOptions.CaseInsensitive);

            Assert.Multiple(() =>
            {
                Assert.That(openResult, Is.Not.Null);
                Assert.That(openResult!.IsRead, Is.True);
                Assert.That(openResult.TargetAvailability, Is.EqualTo("Available"));
                Assert.That(openResult.TargetAvailability, Is.Not.EqualTo("UnsupportedType"));
                Assert.That(openResult.Target, Is.Not.Null);
                Assert.That(openResult.Target!.RecordType, Is.EqualTo(RecordTypeWhitelist.CropSeason));
                Assert.That(openResult.Target.Status, Is.EqualTo(nameof(CropSeasonStatus.Active)));
                Assert.That(openResult.Target.CropSeason, Is.Not.Null);
                Assert.That(openResult.Target.CropSeason!.Id, Is.EqualTo(seasonId));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-013: Multi-tenant and RBAC isolation (foreign OrchardOwner Beta & CooperativeRepresentative)
    [Test]
    public async Task NotificationsApi_ForeignOwnerAndCooperativeRepresentative_CannotListOrOpenAlphaJobNotifications()
    {
        var todayVn = new DateOnly(2026, 11, 25);
        var timeProvider = new FakeTimeProvider(ToVietnamUtc(todayVn, 5, 0, 0));

        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var alphaClient = factory.CreateClient();
            using var betaClient = factory.CreateClient();
            using var coopClient = factory.CreateClient();

            var alpha = await TestAuthHelpers.CreateAndLoginUserAsync(alphaClient, factory, Roles.OrchardOwner);
            var beta = await TestAuthHelpers.CreateAndLoginUserAsync(betaClient, factory, Roles.OrchardOwner);
            var coopRep = await TestAuthHelpers.CreateAndLoginUserAsync(coopClient, factory, Roles.CooperativeRepresentative);

            seededOwnerIds.AddRange([alpha.UserId, beta.UserId, coopRep.UserId]);

            betaClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", beta.Token);
            coopClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopRep.Token);

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    alpha.UserId,
                    startDate: todayVn.AddDays(-20),
                    expectedReviewDate: todayVn,
                    careActions: [("Irrigation", CareActionRecurrence.OneTime, null, "Initial")],
                    expectedCareDatesOverride: [todayVn.AddDays(1)]);

                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(context.Season.Id);
            }

            await using (var jobScope = factory.Services.CreateAsyncScope())
            {
                await jobScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
                await jobScope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            List<Guid> alphaNotificationIds;
            await using (var fetchScope = factory.Services.CreateAsyncScope())
            {
                var db = fetchScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                alphaNotificationIds = await db.Notifications
                    .AsNoTracking()
                    .Where(n => n.UserId == alpha.UserId)
                    .Select(n => n.Id)
                    .ToListAsync();
            }

            Assert.That(alphaNotificationIds, Has.Count.EqualTo(2));

            foreach (var actorClient in new[] { betaClient, coopClient })
            {
                var listResponse = await actorClient.GetAsync("/api/notifications");
                Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                var page = await listResponse.Content.ReadFromJsonAsync<PaginatedList<NotificationResponse>>(TestJsonOptions.CaseInsensitive);
                Assert.That(page!.Metadata.TotalCount, Is.EqualTo(0));
                Assert.That(page.Items, Is.Empty);

                foreach (var alphaNotifId in alphaNotificationIds)
                {
                    var openResponse = await actorClient.PostAsync($"/api/notifications/{alphaNotifId}/open", null);
                    Assert.That(openResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
                }
            }

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var unreadCount = await verifyDb.Notifications
                .AsNoTracking()
                .CountAsync(n => alphaNotificationIds.Contains(n.Id) && !n.IsRead);

            Assert.That(unreadCount, Is.EqualTo(2));
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-014: Per-item SQL fault tolerance, non-starvation, and PII-free log hygiene
    [Test]
    public async Task CareDueJob_WhenFirstOrchardInsertFaults_RollsBackItem1PersistsRestAndLogsWithoutPiiOrSecrets()
    {
        var todayVn = new DateOnly(2026, 11, 25);
        var dueDate = todayVn.AddDays(1);
        var timeProvider = new FakeTimeProvider(ToVietnamUtc(todayVn, 5, 0, 0));

        const string piiOwnerName = "Nguyen Van SensitivePII";
        var piiEmail = $"sensitive_pii_owner_{Guid.NewGuid():N}@example.com";
        var piiPhone = $"09{Random.Shared.Next(10000000, 99999999):D8}";
        const string rawFaultSecret = "Server=secret.sql.internal;Password=UltraSecretSqlPwd!";

        var interceptor = new SingleKeyFaultingInterceptor(rawFaultSecret);
        var logSink = new ConcurrentQueue<string>();
        var loggerProvider = new CapturingLoggerProvider(logSink);

        using var factory = CreateTimeAwareFactory(timeProvider)
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(interceptor);
                services.AddSingleton<ILoggerProvider>(loggerProvider);
                services.AddSingleton<ILogEventSink>(loggerProvider);
            }));

        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            Guid failingExpectedCareId;
            Guid healthyId2;
            Guid healthyId3;

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                var owner1 = User.Create(
                    $"pii1_{Guid.NewGuid():N}"[..20],
                    piiEmail,
                    "HashedPass!123",
                    piiOwnerName,
                    piiPhone);
                var owner2 = User.Create(
                    $"ok2_{Guid.NewGuid():N}"[..20],
                    $"ok2_{Guid.NewGuid():N}@test.local",
                    "HashedPass!123",
                    "Healthy Owner Two");
                var owner3 = User.Create(
                    $"ok3_{Guid.NewGuid():N}"[..20],
                    $"ok3_{Guid.NewGuid():N}@test.local",
                    "HashedPass!123",
                    "Healthy Owner Three");
                await db.Users.AddRangeAsync(owner1, owner2, owner3);
                await db.SaveChangesAsync();
                seededOwnerIds.AddRange([owner1.Id, owner2.Id, owner3.Id]);

                var ctx1 = await SeedSeasonGraphAsync(
                    db,
                    owner1.Id,
                    startDate: todayVn.AddDays(-15),
                    expectedReviewDate: todayVn.AddDays(20),
                    careActions: [("Faulting Care", CareActionRecurrence.OneTime, null, "F1")],
                    expectedCareDatesOverride: [dueDate]);
                var ctx2 = await SeedSeasonGraphAsync(
                    db,
                    owner2.Id,
                    startDate: todayVn.AddDays(-15),
                    expectedReviewDate: todayVn.AddDays(20),
                    careActions: [("Healthy Care 2", CareActionRecurrence.OneTime, null, "H2")],
                    expectedCareDatesOverride: [dueDate]);
                var ctx3 = await SeedSeasonGraphAsync(
                    db,
                    owner3.Id,
                    startDate: todayVn.AddDays(-15),
                    expectedReviewDate: todayVn.AddDays(20),
                    careActions: [("Healthy Care 3", CareActionRecurrence.OneTime, null, "H3")],
                    expectedCareDatesOverride: [dueDate]);

                seededOrchardIds.AddRange([ctx1.Orchard.Id, ctx2.Orchard.Id, ctx3.Orchard.Id]);
                seededSeasonIds.AddRange([ctx1.Season.Id, ctx2.Season.Id, ctx3.Season.Id]);

                failingExpectedCareId = ctx1.ExpectedCares[0].Id;
                healthyId2 = ctx2.ExpectedCares[0].Id;
                healthyId3 = ctx3.ExpectedCares[0].Id;

                interceptor.FailingDeduplicationKey =
                    ReminderNotificationFormatter.BuildCareDueDeduplicationKey(failingExpectedCareId, dueDate);
            }

            await using (var jobScope = factory.Services.CreateAsyncScope())
            {
                var executor = jobScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>();
                var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
                Assert.That(result.FailedCount, Is.EqualTo(1));
            }

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var saved = await verifyDb.Notifications
                .AsNoTracking()
                .Where(n => seededOwnerIds.Contains(n.UserId))
                .ToListAsync();

            var capturedLogs = logSink.ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(saved, Has.Count.EqualTo(2));
                Assert.That(saved.Select(n => n.ReferenceRecordId), Is.EquivalentTo(new Guid?[] { healthyId2, healthyId3 }));
                Assert.That(capturedLogs.Any(m => m.Contains(failingExpectedCareId.ToString(), StringComparison.OrdinalIgnoreCase)), Is.True);
                Assert.That(capturedLogs.All(m => !m.Contains(piiOwnerName, StringComparison.Ordinal)), Is.True);
                Assert.That(capturedLogs.All(m => !m.Contains(piiEmail, StringComparison.Ordinal)), Is.True);
                Assert.That(capturedLogs.All(m => !m.Contains(piiPhone, StringComparison.Ordinal)), Is.True);
                Assert.That(capturedLogs.All(m => !m.Contains(rawFaultSecret, StringComparison.Ordinal)), Is.True);
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-015: Multi-batch keyset cursor pagination (BatchSize = 5, MaxNotificationsPerCycle = 7 across 12 items)
    [Test]
    public async Task CareDueJob_MultiBatchKeysetPagination_ProcessesEntireBacklogWithoutSkippingOrDuplicating()
    {
        var isolatedDate = new DateOnly(2046, 7, 15);
        var dueDate = isolatedDate.AddDays(1);
        var timeProvider = new FakeTimeProvider(ToVietnamUtc(isolatedDate, 5, 0, 0));

        using var baseFactory = CreateTimeAwareFactory(timeProvider);
        using var factory = baseFactory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.Configure<ReminderJobsOptions>(opts =>
            {
                opts.BatchSize = 5;
                opts.MaxNotificationsPerCycle = 7;
                opts.MaxCycleRunTime = TimeSpan.FromMinutes(5);
            });
        }));

        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, baseFactory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);

            var seededCareIds = new List<Guid>();
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                for (var i = 0; i < 12; i++)
                {
                    var context = await SeedSeasonGraphAsync(
                        db,
                        owner.UserId,
                        startDate: isolatedDate.AddDays(-10),
                        expectedReviewDate: isolatedDate.AddDays(20),
                        careActions: [($"Batch Care {i + 1}", CareActionRecurrence.OneTime, null, $"M{i + 1}")],
                        expectedCareDatesOverride: [dueDate]);

                    seededOrchardIds.Add(context.Orchard.Id);
                    seededSeasonIds.Add(context.Season.Id);
                    seededCareIds.Add(context.ExpectedCares[0].Id);
                }
            }

            ReminderCycleResult cycle1;
            ReminderCycleResult cycle2;
            ReminderCycleResult cycle3;

            await using (var scope1 = factory.Services.CreateAsyncScope())
            {
                cycle1 = await scope1.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using (var scope2 = factory.Services.CreateAsyncScope())
            {
                cycle2 = await scope2.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(cycle1.NextCursorId, CancellationToken.None);
            }

            await using (var scope3 = factory.Services.CreateAsyncScope())
            {
                cycle3 = await scope3.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(cycle2.NextCursorId, CancellationToken.None);
            }

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notifications = await verifyDb.Notifications
                .AsNoTracking()
                .Where(n => n.UserId == owner.UserId)
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(cycle1.CreatedCount, Is.EqualTo(7));
                Assert.That(cycle1.ContinuationPending, Is.True);
                Assert.That(cycle1.NextCursorId, Is.Not.EqualTo(Guid.Empty));

                Assert.That(cycle2.CreatedCount, Is.EqualTo(5));
                Assert.That(cycle2.ContinuationPending, Is.False);
                Assert.That(cycle2.NextCursorId, Is.EqualTo(Guid.Empty));

                Assert.That(cycle3.CreatedCount, Is.EqualTo(0));
                Assert.That(notifications, Has.Count.EqualTo(12));
                Assert.That(notifications.Select(n => n.ReferenceRecordId), Is.EquivalentTo(seededCareIds.Cast<Guid?>()));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-016: Real Redis coordination lock mutual exclusion, Lua release ownership protection, and unavailable-Redis fallback
    [Test]
    public async Task RedisCoordinationLocks_WithLiveRedisAndUnavailableFallback_EnforceMutualExclusionAndOwnership()
    {
        var keyPrefix = $"test:rmj:{Guid.NewGuid():N}:";
        var expectedLockKey = keyPrefix + RedisCareDueReminderCoordinationLock.LockKeySuffix;

        using (var redisFactory = new CustomWebApplicationFactory(redisKeyPrefix: keyPrefix))
        {
            var lockService = redisFactory.Services.GetRequiredService<ICareDueReminderCoordinationLock>();
            var multiplexer = redisFactory.Services.GetRequiredService<IConnectionMultiplexer>();
            var redisDb = multiplexer.GetDatabase();

            var worker1Lease = await lockService.TryAcquireAsync(CancellationToken.None);
            var worker2Lease = await lockService.TryAcquireAsync(CancellationToken.None);

            try
            {
                var heldValue = await redisDb.StringGetAsync(expectedLockKey);

                Assert.Multiple(() =>
                {
                    Assert.That(worker1Lease.ShouldProceed, Is.True);
                    Assert.That(worker1Lease.IsAcquired, Is.True);
                    Assert.That(worker2Lease.ShouldProceed, Is.False);
                    Assert.That(heldValue.HasValue, Is.True);
                });

                // Overwrite Redis key with a foreign token before disposing Worker 1 -> Lua check must NOT delete foreign token
                await redisDb.StringSetAsync(expectedLockKey, "foreign-holder-token", TimeSpan.FromMinutes(1));
                await worker1Lease.DisposeAsync();

                var valueAfterDispose = await redisDb.StringGetAsync(expectedLockKey);
                Assert.That((string?)valueAfterDispose, Is.EqualTo("foreign-holder-token"));
            }
            finally
            {
                await worker2Lease.DisposeAsync();
                await worker1Lease.DisposeAsync();
                await redisDb.KeyDeleteAsync(expectedLockKey);
            }
        }

        // Unavailable Redis port -> FallbackProceed executes against SQL Server while UQ_Notifications_DeduplicationKey prevents duplicates
        var todayVn = new DateOnly(2026, 11, 25);
        var timeProvider = new FakeTimeProvider(ToVietnamUtc(todayVn, 5, 0, 0));

        using var baseFallbackFactory = new CustomWebApplicationFactory(
            redisKeyPrefix: keyPrefix,
            timeProvider: timeProvider);
        using var fallbackFactory = baseFallbackFactory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IConnectionMultiplexer>();
            s.AddSingleton<IConnectionMultiplexer>(_ =>
                ConnectionMultiplexer.Connect("127.0.0.1:1,abortConnect=false,connectTimeout=200,syncTimeout=200"));
        }));

        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            var unique = Guid.NewGuid().ToString("N")[..8];
            var ownerId = await TestAuthHelpers.SeedUserAsync(
                fallbackFactory,
                $"user_{unique}",
                $"user_{unique}@hqscare.com",
                "StrongPassword123!",
                role: Roles.OrchardOwner);
            seededOwnerIds.Add(ownerId);

            await using (var seedScope = fallbackFactory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    ownerId,
                    startDate: todayVn.AddDays(-15),
                    expectedReviewDate: todayVn.AddDays(15),
                    careActions: [("Fallback Check", CareActionRecurrence.OneTime, null, "FB")],
                    expectedCareDatesOverride: [todayVn.AddDays(1)]);

                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(context.Season.Id);
            }

            var unavailableLock = fallbackFactory.Services.GetRequiredService<ICareDueReminderCoordinationLock>();
            await using var fallbackLease = await unavailableLock.TryAcquireAsync(CancellationToken.None);

            Assert.Multiple(() =>
            {
                Assert.That(fallbackLease.ShouldProceed, Is.True);
                Assert.That(fallbackLease.IsAcquired, Is.False);
            });

            for (var i = 0; i < 2; i++)
            {
                await using var cycleScope = fallbackFactory.Services.CreateAsyncScope();
                await cycleScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using var verifyScope = fallbackFactory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notificationCount = await verifyDb.Notifications.CountAsync(n => n.UserId == ownerId);
            Assert.That(notificationCount, Is.EqualTo(1));
        }
        finally
        {
            await CleanupSeededDataAsync(fallbackFactory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    // IT-RMJ-017: Filtered unique index UQ_Notifications_DeduplicationKey allows multiple NULL rows and rejects duplicate non-null key
    [Test]
    public async Task NotificationsTable_FilteredUniqueIndex_PermitsMultipleNullKeysAndRejectsDuplicateNonNullKey()
    {
        using var factory = new CustomWebApplicationFactory();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);

            var sharedDedupKey = $"JOB02:CareDue:{Guid.NewGuid():N}:2026-11-25";
            var nowUtc = DateTimeOffset.UtcNow;

            await using (var scope1 = factory.Services.CreateAsyncScope())
            {
                var db = scope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                await db.Notifications.AddRangeAsync(
                    Notification.Create(owner.UserId, "TaskDue", "Ad-hoc notice 1", nowUtc, RecordTypeWhitelist.ExpectedCare, Guid.NewGuid()),
                    Notification.Create(owner.UserId, "TaskDue", "Ad-hoc notice 2", nowUtc, RecordTypeWhitelist.ExpectedCare, Guid.NewGuid(), null),
                    Notification.Create(owner.UserId, "SeasonStarted", "Ad-hoc notice 3", nowUtc, RecordTypeWhitelist.CropSeason, Guid.NewGuid(), null),
                    Notification.Create(owner.UserId, ReminderNotificationFormatter.CareDueEventType, "Job notice 1", nowUtc, RecordTypeWhitelist.ExpectedCare, Guid.NewGuid(), sharedDedupKey));
                await db.SaveChangesAsync();
            }

            await using var scope2 = factory.Services.CreateAsyncScope();
            var db2 = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db2.Notifications.Add(Notification.Create(
                owner.UserId,
                ReminderNotificationFormatter.CareDueEventType,
                "Duplicate key attempt",
                nowUtc,
                RecordTypeWhitelist.ExpectedCare,
                Guid.NewGuid(),
                sharedDedupKey));

            var ex = Assert.ThrowsAsync<DbUpdateException>(async () => await db2.SaveChangesAsync());
            var sqlEx = ex?.InnerException as SqlException;

            Assert.Multiple(() =>
            {
                Assert.That(sqlEx, Is.Not.Null);
                Assert.That(sqlEx!.Number, Is.AnyOf(2601, 2627));
                Assert.That(sqlEx.Message, Does.Contain("UQ_Notifications_DeduplicationKey"));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, [], []);
        }
    }

    // IT-RMJ-018: DI wiring (EnableReminderJobs default false vs true), startup cycle via IServiceScopeFactory, and graceful shutdown
    [Test]
    public async Task HostWiring_DefaultSuppressedAndWhenEnabledExecutesStartupCycleAndShutsDownGracefully()
    {
        using (var defaultFactory = new CustomWebApplicationFactory())
        {
            var hostedTypes = defaultFactory.Services.GetServices<IHostedService>()
                .Select(s => s.GetType())
                .ToList();

            Assert.Multiple(() =>
            {
                Assert.That(hostedTypes, Does.Not.Contain(typeof(CareDueReminderJob)));
                Assert.That(hostedTypes, Does.Not.Contain(typeof(StageReviewReminderJob)));
            });
        }

        var delaySignals = 0;
        var bothIdleTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fakeTime = new FakeTimeProvider(ToVietnamUtc(new DateOnly(2026, 11, 25), 5, 0, 0));
        var observableTime = new IntegrationObservableTimeProvider(fakeTime, delay =>
        {
            if (delay > TimeSpan.Zero && Interlocked.Increment(ref delaySignals) >= 2)
            {
                bothIdleTcs.TrySetResult();
            }
        });

        using var baseEnabledFactory = new CustomWebApplicationFactory(
            redisKeyPrefix: $"test:rmj:wiring:{Guid.NewGuid():N}:",
            timeProvider: observableTime,
            enableReminderJobs: true);
        var enabledFactory = baseEnabledFactory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IConnectionMultiplexer>();
            s.AddSingleton<IConnectionMultiplexer>(_ =>
                ConnectionMultiplexer.Connect("127.0.0.1:1,abortConnect=false,connectTimeout=200,syncTimeout=200"));
        }));

        var disposedGracefully = false;
        try
        {
            var enabledHostedTypes = enabledFactory.Services.GetServices<IHostedService>()
                .Select(s => s.GetType())
                .ToList();

            Assert.Multiple(() =>
            {
                Assert.That(enabledHostedTypes, Does.Contain(typeof(CareDueReminderJob)));
                Assert.That(enabledHostedTypes, Does.Contain(typeof(StageReviewReminderJob)));
            });

            await bothIdleTcs.Task.WaitAsync(TimeSpan.FromSeconds(10));

            // Disposing factory cancels IHostApplicationLifetime / BackgroundService stoppingToken gracefully
            Assert.DoesNotThrowAsync(async () =>
            {
                await enabledFactory.DisposeAsync();
                disposedGracefully = true;
            });
        }
        finally
        {
            if (!disposedGracefully)
            {
                await enabledFactory.DisposeAsync();
            }
        }
    }

    // IT-RMJ-019: OneTime post-verification re-notification after UC-049 CarePlanAdjustment (AppliedAt > VerifiedAt)
    [Test]
    [Category("SequentialPr49Adjustment")]
    public async Task CareDueJob_OneTimeVerifiedThenAdjustedLater_ReNotifiesOnlyAfterAppliedAtExceedsVerifiedAt()
    {
        var initialDate = new DateOnly(2026, 11, 25);
        var verifiedDate = initialDate.AddDays(-2); // 2026-11-23
        var adjustedDate = initialDate.AddDays(5);  // 2026-11-30 (> initialDate.AddDays(3))
        var timeProvider = new FakeTimeProvider(ToVietnamUtc(initialDate.AddDays(-1), 5, 0, 0));

        using var factory = CreateTimeAwareFactory(timeProvider);
        var seededOrchardIds = new List<Guid>();
        var seededSeasonIds = new List<Guid>();
        var seededOwnerIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            seededOwnerIds.Add(owner.UserId);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

            Guid seasonId;
            Guid careActionId;
            Guid expectedCareId;
            byte[] seasonRowVersion;
            var verifiedUtc = ToVietnamUtc(verifiedDate, 9, 0, 0);

            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var context = await SeedSeasonGraphAsync(
                    db,
                    owner.UserId,
                    startDate: initialDate.AddDays(-15),
                    expectedReviewDate: initialDate.AddDays(30),
                    careActions: [("OneTime Graft", CareActionRecurrence.OneTime, null, "Graft")],
                    expectedCareDatesOverride: [initialDate]);

                seasonId = context.Season.Id;
                careActionId = context.CareActions[0].Id;
                expectedCareId = context.ExpectedCares[0].Id;
                seededOrchardIds.Add(context.Orchard.Id);
                seededSeasonIds.Add(seasonId);

                context.ExpectedCares[0].UpdateDate(verifiedDate);
                var verifiedTaskResult = CareTask.CreateRoutine(
                    context.Orchard.Id,
                    seasonId,
                    context.ActiveStage.Id,
                    CareTaskTargetScope.Zone,
                    verifiedDate,
                    expectedCareId: expectedCareId,
                    expectedCare: context.ExpectedCares[0],
                    cropSeason: context.Season,
                    cropSeasonStage: context.ActiveStage,
                    targetZoneId: context.Zone.Id,
                    targetZone: context.Zone);
                Assert.That(verifiedTaskResult.IsSuccess, Is.True, verifiedTaskResult.Error.Code);
                var verifiedTask = verifiedTaskResult.Value;
                verifiedTask.Start(verifiedUtc.AddHours(-2));
                verifiedTask.ReportCompletion(verifiedUtc.AddMinutes(-15), [Guid.NewGuid()], "Graft verified early");
                verifiedTask.Verify(owner.UserId, owner.UserId, verifiedUtc, actualVerifiedDate: verifiedDate);
                context.ExpectedCares[0].UpdateDate(initialDate);

                db.CareTasks.Add(verifiedTask);
                await db.SaveChangesAsync();

                seasonRowVersion = (await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == seasonId)).RowVersion;
            }

            // Step 1: Run JOB-02 before adjustment -> suppressed (0 notifications)
            await using (var preAdjustScope = factory.Services.CreateAsyncScope())
            {
                await preAdjustScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using (var preCheckScope = factory.Services.CreateAsyncScope())
            {
                var db = preCheckScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                Assert.That(await db.Notifications.CountAsync(n => n.ReferenceRecordId == expectedCareId), Is.EqualTo(0));
            }

            // Step 2: Advance time after VerifiedAt and apply UC-049 OneTime adjustment
            timeProvider.SetUtcNow(ToVietnamUtc(initialDate, 10, 0, 0));
            var refreshLoginResp = await client.PostAsJsonAsync(
                "/api/auth/login",
                new { Identifier = owner.Username, Password = owner.Password });
            Assert.That(refreshLoginResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var refreshedAuth = await refreshLoginResp.Content.ReadFromJsonAsync<AuthResponse>(TestJsonOptions.CaseInsensitive);
            Assert.That(refreshedAuth, Is.Not.Null);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", refreshedAuth!.AccessToken);

            var adjustResponse = await client.PostAsJsonAsync(
                $"/api/crop-seasons/{seasonId}/care-plan/adjustments",
                new
                {
                    careActionId,
                    adjustedRule = "Reschedule OneTime graft to 2026-11-30",
                    reason = "Follow-up grafting pass requested",
                    effectiveDate = initialDate,
                    newCycleIntervalDays = (int?)null,
                    newOneTimeDate = adjustedDate,
                    rowVersion = Convert.ToBase64String(seasonRowVersion)
                });

            Assert.That(adjustResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            // Step 3: Advance to adjustedDate - 1 05:00+07:00 and run JOB-02 -> emits 1 notification
            timeProvider.SetUtcNow(ToVietnamUtc(adjustedDate.AddDays(-1), 5, 0, 0));
            await using (var notifyScope = factory.Services.CreateAsyncScope())
            {
                await notifyScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            // Step 4: Re-run on adjustedDate 05:00+07:00 -> 0 duplicates
            timeProvider.SetUtcNow(ToVietnamUtc(adjustedDate, 5, 0, 0));
            await using (var repeatScope = factory.Services.CreateAsyncScope())
            {
                await repeatScope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>()
                    .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
            }

            await using var verifyScope = factory.Services.CreateAsyncScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notifications = await verifyDb.Notifications
                .AsNoTracking()
                .Where(n => n.ReferenceRecordId == expectedCareId)
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(notifications, Has.Count.EqualTo(1));
                Assert.That(
                    notifications[0].DeduplicationKey,
                    Is.EqualTo(ReminderNotificationFormatter.BuildCareDueDeduplicationKey(expectedCareId, adjustedDate)));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, seededOwnerIds, seededSeasonIds, seededOrchardIds);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task CareDueStore_WithMissingAdjustmentMetadata_ReturnsCandidateWithoutReadingAdjustments(
        bool omitAdjustmentEntity)
    {
        var todayVn = new DateOnly(2027, 4, 19);
        var dueDate = todayVn.AddDays(1);
        var now = ToVietnamUtc(todayVn, 5, 0, 0);
        var clock = new FakeTimeProvider(now);
        var ct = TestContext.CurrentContext.CancellationToken;
        var jobOptions = Options.Create(new ReminderJobsOptions { MaxCatchUpDays = 0 });
        await using var factory = CreateTimeAwareFactory(clock);
        var ownerIds = new List<Guid>();
        var seasonIds = new List<Guid>();
        var orchardIds = new List<Guid>();

        try
        {
            using var client = factory.CreateClient();
            var owner = await TestAuthHelpers.CreateAndLoginUserAsync(client, factory, Roles.OrchardOwner);
            ownerIds.Add(owner.UserId);

            Guid expectedCareId;
            Guid adjustmentId;
            await using (var seedScope = factory.Services.CreateAsyncScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var seeded = await SeedSeasonGraphAsync(db, owner.UserId, todayVn.AddDays(-15), todayVn.AddDays(15),
                    [("Canopy Check", CareActionRecurrence.OneTime, null, "Initial")], [todayVn]);
                seasonIds.Add(seeded.Season.Id);
                orchardIds.Add(seeded.Orchard.Id);
                expectedCareId = seeded.ExpectedCares.Single().Id;

                var adjustment = seeded.Season.AdjustCarePlan(seeded.CareActions.Single().Id,
                    "Original schedule", "Check canopy tomorrow", "Field inspection was rescheduled",
                    todayVn, todayVn, now, newOneTimeDate: dueDate, targetStageId: seeded.ActiveStage.Id);
                Assert.That(adjustment.IsSuccess, Is.True, adjustment.Error.Description);
                Assert.That(adjustment.Value.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
                adjustmentId = adjustment.Value.Id;
                db.CarePlanAdjustments.Add(adjustment.Value);
                await db.SaveChangesAsync(ct);
            }

            await using var readScope = factory.Services.CreateAsyncScope();
            var dbRead = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var standardStore = new EfCareDueReminderStore(dbRead, clock, jobOptions);
            var standardCandidates = await standardStore.GetCandidateBatchAsync(Guid.Empty, 100, ct);
            var standard = standardCandidates.Single(candidate => candidate.ExpectedCareId == expectedCareId);
            Assert.That(standard.Adjustments.Select(adjustment => adjustment.AdjustmentId), Is.EqualTo(new[] { adjustmentId }));

            var sql = new ReminderReadProbe();
            var options = new DbContextOptionsBuilder<ApplicationDbContext>(
                    readScope.ServiceProvider.GetRequiredService<DbContextOptions<ApplicationDbContext>>())
                .AddInterceptors(sql)
                .Options;
            await using ApplicationDbContext compatibilityDb = omitAdjustmentEntity
                ? new MissingAdjustmentEntityDbContext(options)
                : new MissingAdjustmentReceiptDbContext(options);
            var adjustmentMapping = compatibilityDb.Model.FindEntityType(typeof(CarePlanAdjustment));
            Assert.That(adjustmentMapping?.FindProperty(nameof(CarePlanAdjustment.AppliedAt)), Is.Null);
            Assert.That(adjustmentMapping is null, Is.EqualTo(omitAdjustmentEntity));

            var compatibilityStore = new EfCareDueReminderStore(compatibilityDb, clock, jobOptions);
            var compatibleCandidates = await compatibilityStore.GetCandidateBatchAsync(Guid.Empty, 100, ct);
            var compatible = compatibleCandidates.Single(candidate => candidate.ExpectedCareId == expectedCareId);

            Assert.Multiple(() =>
            {
                Assert.That(compatible.Recurrence, Is.EqualTo(CareActionRecurrence.OneTime));
                Assert.That(compatible.ExpectedDate, Is.EqualTo(dueDate));
                Assert.That(compatible.CropSeasonId, Is.EqualTo(standard.CropSeasonId));
                Assert.That(compatible.CareActionId, Is.EqualTo(standard.CareActionId));
                Assert.That(compatible.Adjustments, Is.Empty);
                Assert.That(sql.Commands, Has.Some.Contains("[ExpectedCares]"));
                Assert.That(sql.Commands, Has.Some.Contains("[CareTasks]"));
                Assert.That(sql.Commands, Has.None.Contains("[CarePlanAdjustments]"));
            });
        }
        finally
        {
            await CleanupSeededDataAsync(factory, ownerIds, seasonIds, orchardIds);
        }
    }

    private sealed class MissingAdjustmentEntityDbContext(DbContextOptions<ApplicationDbContext> options)
        : ApplicationDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Ignore<CarePlanAdjustment>();
        }
    }

    private sealed class MissingAdjustmentReceiptDbContext(DbContextOptions<ApplicationDbContext> options)
        : ApplicationDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<CarePlanAdjustment>().Ignore(adjustment => adjustment.AppliedAt);
        }
    }

    private sealed class ReminderReadProbe : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private static DateTimeOffset ToVietnamUtc(DateOnly date, int hour, int minute, int second)
    {
        var vnLocal = date.ToDateTime(new TimeOnly(hour, minute, second));
        var offset = _vietnamTimeZone.GetUtcOffset(vnLocal);
        return new DateTimeOffset(vnLocal, offset).ToUniversalTime();
    }

    private static Polygon CreateTestPolygon()
    {
        return _geometryFactory.CreatePolygon(
        [
            new Coordinate(106.1, 10.1),
            new Coordinate(106.2, 10.1),
            new Coordinate(106.2, 10.2),
            new Coordinate(106.1, 10.2),
            new Coordinate(106.1, 10.1)
        ]);
    }

    private static async Task<SeededSeasonContext> SeedSeasonGraphAsync(
        ApplicationDbContext db,
        Guid ownerId,
        DateOnly startDate,
        DateOnly expectedReviewDate,
        IReadOnlyList<(string CareType, CareActionRecurrence Recurrence, int? CycleDays, string? Milestone)> careActions,
        IReadOnlyList<DateOnly> expectedCareDatesOverride,
        string seasonalStageName = "Flowering",
        bool includeSecondNotStartedStage = false,
        DateOnly? secondStageReviewDate = null,
        DateOnly? secondStageCareDate = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var orchard = db.MemberOrchards.Local.FirstOrDefault(o => o.OwnerId == ownerId)
            ?? await db.MemberOrchards.FirstOrDefaultAsync(o => o.OwnerId == ownerId);
        if (orchard is null)
        {
            orchard = MemberOrchard.Create(
                $"Orchard {suffix}",
                "Tien Giang",
                approximateArea: 5000m,
                contactInformation: "0901234567",
                ownerId: ownerId);
            db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"RMJ_{suffix}".Trim().ToUpperInvariant();
#endif
        }

        var fruitType = FruitType.Create($"Fruit {suffix}");
        var variety = Variety.Create(fruitType.Id, "Cat Hoa Loc");
        var zone = Zone.Create(orchard.Id, $"Zone {suffix}", CreateTestPolygon());
        await db.AddRangeAsync(fruitType, variety, zone);
#if !NAME_KEY_DROP
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{suffix}"[..10]);
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{suffix}"[..10]);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = ($"ZN_{suffix}"[..10]).Trim().ToUpperInvariant();
#endif

        var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, startDate, version: 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Production").Value;
        var sStage = lStage.AddSeasonalStage(10, seasonalStageName).Value;

        var addedCareActions = new List<CareAction>();
        var oneTimeDates = new Dictionary<Guid, DateOnly>();

        for (var i = 0; i < careActions.Count; i++)
        {
            var spec = careActions[i];
            var action = sStage.AddCareAction(spec.CareType, spec.Recurrence, spec.CycleDays, spec.Milestone).Value;
            addedCareActions.Add(action);

            if (spec.Recurrence == CareActionRecurrence.OneTime)
            {
                var otd = expectedCareDatesOverride[i];
                oneTimeDates[action.Id] = otd >= startDate ? otd : startDate;
            }
        }

        SeasonalStage? secondSeasonalStage = null;
        CareAction? secondCareAction = null;
        if (includeSecondNotStartedStage)
        {
            secondSeasonalStage = lStage.AddSeasonalStage(20, "Harvest").Value;
            secondCareAction = secondSeasonalStage.AddCareAction("Pre-Harvest Wash", CareActionRecurrence.Recurring, 7, null).Value;
        }

        db.VarietyLifecycles.Add(lifecycle);
        await db.SaveChangesAsync();

        var reviewDates = new Dictionary<Guid, DateOnly>
        {
            [sStage.Id] = expectedReviewDate >= startDate ? expectedReviewDate : startDate
        };
        if (secondSeasonalStage is not null)
        {
            var rev2 = secondStageReviewDate ?? expectedReviewDate;
            reviewDates[secondSeasonalStage.Id] = rev2 >= startDate ? rev2 : startDate;
        }

        var season = CropSeason.Create(
            zone.Id,
            variety.Id,
            lStage.Id,
            lifecycle.Id,
            sStage.Id,
            $"Season {suffix}",
            startDate,
            baselineLifecycle: lifecycle,
            zone: zone).Value;

        var applyResult = season.ApplyCarePlan(lifecycle, startDate, oneTimeDates, reviewDates);
        Assert.That(applyResult.IsSuccess, Is.True);

        db.CropSeasons.Add(season);
        await db.SaveChangesAsync();

        var activeStage = season.Stages.Single(s => s.StageOrder == 10);
        var orderedExpectedCares = new List<ExpectedCare>();
        for (var i = 0; i < addedCareActions.Count; i++)
        {
            var actionId = addedCareActions[i].Id;
            var expectedCare = activeStage.ExpectedCares.Single(e => e.CareActionId == actionId);
            expectedCare.UpdateDate(expectedCareDatesOverride[i], addedCareActions[i].AllowedToleranceDays);
            orderedExpectedCares.Add(expectedCare);
        }

        if (expectedReviewDate < startDate)
        {
            db.Entry(activeStage).Property(s => s.ExpectedReviewDate).CurrentValue = expectedReviewDate;
        }

        if (secondSeasonalStage is not null)
        {
            var secondStage = season.Stages.Single(s => s.StageOrder == 20);
            if (secondStageReviewDate.HasValue)
            {
                db.Entry(secondStage).Property(s => s.ExpectedReviewDate).CurrentValue = secondStageReviewDate.Value;
            }

            if (secondStageCareDate.HasValue && secondCareAction is not null)
            {
                if (secondStage.ExpectedCares.Count > 0)
                {
                    secondStage.ExpectedCares.First().UpdateDate(secondStageCareDate.Value, secondCareAction.AllowedToleranceDays);
                }
                else
                {
                    var createMethod = typeof(ExpectedCare).GetMethod(
                        "Create",
                        BindingFlags.Static | BindingFlags.NonPublic);
                    Assert.That(createMethod, Is.Not.Null);
                    var notStartedExpectedCare = (ExpectedCare)createMethod!.Invoke(
                        null,
                        [
                            secondStage.Id,
                            secondCareAction.Id,
                            secondStageCareDate.Value,
                            secondCareAction.EnforcementLevel,
                            ownerId,
                            secondCareAction.AllowedToleranceDays
                        ])!;
                    db.ExpectedCares.Add(notStartedExpectedCare);
                }
            }
        }

        await db.SaveChangesAsync();

        return new SeededSeasonContext(
            orchard,
            zone,
            season,
            activeStage,
            orderedExpectedCares,
            addedCareActions);
    }

    private static async Task CleanupSeededDataAsync(
        WebApplicationFactory<Program> factory,
        List<Guid> ownerIds,
        List<Guid> seasonIds,
        List<Guid> orchardIds)
    {
        if (ownerIds.Count == 0 && seasonIds.Count == 0 && orchardIds.Count == 0)
        {
            return;
        }

        await using var cleanupScope = factory.Services.CreateAsyncScope();
        var db = cleanupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        if (ownerIds.Count > 0)
        {
            await db.Notifications
                .Where(n => ownerIds.Contains(n.UserId))
                .ExecuteDeleteAsync();
        }

        if (seasonIds.Count > 0)
        {
            await db.CropSeasons
                .Where(s => seasonIds.Contains(s.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, CropSeasonStatus.Closed));

            await db.CropSeasonStages
                .Where(st => seasonIds.Contains(st.CropSeasonId))
                .ExecuteUpdateAsync(s => s.SetProperty(st => st.Status, CropSeasonStageStatus.Closed));
        }

        if (orchardIds.Count > 0)
        {
            var distinctOrchardIds = orchardIds.Distinct().ToList();
            await db.MemberOrchards
                .Where(o => distinctOrchardIds.Contains(o.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrchardStatus.Inactive));
        }
    }

    private sealed class FallbackCareDueLock : ICareDueReminderCoordinationLock
    {
        public ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken)
            => ValueTask.FromResult(CoordinationLockLease.FallbackProceed());
    }

    private sealed class InsertRaceBarrierInterceptor(Barrier barrier) : DbCommandInterceptor
    {
        private int _arrived;
        public string TargetDeduplicationKey { get; set; } = string.Empty;
        public int SynchronizedInsertCount => Volatile.Read(ref _arrived);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            TrySynchronizeTargetInsert(command, cancellationToken);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            TrySynchronizeTargetInsert(command, cancellationToken);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void TrySynchronizeTargetInsert(DbCommand command, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(TargetDeduplicationKey) ||
                !command.CommandText.Contains("INSERT", StringComparison.OrdinalIgnoreCase) ||
                !command.CommandText.Contains("Notifications", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (ContainsParameterValue(command, TargetDeduplicationKey) &&
                Interlocked.Increment(ref _arrived) <= 2)
            {
                if (!barrier.SignalAndWait(TimeSpan.FromSeconds(10), cancellationToken))
                {
                    throw new TimeoutException("Timed out waiting at INSERT barrier in IT-RMJ-010.");
                }
            }
        }
    }

    private sealed class SingleKeyFaultingInterceptor(string secretFaultMessage) : DbCommandInterceptor
    {
        public string FailingDeduplicationKey { get; set; } = string.Empty;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            ThrowIfTargetInsert(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            ThrowIfTargetInsert(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void ThrowIfTargetInsert(DbCommand command)
        {
            if (!string.IsNullOrEmpty(FailingDeduplicationKey) &&
                command.CommandText.Contains("INSERT", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("Notifications", StringComparison.OrdinalIgnoreCase) &&
                ContainsParameterValue(command, FailingDeduplicationKey))
            {
                throw new TimeoutException(secretFaultMessage);
            }
        }
    }

    private static bool ContainsParameterValue(DbCommand command, string expectedValue)
    {
        foreach (DbParameter parameter in command.Parameters)
        {
            if (parameter.Value is string stringValue &&
                string.Equals(stringValue, expectedValue, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private sealed class CapturingLoggerProvider(ConcurrentQueue<string> messages)
        : ILoggerProvider, ILogEventSink
    {
        public ILogger CreateLogger(string categoryName)
            => new CapturingLogger(messages, categoryName.StartsWith("HQSCare.", StringComparison.Ordinal));

        public void Emit(LogEvent logEvent)
        {
            if (logEvent.Properties.TryGetValue("SourceContext", out var sc) &&
                sc is ScalarValue { Value: string src } &&
                src.StartsWith("HQSCare.", StringComparison.Ordinal))
            {
                messages.Enqueue(logEvent.RenderMessage(CultureInfo.InvariantCulture));
                if (logEvent.Exception is not null)
                {
                    messages.Enqueue(logEvent.Exception.ToString());
                }
            }
        }

        public void Dispose() { }

        private sealed class CapturingLogger(ConcurrentQueue<string> messages, bool capture) : ILogger
        {
            public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (!capture)
                {
                    return;
                }

                messages.Enqueue(formatter(state, exception));
                if (exception is not null)
                {
                    messages.Enqueue(exception.ToString());
                }
            }
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();
            public void Dispose() { }
        }
    }

    private static TimeAwareWebApplicationFactory CreateTimeAwareFactory(TimeProvider timeProvider)
        => new(timeProvider);

    private sealed class TimeAwareWebApplicationFactory(TimeProvider timeProvider)
        : CustomWebApplicationFactory(timeProvider: timeProvider)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                    .PostConfigure<TimeProvider>((options, resolvedTimeProvider) =>
                    {
                        options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, parameters) =>
                        {
                            var now = resolvedTimeProvider.GetUtcNow().UtcDateTime;
                            var clockSkew = parameters?.ClockSkew ?? TimeSpan.Zero;
                            if (notBefore.HasValue && now + clockSkew < notBefore.Value)
                            {
                                return false;
                            }

                            if (expires.HasValue && now - clockSkew > expires.Value)
                            {
                                return false;
                            }

                            return true;
                        };
                    });
            });
        }
    }

    private sealed class IntegrationObservableTimeProvider(TimeProvider inner, Action<TimeSpan> onTimerCreated)
        : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => inner.LocalTimeZone;

        public override DateTimeOffset GetUtcNow() => inner.GetUtcNow();

        public override long GetTimestamp() => inner.GetTimestamp();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = inner.CreateTimer(callback, state, dueTime, period);
            onTimerCreated(dueTime);
            return timer;
        }
    }
}
