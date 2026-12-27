using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Serilog.Core;
using Serilog.Events;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.BackgroundJobs;

[TestFixture]
public sealed class SeasonalCarePlanAdjustmentProcessorTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(TestJsonOptions.CaseInsensitive)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ConcurrentDictionary<Guid, byte> _seededVerifiedTaskIds = new();

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync()
    {
        if (_seededVerifiedTaskIds.IsEmpty)
        {
            return;
        }

        await using var cleanupFactory = new CustomWebApplicationFactory();
        await CleanupSeededCareTasksAsync(cleanupFactory.Services, [.. _seededVerifiedTaskIds.Keys]);
    }

    [Test]
    public async Task TC_UC049_018_IT_HostedService_RunsStartupCatchUpAndPeriodicScanAcrossVietnamDates()
    {
        var startUtc = new DateTimeOffset(2026, 11, 18, 3, 0, 0, TimeSpan.Zero); // 2026-11-18 10:00 +07:00
        using var clock = new SynchronizedFakeTimeProvider(startUtc);
        var redisPrefix = $"hqscare:test:{Guid.NewGuid():N}";
        using var cycleObserver = new CycleCompletionObserver();

        await using var baseFactory = new CustomWebApplicationFactory(
            redisKeyPrefix: redisPrefix,
            timeProvider: clock,
            enableSeasonalCarePlanProcessor: true);

        await using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISeasonalCarePlanAdjustmentCycleExecutor>();
                services.AddScoped<ISeasonalCarePlanAdjustmentCycleExecutor>(sp =>
                {
                    var inner = new SeasonalCarePlanAdjustmentCycleExecutor(
                        sp.GetRequiredService<IServiceScopeFactory>(),
                        sp.GetRequiredService<TimeProvider>(),
                        sp.GetRequiredService<ILogger<SeasonalCarePlanAdjustmentCycleExecutor>>(),
                        sp.GetService<ISeasonalCarePlanAdjustmentExecutionHook>());
                    return new ObservingCycleExecutor(inner, cycleObserver);
                });
            });
        });

        using var seedClient = factory.CreateClient();
        await cycleObserver.WaitForCycleAsync(1, TimeSpan.FromSeconds(15));

        var ownerId = await SeedOwnerViaFactoryAsync(factory);
        var todayVn = clock.GetVietnamToday();
        var startDate = todayVn.AddDays(-10);
        var verifiedDate = todayVn.AddDays(-2);
        var verifiedAtUtc = new DateTimeOffset(verifiedDate.ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(7)).ToUniversalTime();

        var seeded = await SeedSeasonWithCarePlanAsync(factory.Services, ownerId, startDate, todayVn.AddDays(30), 7);
        var verifiedTaskId = await SeedVerifiedCareTaskAsync(
            factory.Services,
            seeded.OrchardId,
            seeded.ZoneId,
            seeded.SeasonId,
            seeded.ActiveStageId,
            seeded.RecurringExpectedCareId,
            verifiedDate,
            verifiedAtUtc,
            ownerId);

        try
        {

            Guid dueRecurringId;
            Guid dueOneTimeId;
            Guid dueInstructionsId;
            Guid futureRecurringId;

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var season = await db.CropSeasons
                    .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                    .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                    .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                    .SingleAsync(s => s.Id == seeded.SeasonId);

                var asOfPast = todayVn.AddDays(-3);
                var dueRecurring = season.AdjustCarePlan(
                    seeded.RecurringActionId, "Every 7 days", "Every 5 days", "Due recurring catch-up",
                    todayVn.AddDays(-1), asOfPast, startUtc, newCycleIntervalDays: 5,
                    targetStageId: seeded.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
                db.Entry(dueRecurring).State = EntityState.Added;
                dueRecurringId = dueRecurring.Id;

                var dueOneTime = season.AdjustCarePlan(
                    seeded.OneTimeActionId, "Stage start", $"Shift to {todayVn.AddDays(8):yyyy-MM-dd}", "Due one-time catch-up",
                    todayVn.AddDays(-1), asOfPast, startUtc, newOneTimeDate: todayVn.AddDays(8),
                    targetStageId: seeded.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
                db.Entry(dueOneTime).State = EntityState.Added;
                dueOneTimeId = dueOneTime.Id;

                var dueInstructions = season.AdjustCarePlan(
                    seeded.SecondRecurringActionId, "Standard", "Use organic mulch", "Due instructions catch-up",
                    todayVn.AddDays(-1), asOfPast, startUtc,
                    targetStageId: seeded.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
                db.Entry(dueInstructions).State = EntityState.Added;
                dueInstructionsId = dueInstructions.Id;

                var futureRecurring = season.AdjustCarePlan(
                    seeded.RecurringActionId, "Every 5 days", "Every 4 days", "Future scheduled change",
                    todayVn.AddDays(1), todayVn, startUtc, newCycleIntervalDays: 4,
                    targetStageId: seeded.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
                db.Entry(futureRecurring).State = EntityState.Added;
                futureRecurringId = futureRecurring.Id;

                await db.SaveChangesAsync();
            }

            await clock.WaitForDelayRegistrationAsync(1, TimeSpan.FromSeconds(10));
            clock.Advance(SeasonalCarePlanEffectiveAdjustmentProcessor.CadenceInterval);
            await cycleObserver.WaitForCycleAsync(2, TimeSpan.FromSeconds(15));

            using (var verifyScope1 = factory.Services.CreateScope())
            {
                var db = verifyScope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var adjs = await db.CarePlanAdjustments.AsNoTracking()
                    .Where(a => a.SeasonalCarePlanId == seeded.CarePlanId)
                    .ToDictionaryAsync(a => a.Id);

                Assert.Multiple(() =>
                {
                    Assert.That(adjs[dueRecurringId].Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
                    Assert.That(adjs[dueRecurringId].AnchorVerifiedDate, Is.EqualTo(verifiedDate));
                    Assert.That(adjs[dueRecurringId].AppliedExpectedDate, Is.EqualTo(verifiedDate.AddDays(5)));
                    Assert.That(adjs[dueRecurringId].AppliedAt, Is.Not.Null);

                    Assert.That(adjs[dueOneTimeId].Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
                    Assert.That(adjs[dueOneTimeId].AppliedExpectedDate, Is.EqualTo(todayVn.AddDays(8)));

                    Assert.That(adjs[dueInstructionsId].Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
                    Assert.That(adjs[dueInstructionsId].AppliedExpectedDate, Is.EqualTo(startDate));

                    Assert.That(adjs[futureRecurringId].Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
                });
            }

            // Advance past Vietnam 00:00:05 next day (currently 10:30 +07:00 -> advance 13h 31m in cadence steps or to next timer)
            await clock.WaitForDelayRegistrationAsync(2, TimeSpan.FromSeconds(10));
            clock.Advance(TimeSpan.FromHours(24));
            await cycleObserver.WaitForCycleAsync(3, TimeSpan.FromSeconds(15));

            using (var verifyScope2 = factory.Services.CreateScope())
            {
                var db = verifyScope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var futureAdj = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == futureRecurringId);
                Assert.Multiple(() =>
                {
                    Assert.That(futureAdj.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
                    Assert.That(futureAdj.AnchorVerifiedDate, Is.EqualTo(verifiedDate));
                    Assert.That(futureAdj.AppliedExpectedDate, Is.EqualTo(verifiedDate.AddDays(4)));
                });
            }
        }
        finally
        {
            await CleanupSeededCareTasksAsync(factory.Services, [verifiedTaskId]);
            await CleanupRedisLockAsync(factory.Services);
        }
    }

    [Test]
    public async Task TC_UC049_018b_IT_RealRedisCoordinationLock_SkipsWhenHeldByAnotherNodeAndReleasesWithLua()
    {
        var redisPrefix = $"hqscare:test:{Guid.NewGuid():N}";
        await using var factory = new CustomWebApplicationFactory(redisKeyPrefix: redisPrefix);
        using var scope = factory.Services.CreateScope();

        var multiplexer = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>();
        var redisOptions = scope.ServiceProvider.GetRequiredService<IOptions<RedisOptions>>();
        var coordinationLock = scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCoordinationLock>();
        var db = multiplexer.GetDatabase();
        var lockKey = $"{redisOptions.Value.KeyPrefix}:{SeasonalCarePlanEffectiveAdjustmentProcessor.LockKeySuffix}";

        try
        {
            await db.StringSetAsync(lockKey, "external-node-lease", TimeSpan.FromMinutes(5));

            await using (var contendedLease = await coordinationLock.TryAcquireAsync(TimeSpan.FromMinutes(10), CancellationToken.None))
            {
                Assert.That(contendedLease.ShouldProceed, Is.False);
            }

            Assert.That((string?)await db.StringGetAsync(lockKey), Is.EqualTo("external-node-lease"));

            await db.KeyDeleteAsync(lockKey);

            await using (var acquiredLease = await coordinationLock.TryAcquireAsync(TimeSpan.FromMinutes(10), CancellationToken.None))
            {
                Assert.That(acquiredLease.ShouldProceed, Is.True);
                Assert.That(await db.KeyExistsAsync(lockKey), Is.True);
            }

            Assert.That(await db.KeyExistsAsync(lockKey), Is.False, "DisposeAsync must execute Lua release on Redis.");
        }
        finally
        {
            await db.KeyDeleteAsync(lockKey);
        }
    }

    [Test]
    public async Task TC_UC049_019_IT_DurableIdempotence_SecondCycleDoesNotDuplicateApplicationOrAudit()
    {
        var startUtc = new DateTimeOffset(2026, 11, 18, 4, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(startUtc);
        await using var factory = new CustomWebApplicationFactory(timeProvider: clock);
        using var client = factory.CreateClient();

        var (_, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var todayVn = clock.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(factory.Services, ownerId, todayVn.AddDays(-10), todayVn.AddDays(30), 7);

        Guid adjId;
        using (var seedScope = factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == seeded.SeasonId);

            var adj = season.AdjustCarePlan(
                seeded.RecurringActionId, "Every 7 days", "Every 5 days", "Idempotence test",
                todayVn.AddDays(-1), todayVn.AddDays(-2), startUtc, newCycleIntervalDays: 5,
                targetStageId: seeded.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
            db.Entry(adj).State = EntityState.Added;
            adjId = adj.Id;
            await db.SaveChangesAsync();
        }

        using (var run1Scope = factory.Services.CreateScope())
        {
            var executor = run1Scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>();
            await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
        }

        DateTimeOffset? appliedAt1;
        DateOnly expectedDate1;
        byte[] rowVersion1;
        int auditCount1;
        using (var check1 = factory.Services.CreateScope())
        {
            var db = check1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var adj = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == adjId);
            var care = await db.ExpectedCares.AsNoTracking().SingleAsync(e => e.Id == seeded.RecurringExpectedCareId);
            var season = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == seeded.SeasonId);
            auditCount1 = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == seeded.SeasonId);

            Assert.That(adj.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
            appliedAt1 = adj.AppliedAt;
            expectedDate1 = care.ExpectedDate;
            rowVersion1 = season.RowVersion;
            Assert.That(auditCount1, Is.EqualTo(1));
        }

        clock.Advance(TimeSpan.FromMinutes(30));
        using (var run2Scope = factory.Services.CreateScope())
        {
            var executor = run2Scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>();
            await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
        }

        using (var check2 = factory.Services.CreateScope())
        {
            var db = check2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var adj = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == adjId);
            var care = await db.ExpectedCares.AsNoTracking().SingleAsync(e => e.Id == seeded.RecurringExpectedCareId);
            var season = await db.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == seeded.SeasonId);
            var auditCount2 = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == seeded.SeasonId);

            Assert.Multiple(() =>
            {
                Assert.That(adj.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
                Assert.That(adj.AppliedAt, Is.EqualTo(appliedAt1));
                Assert.That(care.ExpectedDate, Is.EqualTo(expectedDate1));
                Assert.That(season.RowVersion, Is.EqualTo(rowVersion1));
                Assert.That(auditCount2, Is.EqualTo(auditCount1));
            });
        }
    }

    [Test]
    public async Task TC_UC049_020_IT_PoisonRecordQuarantine_QuarantinesAfter3AttemptsWithoutAuditsOrStarvingOtherSeasons()
    {
        var startUtc = new DateTimeOffset(2026, 11, 18, 4, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(startUtc);
        var sink = new InMemoryLogSink();
        var failingHook = new TargetThrowingExecutionHook("Simulated timeout secret=PoisonSecretToken");

        await using var baseFactory = new CustomWebApplicationFactory(timeProvider: clock);
        await using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                services.AddSingleton<ISeasonalCarePlanAdjustmentExecutionHook>(failingHook);
            });
        });

        using var client = factory.CreateClient();
        var owner1Id = await SeedOwnerViaFactoryAsync(factory);
        var owner2Id = await SeedOwnerViaFactoryAsync(factory);
        var todayVn = clock.GetVietnamToday();

        var season1 = await SeedSeasonWithCarePlanAsync(factory.Services, owner1Id, todayVn.AddDays(-10), todayVn.AddDays(30), 7);
        var season2 = await SeedSeasonWithCarePlanAsync(factory.Services, owner2Id, todayVn.AddDays(-10), todayVn.AddDays(30), 7);

        Guid poisonAdjId;
        Guid healthyAdjId;
        using (var seedScope = factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var s1 = await db.CropSeasons
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == season1.SeasonId);
            var s2 = await db.CropSeasons
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == season2.SeasonId);

            var poisonAdj = s1.AdjustCarePlan(
                season1.RecurringActionId, "Every 7 days", "Every 5 days", "Poisoned adjustment",
                todayVn.AddDays(-1), todayVn.AddDays(-2), startUtc, newCycleIntervalDays: 5,
                targetStageId: season1.ActiveStageId, baselineLifecycle: s1.BaselineLifecycle).Value;
            db.Entry(poisonAdj).State = EntityState.Added;
            poisonAdjId = poisonAdj.Id;

            var healthyAdj = s2.AdjustCarePlan(
                season2.RecurringActionId, "Every 7 days", "Every 4 days", "Healthy adjustment",
                todayVn.AddDays(-1), todayVn.AddDays(-2), startUtc, newCycleIntervalDays: 4,
                targetStageId: season2.ActiveStageId, baselineLifecycle: s2.BaselineLifecycle).Value;
            db.Entry(healthyAdj).State = EntityState.Added;
            healthyAdjId = healthyAdj.Id;

            await db.SaveChangesAsync();
        }

        failingHook.TargetAdjustmentId = poisonAdjId;

        // Attempt 1: Season 1 -> FailureCount 1 (Pending + NextAttemptAt), Season 2 -> Applied (non-starving!)
        using (var s1 = factory.Services.CreateScope())
        {
            await s1.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>()
                .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
        }

        using (var c1 = factory.Services.CreateScope())
        {
            var db = c1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var poison = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == poisonAdjId);
            var healthy = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == healthyAdjId);
            var s1Audits = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == season1.SeasonId);

            Assert.Multiple(() =>
            {
                Assert.That(poison.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
                Assert.That(poison.FailureCount, Is.EqualTo(1));
                Assert.That(poison.ErrorMessage, Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.TransientTimeout));
                Assert.That(poison.NextAttemptAt, Is.EqualTo(startUtc.AddMinutes(30)));
                Assert.That(s1Audits, Is.EqualTo(0));
                Assert.That(healthy.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
            });
        }

        // Attempt 2 (+30m)
        clock.Advance(TimeSpan.FromMinutes(30));
        using (var s2 = factory.Services.CreateScope())
        {
            await s2.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>()
                .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
        }

        using (var c2 = factory.Services.CreateScope())
        {
            var db = c2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var poison = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == poisonAdjId);
            var s1AuditCount2 = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == season1.SeasonId);
            Assert.Multiple(() =>
            {
                Assert.That(poison.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
                Assert.That(poison.FailureCount, Is.EqualTo(2));
                Assert.That(s1AuditCount2, Is.EqualTo(0));
            });
        }

        // Attempt 3 (+30m) -> Terminal Failed + 0 ChangeHistory + 1 LogLevel.Error without raw exception text
        clock.Advance(TimeSpan.FromMinutes(30));
        using (var s3 = factory.Services.CreateScope())
        {
            await s3.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>()
                .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
        }

        using (var c3 = factory.Services.CreateScope())
        {
            var db = c3.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var poison = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == poisonAdjId);
            var s1AuditCount3 = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == season1.SeasonId);
            var errorLogs = sink.Events.Where(e =>
                e.Level == LogEventLevel.Error &&
                e.RenderMessage(CultureInfo.InvariantCulture).Contains(poisonAdjId.ToString(), StringComparison.OrdinalIgnoreCase)).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(poison.Status, Is.EqualTo(CarePlanAdjustmentStatus.Failed));
                Assert.That(poison.FailureCount, Is.EqualTo(3));
                Assert.That(poison.ErrorMessage, Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.TransientTimeout));
                Assert.That(s1AuditCount3, Is.EqualTo(0));
                Assert.That(errorLogs, Has.Count.EqualTo(1));
                Assert.That(sink.Events.Any(e => e.RenderMessage(CultureInfo.InvariantCulture).Contains("PoisonSecretToken", StringComparison.Ordinal)), Is.False);
            });
        }
    }

    [Test]
    public async Task TC_UC049_022_IT_AuditModelCompliance_RecordsUserActorOnImmediateAndBackgroundJobActorOnDeferred()
    {
        var startUtc = TimeProvider.System.GetUtcNow();
        var clock = new FakeTimeProvider(startUtc);
        await using var factory = new CustomWebApplicationFactory(timeProvider: clock);
        using var client = factory.CreateClient();

        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var todayVn = clock.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(factory.Services, ownerId, todayVn.AddDays(-5), todayVn.AddDays(30), 7);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var immediateResp = await client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.RecurringActionId,
                AdjustedRule = "Every 5 days",
                Reason = "Immediate HTTP adjustment",
                EffectiveDate = todayVn,
                NewCycleIntervalDays = 5,
                RowVersion = seeded.RowVersionBase64
            });
        Assert.That(immediateResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var immediateDto = await immediateResp.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(JsonOptions);

        clock.Advance(TimeSpan.FromSeconds(1));

        var deferredResp = await client.PostAsJsonAsync(
            $"/api/crop-seasons/{seeded.SeasonId}/care-plan/adjustments",
            new AdjustCarePlanRequest
            {
                CareActionId = seeded.RecurringActionId,
                AdjustedRule = "Every 4 days",
                Reason = "Future adjustment for JOB-04",
                EffectiveDate = todayVn.AddDays(1),
                NewCycleIntervalDays = 4,
                RowVersion = immediateDto!.NewRowVersion
            });
        Assert.That(deferredResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var pending = await deferredResp.Content.ReadFromJsonAsync<AdjustCarePlanResponse>(JsonOptions);
        Assert.That(pending!.Status, Is.EqualTo("Pending"));
        Assert.That(pending.EffectiveDate, Is.EqualTo(todayVn.AddDays(1)));
        Assert.That(pending.AppliedAt, Is.Null);

        clock.Advance(TimeSpan.FromDays(1));
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var scope = factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>()
                .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
        }

        using var verifyScope = factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var histories = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == "CropSeason" && h.EntityId == seeded.SeasonId)
            .OrderBy(h => h.ChangedAt)
            .ToListAsync();

        Assert.That(histories, Has.Count.EqualTo(3));
        Assert.Multiple(() =>
        {
            Assert.That(histories[0].ActorType, Is.EqualTo(ActorType.User));
            Assert.That(histories[0].ChangedBy, Is.EqualTo(ownerId));
            Assert.That(histories[0].ChangedFields, Is.EqualTo("CarePlanAdjustments,ExpectedCares"));

            Assert.That(histories[1].ActorType, Is.EqualTo(ActorType.User));
            Assert.That(histories[1].ChangedBy, Is.EqualTo(ownerId));
            Assert.That(histories[1].ChangedFields, Is.EqualTo("CarePlanAdjustments"));

            Assert.That(histories[2].ActorType, Is.EqualTo(ActorType.BackgroundJob));
            Assert.That(histories[2].ChangedBy, Is.Null);
            Assert.That(histories[2].ChangedFields, Is.EqualTo("ExpectedCares,CarePlanAdjustments"));
        });
    }

    [Test]
    public async Task TC_UC049_034_IT_FailureAfterConcurrentApply_ConditionalSqlUpdateDoesNotOverwriteAppliedReceipt()
    {
        var startUtc = new DateTimeOffset(2026, 11, 18, 4, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(startUtc);
        ConcurrentApplyThenThrowHook? hook = null;

        await using var baseFactory = new CustomWebApplicationFactory(timeProvider: clock);
        await using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ISeasonalCarePlanAdjustmentExecutionHook>(sp =>
                {
                    hook ??= new ConcurrentApplyThenThrowHook(sp.GetRequiredService<IServiceScopeFactory>(), startUtc);
                    return hook;
                });
            });
        });

        using var client = factory.CreateClient();
        var ownerId = await SeedOwnerViaFactoryAsync(factory);
        var todayVn = clock.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(factory.Services, ownerId, todayVn.AddDays(-10), todayVn.AddDays(30), 7);

        Guid adjId;
        using (var seedScope = factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == seeded.SeasonId);

            var seededAdj = season.AdjustCarePlan(
                seeded.RecurringActionId, "Every 7 days", "Every 5 days", "Race with concurrent apply",
                todayVn.AddDays(-1), todayVn.AddDays(-2), startUtc, newCycleIntervalDays: 5,
                targetStageId: seeded.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
            db.Entry(seededAdj).State = EntityState.Added;
            adjId = seededAdj.Id;
            await db.SaveChangesAsync();
        }

        using (var runScope = factory.Services.CreateScope())
        {
            await runScope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>()
                .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
        }

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var adj = await verifyDb.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == adjId);

        Assert.Multiple(() =>
        {
            Assert.That(adj.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
            Assert.That(adj.FailureCount, Is.EqualTo(0));
            Assert.That(adj.ErrorMessage, Is.Null);
            Assert.That(adj.NextAttemptAt, Is.Null);
        });
    }

    [Test]
    public async Task TC_UC049_035_IT_SqlConcurrencyConflict_RetriesOnNextCycleWithoutIncrementingFailureCount()
    {
        var startUtc = new DateTimeOffset(2026, 11, 18, 4, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(startUtc);
        ConcurrentSeasonBumpOnceHook? hook = null;

        await using var baseFactory = new CustomWebApplicationFactory(timeProvider: clock);
        await using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ISeasonalCarePlanAdjustmentExecutionHook>(sp =>
                {
                    hook ??= new ConcurrentSeasonBumpOnceHook(sp.GetRequiredService<IServiceScopeFactory>());
                    return hook;
                });
            });
        });

        using var client = factory.CreateClient();
        var ownerId = await SeedOwnerViaFactoryAsync(factory);
        var todayVn = clock.GetVietnamToday();
        var seeded = await SeedSeasonWithCarePlanAsync(factory.Services, ownerId, todayVn.AddDays(-10), todayVn.AddDays(30), 7);

        Guid adjId;
        using (var seedScope = factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == seeded.SeasonId);

            var adj = season.AdjustCarePlan(
                seeded.RecurringActionId, "Every 7 days", "Every 5 days", "Concurrency retry test",
                todayVn.AddDays(-1), todayVn.AddDays(-2), startUtc, newCycleIntervalDays: 5,
                targetStageId: seeded.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
            db.Entry(adj).State = EntityState.Added;
            adjId = adj.Id;
            await db.SaveChangesAsync();
        }

        // Cycle 1: hook bumps CropSeason.RowVersion on SQL Server -> DbUpdateConcurrencyException
        using (var run1Scope = factory.Services.CreateScope())
        {
            await run1Scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>()
                .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
        }

        using (var verify1Scope = factory.Services.CreateScope())
        {
            var db = verify1Scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var adj = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == adjId);
            var audits = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == seeded.SeasonId);

            Assert.Multiple(() =>
            {
                Assert.That(adj.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
                Assert.That(adj.FailureCount, Is.EqualTo(0));
                Assert.That(adj.NextAttemptAt, Is.Null);
                Assert.That(audits, Is.EqualTo(0));
            });
        }

        // Cycle 2: hook does not interfere -> reloads fresh RowVersion and applies cleanly
        using (var run2Scope = factory.Services.CreateScope())
        {
            await run2Scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>()
                .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
        }

        using (var verify2Scope = factory.Services.CreateScope())
        {
            var db = verify2Scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var adj = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == adjId);
            var audits = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == seeded.SeasonId);

            Assert.Multiple(() =>
            {
                Assert.That(adj.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
                Assert.That(adj.FailureCount, Is.EqualTo(0));
                Assert.That(audits, Is.EqualTo(1));
            });
        }
    }

    [Test]
    public async Task TC_UC049_036_IT_Revalidation_SupersedesStageClosed_SeasonClosed_AndOneTimeOutOfBounds()
    {
        var startUtc = new DateTimeOffset(2026, 11, 18, 4, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(startUtc);
        await using var factory = new CustomWebApplicationFactory(timeProvider: clock);
        using var client = factory.CreateClient();

        var (_, _, _, _, owner1Id) = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var owner2Id = await SeedOwnerViaFactoryAsync(factory);
        var owner3Id = await SeedOwnerViaFactoryAsync(factory);
        var todayVn = clock.GetVietnamToday();

        // Scenario A: Target stage closed after transition to stage 2
        var stageClosedSeason = await SeedSeasonWithCarePlanAsync(factory.Services, owner1Id, todayVn.AddDays(-20), todayVn.AddDays(30), 7);
        Guid stageClosedAdjId;
        using (var sScope = factory.Services.CreateScope())
        {
            var db = sScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == stageClosedSeason.SeasonId);

            var stageClosedAdj = season.AdjustCarePlan(
                stageClosedSeason.RecurringActionId, "Every 7 days", "Every 5 days", "User stage 1 reason",
                todayVn.AddDays(-1), todayVn.AddDays(-3), startUtc, newCycleIntervalDays: 5,
                targetStageId: stageClosedSeason.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
            db.Entry(stageClosedAdj).State = EntityState.Added;
            stageClosedAdjId = stageClosedAdj.Id;

            var reviewResult = season.ReviewStageTransition(
                stageClosedSeason.ActiveStageId, todayVn.AddDays(-2), "Stage 1 finished",
                StageReviewDecision.Transition, null, null, true, season.BaselineLifecycle, null);
            Assert.That(reviewResult.IsSuccess, Is.True);
            db.Entry(reviewResult.Value).State = EntityState.Added;
            foreach (var care in season.Stages.Single(s => s.Status == CropSeasonStageStatus.Active).ExpectedCares)
            {
                db.Entry(care).State = EntityState.Added;
            }

            await db.SaveChangesAsync();
        }

        // Scenario B: Season closed while pending adjustment remains due
        var closedSeason = await SeedSeasonWithCarePlanAsync(factory.Services, owner2Id, todayVn.AddDays(-15), todayVn.AddDays(30), 7);
        Guid closedSeasonAdjId;
        using (var cScope = factory.Services.CreateScope())
        {
            var db = cScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == closedSeason.SeasonId);

            var closedAdj = season.AdjustCarePlan(
                closedSeason.RecurringActionId, "Every 7 days", "Every 5 days", "User closed season reason",
                todayVn.AddDays(-1), todayVn.AddDays(-3), startUtc, newCycleIntervalDays: 5,
                targetStageId: closedSeason.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
            db.Entry(closedAdj).State = EntityState.Added;
            closedSeasonAdjId = closedAdj.Id;

            Assert.That(season.CloseSeason(todayVn, allTasksFinishedOrCancelled: true).IsSuccess, Is.True);
            await db.SaveChangesAsync();
        }

        // Scenario C: OneTime adjustment whose NewOneTimeDate exceeds season.EndDate
        var boundsSeason = await SeedSeasonWithCarePlanAsync(factory.Services, owner3Id, todayVn.AddDays(-10), todayVn.AddDays(10), 7);
        Guid outOfBoundsAdjId;
        using (var bScope = factory.Services.CreateScope())
        {
            var db = bScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == boundsSeason.SeasonId);

            var boundsAdj = season.AdjustCarePlan(
                boundsSeason.OneTimeActionId, "Stage start", "Out of bounds date", "User one-time reason",
                todayVn.AddDays(-1), todayVn.AddDays(-3), startUtc, newOneTimeDate: todayVn.AddDays(5),
                targetStageId: boundsSeason.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
            db.Entry(boundsAdj).State = EntityState.Added;
            outOfBoundsAdjId = boundsAdj.Id;
            await db.SaveChangesAsync();

            await db.CarePlanAdjustments
                .Where(a => a.Id == outOfBoundsAdjId)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.NewOneTimeDate, todayVn.AddDays(25)));
        }

        using (var runScope = factory.Services.CreateScope())
        {
            await runScope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>()
                .ExecuteCycleAsync(Guid.Empty, CancellationToken.None);
        }

        using (var verifyScope = factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var adjStage = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == stageClosedAdjId);
            var adjSeason = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == closedSeasonAdjId);
            var adjBounds = await db.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == outOfBoundsAdjId);

            var histStage = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == stageClosedSeason.SeasonId);
            var histSeason = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == closedSeason.SeasonId);
            var histBounds = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == boundsSeason.SeasonId);

            Assert.Multiple(() =>
            {
                Assert.That(adjStage.Status, Is.EqualTo(CarePlanAdjustmentStatus.Superseded));
                Assert.That(adjStage.ErrorMessage, Is.EqualTo("Target stage is no longer active"));
                Assert.That(histStage.ActorType, Is.EqualTo(ActorType.BackgroundJob));
                Assert.That(histStage.ChangedBy, Is.Null);
                Assert.That(histStage.ChangedFields, Is.EqualTo("CarePlanAdjustments"));
                Assert.That(histStage.Reason, Is.EqualTo("Target stage is no longer active"));

                Assert.That(adjSeason.Status, Is.EqualTo(CarePlanAdjustmentStatus.Superseded));
                Assert.That(adjSeason.ErrorMessage, Is.EqualTo("Crop season is closed"));
                Assert.That(histSeason.ActorType, Is.EqualTo(ActorType.BackgroundJob));
                Assert.That(histSeason.Reason, Is.EqualTo("Crop season is closed"));

                Assert.That(adjBounds.Status, Is.EqualTo(CarePlanAdjustmentStatus.Superseded));
                Assert.That(adjBounds.ErrorMessage, Is.EqualTo("OneTime date out of active season bounds"));
                Assert.That(histBounds.ActorType, Is.EqualTo(ActorType.BackgroundJob));
                Assert.That(histBounds.Reason, Is.EqualTo("OneTime date out of active season bounds"));
            });
        }
    }

    [Test]
    public async Task TC_UC049_037_IT_KeysetCursorWrap_ResetsToEmptyAtEndAndProcessesLowerSeasonIdNextCycle()
    {
        var startUtc = new DateTimeOffset(2026, 11, 18, 4, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(startUtc);
        await using var factory = new CustomWebApplicationFactory(timeProvider: clock);
        using var client = factory.CreateClient();

        var (_, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        var todayVn = clock.GetVietnamToday();
        var lowSeason = await SeedSeasonWithCarePlanAsync(factory.Services, ownerId, todayVn.AddDays(-10), todayVn.AddDays(30), 7);

        Guid adjId;
        using (var seedScope = factory.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(s => s.BaselineLifecycle).ThenInclude(l => l!.Stages).ThenInclude(ls => ls.SeasonalStages).ThenInclude(ss => ss.CareActions)
                .Include(s => s.CarePlan).ThenInclude(p => p!.Adjustments)
                .Include(s => s.Stages).ThenInclude(s => s.ExpectedCares)
                .SingleAsync(s => s.Id == lowSeason.SeasonId);

            var seededAdj = season.AdjustCarePlan(
                lowSeason.RecurringActionId, "Every 7 days", "Every 5 days", "Lower ID wrap test",
                todayVn.AddDays(-1), todayVn.AddDays(-2), startUtc, newCycleIntervalDays: 5,
                targetStageId: lowSeason.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
            db.Entry(seededAdj).State = EntityState.Added;
            adjId = seededAdj.Id;
            await db.SaveChangesAsync();
        }

        var maxCursor = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        Guid nextCursor;
        using (var wrapScope = factory.Services.CreateScope())
        {
            var executor = wrapScope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>();
            nextCursor = await executor.ExecuteCycleAsync(maxCursor, CancellationToken.None);
        }

        Assert.That(nextCursor, Is.EqualTo(Guid.Empty), "Reaching end of table with < BatchSize rows must wrap cursor back to Guid.Empty.");

        using (var processScope = factory.Services.CreateScope())
        {
            var executor = processScope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>();
            await executor.ExecuteCycleAsync(nextCursor, CancellationToken.None);
        }

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var adj = await verifyDb.CarePlanAdjustments.AsNoTracking().SingleAsync(a => a.Id == adjId);
        Assert.That(adj.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
    }

    private static async Task CleanupRedisLockAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var multiplexer = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>();
        var redisOptions = scope.ServiceProvider.GetRequiredService<IOptions<RedisOptions>>();
        var lockKey = $"{redisOptions.Value.KeyPrefix}:{SeasonalCarePlanEffectiveAdjustmentProcessor.LockKeySuffix}";
        await multiplexer.GetDatabase().KeyDeleteAsync(lockKey);
    }

    [Test]
    public async Task Rf30_CareDueStore_ProjectsOnlyAppliedDatedAdjustmentsWithoutChangingCandidateOrCursor()
    {
        var now = new DateTimeOffset(2027, 4, 11, 4, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(now);
        var today = clock.GetVietnamToday();
        await using var factory = new CustomWebApplicationFactory(timeProvider: clock);
        var ownerId = await SeedOwnerViaFactoryAsync(factory);
        var seeded = await SeedSeasonWithCarePlanAsync(factory.Services, ownerId, today.AddDays(-6), today.AddDays(30), 7);
        var dueDate = today.AddDays(1);
        Guid appliedId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons
                .Include(item => item.BaselineLifecycle).ThenInclude(lifecycle => lifecycle!.Stages)
                    .ThenInclude(stage => stage.SeasonalStages).ThenInclude(stage => stage.CareActions)
                .Include(item => item.CarePlan).ThenInclude(plan => plan!.Adjustments)
                .Include(item => item.Stages).ThenInclude(stage => stage.ExpectedCares)
                .SingleAsync(item => item.Id == seeded.SeasonId);
            var applied = season.AdjustCarePlan(seeded.OneTimeActionId, "Original", "Updated field date",
                "Verified field schedule", today.AddDays(-1), today, now, newOneTimeDate: dueDate,
                targetStageId: seeded.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
            var instructions = season.AdjustCarePlan(seeded.OneTimeActionId, "Original", "Updated instruction",
                "Use the new hand tool", today, today, now, targetStageId: seeded.ActiveStageId,
                baselineLifecycle: season.BaselineLifecycle).Value;
            var pending = season.AdjustCarePlan(seeded.OneTimeActionId, "Updated", "Future schedule",
                "Expected field access", today.AddDays(5), today, now, newOneTimeDate: today.AddDays(6),
                targetStageId: seeded.ActiveStageId, baselineLifecycle: season.BaselineLifecycle).Value;
            await db.AddRangeAsync(applied, instructions, pending);
            await db.SaveChangesAsync();
            appliedId = applied.Id;
            Assert.That(applied.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
            Assert.That(instructions.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
            Assert.That(pending.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
        }

        using var readScope = factory.Services.CreateScope();
        var dbRead = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await dbRead.Database.OpenConnectionAsync();
        var connection = (SqlConnection)dbRead.Database.GetDbConnection();
        connection.StatisticsEnabled = true;
        var store = new EfCareDueReminderStore(dbRead, clock, Options.Create(new ReminderJobsOptions()));
        var ct = TestContext.CurrentContext.CancellationToken;
        Guid cursor = Guid.Empty;
        for (var repeat = 0; repeat < 3; repeat++)
        {
            connection.ResetStatistics();
            // Compare the snapshot query with the pre-RF-28 entity materialization on the same rows.
            var adjustments = dbRead.CarePlanAdjustments.AsNoTracking()
                .Where(item => item.SeasonalCarePlan != null && item.SeasonalCarePlan.CropSeasonId == seeded.SeasonId);
            connection.ResetStatistics();
            var legacyRows = await adjustments
                .Select(item => new { Adjustment = item, item.SeasonalCarePlan!.CropSeasonId })
                .ToListAsync(ct);
            var legacyStats = connection.RetrieveStatistics();

            connection.ResetStatistics();
            var projected = await adjustments
                .Where(item => item.Status == CarePlanAdjustmentStatus.Applied
                    && item.NewOneTimeDate != null && item.AppliedAt != null)
                .Select(item => new AppliedOneTimeAdjustmentSnapshot(
                    item.Id, item.TargetCropSeasonStageId, item.CareActionId, true, item.NewOneTimeDate, item.AppliedAt))
                .ToListAsync(ct);
            var projectedStats = connection.RetrieveStatistics();

            var legacyApplied = legacyRows.Where(row => row.Adjustment.Status == CarePlanAdjustmentStatus.Applied
                && row.Adjustment.NewOneTimeDate != null && row.Adjustment.AppliedAt != null).Single().Adjustment;
            var projection = projected.Single();
            Assert.Multiple(() =>
            {
                Assert.That(legacyRows, Has.Count.EqualTo(3));
                Assert.That(projection.AdjustmentId, Is.EqualTo(legacyApplied.Id));
                Assert.That(projection.TargetCropSeasonStageId, Is.EqualTo(legacyApplied.TargetCropSeasonStageId));
                Assert.That(projection.CareActionId, Is.EqualTo(legacyApplied.CareActionId));
                Assert.That(projection.NewOneTimeDate, Is.EqualTo(legacyApplied.NewOneTimeDate));
                Assert.That(projection.AppliedAt, Is.EqualTo(legacyApplied.AppliedAt));
                Assert.That((long)projectedStats["SelectRows"]!, Is.LessThan((long)legacyStats["SelectRows"]!));
                Assert.That((long)projectedStats["BytesReceived"]!, Is.LessThan((long)legacyStats["BytesReceived"]!));
                Assert.That(projectedStats["ServerRoundtrips"], Is.EqualTo(legacyStats["ServerRoundtrips"]));
            });
            await TestContext.Progress.WriteLineAsync($"RF28_COMPARISON repeat={repeat + 1} "
                + $"old_bytes={legacyStats["BytesReceived"]} projected_bytes={projectedStats["BytesReceived"]} "
                + $"old_rows={legacyStats["SelectRows"]} projected_rows={projectedStats["SelectRows"]} "
                + $"old_roundtrips={legacyStats["ServerRoundtrips"]} projected_roundtrips={projectedStats["ServerRoundtrips"]}");

            connection.ResetStatistics();
            var batch = await store.GetCandidateBatchAsync(Guid.Empty, 100, ct);
            var item = batch.Single(candidate => candidate.CropSeasonId == seeded.SeasonId
                && candidate.Recurrence == CareActionRecurrence.OneTime);
            var adjustment = item.Adjustments.Single();
            cursor = item.ExpectedCareId;
            Assert.Multiple(() =>
            {
                Assert.That(item.ExpectedDate, Is.EqualTo(dueDate));
                Assert.That(adjustment.AdjustmentId, Is.EqualTo(appliedId));
                Assert.That(adjustment.TargetCropSeasonStageId, Is.EqualTo(seeded.ActiveStageId));
                Assert.That(adjustment.CareActionId, Is.EqualTo(seeded.OneTimeActionId));
                Assert.That(adjustment.NewOneTimeDate, Is.EqualTo(dueDate));
                Assert.That(adjustment.AppliedAt, Is.EqualTo(now));
                Assert.That(adjustment.IsApplied, Is.True);
            });
            var stats = connection.RetrieveStatistics();
            await TestContext.Progress.WriteLineAsync($"RF28_REMINDER repeat={repeat + 1} bytes={stats["BytesReceived"]} rows={stats["SelectRows"]}"
                + $" roundtrips={stats["ServerRoundtrips"]} adjustments={item.Adjustments.Count}");
        }

        Assert.That(await store.GetCandidateBatchAsync(cursor, 100, ct),
            Has.None.Matches<CareDueReminderCandidate>(item => item.ExpectedCareId == cursor));
    }

    private static async Task<SeededJobSeason> SeedSeasonWithCarePlanAsync(
        IServiceProvider services,
        Guid ownerId,
        DateOnly startDate,
        DateOnly? endDate,
        int recurringCycleDays)
    {
        var planted = await PlantSpatialSeeder.SeedPlantAsync(services, ownerId);
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var lifecycle = VarietyLifecycle.Create(planted.OrchardId, planted.VarietyId, new DateOnly(2026, 1, 1), 1).Value;
        var stage = lifecycle.AddLifecycleStage(1, "Vegetative", "Standard guidance").Value;
        var seasonalStage1 = stage.AddSeasonalStage(1, "Stage 1").Value;
        var seasonalStage2 = stage.AddSeasonalStage(2, "Stage 2").Value;
        var recurringAction = seasonalStage1.AddCareAction("Watering", CareActionRecurrence.Recurring, recurringCycleDays, null, "Routine irrigation").Value;
        var secondRecurringAction = seasonalStage1.AddCareAction("Weeding", CareActionRecurrence.Recurring, 14, null, "Canopy weeding").Value;
        var oneTimeAction = seasonalStage1.AddCareAction("Fertilizing", CareActionRecurrence.OneTime, null, "Initial", "Basal fertilizing").Value;
        _ = seasonalStage2.AddCareAction("HarvestPrep", CareActionRecurrence.Recurring, 10, null, "Stage 2 care").Value;

        db.VarietyLifecycles.Add(lifecycle);
        await db.SaveChangesAsync();

        var position = await db.PlantPositions
            .Include(pp => pp.PlantingRow!)
                .ThenInclude(r => r.Zone)
            .SingleAsync(pp => pp.Id == planted.PositionId);
        var zone = position.PlantingRow!.Zone!;

        var season = CropSeason.Create(
            zone.Id,
            planted.VarietyId,
            stage.Id,
            lifecycle.Id,
            seasonalStage1.Id,
            $"JobSeason_{Guid.NewGuid():N}"[..20],
            startDate,
            endDate,
            lifecycle,
            zone).Value;

        var review1Date = endDate.HasValue && startDate.AddDays(10) > endDate.Value ? endDate.Value : startDate.AddDays(10);
        var review2Date = endDate.HasValue && startDate.AddDays(15) > endDate.Value ? endDate.Value : startDate.AddDays(15);

        Assert.That(season.ApplyCarePlan(
            lifecycle,
            startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate.AddDays(4) },
            new Dictionary<Guid, DateOnly>
            {
                [seasonalStage1.Id] = review1Date,
                [seasonalStage2.Id] = review2Date
            }).IsSuccess, Is.True);

        db.CropSeasons.Add(season);
        await db.SaveChangesAsync();

        var activeStage = season.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
        var recurringCare = activeStage.ExpectedCares.Single(e => e.CareActionId == recurringAction.Id);

        return new SeededJobSeason(
            planted.OrchardId,
            zone.Id,
            season.Id,
            season.CarePlan!.Id,
            activeStage.Id,
            recurringAction.Id,
            secondRecurringAction.Id,
            oneTimeAction.Id,
            recurringCare.Id,
            Convert.ToBase64String(season.RowVersion));
    }

    private async Task<Guid> SeedVerifiedCareTaskAsync(
        IServiceProvider services,
        Guid orchardId,
        Guid zoneId,
        Guid seasonId,
        Guid stageId,
        Guid expectedCareId,
        DateOnly verifiedLocalDate,
        DateTimeOffset verifiedAtUtc,
        Guid ownerId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons
            .Include(s => s.Zone)
            .Include(s => s.Stages).ThenInclude(st => st.ExpectedCares)
            .SingleAsync(s => s.Id == seasonId);
        var stage = season.Stages.Single(s => s.Id == stageId);
        var expectedCare = stage.ExpectedCares.Single(e => e.Id == expectedCareId);

        var currentDate = expectedCare.ExpectedDate;
        var tolerance = expectedCare.DueWindowEnd.DayNumber - expectedCare.DueWindowStart.DayNumber;
        expectedCare.UpdateDate(verifiedLocalDate, tolerance);
        var taskResult = CareTask.Create(
            orchardId, CareTaskType.RoutineCare, CareTaskTargetScope.Zone,
            verifiedLocalDate, CareTaskExecutionMethod.Personal,
            seasonId, season, stageId, stage, expectedCareId, expectedCare,
            targetZoneId: zoneId, targetZone: season.Zone);
        Assert.That(taskResult.IsSuccess, Is.True, taskResult.Error.Code);
        var task = taskResult.Value;

        Assert.That(task.Start(verifiedAtUtc.AddHours(-2)).IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(verifiedAtUtc.AddHours(-1), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        Assert.That(task.Verify(ownerId, ownerId, verifiedAtUtc, actualVerifiedDate: verifiedLocalDate).IsSuccess, Is.True);

        expectedCare.UpdateDate(currentDate, tolerance);
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();
        _seededVerifiedTaskIds.TryAdd(task.Id, 0);
        return task.Id;
    }

    private async Task CleanupSeededCareTasksAsync(IServiceProvider services, Guid[] taskIds)
    {
        if (taskIds.Length == 0)
        {
            return;
        }

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.CareTasks
            .IgnoreQueryFilters()
            .Where(t => taskIds.Contains(t.Id))
            .ExecuteDeleteAsync();

        foreach (var id in taskIds)
        {
            _seededVerifiedTaskIds.TryRemove(id, out _);
        }
    }

    private sealed record SeededJobSeason(
        Guid OrchardId,
        Guid ZoneId,
        Guid SeasonId,
        Guid CarePlanId,
        Guid ActiveStageId,
        Guid RecurringActionId,
        Guid SecondRecurringActionId,
        Guid OneTimeActionId,
        Guid RecurringExpectedCareId,
        string RowVersionBase64);

    private static Task<Guid> SeedOwnerViaFactoryAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory)
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        return TestAuthHelpers.SeedUserAsync(
            factory,
            $"job_{unique}",
            $"job_{unique}@hqscare.com",
            "StrongPassword123!",
            role: Roles.OrchardOwner);
    }

    private sealed class CycleCompletionObserver : IDisposable
    {
        private readonly SemaphoreSlim _completedSignal = new(0);
        private int _completedCount;

        public void Dispose() => _completedSignal.Dispose();

        public void RecordCompleted()
        {
            Interlocked.Increment(ref _completedCount);
            _completedSignal.Release();
        }

        public async Task WaitForCycleAsync(int expectedCount, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (Volatile.Read(ref _completedCount) < expectedCount)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero || !await _completedSignal.WaitAsync(remaining))
                {
                    throw new TimeoutException($"Timed out waiting for cycle completion #{expectedCount}.");
                }
            }
        }
    }

    private sealed class ObservingCycleExecutor(
        ISeasonalCarePlanAdjustmentCycleExecutor inner,
        CycleCompletionObserver observer) : ISeasonalCarePlanAdjustmentCycleExecutor
    {
        public async Task<Guid> ExecuteCycleAsync(Guid lastProcessedSeasonId, CancellationToken stoppingToken)
        {
            var cursor = await inner.ExecuteCycleAsync(lastProcessedSeasonId, stoppingToken);
            observer.RecordCompleted();
            return cursor;
        }
    }

    private sealed class SynchronizedFakeTimeProvider(DateTimeOffset startUtc) : TimeProvider, IDisposable
    {
        private readonly FakeTimeProvider _inner = new(startUtc);
        private readonly SemaphoreSlim _delaySignal = new(0);
        private int _delayCount;

        public void Dispose() => _delaySignal.Dispose();

        public override DateTimeOffset GetUtcNow() => _inner.GetUtcNow();

        public void Advance(TimeSpan delta) => _inner.Advance(delta);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = _inner.CreateTimer(callback, state, dueTime, period);
            if (dueTime > SeasonalCarePlanEffectiveAdjustmentProcessor.MaxCycleRunTime && dueTime != Timeout.InfiniteTimeSpan)
            {
                Interlocked.Increment(ref _delayCount);
                _delaySignal.Release();
            }

            return timer;
        }

        public async Task WaitForDelayRegistrationAsync(int expectedCount, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (Volatile.Read(ref _delayCount) < expectedCount)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero || !await _delaySignal.WaitAsync(remaining))
                {
                    throw new TimeoutException($"Timed out waiting for delay registration #{expectedCount}.");
                }
            }
        }
    }

    private sealed class TargetThrowingExecutionHook(string message) : ISeasonalCarePlanAdjustmentExecutionHook
    {
        public Guid TargetAdjustmentId { get; set; }

        public Task BeforeSaveAdjustmentAsync(Guid adjustmentId, Guid cropSeasonId, CancellationToken ct)
        {
            if (adjustmentId == TargetAdjustmentId)
            {
                throw new TimeoutException(message);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class ConcurrentApplyThenThrowHook(
        IServiceScopeFactory scopeFactory,
        DateTimeOffset appliedAtUtc) : ISeasonalCarePlanAdjustmentExecutionHook
    {
        public async Task BeforeSaveAdjustmentAsync(Guid adjustmentId, Guid cropSeasonId, CancellationToken ct)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var expectedDate = DateOnly.FromDateTime(appliedAtUtc.UtcDateTime);

            await db.CarePlanAdjustments
                .Where(a => a.Id == adjustmentId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(a => a.Status, CarePlanAdjustmentStatus.Applied)
                        .SetProperty(a => a.AppliedAt, appliedAtUtc)
                        .SetProperty(a => a.AppliedExpectedDate, expectedDate),
                    ct);

            throw new TimeoutException("Simulated timeout after concurrent external apply");
        }
    }

    private sealed class ConcurrentSeasonBumpOnceHook(IServiceScopeFactory scopeFactory)
        : ISeasonalCarePlanAdjustmentExecutionHook
    {
        private int _triggered;

        public async Task BeforeSaveAdjustmentAsync(Guid adjustmentId, Guid cropSeasonId, CancellationToken ct)
        {
            if (Interlocked.Exchange(ref _triggered, 1) != 0)
            {
                return;
            }

            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var season = await db.CropSeasons.SingleAsync(s => s.Id == cropSeasonId, ct);
            db.Entry(season).Property(x => x.SeasonName).IsModified = true;
            await db.SaveChangesAsync(ct);
        }
    }
}
