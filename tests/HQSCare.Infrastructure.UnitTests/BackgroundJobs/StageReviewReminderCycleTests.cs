using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.BackgroundJobs;

[TestFixture]
public sealed class StageReviewReminderCycleTests
{
    private static readonly DateTimeOffset DefaultRunUtc = new(2026, 11, 24, 22, 0, 0, TimeSpan.Zero); // 2026-11-25 05:00:00+07:00
    private static readonly DateOnly DefaultEffectiveRunDate = new(2026, 11, 25);

    private FakeTimeProvider _timeProvider = null!;

    [SetUp]
    public void SetUp()
    {
        _timeProvider = new FakeTimeProvider(DefaultRunUtc);
    }

    // UT-RMJ-017: Initial review path with zero StageReview rows and UC-086 CropSeason whitelist compliance
    [Test]
    public async Task ExecuteCycleAsync_WithDueActiveStageAndNoReviews_EmitsStageReviewNotification()
    {
        var stageId = Guid.NewGuid();
        var cropSeasonId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();

        var candidate = CreateCandidate(
            stageId: stageId,
            stageName: "Flowering",
            expectedReviewDate: DefaultEffectiveRunDate,
            cropSeasonId: cropSeasonId,
            seasonName: "Spring Mango 2026",
            zoneName: "Zone East",
            ownerId: ownerId);

        var (executor, store, _) = CreateExecutor([candidate]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(1));
            Assert.That(result.NextCursorId, Is.EqualTo(Guid.Empty));
            Assert.That(store.SavedNotifications, Has.Count.EqualTo(1));

            var notification = store.SavedNotifications[0];
            Assert.That(notification.UserId, Is.EqualTo(ownerId));
            Assert.That(notification.EventType, Is.EqualTo(ReminderNotificationFormatter.StageReviewEventType));
            Assert.That(notification.ReferenceRecordType, Is.EqualTo(RecordTypeWhitelist.CropSeason));
            Assert.That(notification.ReferenceRecordId, Is.EqualTo(cropSeasonId));
            Assert.That(notification.IsRead, Is.False);
            Assert.That(notification.CreatedAt, Is.EqualTo(DefaultRunUtc));
            Assert.That(notification.Content, Does.Contain("Flowering"));
            Assert.That(notification.Content, Does.Contain("25/11/2026"));
            Assert.That(
                notification.DeduplicationKey,
                Is.EqualTo(ReminderNotificationFormatter.BuildStageReviewDeduplicationKey(stageId, DefaultEffectiveRunDate)));
        });
    }

    // UT-RMJ-018: UC-050 Keep overrides unchanging CropSeasonStage.ExpectedReviewDate when NextReviewDate is in future
    [Test]
    public async Task ExecuteCycleAsync_WhenKeepReviewExtendsNextReviewDateIntoFuture_SuppressesNotification()
    {
        var stageId = Guid.NewGuid();
        var candidate = CreateCandidate(
            stageId: stageId,
            expectedReviewDate: new DateOnly(2026, 11, 20), // original date stays unchanged in stage entity
            reviews:
            [
                new StageReviewSnapshot(
                    Guid.NewGuid(),
                    StageReviewDecision.Keep,
                    ReviewDate: new DateOnly(2026, 11, 20),
                    NextReviewDate: new DateOnly(2026, 12, 1))
            ]);

        var (executor, store, _) = CreateExecutor([candidate]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(0));
            Assert.That(store.SavedNotifications, Is.Empty);
        });
    }

    // UT-RMJ-019: Multiple Keep reviews resolved deterministically by (ReviewDate DESC, NextReviewDate DESC, Id DESC)
    [Test]
    public async Task ExecuteCycleAsync_WithMultipleKeepReviewsAndPriorEmission_ResolvesLatestReviewAndEmitsNewKey()
    {
        var stageId = Guid.NewGuid();
        var cropSeasonId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();

        var smallerTieId = Guid.Parse("00000000-0000-0000-0000-000000000010");
        var largerTieId = Guid.Parse("00000000-0000-0000-0000-000000000020");

        var candidate = CreateCandidate(
            stageId: stageId,
            stageName: "Fruit Set",
            expectedReviewDate: new DateOnly(2026, 11, 10),
            cropSeasonId: cropSeasonId,
            ownerId: ownerId,
            reviews:
            [
                // Intentionally unsorted input list to verify ordering by ReviewDate DESC, NextReviewDate DESC, Id DESC
                new StageReviewSnapshot(
                    Guid.NewGuid(),
                    StageReviewDecision.Keep,
                    ReviewDate: new DateOnly(2026, 11, 10),
                    NextReviewDate: new DateOnly(2026, 11, 18)),
                new StageReviewSnapshot(
                    smallerTieId,
                    StageReviewDecision.Keep,
                    ReviewDate: new DateOnly(2026, 11, 18),
                    NextReviewDate: new DateOnly(2026, 11, 22)),
                new StageReviewSnapshot(
                    largerTieId,
                    StageReviewDecision.Keep,
                    ReviewDate: new DateOnly(2026, 11, 18),
                    NextReviewDate: new DateOnly(2026, 11, 25))
            ]);

        var (executor, store, _) = CreateExecutor([candidate]);
        store.SeedExistingDeduplicationKey(
            ReminderNotificationFormatter.BuildStageReviewDeduplicationKey(stageId, new DateOnly(2026, 11, 18)));

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(1));
            Assert.That(store.SavedNotifications, Has.Count.EqualTo(1));
            Assert.That(
                store.SavedNotifications[0].DeduplicationKey,
                Is.EqualTo(ReminderNotificationFormatter.BuildStageReviewDeduplicationKey(stageId, new DateOnly(2026, 11, 25))));
        });
    }

    // UT-RMJ-020: Closed/NotStarted stage, closed season, inactive orchard, missing/inactive/deleted owner, and lookback window exclusion
    [Test]
    public async Task ExecuteCycleAsync_WithIneligibleContextsOrOutsideWindow_EmitsZeroNotifications()
    {
        var (executor, store, _) = CreateExecutor(
        [
            CreateCandidate(
                stageId: Guid.Parse("00000000-0000-0000-0000-000000000001"),
                stageStatus: CropSeasonStageStatus.Closed,
                expectedReviewDate: DefaultEffectiveRunDate),
            CreateCandidate(
                stageId: Guid.Parse("00000000-0000-0000-0000-000000000002"),
                stageStatus: CropSeasonStageStatus.NotStarted,
                expectedReviewDate: DefaultEffectiveRunDate),
            CreateCandidate(
                stageId: Guid.Parse("00000000-0000-0000-0000-000000000003"),
                seasonStatus: CropSeasonStatus.Closed,
                expectedReviewDate: DefaultEffectiveRunDate),
            CreateCandidate(
                stageId: Guid.Parse("00000000-0000-0000-0000-000000000004"),
                orchardStatus: OrchardStatus.Inactive,
                expectedReviewDate: DefaultEffectiveRunDate),
            CreateCandidate(
                stageId: Guid.Parse("00000000-0000-0000-0000-000000000005"),
                ownerId: null,
                useExplicitOwner: true,
                expectedReviewDate: DefaultEffectiveRunDate),
            CreateCandidate(
                stageId: Guid.Parse("00000000-0000-0000-0000-000000000006"),
                ownerIsActive: false,
                expectedReviewDate: DefaultEffectiveRunDate),
            CreateCandidate(
                stageId: Guid.Parse("00000000-0000-0000-0000-000000000007"),
                ownerIsDeleted: true,
                expectedReviewDate: DefaultEffectiveRunDate),
            CreateCandidate(
                stageId: Guid.Parse("00000000-0000-0000-0000-000000000008"),
                expectedReviewDate: DefaultEffectiveRunDate.AddDays(-8)), // beyond MaxCatchUpDays = 7
            CreateCandidate(
                stageId: Guid.Parse("00000000-0000-0000-0000-000000000009"),
                expectedReviewDate: DefaultEffectiveRunDate.AddDays(1))   // not yet due
        ]);

        var result = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.CreatedCount, Is.EqualTo(0));
            Assert.That(store.SavedNotifications, Is.Empty);
        });
    }

    // UT-RMJ-024 (StageReview parity): Keyset pagination, MaxNotificationsPerCycle cap, MaxCycleRunTime yield, and per-item fault isolation
    [Test]
    public async Task ExecuteCycleAsync_KeysetPaginationBudgetYieldAndFaultIsolation_CompletesDeterministically()
    {
        var id1 = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var id2 = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var id3 = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var id4 = Guid.Parse("00000000-0000-0000-0000-000000000004");
        var id5 = Guid.Parse("00000000-0000-0000-0000-000000000005");

        var candidates = new[] { id1, id2, id3, id4, id5 }
            .Select(id => CreateCandidate(stageId: id, expectedReviewDate: DefaultEffectiveRunDate))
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
            Assert.That(cycle1.ContinuationPending, Is.True);
            Assert.That(cycle1.NextCursorId, Is.EqualTo(id2));
            Assert.That(cycle2.ContinuationPending, Is.True);
            Assert.That(cycle2.NextCursorId, Is.EqualTo(id4));
            Assert.That(cycle3.ContinuationPending, Is.False);
            Assert.That(cycle3.NextCursorId, Is.EqualTo(Guid.Empty));
            Assert.That(store.RequestedCursors, Is.EqualTo(new[] { Guid.Empty, id2, id4 }));
            Assert.That(store.SavedNotifications, Has.Count.EqualTo(5));
        });

        var seasonId1 = Guid.NewGuid();
        var seasonId2 = Guid.NewGuid();
        var faultStore = new FakeStageReviewReminderStore(
            [
                CreateCandidate(stageId: id1, cropSeasonId: seasonId1, expectedReviewDate: DefaultEffectiveRunDate),
                CreateCandidate(stageId: id2, cropSeasonId: seasonId2, expectedReviewDate: DefaultEffectiveRunDate)
            ],
            onBeforeSave: (notification, _) =>
            {
                if (notification.ReferenceRecordId == seasonId1)
                {
                    _timeProvider.Advance(TimeSpan.FromMinutes(6));
                }
            });

        var scopeFactory = new RecordingServiceScopeFactory(_ => new TestServiceProvider(
            new Dictionary<Type, object> { [typeof(IStageReviewReminderStore)] = faultStore }));
        var budgetExecutor = new StageReviewReminderCycleExecutor(
            scopeFactory,
            _timeProvider,
            Microsoft.Extensions.Options.Options.Create(new ReminderJobsOptions
            {
                BatchSize = 5,
                MaxNotificationsPerCycle = 500,
                MaxCycleRunTime = TimeSpan.FromMinutes(5)
            }),
            new RecordingLogger<StageReviewReminderCycleExecutor>());

        var budgetResult = await budgetExecutor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(budgetResult.ContinuationPending, Is.True);
            Assert.That(budgetResult.NextCursorId, Is.EqualTo(id1));
            Assert.That(faultStore.SavedNotifications, Has.Count.EqualTo(1));
            Assert.That(faultStore.SavedNotifications[0].ReferenceRecordId, Is.EqualTo(seasonId1));
        });
    }

    private (
        StageReviewReminderCycleExecutor Executor,
        FakeStageReviewReminderStore Store,
        RecordingLogger<StageReviewReminderCycleExecutor> Logger)
        CreateExecutor(
            IReadOnlyList<StageReviewReminderCandidate> candidates,
            Microsoft.Extensions.Options.IOptions<ReminderJobsOptions>? options = null)
    {
        var store = new FakeStageReviewReminderStore(candidates);
        var scopeFactory = new RecordingServiceScopeFactory(_ => new TestServiceProvider(
            new Dictionary<Type, object> { [typeof(IStageReviewReminderStore)] = store }));
        var logger = new RecordingLogger<StageReviewReminderCycleExecutor>();
        var executor = new StageReviewReminderCycleExecutor(
            scopeFactory,
            _timeProvider,
            options ?? Microsoft.Extensions.Options.Options.Create(new ReminderJobsOptions()),
            logger);

        return (executor, store, logger);
    }

    private static StageReviewReminderCandidate CreateCandidate(
        Guid? stageId = null,
        string stageName = "Vegetative Growth",
        CropSeasonStageStatus stageStatus = CropSeasonStageStatus.Active,
        DateOnly? expectedReviewDate = null,
        Guid? cropSeasonId = null,
        string seasonName = "Spring Mango 2026",
        CropSeasonStatus seasonStatus = CropSeasonStatus.Active,
        string? zoneName = "Zone A",
        OrchardStatus orchardStatus = OrchardStatus.Active,
        Guid? ownerId = null,
        bool useExplicitOwner = false,
        bool ownerIsActive = true,
        bool ownerIsDeleted = false,
        IReadOnlyList<StageReviewSnapshot>? reviews = null)
    {
        var resolvedOwnerId = useExplicitOwner ? ownerId : (ownerId ?? Guid.NewGuid());
        return new StageReviewReminderCandidate(
            stageId ?? Guid.NewGuid(),
            stageName,
            stageStatus,
            expectedReviewDate ?? DefaultEffectiveRunDate,
            cropSeasonId ?? Guid.NewGuid(),
            seasonName,
            seasonStatus,
            zoneName,
            orchardStatus,
            resolvedOwnerId,
            ownerIsActive,
            ownerIsDeleted,
            reviews ?? []);
    }

    private sealed class FakeStageReviewReminderStore(
        IReadOnlyList<StageReviewReminderCandidate> candidates,
        Action<Notification, CancellationToken>? onBeforeSave = null)
        : IStageReviewReminderStore
    {
        private readonly HashSet<string> _dedupKeys = new(StringComparer.Ordinal);
        public List<Notification> SavedNotifications { get; } = [];
        public List<Guid> RequestedCursors { get; } = [];

        public Task<IReadOnlyList<StageReviewReminderCandidate>> GetCandidateBatchAsync(
            Guid lastProcessedId,
            int batchSize,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequestedCursors.Add(lastProcessedId);
            IReadOnlyList<StageReviewReminderCandidate> batch = candidates
                .Where(c => c.CropSeasonStageId > lastProcessedId)
                .OrderBy(c => c.CropSeasonStageId)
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

        public void SeedExistingDeduplicationKey(string key) => _dedupKeys.Add(key);
    }
}
