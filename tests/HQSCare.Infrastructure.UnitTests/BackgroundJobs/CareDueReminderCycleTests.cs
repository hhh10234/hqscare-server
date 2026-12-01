using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.BackgroundJobs;

[TestFixture]
public sealed class CareDueReminderCycleTests
{
    private static readonly DateTimeOffset DefaultRunUtc = new(2026, 11, 24, 22, 0, 0, TimeSpan.Zero); // 2026-11-25 05:00:00+07:00
    private static readonly DateOnly DefaultEffectiveRunDate = new(2026, 11, 25);

    private FakeTimeProvider _timeProvider = null!;

    [SetUp]
    public void SetUp()
    {
        _timeProvider = new FakeTimeProvider(DefaultRunUtc);
    }

    // UT-RMJ-004: Primary path for eligible active ExpectedCare due tomorrow
    [Test]
    public async Task ExecuteCycleAsync_WithEligibleExpectedCareDueTomorrow_EmitsSingleCareDueNotification()
    {
        var expectedCareId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var candidate = CreateCandidate(
            expectedCareId: expectedCareId,
            expectedDate: DefaultEffectiveRunDate.AddDays(1),
            ownerId: ownerId,
            careType: "Organic Fertilization",
            seasonName: "Winter-Spring 2026",
            zoneName: "Zone A");

        var (executor, store, _) = CreateExecutor([candidate]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(1));
            Assert.That(result.NextCursorId, Is.EqualTo(Guid.Empty));
            Assert.That(store.SavedNotifications, Has.Count.EqualTo(1));

            var notification = store.SavedNotifications[0];
            Assert.That(notification.UserId, Is.EqualTo(ownerId));
            Assert.That(notification.EventType, Is.EqualTo(ReminderNotificationFormatter.CareDueEventType));
            Assert.That(notification.ReferenceRecordType, Is.EqualTo(RecordTypeWhitelist.ExpectedCare));
            Assert.That(notification.ReferenceRecordId, Is.EqualTo(expectedCareId));
            Assert.That(notification.IsRead, Is.False);
            Assert.That(notification.CreatedAt, Is.EqualTo(DefaultRunUtc));
            Assert.That(notification.Content, Is.Not.Null.And.Not.Empty);
            Assert.That(notification.Content, Does.Contain("Organic Fertilization"));
            Assert.That(notification.Content, Does.Contain("26/11/2026"));
            Assert.That(
                notification.DeduplicationKey,
                Is.EqualTo(ReminderNotificationFormatter.BuildCareDueDeduplicationKey(expectedCareId, new DateOnly(2026, 11, 26))));
        });
    }

    // UT-RMJ-005: Due window upper bound (D + 1) and MaxCatchUpDays lower bound (D - 7)
    [Test]
    public async Task ExecuteCycleAsync_DueWindowAndMaxCatchUpDaysBoundaries_IncludeOnlyWindowDates()
    {
        var tooEarlyId = Guid.Parse("00000000-0000-0000-0000-000000000001");     // D + 2 -> excluded
        var tomorrowDueId = Guid.Parse("00000000-0000-0000-0000-000000000002");  // D + 1 -> included
        var todayDueId = Guid.Parse("00000000-0000-0000-0000-000000000003");     // D     -> included
        var lookbackEdgeId = Guid.Parse("00000000-0000-0000-0000-000000000004"); // D - 7 -> included
        var expiredId = Guid.Parse("00000000-0000-0000-0000-000000000005");      // D - 8 -> excluded

        var (executor, store, _) = CreateExecutor(
        [
            CreateCandidate(expectedCareId: tooEarlyId, expectedDate: DefaultEffectiveRunDate.AddDays(2)),
            CreateCandidate(expectedCareId: tomorrowDueId, expectedDate: DefaultEffectiveRunDate.AddDays(1)),
            CreateCandidate(expectedCareId: todayDueId, expectedDate: DefaultEffectiveRunDate),
            CreateCandidate(expectedCareId: lookbackEdgeId, expectedDate: DefaultEffectiveRunDate.AddDays(-7)),
            CreateCandidate(expectedCareId: expiredId, expectedDate: DefaultEffectiveRunDate.AddDays(-8))
        ]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(3));
            Assert.That(
                store.SavedNotifications.Select(n => n.ReferenceRecordId),
                Is.EquivalentTo(new Guid?[] { tomorrowDueId, todayDueId, lookbackEdgeId }));
        });
    }

    // UT-RMJ-006: Inactive orchard exclusion
    [Test]
    public async Task ExecuteCycleAsync_WhenOrchardIsInactive_EmitsZeroNotifications()
    {
        var candidate = CreateCandidate(
            expectedDate: DefaultEffectiveRunDate.AddDays(1),
            orchardStatus: OrchardStatus.Inactive);

        var (executor, store, _) = CreateExecutor([candidate]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(0));
            Assert.That(store.SavedNotifications, Is.Empty);
        });
    }

    // UT-RMJ-007: Missing, deactivated (GBR-08), and soft-deleted (GBR-11) owners excluded
    [Test]
    public async Task ExecuteCycleAsync_WhenOwnerMissingDeactivatedOrSoftDeleted_EmitsZeroNotifications()
    {
        var (executor, store, _) = CreateExecutor(
        [
            CreateCandidate(
                expectedCareId: Guid.Parse("00000000-0000-0000-0000-000000000011"),
                expectedDate: DefaultEffectiveRunDate.AddDays(1),
                ownerId: null,
                useExplicitOwner: true),
            CreateCandidate(
                expectedCareId: Guid.Parse("00000000-0000-0000-0000-000000000012"),
                expectedDate: DefaultEffectiveRunDate.AddDays(1),
                ownerIsActive: false),
            CreateCandidate(
                expectedCareId: Guid.Parse("00000000-0000-0000-0000-000000000013"),
                expectedDate: DefaultEffectiveRunDate.AddDays(1),
                ownerIsDeleted: true)
        ]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(0));
            Assert.That(store.SavedNotifications, Is.Empty);
        });
    }

    // UT-RMJ-008: Closed season and non-active stages excluded (GBR-47)
    [Test]
    public async Task ExecuteCycleAsync_WhenSeasonClosedOrStageNotActive_EmitsZeroNotifications()
    {
        var (executor, store, _) = CreateExecutor(
        [
            CreateCandidate(
                expectedCareId: Guid.Parse("00000000-0000-0000-0000-000000000021"),
                expectedDate: DefaultEffectiveRunDate.AddDays(1),
                seasonStatus: CropSeasonStatus.Closed,
                stageStatus: CropSeasonStageStatus.Active),
            CreateCandidate(
                expectedCareId: Guid.Parse("00000000-0000-0000-0000-000000000022"),
                expectedDate: DefaultEffectiveRunDate.AddDays(1),
                seasonStatus: CropSeasonStatus.Active,
                stageStatus: CropSeasonStageStatus.NotStarted),
            CreateCandidate(
                expectedCareId: Guid.Parse("00000000-0000-0000-0000-000000000023"),
                expectedDate: DefaultEffectiveRunDate.AddDays(1),
                seasonStatus: CropSeasonStatus.Active,
                stageStatus: CropSeasonStageStatus.Closed)
        ]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(0));
            Assert.That(store.SavedNotifications, Is.Empty);
        });
    }

    // UT-RMJ-009, UT-RMJ-010, UT-RMJ-011: Linked Scheduled, InProgress, or Completed CareTask suppresses reminder
    [TestCase(CareTaskStatus.Scheduled)]
    [TestCase(CareTaskStatus.InProgress)]
    [TestCase(CareTaskStatus.Completed)]
    public async Task ExecuteCycleAsync_WhenLinkedTaskIsOpenOrAwaitingVerification_SuppressesNotification(
        CareTaskStatus blockingStatus)
    {
        var expectedCareId = Guid.NewGuid();
        var candidate = CreateCandidate(
            expectedCareId: expectedCareId,
            expectedDate: DefaultEffectiveRunDate.AddDays(1),
            linkedTasks: [new LinkedCareTaskSnapshot(Guid.NewGuid(), expectedCareId, blockingStatus, VerifiedAt: null)]);

        var (executor, store, _) = CreateExecutor([candidate]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(0));
            Assert.That(result.SuppressedCount, Is.EqualTo(1));
            Assert.That(store.SavedNotifications, Is.Empty);
        });
    }

    // UT-RMJ-012: Linked Cancelled task does NOT suppress reminder (GBR-61)
    [Test]
    public async Task ExecuteCycleAsync_WhenLinkedTaskIsCancelledOnly_EmitsNotification()
    {
        var expectedCareId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var candidate = CreateCandidate(
            expectedCareId: expectedCareId,
            expectedDate: DefaultEffectiveRunDate.AddDays(1),
            ownerId: ownerId,
            linkedTasks: [new LinkedCareTaskSnapshot(Guid.NewGuid(), expectedCareId, CareTaskStatus.Cancelled, VerifiedAt: null)]);

        var (executor, store, _) = CreateExecutor([candidate]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(1));
            Assert.That(store.SavedNotifications, Has.Count.EqualTo(1));
            Assert.That(store.SavedNotifications[0].UserId, Is.EqualTo(ownerId));
        });
    }

    // UT-RMJ-013: Standalone task in same stage (ExpectedCareId == null) does NOT suppress ExpectedCare
    [Test]
    public async Task ExecuteCycleAsync_WhenSameStageHasUnlinkedScheduledTask_EmitsNotification()
    {
        var expectedCareId = Guid.NewGuid();
        var candidate = CreateCandidate(
            expectedCareId: expectedCareId,
            expectedDate: DefaultEffectiveRunDate.AddDays(1),
            linkedTasks: [new LinkedCareTaskSnapshot(Guid.NewGuid(), ExpectedCareId: null, CareTaskStatus.Scheduled, VerifiedAt: null)]);

        var (executor, store, _) = CreateExecutor([candidate]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(1));
            Assert.That(store.SavedNotifications, Has.Count.EqualTo(1));
        });
    }

    // UT-RMJ-014: OneTime care verified early suppresses future reminder for that milestone
    [Test]
    public async Task ExecuteCycleAsync_WhenOneTimeCareAlreadyVerifiedEarly_SuppressesNotification()
    {
        var expectedCareId = Guid.NewGuid();
        var verifiedAt = new DateTimeOffset(2026, 11, 25, 2, 0, 0, TimeSpan.Zero);
        var candidate = CreateCandidate(
            expectedCareId: expectedCareId,
            expectedDate: new DateOnly(2026, 11, 26),
            recurrence: CareActionRecurrence.OneTime,
            linkedTasks: [new LinkedCareTaskSnapshot(Guid.NewGuid(), expectedCareId, CareTaskStatus.Verified, verifiedAt)]);

        var (executor, store, _) = CreateExecutor([candidate]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(0));
            Assert.That(result.SuppressedCount, Is.EqualTo(1));
            Assert.That(store.SavedNotifications, Is.Empty);
        });
    }

    // UT-RMJ-015: Recurring care rollover (OD-1, GBR-52) notifies Cycle 2 after VerifyCareTask updated ExpectedDate
    [Test]
    public async Task ExecuteCycleAsync_WhenRecurringRolledOverAfterVerification_EmitsCycle2Notification()
    {
        var expectedCareId = Guid.NewGuid();
        var cycle1VerifiedAt = new DateTimeOffset(2026, 11, 18, 3, 0, 0, TimeSpan.Zero);
        var cycle2ExpectedDate = new DateOnly(2026, 11, 25);

        // Set clock to Cycle 2 reminder day: 2026-11-24 05:00:00+07:00 (2026-11-23T22:00:00Z)
        _timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 11, 23, 22, 0, 0, TimeSpan.Zero));

        var candidate = CreateCandidate(
            expectedCareId: expectedCareId,
            expectedDate: cycle2ExpectedDate,
            recurrence: CareActionRecurrence.Recurring,
            linkedTasks: [new LinkedCareTaskSnapshot(Guid.NewGuid(), expectedCareId, CareTaskStatus.Verified, cycle1VerifiedAt)]);

        var (executor, store, _) = CreateExecutor([candidate]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(1));
            Assert.That(store.SavedNotifications, Has.Count.EqualTo(1));
            Assert.That(
                store.SavedNotifications[0].DeduplicationKey,
                Is.EqualTo(ReminderNotificationFormatter.BuildCareDueDeduplicationKey(expectedCareId, cycle2ExpectedDate)));
        });
    }

    // UT-RMJ-016: Mixed task history (Cancelled + Scheduled) still suppresses reminder
    [Test]
    public async Task ExecuteCycleAsync_WhenCancelledAndScheduledTasksCoexist_SuppressesNotification()
    {
        var expectedCareId = Guid.NewGuid();
        var candidate = CreateCandidate(
            expectedCareId: expectedCareId,
            expectedDate: DefaultEffectiveRunDate.AddDays(1),
            linkedTasks:
            [
                new LinkedCareTaskSnapshot(Guid.NewGuid(), expectedCareId, CareTaskStatus.Cancelled, VerifiedAt: null),
                new LinkedCareTaskSnapshot(Guid.NewGuid(), expectedCareId, CareTaskStatus.Scheduled, VerifiedAt: null)
            ]);

        var (executor, store, _) = CreateExecutor([candidate]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(0));
            Assert.That(result.SuppressedCount, Is.EqualTo(1));
            Assert.That(store.SavedNotifications, Is.Empty);
        });
    }

    // UT-RMJ-023: Per-item fault isolation, isolated scope disposal, PII-free safe logging, zero CareTask/stage/audit writes
    [Test]
    public async Task ExecuteCycleAsync_WhenFirstItemPersistenceThrows_IsolatesFaultDisposesScopeAndContinuesToSecondItem()
    {
        var failingId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var succeedingId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        const string sensitiveSecret = "Server=10.9.9.9;Password=LeakedSqlPassword!";
        const string sensitiveOwnerContent = "PrivateOrchardSecretContent";

        var candidates = new[]
        {
            CreateCandidate(
                expectedCareId: failingId,
                expectedDate: DefaultEffectiveRunDate.AddDays(1),
                seasonName: sensitiveOwnerContent),
            CreateCandidate(
                expectedCareId: succeedingId,
                expectedDate: DefaultEffectiveRunDate.AddDays(1),
                seasonName: "Healthy Season 2")
        };

        var store = new FakeCareDueReminderStore(
            candidates,
            onBeforeSave: (notification, _) =>
            {
                if (notification.ReferenceRecordId == failingId)
                {
                    throw new TimeoutException($"Timeout against {sensitiveSecret}");
                }
            });

        var scopeFactory = new RecordingServiceScopeFactory(_ => new TestServiceProvider(
            new Dictionary<Type, object> { [typeof(ICareDueReminderStore)] = store }));
        var logger = new RecordingLogger<CareDueReminderCycleExecutor>();
        var executor = new CareDueReminderCycleExecutor(
            scopeFactory,
            _timeProvider,
            Microsoft.Extensions.Options.Options.Create(new ReminderJobsOptions()),
            logger);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.FailedCount, Is.EqualTo(1));
            Assert.That(result.CreatedCount, Is.EqualTo(1));
            Assert.That(result.NextCursorId, Is.EqualTo(Guid.Empty));
            Assert.That(store.SavedNotifications, Has.Count.EqualTo(1));
            Assert.That(store.SavedNotifications[0].ReferenceRecordId, Is.EqualTo(succeedingId));
            Assert.That(scopeFactory.CreateScopeCallCount, Is.GreaterThanOrEqualTo(3));
            Assert.That(scopeFactory.DisposedScopeCount, Is.EqualTo(scopeFactory.CreateScopeCallCount));
            Assert.That(logger.Entries.Any(e => e.FormattedMessage.Contains(failingId.ToString(), StringComparison.OrdinalIgnoreCase)), Is.True);
            Assert.That(logger.Entries.All(e => !e.FormattedMessage.Contains(sensitiveSecret, StringComparison.Ordinal)), Is.True);
            Assert.That(logger.Entries.All(e => !e.FormattedMessage.Contains(sensitiveOwnerContent, StringComparison.Ordinal)), Is.True);
        });
    }

    // UT-RMJ-024: Keyset pagination cursor progression & MaxNotificationsPerCycle / MaxCycleRunTime budget yielding
    [Test]
    public async Task ExecuteCycleAsync_WithBoundedCapAndTimeBudget_YieldsCursorDeterministicallyAndCompletesWithoutDuplicates()
    {
        var id1 = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var id2 = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var id3 = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var id4 = Guid.Parse("00000000-0000-0000-0000-000000000004");
        var id5 = Guid.Parse("00000000-0000-0000-0000-000000000005");

        var candidates = new[] { id1, id2, id3, id4, id5 }
            .Select(id => CreateCandidate(expectedCareId: id, expectedDate: DefaultEffectiveRunDate.AddDays(1)))
            .ToArray();

        var cappedOptions = Microsoft.Extensions.Options.Options.Create(new ReminderJobsOptions
        {
            BatchSize = 2,
            MaxNotificationsPerCycle = 2,
            MaxCycleRunTime = TimeSpan.FromMinutes(5)
        });

        var (executor, store, _) = CreateExecutor(candidates, cappedOptions);

        var cycle1 = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
        var cycle2 = await executor.ExecuteCycleAsync(cycle1.NextCursorId, CancellationToken.None);
        var cycle3 = await executor.ExecuteCycleAsync(cycle2.NextCursorId, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(cycle1.CreatedCount, Is.EqualTo(2));
            Assert.That(cycle1.ContinuationPending, Is.True);
            Assert.That(cycle1.NextCursorId, Is.EqualTo(id2));

            Assert.That(cycle2.CreatedCount, Is.EqualTo(2));
            Assert.That(cycle2.ContinuationPending, Is.True);
            Assert.That(cycle2.NextCursorId, Is.EqualTo(id4));

            Assert.That(cycle3.CreatedCount, Is.EqualTo(1));
            Assert.That(cycle3.ContinuationPending, Is.False);
            Assert.That(cycle3.NextCursorId, Is.EqualTo(Guid.Empty));

            Assert.That(store.RequestedCursors, Is.EqualTo(new[] { Guid.Empty, id2, id4 }));
            Assert.That(store.SavedNotifications.Select(n => n.ReferenceRecordId), Is.EqualTo(new Guid?[] { id1, id2, id3, id4, id5 }));
        });

        // Also verify MaxCycleRunTime CancellationTokenSource yield treats OperationCanceledException as a clean yield
        var budgetStore = new FakeCareDueReminderStore(
            candidates,
            onBeforeSave: (notification, _) =>
            {
                if (notification.ReferenceRecordId == id2)
                {
                    _timeProvider.Advance(TimeSpan.FromMinutes(6));
                }
            });
        var budgetScopeFactory = new RecordingServiceScopeFactory(_ => new TestServiceProvider(
            new Dictionary<Type, object> { [typeof(ICareDueReminderStore)] = budgetStore }));
        var budgetLogger = new RecordingLogger<CareDueReminderCycleExecutor>();
        var budgetExecutor = new CareDueReminderCycleExecutor(
            budgetScopeFactory,
            _timeProvider,
            Microsoft.Extensions.Options.Options.Create(new ReminderJobsOptions
            {
                BatchSize = 5,
                MaxNotificationsPerCycle = 500,
                MaxCycleRunTime = TimeSpan.FromMinutes(5)
            }),
            budgetLogger);

        var budgetResult = await budgetExecutor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(budgetResult.ContinuationPending, Is.True);
            Assert.That(budgetResult.NextCursorId, Is.EqualTo(id2));
            Assert.That(budgetStore.SavedNotifications.Select(n => n.ReferenceRecordId), Is.EqualTo(new Guid?[] { id1, id2 }));
        });
    }

    // UT-RMJ-025: Post-verification OneTime CarePlanAdjustment (OD-3: AppliedAt > VerifiedAt re-notifies; <= VerifiedAt stays suppressed)
    [Test]
    public async Task ExecuteCycleAsync_OneTimeVerifiedWithCarePlanAdjustment_EnforcesAppliedAtAfterVerifiedAt()
    {
        var runUtc = new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero); // effectiveRunDate = 2026-11-27
        _timeProvider.SetUtcNow(runUtc);

        var verifiedAt = new DateTimeOffset(2026, 11, 20, 3, 0, 0, TimeSpan.Zero);
        var adjustedExpectedDate = new DateOnly(2026, 11, 28);

        var stageId1 = Guid.NewGuid();
        var actionId1 = Guid.NewGuid();
        var careId1 = Guid.Parse("00000000-0000-0000-0000-000000000201");

        // Scenario 1: Applied adjustment occurred BEFORE VerifiedAt -> stays suppressed
        var staleAdjustmentCandidate = CreateCandidate(
            expectedCareId: careId1,
            expectedDate: adjustedExpectedDate,
            recurrence: CareActionRecurrence.OneTime,
            cropSeasonStageId: stageId1,
            careActionId: actionId1,
            linkedTasks: [new LinkedCareTaskSnapshot(Guid.NewGuid(), careId1, CareTaskStatus.Verified, verifiedAt)],
            adjustments:
            [
                new AppliedOneTimeAdjustmentSnapshot(
                    Guid.NewGuid(),
                    stageId1,
                    actionId1,
                    IsApplied: true,
                    NewOneTimeDate: adjustedExpectedDate,
                    AppliedAt: new DateTimeOffset(2026, 11, 19, 3, 0, 0, TimeSpan.Zero))
            ]);

        var stageId2 = Guid.NewGuid();
        var actionId2 = Guid.NewGuid();
        var careId2 = Guid.Parse("00000000-0000-0000-0000-000000000202");

        // Scenario 2: Applied adjustment occurred AFTER VerifiedAt -> re-notifies for adjusted date
        var newerAdjustmentCandidate = CreateCandidate(
            expectedCareId: careId2,
            expectedDate: adjustedExpectedDate,
            recurrence: CareActionRecurrence.OneTime,
            cropSeasonStageId: stageId2,
            careActionId: actionId2,
            linkedTasks: [new LinkedCareTaskSnapshot(Guid.NewGuid(), careId2, CareTaskStatus.Verified, verifiedAt)],
            adjustments:
            [
                new AppliedOneTimeAdjustmentSnapshot(
                    Guid.NewGuid(),
                    stageId2,
                    actionId2,
                    IsApplied: true,
                    NewOneTimeDate: adjustedExpectedDate,
                    AppliedAt: new DateTimeOffset(2026, 11, 24, 4, 0, 0, TimeSpan.Zero))
            ]);

        var (executor, store, _) = CreateExecutor([staleAdjustmentCandidate, newerAdjustmentCandidate]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(1));
            Assert.That(result.SuppressedCount, Is.EqualTo(1));
            Assert.That(store.SavedNotifications, Has.Count.EqualTo(1));
            Assert.That(store.SavedNotifications[0].ReferenceRecordId, Is.EqualTo(careId2));
            Assert.That(
                store.SavedNotifications[0].DeduplicationKey,
                Is.EqualTo(ReminderNotificationFormatter.BuildCareDueDeduplicationKey(careId2, adjustedExpectedDate)));
        });
    }

    private (
        CareDueReminderCycleExecutor Executor,
        FakeCareDueReminderStore Store,
        RecordingLogger<CareDueReminderCycleExecutor> Logger)
        CreateExecutor(
            IReadOnlyList<CareDueReminderCandidate> candidates,
            Microsoft.Extensions.Options.IOptions<ReminderJobsOptions>? options = null)
    {
        var store = new FakeCareDueReminderStore(candidates);
        var scopeFactory = new RecordingServiceScopeFactory(_ => new TestServiceProvider(
            new Dictionary<Type, object> { [typeof(ICareDueReminderStore)] = store }));
        var logger = new RecordingLogger<CareDueReminderCycleExecutor>();
        var executor = new CareDueReminderCycleExecutor(
            scopeFactory,
            _timeProvider,
            options ?? Microsoft.Extensions.Options.Options.Create(new ReminderJobsOptions()),
            logger);

        return (executor, store, logger);
    }

    private static CareDueReminderCandidate CreateCandidate(
        Guid? expectedCareId = null,
        DateOnly? expectedDate = null,
        string careType = "Prune Canopy",
        CareActionRecurrence recurrence = CareActionRecurrence.Recurring,
        Guid? cropSeasonStageId = null,
        CropSeasonStageStatus stageStatus = CropSeasonStageStatus.Active,
        Guid? cropSeasonId = null,
        string seasonName = "Summer-Autumn 2026",
        CropSeasonStatus seasonStatus = CropSeasonStatus.Active,
        string? zoneName = "Zone A",
        OrchardStatus orchardStatus = OrchardStatus.Active,
        Guid? ownerId = null,
        bool useExplicitOwner = false,
        bool ownerIsActive = true,
        bool ownerIsDeleted = false,
        Guid? careActionId = null,
        IReadOnlyList<LinkedCareTaskSnapshot>? linkedTasks = null,
        IReadOnlyList<AppliedOneTimeAdjustmentSnapshot>? adjustments = null)
    {
        var resolvedOwnerId = useExplicitOwner ? ownerId : (ownerId ?? Guid.NewGuid());
        return new CareDueReminderCandidate(
            expectedCareId ?? Guid.NewGuid(),
            expectedDate ?? DefaultEffectiveRunDate.AddDays(1),
            careType,
            recurrence,
            cropSeasonStageId ?? Guid.NewGuid(),
            stageStatus,
            cropSeasonId ?? Guid.NewGuid(),
            seasonName,
            seasonStatus,
            zoneName,
            orchardStatus,
            resolvedOwnerId,
            ownerIsActive,
            ownerIsDeleted,
            careActionId ?? Guid.NewGuid(),
            linkedTasks ?? [],
            adjustments ?? []);
    }

    private sealed class FakeCareDueReminderStore(
        IReadOnlyList<CareDueReminderCandidate> candidates,
        Action<Notification, CancellationToken>? onBeforeSave = null)
        : ICareDueReminderStore
    {
        private readonly HashSet<string> _dedupKeys = new(StringComparer.Ordinal);
        public List<Notification> SavedNotifications { get; } = [];
        public List<Guid> RequestedCursors { get; } = [];

        public Task<IReadOnlyList<CareDueReminderCandidate>> GetCandidateBatchAsync(
            Guid lastProcessedId,
            int batchSize,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequestedCursors.Add(lastProcessedId);
            IReadOnlyList<CareDueReminderCandidate> batch = candidates
                .Where(c => c.ExpectedCareId > lastProcessedId)
                .OrderBy(c => c.ExpectedCareId)
                .Take(batchSize)
                .ToList();
            return Task.FromResult(batch);
        }

        public Task<bool> ExistsByDeduplicationKeyAsync(string deduplicationKey, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_dedupKeys.Contains(deduplicationKey));
        }

        public Task<NotificationPersistenceOutcome> SaveNotificationAsync(
            Notification notification,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            onBeforeSave?.Invoke(notification, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            if (notification.DeduplicationKey is not null && !_dedupKeys.Add(notification.DeduplicationKey))
            {
                return Task.FromResult(NotificationPersistenceOutcome.Deduplicated);
            }

            SavedNotifications.Add(notification);
            return Task.FromResult(NotificationPersistenceOutcome.Created);
        }
    }
}
