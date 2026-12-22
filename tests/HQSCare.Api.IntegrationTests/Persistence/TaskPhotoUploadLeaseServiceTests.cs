using System.Data.Common;
using System.Threading.Channels;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Findings;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

/// <summary>
/// Integration tests for <see cref="ITaskPhotoUploadLeaseService"/> and <see cref="TaskPhotoUploadLeaseService"/>
/// on real SQL Server verifying two-tier <c>sp_getapplock</c> ordering and return codes (-1/-2/-3/other negative),
/// 15 slots / 150 MiB staging quota (ERR-16), 2 GiB UTC daily ceiling (ERR-22), logical ceiling 507 (ERR-23),
/// physical telemetry fail-closed 503 (ERR-24), idempotent Reconcile and replay (200/409/410/422),
/// atomic CAS Finalize and Complete-vs-Cleanup coordination, crash-resumable cleanup exact-once refund,
/// Acquire/Finalize commit-unknown recovery via <c>ResolveUploadAttemptAsync</c>, and fail-closed
/// <c>TerminationAmbiguous</c> indefinite liability retention (<c>RequiresManualReconciliation = true</c>).
/// SPEC §3.3 ERR-16..33, §5.2 DATA-01..07, §5.3 OPS-02, IT-EXV-027..038, IT-EXV-042.
/// </summary>
[TestFixture]
[NonParallelizable]
public class TaskPhotoUploadLeaseServiceTests
{
    private const long TenMiB = 10L * 1024 * 1024;
    private const long OneHundredFiftyMiB = 150L * 1024 * 1024;
    private const long TwoGiB = 2L * 1024 * 1024 * 1024;
    private const long NineGiB = 9L * 1024 * 1024 * 1024;
    private const long TenGiB = 10L * 1024 * 1024 * 1024;
    private static readonly DateTimeOffset BaseUtc = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    private sealed class SettableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;

        public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private readonly System.Collections.Concurrent.ConcurrentBag<IServiceScope> _createdScopes = [];
    private SettableTimeProvider _timeProvider = null!;
    private LeaseSqlTestInterceptor _sqlInterceptor = null!;
    private CustomWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _testFactory = null!;
    private HttpClient _client = null!;
    private TelemetrySourceStub _telemetrySource = null!;

    [Order(1)]
    [TestCase(0, 0, false, true)]
    [TestCase(123, 0, false, false)]
    [TestCase(0, -181, false, false)]
    [TestCase(0, 0, true, false)]
    public async Task StorageTelemetryWriter_EmptyLedgerRequiresFreshEmptyStorage(
        long bytes, int minutes, bool priorIngestion, bool eligible)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var scope = _testFactory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.StorageVolumeAccountings.ExecuteDeleteAsync(timeout.Token), Is.EqualTo(1));
        if (priorIngestion)
        {
            db.DailyStorageIngestionLedgers.Add(DailyStorageIngestionLedger.Create(
                DateOnly.FromDateTime(BaseUtc.UtcDateTime), 42, TwoGiB));
            await db.SaveChangesAsync(timeout.Token);
        }

        // A shared integration database can retain files belonging to other tests. Never delete those files.
        var previousFiles = await db.Attachments.IgnoreQueryFilters().AnyAsync(timeout.Token)
            || await db.WorkerPhotoBindings.IgnoreQueryFilters().AnyAsync(timeout.Token);
        var expected = eligible && !previousFiles;
        await TestContext.Out.WriteLineAsync($"Empty ledger initialization expected: {expected}, previous files: {previousFiles}");
        _telemetrySource.Return(new PhysicalStorageTelemetryReading(bytes, BaseUtc.AddMinutes(minutes), BaseUtc));
        using var writer = new StorageTelemetryWriter(
            _testFactory.Services.GetRequiredService<IServiceScopeFactory>(), _timeProvider,
            Microsoft.Extensions.Options.Options.Create(new StorageTelemetryWriterOptions
            {
                Enabled = true,
                ExclusiveWriterConfirmed = true,
                InitializeEmptyLedger = true
            }), NullLogger<StorageTelemetryWriter>.Instance);
        await writer.WriteObservationAsync(timeout.Token);
        var ledger = await db.StorageVolumeAccountings.AsNoTracking().SingleOrDefaultAsync(timeout.Token);
        Assert.That(ledger is not null, Is.EqualTo(expected));
        if (expected)
        {
            Assert.That(ledger!.MaxVolumeBytes, Is.EqualTo(TenGiB));
            Assert.That(ledger.LastPhysicalBytesObserved, Is.Zero);
            Assert.That(ledger.LastObservedMetricTimestamp, Is.EqualTo(BaseUtc));
        }
    }

    [Test]
    public void StorageTelemetryWriter_IsRegisteredForTheNormalHost()
    {
        Assert.That(_testFactory.Services.GetServices<IHostedService>().OfType<StorageTelemetryWriter>().Count(), Is.EqualTo(1));
        Assert.That(_telemetrySource.PollCount, Is.Zero);
    }

    [TestCase(false, false, TimeSpan.TicksPerSecond)]
    [TestCase(false, true, TimeSpan.TicksPerSecond)]
    [TestCase(true, false, TimeSpan.TicksPerSecond)]
    [TestCase(true, true, 1L)]
    public async Task StorageTelemetryWriter_HostRequiresBothFlagsAndValidCadence(bool enabled, bool confirmed, long intervalTicks)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var writer = new StorageTelemetryWriter(
            _testFactory.Services.GetRequiredService<IServiceScopeFactory>(), _timeProvider,
            Microsoft.Extensions.Options.Options.Create(new StorageTelemetryWriterOptions
            {
                Enabled = enabled,
                ExclusiveWriterConfirmed = confirmed,
                PollInterval = TimeSpan.FromTicks(intervalTicks)
            }), NullLogger<StorageTelemetryWriter>.Instance);

        await writer.StartAsync(timeout.Token);
        await writer.ExecuteTask!.WaitAsync(timeout.Token);

        Assert.That(_telemetrySource.PollCount, Is.Zero);
    }

    [Test]
    public async Task StorageTelemetryWriter_HostPollsOnFakeClockRecoversFailureAndRestoresUploadAdmission()
    {
        await ConfigureGlobalAccountingAsync(lastObservedTimestamp: BaseUtc.AddHours(-3), lastPolledAt: BaseUtc.AddHours(-2));
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        var lease = CreateLeaseService();
        var stale = await lease.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB);
        Assert.That(stale.IsFailure, Is.True);
        Assert.That(stale.Error.Code, Is.EqualTo(StorageErrors.CapacityUnknownOrExceeded.Code));

        var clock = new FakeTimeProvider(BaseUtc);
        var cadence = TimeSpan.FromMinutes(15);
        var logger = new TelemetryWrittenProbe();
        var failedPoll = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceledPollStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pollCanceled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _telemetrySource.Poll = async ct =>
        {
            var now = clock.GetUtcNow();
            switch (_telemetrySource.PollCount)
            {
                case 1:
                    return Result.Success(new PhysicalStorageTelemetryReading(500, now.AddMinutes(-5), now));
                case 2:
                    failedPoll.SetResult();
                    throw new IOException("Injected metric transport failure.");
                case 3:
                    return Result.Success(new PhysicalStorageTelemetryReading(900, now.AddMinutes(-5), now));
                default:
                    canceledPollStarted.SetResult();
                    try
                    {
                        await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                        throw new InvalidOperationException("Canceled telemetry poll unexpectedly completed.");
                    }
                    finally
                    {
                        pollCanceled.SetResult();
                    }
            }
        };

        using var writer = new StorageTelemetryWriter(
            _testFactory.Services.GetRequiredService<IServiceScopeFactory>(), clock,
            Microsoft.Extensions.Options.Options.Create(new StorageTelemetryWriterOptions
            {
                Enabled = true, ExclusiveWriterConfirmed = true, PollInterval = cadence
            }), logger);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        await writer.StartAsync(timeout.Token);
        try
        {
            Assert.That(await logger.Written.Reader.ReadAsync(timeout.Token), Is.True);
            await AssertActualReadingAsync(500, BaseUtc);
            var admitted = await lease.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, timeout.Token);
            Assert.That(admitted.IsSuccess, Is.True);

            clock.Advance(cadence);
            await failedPoll.Task.WaitAsync(timeout.Token);
            await AssertActualReadingAsync(500, BaseUtc);
            Assert.That(logger.Written.Reader.TryRead(out _), Is.False);

            clock.Advance(cadence);
            Assert.That(await logger.Written.Reader.ReadAsync(timeout.Token), Is.True);
            await AssertActualReadingAsync(900, BaseUtc.Add(cadence * 2));

            clock.Advance(cadence);
            await canceledPollStarted.Task.WaitAsync(timeout.Token);
            await writer.StopAsync(timeout.Token);
            await pollCanceled.Task.WaitAsync(timeout.Token);
            await AssertActualReadingAsync(900, BaseUtc.Add(cadence * 2));
            Assert.That(_telemetrySource.PollCount, Is.EqualTo(4));
        }
        finally
        {
            await writer.StopAsync(timeout.Token);
        }

        async Task AssertActualReadingAsync(long bytes, DateTimeOffset polledAt)
        {
            await using var scope = _testFactory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var actual = await db.StorageVolumeAccountings.AsNoTracking().SingleAsync(timeout.Token);
            Assert.Multiple(() =>
            {
                Assert.That(actual.LastPhysicalBytesObserved, Is.EqualTo(bytes));
                Assert.That(actual.LastObservedMetricTimestamp, Is.EqualTo(polledAt.AddMinutes(-5)));
                Assert.That(actual.LastTelemetryPolledAt, Is.EqualTo(polledAt));
            });
        }
    }

    private sealed class TelemetryWrittenProbe : ILogger<StorageTelemetryWriter>
    {
        public Channel<bool> Written { get; } = Channel.CreateUnbounded<bool>();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel) && formatter(state, exception).StartsWith("Recorded storage telemetry.", StringComparison.Ordinal))
            {
                Written.Writer.TryWrite(true);
            }
        }
    }

    [Test]
    public async Task StorageTelemetryWriter_UpdatesOnlyPhysicalColumnsAndRejectsMissingOrLateReadings()
    {
        await ConfigureGlobalAccountingAsync(totalAllocatedBytes: 100, outstandingBytes: 25,
            lastObservedTimestamp: BaseUtc.AddHours(-2), lastPolledAt: BaseUtc.AddHours(-1));
        var writer = _testFactory.Services.GetServices<IHostedService>().OfType<StorageTelemetryWriter>().Single();

        var first = new PhysicalStorageTelemetryReading(500, BaseUtc.AddMinutes(-30), BaseUtc);
        _telemetrySource.Return(first);
        await writer.WriteObservationAsync(CancellationToken.None);
        await AssertTelemetryAsync(first);

        _timeProvider.Advance(TimeSpan.FromHours(1));
        var second = new PhysicalStorageTelemetryReading(700, BaseUtc.AddMinutes(30), _timeProvider.GetUtcNow());
        _telemetrySource.Return(second);
        await writer.WriteObservationAsync(CancellationToken.None);
        await AssertTelemetryAsync(second);

        _telemetrySource.Return(first with { PolledAt = _timeProvider.GetUtcNow() });
        await writer.WriteObservationAsync(CancellationToken.None);
        _telemetrySource.Return(second with { ObservedBytes = 900, PolledAt = second.PolledAt.AddMinutes(1) });
        await writer.WriteObservationAsync(CancellationToken.None);
        _telemetrySource.Return(new PhysicalStorageTelemetryReading(null, null, _timeProvider.GetUtcNow()));
        await writer.WriteObservationAsync(CancellationToken.None);
        _telemetrySource.Poll = _ => Task.FromResult(Result.Failure<PhysicalStorageTelemetryReading>(StorageErrors.CapacityUnknownOrExceeded));
        await writer.WriteObservationAsync(CancellationToken.None);
        await AssertTelemetryAsync(second);

        async Task AssertTelemetryAsync(PhysicalStorageTelemetryReading expected)
        {
            await using var verify = _testFactory.Services.CreateAsyncScope();
            var db = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ledger = await db.StorageVolumeAccountings.AsNoTracking().SingleAsync();
            Assert.Multiple(() =>
            {
                Assert.That(ledger.LastPhysicalBytesObserved, Is.EqualTo(expected.ObservedBytes));
                Assert.That(ledger.LastObservedMetricTimestamp, Is.EqualTo(expected.ObservedTimestamp));
                Assert.That(ledger.LastTelemetryPolledAt, Is.EqualTo(expected.PolledAt));
                Assert.That(ledger.TotalAllocatedBytes, Is.EqualTo(100));
                Assert.That(ledger.OutstandingWriterLiabilityBytes, Is.EqualTo(25));
                Assert.That(ledger.MaxVolumeBytes, Is.EqualTo(TenGiB));
            });
        }
    }

    [Test]
    public async Task StorageTelemetryWriter_SerializesInstancesAndSkipsMissingSingleton()
    {
        var sourceStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unblock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _telemetrySource.Poll = async ct =>
        {
            sourceStarted.SetResult();
            await unblock.Task.WaitAsync(ct);
            return Result.Success(new PhysicalStorageTelemetryReading(900, BaseUtc.AddMinutes(-5), BaseUtc.AddMinutes(1)));
        };
        var firstInstance = _testFactory.Services.GetServices<IHostedService>().OfType<StorageTelemetryWriter>().Single();
        using var secondInstance = ActivatorUtilities.CreateInstance<StorageTelemetryWriter>(_testFactory.Services);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var writing = firstInstance.WriteObservationAsync(timeout.Token);
        try
        {
            await sourceStarted.Task.WaitAsync(timeout.Token);
            await secondInstance.WriteObservationAsync(timeout.Token);
            Assert.That(_telemetrySource.PollCount, Is.EqualTo(1));
        }
        finally
        {
            unblock.SetResult();
            await writing;
        }

        await using var scope = _testFactory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.StorageVolumeAccountings.ExecuteDeleteAsync(timeout.Token), Is.EqualTo(1));
        await secondInstance.WriteObservationAsync(timeout.Token);
        Assert.Multiple(() =>
        {
            Assert.That(_telemetrySource.PollCount, Is.EqualTo(1));
            Assert.That(secondInstance.ExecuteTask, Is.Null);
        });
        Assert.That(await db.StorageVolumeAccountings.AnyAsync(timeout.Token), Is.False);
    }

    [TestCase("Global_StorageVolume_Accounting")]
    [TestCase("HQSCare:GlobalStorageVolumeAccounting")]
    public async Task StorageTelemetryWriter_DefersWhileAnUploadOwnsTheLedger(string uploadLock)
    {
        var reading = new PhysicalStorageTelemetryReading(111, BaseUtc.AddMinutes(1), BaseUtc.AddMinutes(2));
        _telemetrySource.Return(reading);
        var writer = _testFactory.Services.GetServices<IHostedService>().OfType<StorageTelemetryWriter>().Single();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var scope = _testFactory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using (var transaction = await db.Database.BeginTransactionAsync(timeout.Token))
        {
            var locked = await SqlServerAppLockHelper.AcquireAsync(db, transaction, uploadLock, 0, _timeProvider,
                NullLogger<StorageTelemetryWriter>.Instance, timeout.Token);
            Assert.That(locked.IsSuccess, Is.True);

            await writer.WriteObservationAsync(timeout.Token);
            var current = await db.StorageVolumeAccountings.AsNoTracking().SingleAsync(timeout.Token);
            Assert.That(current.LastPhysicalBytesObserved, Is.Zero);
            await transaction.CommitAsync(timeout.Token);
        }

        await writer.WriteObservationAsync(timeout.Token);
        var updated = await db.StorageVolumeAccountings.AsNoTracking().SingleAsync(timeout.Token);
        Assert.Multiple(() =>
        {
            Assert.That(updated.LastPhysicalBytesObserved, Is.EqualTo(reading.ObservedBytes));
            Assert.That(updated.LastObservedMetricTimestamp, Is.EqualTo(reading.ObservedTimestamp));
            Assert.That(_telemetrySource.PollCount, Is.EqualTo(2));
        });
    }

    private sealed class TelemetrySourceStub : IStorageTelemetrySource
    {
        private int _pollCount;

        public Func<CancellationToken, Task<Result<PhysicalStorageTelemetryReading>>> Poll { get; set; } = UnexpectedPoll;

        public int PollCount => Volatile.Read(ref _pollCount);

        public void Reset()
        {
            _pollCount = 0;
            Poll = UnexpectedPoll;
        }

        public void Return(PhysicalStorageTelemetryReading reading) => Poll = _ => Task.FromResult(Result.Success(reading));

        public Task<Result<PhysicalStorageTelemetryReading>> PollUsedCapacityAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref _pollCount);
            return Poll(ct);
        }

        private static Task<Result<PhysicalStorageTelemetryReading>> UnexpectedPoll(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Test did not configure a telemetry source.");
        }
    }

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _timeProvider = new SettableTimeProvider(BaseUtc);
        _sqlInterceptor = new LeaseSqlTestInterceptor();
        _telemetrySource = new TelemetrySourceStub();
        _factory = new CustomWebApplicationFactory(timeProvider: _timeProvider);
        _testFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(_sqlInterceptor);
                services.AddSingleton<IStorageTelemetrySource>(_telemetrySource);
            });
        });
        _client = _testFactory.CreateClient();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync()
    {
        while (_createdScopes.TryTake(out var scope))
        {
            scope.Dispose();
        }

        _client.Dispose();
        await _testFactory.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [SetUp]
    public async Task SetUpAsync()
    {
        _sqlInterceptor.Reset();
        _telemetrySource.Reset();
        _timeProvider.SetUtcNow(BaseUtc);
        await ResetGlobalAccountingAndLedgersAsync();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        _sqlInterceptor.Reset();
        await ResetGlobalAccountingAndLedgersAsync();

        while (_createdScopes.TryTake(out var scope))
        {
            scope.Dispose();
        }
    }

    private async Task ResetGlobalAccountingAndLedgersAsync()
    {
        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        await db.Set<TaskPhotoUploadReservation>().ExecuteDeleteAsync();
        await db.Set<DailyStorageIngestionLedger>().ExecuteDeleteAsync();

        var accounting = await db.Set<StorageVolumeAccounting>().FirstOrDefaultAsync(x => x.Id == 1);
        var now = _timeProvider.GetUtcNow();
        if (accounting is null)
        {
            accounting = StorageVolumeAccounting.CreateSingleton(
                maxVolumeBytes: TenGiB,
                totalAllocatedBytes: 0,
                outstandingWriterLiabilityBytes: 0,
                lastPhysicalBytesObserved: 0,
                lastObservedMetricTimestamp: now,
                lastTelemetryPolledAt: now);
            await db.Set<StorageVolumeAccounting>().AddAsync(accounting);
            await db.SaveChangesAsync();
        }
        else
        {
            await db.Set<StorageVolumeAccounting>()
                .Where(x => x.Id == 1)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.TotalAllocatedBytes, 0L)
                    .SetProperty(x => x.OutstandingWriterLiabilityBytes, 0L)
                    .SetProperty(x => x.MaxVolumeBytes, TenGiB)
                    .SetProperty(x => x.LastPhysicalBytesObserved, (long?)0L)
                    .SetProperty(x => x.LastObservedMetricTimestamp, (DateTimeOffset?)now)
                    .SetProperty(x => x.LastTelemetryPolledAt, (DateTimeOffset?)now));
        }
    }

    private async Task ConfigureGlobalAccountingAsync(
        long maxVolumeBytes = TenGiB,
        long totalAllocatedBytes = 0,
        long outstandingBytes = 0,
        long? lastPhysicalBytes = 0,
        DateTimeOffset? lastObservedTimestamp = null,
        DateTimeOffset? lastPolledAt = null)
    {
        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Set<StorageVolumeAccounting>()
            .Where(x => x.Id == 1)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.MaxVolumeBytes, maxVolumeBytes)
                .SetProperty(x => x.TotalAllocatedBytes, totalAllocatedBytes)
                .SetProperty(x => x.OutstandingWriterLiabilityBytes, outstandingBytes)
                .SetProperty(x => x.LastPhysicalBytesObserved, lastPhysicalBytes)
                .SetProperty(x => x.LastObservedMetricTimestamp, lastObservedTimestamp)
                .SetProperty(x => x.LastTelemetryPolledAt, lastPolledAt));
    }

    private async Task RefreshTelemetryFreshnessAsync()
    {
        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = _timeProvider.GetUtcNow();
        await db.Set<StorageVolumeAccounting>()
            .Where(x => x.Id == 1)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.LastObservedMetricTimestamp, (DateTimeOffset?)now)
                .SetProperty(x => x.LastTelemetryPolledAt, (DateTimeOffset?)now));
    }

    private async Task<(Guid OwnerId, Guid TaskId)> SeedInProgressTaskAsync()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seededPlant = await PlantSpatialSeeder.SeedPlantAsync(_testFactory.Services, ownerId);

        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = PlantSpatialSeeder.VietnamToday();

        var plant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == seededPlant.PlantId);
        var zone = plant.PlantPosition!.PlantingRow!.Zone!;

        var lifecycle = VarietyLifecycle.Create(seededPlant.OrchardId, seededPlant.VarietyId, today, 1).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;

        var season = CropSeason.Create(
            zone.Id,
            seededPlant.VarietyId,
            lifecycleStage.Id,
            lifecycle.Id,
            seasonalStage.Id,
            $"Season {suffix}",
            today,
            baselineLifecycle: lifecycle,
            zone: zone).Value;

        var applyResult = season.ApplyCarePlan(lifecycle, today, new Dictionary<Guid, DateOnly>());
        Assert.That(applyResult.IsSuccess, Is.True);

        var stage = season.Stages.First(s => s.SeasonalStageId == seasonalStage.Id);
        var task = CareTask.CreateRoutine(
            seededPlant.OrchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            today,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone).Value;

        var startResult = task.Start(_timeProvider.GetUtcNow());
        Assert.That(startResult.IsSuccess, Is.True);

        await db.VarietyLifecycles.AddAsync(lifecycle);
        await db.CropSeasons.AddAsync(season);
        await db.CareTasks.AddAsync(task);
        await db.SaveChangesAsync();

        return (ownerId, task.Id);
    }

    private TaskPhotoUploadLeaseService CreateLeaseService(
        IFileStorage? overrideStorage = null,
        PhotoStorageOptions? overrideOptions = null,
        IDbContextFactory<ApplicationDbContext>? overrideDbFactory = null)
    {
        var scope = _testFactory.Services.CreateScope();
        _createdScopes.Add(scope);
        var sp = scope.ServiceProvider;
        var dbFactory = overrideDbFactory ?? sp.GetRequiredService<IDbContextFactory<ApplicationDbContext>>();
        var storage = overrideStorage ?? sp.GetRequiredService<IFileStorage>();
        var opts = Microsoft.Extensions.Options.Options.Create(overrideOptions ?? new PhotoStorageOptions());
        return new TaskPhotoUploadLeaseService(
            dbFactory,
            storage,
            _timeProvider,
            opts,
            NullLogger<TaskPhotoUploadLeaseService>.Instance);
    }

    #region DATA-02 & ERR-27/28: AppLock Ordering, Return Codes & Context Isolation

    [Test]
    public async Task AcquireLeaseAsync_ShouldResolveFromDI_UseDedicatedDbContext_AndAcquireGlobalLockBeforeTaskLock()
    {
        // Arrange
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        using var scope = _testFactory.Services.CreateScope();
        var leaseService = scope.ServiceProvider.GetRequiredService<ITaskPhotoUploadLeaseService>();
        var scopedDb = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(scopedDb.ChangeTracker.Entries(), Is.Empty);

        // Act
        var attemptKey = Guid.NewGuid();
        var result = await leaseService.AcquireLeaseAsync(taskId, ownerId, attemptKey, null, TenMiB, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(scopedDb.ChangeTracker.Entries(), Is.Empty,
                "TaskPhotoUploadLeaseService must use IDbContextFactory and never leak tracked entities into scoped ApplicationDbContext.");
            Assert.That(_sqlInterceptor.AppLockResources, Has.Count.GreaterThanOrEqualTo(2));
            Assert.That(_sqlInterceptor.AppLockResources[0], Is.EqualTo("Global_StorageVolume_Accounting"),
                "Global_StorageVolume_Accounting lock MUST be acquired before CareTask_PhotoUpload_{taskId} (DATA-02).");
            Assert.That(_sqlInterceptor.AppLockResources[1], Does.StartWith("CareTask_PhotoUpload_"));
            Assert.That(_sqlInterceptor.AppLockResources[1].Replace("-", string.Empty, StringComparison.Ordinal),
                Does.Contain(taskId.ToString("N")).IgnoreCase);
            Assert.That(_sqlInterceptor.LastAppLockMode, Is.EqualTo("Exclusive"));
            Assert.That(_sqlInterceptor.LastAppLockOwner, Is.EqualTo("Transaction"));
            Assert.That(_sqlInterceptor.LastAppLockTimeoutMs, Is.EqualTo(5000));
        });
    }

    [TestCase(-1, "Storage.LockTimeout")]
    [TestCase(-2, "Storage.LockCancelled")]
    [TestCase(-3, "Common.ConcurrencyConflict")]
    [TestCase(-999, "Storage.LockFailed")]
    public async Task AcquireLeaseAsync_WhenSpGetAppLockReturnsNegativeCode_ShouldRollbackAndMapExpectedError(
        int lockReturnCode,
        string expectedErrorCode)
    {
        // Arrange
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        var leaseService = CreateLeaseService();
        _sqlInterceptor.OverrideNextAppLockReturnValue = lockReturnCode;

        // Act
        var result = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None);

        // Assert
        using var verifyScope = _testFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var accounting = await verifyDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(x => x.Id == 1);
        var reservationCount = await verifyDb.Set<TaskPhotoUploadReservation>().CountAsync(r => r.TaskId == taskId);
        var dailyLedger = await verifyDb.Set<DailyStorageIngestionLedger>().AsNoTracking().FirstOrDefaultAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(expectedErrorCode));
            Assert.That(reservationCount, Is.EqualTo(0), "Rollback must prevent reservation persistence.");
            Assert.That(accounting.OutstandingWriterLiabilityBytes, Is.EqualTo(0L));
            Assert.That(dailyLedger?.IngestedBytes ?? 0L, Is.EqualTo(0L));
        });
    }

    #endregion

    #region IT-EXV-029 / ERR-16: Per-Task Staging Quota (15 Slots / 150 MiB)

    [Test]
    public async Task IT_EXV_029_AcquireLeaseAsync_WhenTaskReaches15StagingSlotsOr150MiBIncludingClaimed_ShouldRejectWithStagingQuotaExceeded()
    {
        // Arrange
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        var leaseService = CreateLeaseService();

        var ids = new List<Guid>(15);
        for (var i = 0; i < 15; i++)
        {
            var acquire = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None);
            Assert.That(acquire.IsSuccess, Is.True, $"Slot {i + 1} should succeed.");
            ids.Add(acquire.Value.ReservationId);
        }

        // Simulate one staging row being claimed for purge (PurgeClaimedAt != null) — MUST still count toward 15/150 MiB!
        using (var claimScope = _testFactory.Services.CreateScope())
        {
            var claimDb = claimScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var firstId = ids[0];
            var now = _timeProvider.GetUtcNow();
            var claimToken = Guid.NewGuid();
            await claimDb.Set<TaskPhotoUploadReservation>()
                .Where(x => x.Id == firstId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, UploadReservationStatus.Expired)
                    .SetProperty(x => x.PurgeClaimedAt, (DateTimeOffset?)now)
                    .SetProperty(x => x.PurgeClaimToken, (Guid?)claimToken));
        }

        // Act: 16th upload must be rejected (ERR-16) even though one slot has PurgeClaimedAt populated
        var sixteenth = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None);

        using (var pressureScope = _testFactory.Services.CreateScope())
        {
            var pressureDb = pressureScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await pressureDb.Set<StorageVolumeAccounting>().Where(x => x.Id == 1)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.MaxVolumeBytes, OneHundredFiftyMiB)
                    .SetProperty(x => x.LastPhysicalBytesObserved, (long?)NineGiB));
            await pressureDb.Set<DailyStorageIngestionLedger>()
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.MaxDailyIngestionBytes, OneHundredFiftyMiB));
        }

        var physicalFirst = await leaseService.AcquireLeaseAsync(
            taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None);

        using (var healthyScope = _testFactory.Services.CreateScope())
        {
            var healthyDb = healthyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await healthyDb.Set<StorageVolumeAccounting>().Where(x => x.Id == 1)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastPhysicalBytesObserved, (long?)0L));
        }

        var stagingFirst = await leaseService.AcquireLeaseAsync(
            taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None);

        // Assert
        using var verifyScope = _testFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var accounting = await verifyDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(x => x.Id == 1);
        var daily = await verifyDb.Set<DailyStorageIngestionLedger>().AsNoTracking().SingleAsync();
        var taskCount = await verifyDb.Set<TaskPhotoUploadReservation>().CountAsync(r => r.TaskId == taskId);

        Assert.Multiple(() =>
        {
            Assert.That(sixteenth.IsFailure, Is.True);
            Assert.That(sixteenth.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code));
            Assert.That(physicalFirst.Error.Code, Is.EqualTo(StorageErrors.CapacityUnknownOrExceeded.Code));
            Assert.That(physicalFirst.Error, Is.Not.InstanceOf<StorageLogicalCapacityExceededError>());
            Assert.That(stagingFirst.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code));
            Assert.That(daily.IngestedBytes, Is.EqualTo(OneHundredFiftyMiB));
            Assert.That(taskCount, Is.EqualTo(15));
            Assert.That(accounting.OutstandingWriterLiabilityBytes, Is.EqualTo(OneHundredFiftyMiB));
        });
    }

    #endregion

    #region IT-EXV-037 / ERR-22: 2 GiB UTC Daily Ingestion Ceiling & No-Refund Invariant

    [Test]
    public async Task IT_EXV_037_AcquireLeaseAsync_WhenDailyUtcCeiling2GiBReached_ShouldRejectWith429_AndResetNextUtcDay()
    {
        // Arrange: Seed current UTC date at (2 GiB - 5 MiB) so a 10 MiB worst-case admission exceeds 2 GiB
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        var leaseService = CreateLeaseService();
        var utcToday = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime);

        using (var seedScope = _testFactory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await seedDb.Set<DailyStorageIngestionLedger>().AddAsync(
                DailyStorageIngestionLedger.Create(utcToday, TwoGiB - (5L * 1024 * 1024), TwoGiB));
            await seedDb.SaveChangesAsync();
        }

        // Act 1: Same UTC day rejects with Storage.DailyIngestionCeilingExceeded
        var blocked = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None);

        // Act 2: Advance across UTC midnight -> fresh UTC day resets daily bucket
        _timeProvider.SetUtcNow(new DateTimeOffset(2026, 11, 26, 0, 0, 5, TimeSpan.Zero));
        await RefreshTelemetryFreshnessAsync();

        var nextDayAllowed = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None);

        // Assert
        using var verifyScope = _testFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var accounting = await verifyDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(x => x.Id == 1);
        var todayLedger = await verifyDb.Set<DailyStorageIngestionLedger>().AsNoTracking().SingleAsync(x => x.DateUtc == utcToday);

        Assert.Multiple(() =>
        {
            Assert.That(blocked.IsFailure, Is.True);
            Assert.That(blocked.Error.Code, Is.EqualTo(StorageErrors.DailyIngestionCeilingExceeded.Code));
            Assert.That(todayLedger.IngestedBytes, Is.EqualTo(TwoGiB - (5L * 1024 * 1024)));
            Assert.That(nextDayAllowed.IsSuccess, Is.True);
            Assert.That(accounting.OutstandingWriterLiabilityBytes, Is.EqualTo(TenMiB));
        });
    }

    #endregion

    #region IT-EXV-030 / ERR-23 & IT-EXV-038 / ERR-24: Logical Volume 507 vs Physical Telemetry 503

    [Test]
    public async Task IT_EXV_030_AcquireLeaseAsync_WhenTwoTasksCompeteNearGlobalLogicalCeiling_ShouldAllowOneAndRejectSecondWithLogical507()
    {
        // Arrange: MaxVolume = 25 MiB, already Allocated = 10 MiB -> 15 MiB remaining (fits 1 x 10 MiB, fails 2nd with 507)
        var (ownerA, taskA) = await SeedInProgressTaskAsync();
        var (ownerB, taskB) = await SeedInProgressTaskAsync();
        await ConfigureGlobalAccountingAsync(
            maxVolumeBytes: 25L * 1024 * 1024,
            totalAllocatedBytes: TenMiB,
            outstandingBytes: 0,
            lastPhysicalBytes: TenMiB,
            lastObservedTimestamp: _timeProvider.GetUtcNow(),
            lastPolledAt: _timeProvider.GetUtcNow());

        var serviceA = CreateLeaseService();
        var serviceB = CreateLeaseService();

        // Act: Compete concurrently under serialized Global_StorageVolume_Accounting AppLock
        var taskCallA = serviceA.AcquireLeaseAsync(taskA, ownerA, Guid.NewGuid(), null, TenMiB, CancellationToken.None);
        var taskCallB = serviceB.AcquireLeaseAsync(taskB, ownerB, Guid.NewGuid(), null, TenMiB, CancellationToken.None);
        var results = await Task.WhenAll(taskCallA, taskCallB);

        // Assert
        var successes = results.Where(r => r.IsSuccess).ToList();
        var failures = results.Where(r => r.IsFailure).ToList();

        using var verifyScope = _testFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var accounting = await verifyDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(x => x.Id == 1);

        Assert.Multiple(() =>
        {
            Assert.That(successes, Has.Count.EqualTo(1));
            Assert.That(failures, Has.Count.EqualTo(1));
            Assert.That(failures[0].Error.Code, Is.EqualTo(StorageErrors.CapacityUnknownOrExceeded.Code));
            Assert.That(failures[0].Error, Is.InstanceOf<StorageLogicalCapacityExceededError>(),
                "Logical ceiling breach must return ERR-23 507 StorageLogicalCapacityExceededError.");
            Assert.That(accounting.TotalAllocatedBytes + accounting.OutstandingWriterLiabilityBytes, Is.EqualTo(2L * TenMiB));
        });
    }

    [Test]
    public async Task IT_EXV_038_AcquireLeaseAsync_WhenPhysicalMetricMissingStaleOrAtThreshold_ShouldFailClosedWith503()
    {
        // Arrange
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        var leaseService = CreateLeaseService(overrideOptions: new PhotoStorageOptions
        {
            MaxPhysicalThresholdBytes = NineGiB,
            MaxLogicalVolumeBytes = TenGiB
        });
        var now = _timeProvider.GetUtcNow();

        // Variant A: Null LastObservedMetricTimestamp even with fresh LastTelemetryPolledAt
        await ConfigureGlobalAccountingAsync(
            lastPhysicalBytes: 1_000_000L,
            lastObservedTimestamp: null,
            lastPolledAt: now);
        var missingResult = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None);

        // Variant B: Stale > 2 hours (2h + 1s) even with fresh LastTelemetryPolledAt
        await ConfigureGlobalAccountingAsync(
            lastPhysicalBytes: 1_000_000L,
            lastObservedTimestamp: now.AddHours(-2).AddSeconds(-1),
            lastPolledAt: now);
        var staleResult = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None);

        // Variant C: Physical bytes >= MaxPhysicalThresholdBytes with fresh timestamp
        await ConfigureGlobalAccountingAsync(
            lastPhysicalBytes: NineGiB,
            lastObservedTimestamp: now,
            lastPolledAt: now);
        var thresholdResult = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error.Code, Is.EqualTo("Storage.CapacityUnknownOrExceeded"));
            Assert.That(missingResult.Error, Is.Not.InstanceOf<StorageLogicalCapacityExceededError>());

            Assert.That(staleResult.IsFailure, Is.True);
            Assert.That(staleResult.Error.Code, Is.EqualTo("Storage.CapacityUnknownOrExceeded"));
            Assert.That(staleResult.Error, Is.Not.InstanceOf<StorageLogicalCapacityExceededError>());

            Assert.That(thresholdResult.IsFailure, Is.True);
            Assert.That(thresholdResult.Error.Code, Is.EqualTo("Storage.CapacityUnknownOrExceeded"));
            Assert.That(thresholdResult.Error, Is.Not.InstanceOf<StorageLogicalCapacityExceededError>());
        });
    }

    #endregion

    #region DATA-04, IT-EXV-028, IT-EXV-031: Reconcile Idempotency, Atomic CAS Finalize, Fencing & Replay

    [TestCase(false)]
    [TestCase(true)]
    public async Task Reconcile_WhenDifferentPayloadsRace_ChargesOnlyTheWinningSizeAndHonorsFences(bool finding)
    {
        var scopeId = Guid.NewGuid();
        var attempt = Guid.NewGuid();
        var token = Guid.NewGuid();
        var ct = TestContext.CurrentContext.CancellationToken;
        var reservation = TaskPhotoUploadReservation.CreateReserved(
            scopeId, Guid.NewGuid(), null, $"reconcile/{attempt:N}.png", 1_000L, attempt,
            token, BaseUtc, BaseUtc.AddMinutes(5));

        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.TaskPhotoUploadReservations.Add(reservation);
        await db.SaveChangesAsync(ct);
        await db.StorageVolumeAccountings.ExecuteUpdateAsync(
            update => update.SetProperty(row => row.OutstandingWriterLiabilityBytes, 1_000L), ct);

        Func<Guid, Guid, long, string, CancellationToken, Task<Result>> reconcile = finding
            ? scope.ServiceProvider.GetRequiredService<IFindingPhotoUploadLeaseService>().ReconcileActualSizeAsync
            : CreateLeaseService().ReconcileActualSizeAsync;

        const string hashA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string hashB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        _sqlInterceptor.Reset();
        var wrongToken = await reconcile(reservation.Id, Guid.NewGuid(), 400L, hashA, ct);
        Assert.Multiple(() =>
        {
            Assert.That(wrongToken.Error, Is.EqualTo(CareTaskErrors.PhotoAttachment.LeaseFencedOut));
            Assert.That(_sqlInterceptor.AppLockResources, Is.EqualTo(new[]
            {
                "Global_StorageVolume_Accounting",
                finding ? $"Finding_Upload_{scopeId:N}" : $"CareTask_PhotoUpload_{scopeId:N}"
            }));
        });

        var results = await Task.WhenAll(
            reconcile(reservation.Id, token, 400L, hashA, ct),
            reconcile(reservation.Id, token, 600L, hashB, ct));
        Assert.That(results.Count(result => result.IsSuccess), Is.EqualTo(1));
        Assert.That(results.Single(result => result.IsFailure).Error,
            Is.EqualTo(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch));
        var acceptedBytes = results[0].IsSuccess ? 400L : 600L;
        var acceptedHash = results[0].IsSuccess ? hashA : hashB;
        var replay = await reconcile(reservation.Id, token, acceptedBytes, acceptedHash.ToUpperInvariant(), ct);
        Assert.That(replay.IsSuccess, Is.True);

        await db.TaskPhotoUploadReservations.Where(row => row.Id == reservation.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.PurgeClaimedAt, (DateTimeOffset?)BaseUtc), ct);
        var fenced = await reconcile(reservation.Id, token, acceptedBytes, acceptedHash, ct);

        using var readScope = _testFactory.Services.CreateScope();
        var readDb = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await readDb.TaskPhotoUploadReservations.AsNoTracking().SingleAsync(row => row.Id == reservation.Id, ct);
        var accounting = await readDb.StorageVolumeAccountings.AsNoTracking().SingleAsync(ct);
        Assert.Multiple(() =>
        {
            Assert.That(fenced.Error, Is.EqualTo(CareTaskErrors.PhotoAttachment.LeaseFencedOut));
            Assert.That(saved.Status, Is.EqualTo(UploadReservationStatus.Uploaded));
            Assert.That(saved.ChargeState, Is.EqualTo(ChargeAccountingState.Outstanding));
            Assert.That(saved.FileSize, Is.EqualTo(acceptedBytes));
            Assert.That(saved.ReservedBytes, Is.EqualTo(acceptedBytes));
            Assert.That(saved.PayloadHash, Is.EqualTo(acceptedHash));
            Assert.That(accounting.OutstandingWriterLiabilityBytes, Is.EqualTo(acceptedBytes));
        });
    }

    [Test]
    public async Task ReconcileAndFinalize_ShouldBeIdempotentOnReconcile_AndAtomicallyAllocateAndCreateAttachment()
    {
        // Arrange
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        var leaseService = CreateLeaseService();
        var attemptKey = Guid.NewGuid();
        const long actualSize = 2_345_678L;
        const string sha256Hex = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

        var lease = (await leaseService.AcquireLeaseAsync(taskId, ownerId, attemptKey, "idem-reconcile", TenMiB, CancellationToken.None)).Value;

        // Act 1: Reconcile twice — second call must NOT subtract delta a second time
        var rec1 = await leaseService.ReconcileActualSizeAsync(lease.ReservationId, lease.LeaseToken, actualSize, sha256Hex, CancellationToken.None);
        var rec2 = await leaseService.ReconcileActualSizeAsync(lease.ReservationId, lease.LeaseToken, actualSize, sha256Hex, CancellationToken.None);

        using (var midScope = _testFactory.Services.CreateScope())
        {
            var midDb = midScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var midAccounting = await midDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(x => x.Id == 1);
            var midReservation = await midDb.Set<TaskPhotoUploadReservation>().AsNoTracking().SingleAsync(r => r.Id == lease.ReservationId);
            var daily = await midDb.Set<DailyStorageIngestionLedger>().AsNoTracking().SingleAsync();

            Assert.Multiple(() =>
            {
                Assert.That(rec1.IsSuccess, Is.True);
                Assert.That(rec2.IsSuccess, Is.True);
                Assert.That(midReservation.Status, Is.EqualTo(UploadReservationStatus.Uploaded));
                Assert.That(midReservation.ChargeState, Is.EqualTo(ChargeAccountingState.Outstanding));
                Assert.That(midReservation.ReservedBytes, Is.EqualTo(actualSize));
                Assert.That(midAccounting.OutstandingWriterLiabilityBytes, Is.EqualTo(actualSize),
                    "Repeated Reconcile CAS must never subtract (10MiB - actualSize) twice.");
                Assert.That(midAccounting.TotalAllocatedBytes, Is.EqualTo(0L));
                Assert.That(daily.IngestedBytes, Is.EqualTo(TenMiB),
                    "Daily ingestion charge-on-admission must NOT be refunded by Reconcile (DATA-03).");
            });
        }

        // Act 2: Finalize atomically moves Outstanding -> TotalAllocated and creates Attachment
        var finalize = await leaseService.FinalizeUploadAsync(
            lease.ReservationId,
            lease.LeaseToken,
            taskId,
            ownerId,
            attemptKey,
            sha256Hex,
            actualSize,
            "field-proof.jpg",
            "image/jpeg",
            CancellationToken.None);

        // Assert Finalize
        using var verifyScope = _testFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalAccounting = await verifyDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(x => x.Id == 1);
        var finalReservation = await verifyDb.Set<TaskPhotoUploadReservation>().AsNoTracking().SingleAsync(r => r.Id == lease.ReservationId);
        var attachment = await verifyDb.Attachments.AsNoTracking().SingleOrDefaultAsync(a => a.Id == finalize.Value.AttachmentId);

        Assert.Multiple(() =>
        {
            Assert.That(finalize.IsSuccess, Is.True);
            Assert.That(finalReservation.Status, Is.EqualTo(UploadReservationStatus.Committed));
            Assert.That(finalReservation.ChargeState, Is.EqualTo(ChargeAccountingState.Allocated));
            Assert.That(finalReservation.AttachmentId, Is.EqualTo(finalize.Value.AttachmentId));
            Assert.That(finalAccounting.OutstandingWriterLiabilityBytes, Is.EqualTo(0L));
            Assert.That(finalAccounting.TotalAllocatedBytes, Is.EqualTo(actualSize));
            Assert.That(attachment, Is.Not.Null);
            Assert.That(attachment!.EntityType, Is.EqualTo("CareTask"));
            Assert.That(attachment.EntityId, Is.EqualTo(taskId));
            Assert.That(attachment.FileUrl, Is.EqualTo(lease.StorageKey));
            Assert.That(attachment.FileSize, Is.EqualTo(actualSize));
            Assert.That(attachment.UploadedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task IT_EXV_031_FinalizeUploadAsync_WhenClaimedByCleanupOrExpired_ShouldFenceOutWithoutCreatingAttachment()
    {
        // Arrange
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        var leaseService = CreateLeaseService();
        const string hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

        var claimedLease = (await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None)).Value;
        await leaseService.ReconcileActualSizeAsync(claimedLease.ReservationId, claimedLease.LeaseToken, 1024 * 1024, hash, CancellationToken.None);

        // Variant A: Cleanup claims row (PurgeClaimedAt != null) before late Finalize arrives
        using (var claimScope = _testFactory.Services.CreateScope())
        {
            var claimDb = claimScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var now = _timeProvider.GetUtcNow();
            var claimToken = Guid.NewGuid();
            await claimDb.Set<TaskPhotoUploadReservation>()
                .Where(x => x.Id == claimedLease.ReservationId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.PurgeClaimedAt, (DateTimeOffset?)now)
                    .SetProperty(x => x.PurgeClaimToken, (Guid?)claimToken));
        }

        var fencedResult = await leaseService.FinalizeUploadAsync(
            claimedLease.ReservationId, claimedLease.LeaseToken, taskId, ownerId, claimedLease.AttemptKey, hash, 1024 * 1024, "late.jpg", "image/jpeg", CancellationToken.None);

        // Variant B: Unclaimed lease expires (> 30 min TTL)
        var expiredLease = (await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None)).Value;
        _timeProvider.Advance(TimeSpan.FromMinutes(31));
        await RefreshTelemetryFreshnessAsync();

        var expiredResult = await leaseService.FinalizeUploadAsync(
            expiredLease.ReservationId, expiredLease.LeaseToken, taskId, ownerId, expiredLease.AttemptKey, hash, 1024 * 1024, "expired.jpg", "image/jpeg", CancellationToken.None);

        // Assert
        using var verifyScope = _testFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var attachmentCount = await verifyDb.Attachments.CountAsync(a => a.EntityId == taskId);

        Assert.Multiple(() =>
        {
            Assert.That(fencedResult.IsFailure, Is.True);
            Assert.That(fencedResult.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.LeaseFencedOut.Code));
            Assert.That(expiredResult.IsFailure, Is.True);
            Assert.That(
                expiredResult.Error.Code == CareTaskErrors.PhotoAttachment.LeaseExpired.Code ||
                expiredResult.Error.Code == CareTaskErrors.PhotoAttachment.LeaseFencedOut.Code,
                Is.True);
            Assert.That(attachmentCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task IT_EXV_028_IdempotentReplay_ShouldEnforce409InProgress_200MatchingHash_422Mismatch_And410Expired()
    {
        // Arrange
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        var leaseService = CreateLeaseService();
        const string idemKey = "client-upload-key-001";
        const string validHash = "1111111111111111111111111111111111111111111111111111111111111111";
        const string wrongHash = "2222222222222222222222222222222222222222222222222222222222222222";
        const long actualBytes = 500_000L;

        // Step 1: First lease in Reserved (in-progress) -> concurrent same IdempotencyKey gets 409 UploadInProgress
        var first = (await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), idemKey, TenMiB, CancellationToken.None)).Value;
        var concurrentReplay = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), idemKey, TenMiB, CancellationToken.None);

        // Step 2: Reconcile + Finalize to Committed
        await leaseService.ReconcileActualSizeAsync(first.ReservationId, first.LeaseToken, actualBytes, validHash, CancellationToken.None);
        var finalized = (await leaseService.FinalizeUploadAsync(
            first.ReservationId, first.LeaseToken, taskId, ownerId, first.AttemptKey, validHash, actualBytes, "photo.jpg", "image/jpeg", CancellationToken.None)).Value;

        // Step 3: Sequential ReplayPending acquire + matching SHA-256 -> 200 without new quota charge
        var replayAcquire = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), idemKey, TenMiB, CancellationToken.None);
        var replayVerifyMatch = await leaseService.VerifyIdempotentReplayAsync(taskId, ownerId, idemKey, validHash, CancellationToken.None);
        var replayVerifyMismatch = await leaseService.VerifyIdempotentReplayAsync(taskId, ownerId, idemKey, wrongHash, CancellationToken.None);

        // Step 4: Expired key returns 410 LeaseExpired
        const string expiredKey = "expired-key-002";
        var expLease = (await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), expiredKey, TenMiB, CancellationToken.None)).Value;
        using (var expireScope = _testFactory.Services.CreateScope())
        {
            var expireDb = expireScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await expireDb.Set<TaskPhotoUploadReservation>()
                .Where(x => x.Id == expLease.ReservationId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, UploadReservationStatus.Expired));
        }

        var expiredReplay = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), expiredKey, TenMiB, CancellationToken.None);

        // Assert
        using var verifyScope = _testFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var accounting = await verifyDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(x => x.Id == 1);
        var dailyLedger = await verifyDb.Set<DailyStorageIngestionLedger>().AsNoTracking().SingleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(concurrentReplay.IsFailure, Is.True);
            Assert.That(concurrentReplay.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.UploadInProgress.Code));

            Assert.That(replayAcquire.IsSuccess, Is.True);
            Assert.That(replayAcquire.Value.IsReplayPending, Is.True);
            Assert.That(replayVerifyMatch.IsSuccess, Is.True);
            Assert.That(replayVerifyMatch.Value, Is.EqualTo(finalized.AttachmentId));

            Assert.That(replayVerifyMismatch.IsFailure, Is.True);
            Assert.That(replayVerifyMismatch.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch.Code));

            Assert.That(expiredReplay.IsFailure, Is.True);
            Assert.That(expiredReplay.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.LeaseExpired.Code));

            Assert.That(accounting.TotalAllocatedBytes, Is.EqualTo(actualBytes));
            Assert.That(dailyLedger.IngestedBytes, Is.EqualTo(2L * TenMiB),
                "ReplayPending on committed idempotency key must NOT deduct daily ingestion quota again.");
        });
    }

    #endregion

    #region IT-EXV-027, IT-EXV-033, IT-EXV-034: Orphan Bounding & Server-Side Commit-Unknown Recovery

    [Test]
    public async Task IT_EXV_027_IT_EXV_033_IT_EXV_034_CommitUnknownRecovery_ShouldResolveCommitted_Absent_Reconciled_AndDbUnavailable()
    {
        // Arrange
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        var leaseService = CreateLeaseService();
        const string hash = "3333333333333333333333333333333333333333333333333333333333333333";

        // 1. IT-EXV-033 Variant A: Acquire SQL commits, then transport drops AFTER commit (TransactionCommitted)
        var acqCommittedAttempt = Guid.NewGuid();
        _sqlInterceptor.ThrowAfterCommitOnce = true;
        Assert.CatchAsync<Exception>(async () =>
        {
            await leaseService.AcquireLeaseAsync(taskId, ownerId, acqCommittedAttempt, "acq-commit-a", TenMiB, CancellationToken.None);
        });

        var resolvedAcqA = await leaseService.ResolveUploadAttemptAsync(taskId, ownerId, acqCommittedAttempt, "acq-commit-a", CancellationToken.None);

        // 2. IT-EXV-033 Variant B: Acquire SQL fails BEFORE commit (TransactionCommitting)
        var acqRolledBackAttempt = Guid.NewGuid();
        _sqlInterceptor.ThrowBeforeCommitOnce = true;
        Assert.CatchAsync<Exception>(async () =>
        {
            await leaseService.AcquireLeaseAsync(taskId, ownerId, acqRolledBackAttempt, "acq-commit-b", TenMiB, CancellationToken.None);
        });

        var resolvedAcqB = await leaseService.ResolveUploadAttemptAsync(taskId, ownerId, acqRolledBackAttempt, "acq-commit-b", CancellationToken.None);

        // 3. IT-EXV-027 + IT-EXV-034 Variant B: Reconciled Uploaded; Finalize drops BEFORE commit -> keeps Uploaded + Outstanding; ResolveOrRetry commits cleanly
        await leaseService.ReconcileActualSizeAsync(resolvedAcqA.Value.ReservationId!.Value, resolvedAcqA.Value.LeaseToken!.Value, 1_500_000L, hash, CancellationToken.None);
        _sqlInterceptor.ThrowBeforeCommitOnce = true;
        Assert.CatchAsync<Exception>(async () =>
        {
            await leaseService.FinalizeUploadAsync(
                resolvedAcqA.Value.ReservationId!.Value, resolvedAcqA.Value.LeaseToken!.Value, taskId, ownerId, acqCommittedAttempt, hash, 1_500_000L, "orphan.jpg", "image/jpeg", CancellationToken.None);
        });

        using (var midScope = _testFactory.Services.CreateScope())
        {
            var midDb = midScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var midRes = await midDb.Set<TaskPhotoUploadReservation>().AsNoTracking().SingleAsync(r => r.Id == resolvedAcqA.Value.ReservationId!.Value);
            var midAcc = await midDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(x => x.Id == 1);
            Assert.That(midRes.Status, Is.EqualTo(UploadReservationStatus.Uploaded));
            Assert.That(midRes.ChargeState, Is.EqualTo(ChargeAccountingState.Outstanding));
            Assert.That(midAcc.OutstandingWriterLiabilityBytes, Is.EqualTo(1_500_000L));
        }

        // Now resolve/retry Finalize (Variant B recovery)
        var retriedFinalize = await leaseService.ResolveOrRetryFinalizeAsync(
            resolvedAcqA.Value.ReservationId!.Value, resolvedAcqA.Value.LeaseToken!.Value, taskId, ownerId, acqCommittedAttempt, hash, 1_500_000L, "orphan.jpg", "image/jpeg", CancellationToken.None);

        // 4. IT-EXV-034 Variant A: Finalize drops AFTER SQL commit -> ResolveOrRetry returns existing Attachment without duplicate allocation
        var lease2 = (await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), "fin-after", TenMiB, CancellationToken.None)).Value;
        await leaseService.ReconcileActualSizeAsync(lease2.ReservationId, lease2.LeaseToken, 2_000_000L, hash, CancellationToken.None);
        _sqlInterceptor.ThrowAfterCommitOnce = true;
        Assert.CatchAsync<Exception>(async () =>
        {
            await leaseService.FinalizeUploadAsync(
                lease2.ReservationId, lease2.LeaseToken, taskId, ownerId, lease2.AttemptKey, hash, 2_000_000L, "committed.jpg", "image/jpeg", CancellationToken.None);
        });

        var recoveredFinalizeA = await leaseService.ResolveOrRetryFinalizeAsync(
            lease2.ReservationId, lease2.LeaseToken, taskId, ownerId, lease2.AttemptKey, hash, 2_000_000L, "committed.jpg", "image/jpeg", CancellationToken.None);

        // 5. IT-EXV-033 Variant C & IT-EXV-034 Variant C: Database unavailable during fresh resolve
        var trackingStorage = new ControlledFileStorage(StorageTerminationResult.Ambiguous);
        var failingLeaseService = CreateLeaseService(
            overrideStorage: trackingStorage,
            overrideDbFactory: new FailingDbContextFactory(CustomWebApplicationFactory.GetIntegrationConnectionString()));

        var acquireDbDown = await failingLeaseService.ResolveUploadAttemptAsync(taskId, ownerId, Guid.NewGuid(), null, CancellationToken.None);
        var finalizeDbDown = await failingLeaseService.ResolveOrRetryFinalizeAsync(
            lease2.ReservationId, lease2.LeaseToken, taskId, ownerId, lease2.AttemptKey, hash, 2_000_000L, "committed.jpg", "image/jpeg", CancellationToken.None);

        // Assert
        using var verifyScope = _testFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalAccounting = await verifyDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(x => x.Id == 1);

        Assert.Multiple(() =>
        {
            Assert.That(resolvedAcqA.IsSuccess, Is.True);
            Assert.That(resolvedAcqA.Value.Found, Is.True);
            Assert.That(resolvedAcqA.Value.Status, Is.EqualTo(UploadReservationStatus.Reserved));

            Assert.That(resolvedAcqB.IsSuccess, Is.True);
            Assert.That(resolvedAcqB.Value.Found, Is.False);

            Assert.That(retriedFinalize.IsSuccess, Is.True);
            Assert.That(recoveredFinalizeA.IsSuccess, Is.True);
            Assert.That(finalAccounting.TotalAllocatedBytes, Is.EqualTo(3_500_000L));
            Assert.That(finalAccounting.OutstandingWriterLiabilityBytes, Is.EqualTo(0L));

            Assert.That(acquireDbDown.IsFailure, Is.True);
            Assert.That(acquireDbDown.Error.Code, Is.EqualTo(StorageErrors.DatabaseUnavailable.Code));

            Assert.That(finalizeDbDown.IsFailure, Is.True);
            Assert.That(finalizeDbDown.Error.Code, Is.EqualTo(StorageErrors.CommitAmbiguous.Code));
            Assert.That(trackingStorage.DeletedKeys, Is.Empty,
                "CommitAmbiguous must NEVER physically delete blobs or refund quota.");
        });
    }

    #endregion

    #region IT-EXV-035, IT-EXV-036, IT-EXV-042: Cleanup, Complete Exclusion, Referenced NoDelete & TerminationAmbiguous

    [Test]
    public async Task IT_EXV_035_CleanupWithConfirmedTerminated_ShouldNotRefundOnClaim_RefundExactOnce_HandleTakeover_AndNotRefundDaily()
    {
        // Arrange
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        var confirmedStorage = new ControlledFileStorage(StorageTerminationResult.ConfirmedTerminated, _sqlInterceptor);
        var leaseService = CreateLeaseService(overrideStorage: confirmedStorage);
        const string hash = "4444444444444444444444444444444444444444444444444444444444444444";

        // Pre-finalize lease (ChargeState = Outstanding, 10 MiB)
        var preFinLease = (await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None)).Value;

        // Post-finalize unreferenced lease (ChargeState = Allocated, 3 MiB)
        var postFinLease = (await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None)).Value;
        const long postFinSize = 3_000_000L;
        await leaseService.ReconcileActualSizeAsync(postFinLease.ReservationId, postFinLease.LeaseToken, postFinSize, hash, CancellationToken.None);
        await leaseService.FinalizeUploadAsync(postFinLease.ReservationId, postFinLease.LeaseToken, taskId, ownerId, postFinLease.AttemptKey, hash, postFinSize, "orphan-committed.jpg", "image/jpeg", CancellationToken.None);

        // Takeover target lease
        var takeoverLease = (await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None)).Value;

        // Advance past 30m TTL + 24h quarantine (25h)
        _timeProvider.Advance(TimeSpan.FromHours(25));
        await RefreshTelemetryFreshnessAsync();

        // Act 1: Worker A claims all 3 eligible leases -> quota MUST NOT be refunded upon claim
        var workerAToken = Guid.NewGuid();
        var claimedCount = await leaseService.ClaimExpiredForCleanupAsync(taskId, workerAToken, CancellationToken.None);

        using (var midScope = _testFactory.Services.CreateScope())
        {
            var midDb = midScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var midAcc = await midDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(x => x.Id == 1);
            Assert.That(claimedCount, Is.EqualTo(3));
            Assert.That(midAcc.OutstandingWriterLiabilityBytes, Is.EqualTo(2L * TenMiB));
            Assert.That(midAcc.TotalAllocatedBytes, Is.EqualTo(postFinSize));
        }

        // Act 2: Pre-finalize exact-once refund (Variant A) + repeat CAS (Variant C)
        var prePurge1 = await leaseService.ExecuteCleanupPurgeAndRefundAsync(preFinLease.ReservationId, workerAToken, CancellationToken.None);
        var prePurgeRepeat = await leaseService.ExecuteCleanupPurgeAndRefundAsync(preFinLease.ReservationId, workerAToken, CancellationToken.None);

        // Act 3: Post-finalize exact-once refund (Variant B) + repeat CAS (Variant C)
        var postPurge1 = await leaseService.ExecuteCleanupPurgeAndRefundAsync(postFinLease.ReservationId, workerAToken, CancellationToken.None);
        var postPurgeRepeat = await leaseService.ExecuteCleanupPurgeAndRefundAsync(postFinLease.ReservationId, workerAToken, CancellationToken.None);

        // Act 4: Takeover after > 1h (Variant D)
        _timeProvider.Advance(TimeSpan.FromMinutes(61));
        var workerBToken = Guid.NewGuid();
        var takeoverCount = await leaseService.ClaimExpiredForCleanupAsync(taskId, workerBToken, CancellationToken.None);
        var staleWorkerARefund = await leaseService.ExecuteCleanupPurgeAndRefundAsync(takeoverLease.ReservationId, workerAToken, CancellationToken.None);
        var workerBRefund = await leaseService.ExecuteCleanupPurgeAndRefundAsync(takeoverLease.ReservationId, workerBToken, CancellationToken.None);

        // Assert
        using var verifyScope = _testFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalAcc = await verifyDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(x => x.Id == 1);
        var dailyLedger = await verifyDb.Set<DailyStorageIngestionLedger>().AsNoTracking().SingleAsync();

        Assert.Multiple(() =>
        {
            Assert.That(prePurge1.IsSuccess && prePurge1.Value, Is.True);
            Assert.That(prePurgeRepeat.IsSuccess && !prePurgeRepeat.Value, Is.True, "Repeated CAS must refund 0 rows.");
            Assert.That(postPurge1.IsSuccess && postPurge1.Value, Is.True);
            Assert.That(postPurgeRepeat.IsSuccess && !postPurgeRepeat.Value, Is.True, "Repeated CAS must refund 0 rows.");

            Assert.That(takeoverCount, Is.EqualTo(1));
            Assert.That(staleWorkerARefund.IsSuccess && !staleWorkerARefund.Value, Is.True, "Stale worker A claim token must be fenced out after takeover.");
            Assert.That(workerBRefund.IsSuccess && workerBRefund.Value, Is.True);

            Assert.That(finalAcc.OutstandingWriterLiabilityBytes, Is.EqualTo(0L));
            Assert.That(finalAcc.TotalAllocatedBytes, Is.EqualTo(0L));
            Assert.That(dailyLedger.IngestedBytes, Is.EqualTo(3L * TenMiB),
                "DailyStorageIngestionLedger must NEVER be refunded by purge/cleanup (DATA-03).");
            Assert.That(confirmedStorage.WasTransactionOpenDuringDelete, Is.False,
                "Physical blob deletion must execute outside open SQL transactions (DATA-05).");
        });
    }

    [Test]
    public async Task IT_EXV_036_CompleteVsCleanup_ShouldBeMutuallyExclusive_AndProtectReferencedAcrossTaskCancel()
    {
        // Arrange
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        var confirmedStorage = new ControlledFileStorage(StorageTerminationResult.ConfirmedTerminated);
        var leaseService = CreateLeaseService(overrideStorage: confirmedStorage);
        const string hash = "5555555555555555555555555555555555555555555555555555555555555555";

        var lease1 = (await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None)).Value;
        await leaseService.ReconcileActualSizeAsync(lease1.ReservationId, lease1.LeaseToken, 1_000_000L, hash, CancellationToken.None);
        var att1 = (await leaseService.FinalizeUploadAsync(lease1.ReservationId, lease1.LeaseToken, taskId, ownerId, lease1.AttemptKey, hash, 1_000_000L, "p1.jpg", "image/jpeg", CancellationToken.None)).Value;

        var lease2 = (await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None)).Value;
        await leaseService.ReconcileActualSizeAsync(lease2.ReservationId, lease2.LeaseToken, 1_000_000L, hash, CancellationToken.None);
        var att2 = (await leaseService.FinalizeUploadAsync(lease2.ReservationId, lease2.LeaseToken, taskId, ownerId, lease2.AttemptKey, hash, 1_000_000L, "p2.jpg", "image/jpeg", CancellationToken.None)).Value;

        // Variant A: Mark att1 Referenced first
        var refResult = await leaseService.MarkAttachmentsReferencedAsync(taskId, ownerId, [att1.AttachmentId], CancellationToken.None);
        Assert.That(refResult.IsSuccess, Is.True);

        // Advance past quarantine so att2 becomes cleanup-eligible while att1 MUST stay immune (ReferencedNoDelete)
        _timeProvider.Advance(TimeSpan.FromHours(25));
        await RefreshTelemetryFreshnessAsync();

        var workerToken = Guid.NewGuid();
        var claimed = await leaseService.ClaimExpiredForCleanupAsync(taskId, workerToken, CancellationToken.None);

        // Variant B: Complete attempts to reference [att1, att2] where att2 is now claimed -> rowcount mismatch rolls back ALL
        var lease3 = (await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None)).Value;
        await leaseService.ReconcileActualSizeAsync(lease3.ReservationId, lease3.LeaseToken, 1_000_000L, hash, CancellationToken.None);
        var att3 = (await leaseService.FinalizeUploadAsync(lease3.ReservationId, lease3.LeaseToken, taskId, ownerId, lease3.AttemptKey, hash, 1_000_000L, "p3.jpg", "image/jpeg", CancellationToken.None)).Value;

        var completeConflictResult = await leaseService.MarkAttachmentsReferencedAsync(taskId, ownerId, [att3.AttachmentId, att2.AttachmentId], CancellationToken.None);
        // Finish purging claimed att2 before advancing 30 days so only att3 becomes eligible post-cancel
        await leaseService.ExecuteCleanupPurgeAndRefundAsync(lease2.ReservationId, workerToken, CancellationToken.None);

        // Variant C: Mark CareTask Cancelled and advance 30 days -> Referenced att1 MUST NOT be deleted/purged
        using (var cancelScope = _testFactory.Services.CreateScope())
        {
            var cancelDb = cancelScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await cancelDb.CareTasks.SingleAsync(t => t.Id == taskId);
            task.Cancel("Owner cancelled task", _timeProvider.GetUtcNow());
            await cancelDb.SaveChangesAsync();
        }

        _timeProvider.Advance(TimeSpan.FromDays(30));
        await RefreshTelemetryFreshnessAsync();

        var postCancelClaim = await leaseService.ClaimExpiredForCleanupAsync(taskId, Guid.NewGuid(), CancellationToken.None);
        var purgeAtt1 = await leaseService.ExecuteCleanupPurgeAndRefundAsync(lease1.ReservationId, workerToken, CancellationToken.None);

        // Assert
        using var verifyScope = _testFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var res1 = await verifyDb.Set<TaskPhotoUploadReservation>().AsNoTracking().SingleAsync(r => r.Id == lease1.ReservationId);
        var res3 = await verifyDb.Set<TaskPhotoUploadReservation>().AsNoTracking().SingleAsync(r => r.Id == lease3.ReservationId);

        Assert.Multiple(() =>
        {
            Assert.That(claimed, Is.EqualTo(1), "Only unreferenced att2 may be claimed; Referenced att1 must be excluded.");
            Assert.That(completeConflictResult.IsFailure, Is.True);
            Assert.That(completeConflictResult.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.InvalidAttachment.Code));
            Assert.That(res3.Status, Is.EqualTo(UploadReservationStatus.Committed),
                "Complete CAS rowcount mismatch must roll back ALL rows without partial Referenced transitions.");
            Assert.That(res1.Status, Is.EqualTo(UploadReservationStatus.Referenced),
                "Referenced photo on Cancelled task must stay immutable forever (NoDelete).");
            Assert.That(postCancelClaim, Is.EqualTo(1), "Cancelled task cleanup only targets unclaimed att3, never Referenced att1.");
            Assert.That(purgeAtt1.IsSuccess && !purgeAtt1.Value, Is.True);
            Assert.That(confirmedStorage.DeletedKeys, Does.Not.Contain(lease1.StorageKey));
        });
    }

    [Test]
    public async Task IT_EXV_042_TerminationAmbiguous_ShouldRetainOutstandingLiabilityAndStagingIndefinitely_SettingRequiresManualReconciliation()
    {
        // Arrange: Use Ambiguous storage (matching real LocalFileStorage & AzureBlobStorage DATA-06 contract)
        var (ownerId, taskId) = await SeedInProgressTaskAsync();
        var ambiguousStorage = new ControlledFileStorage(StorageTerminationResult.Ambiguous);
        var leaseService = CreateLeaseService(overrideStorage: ambiguousStorage);

        var lease = (await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None)).Value;

        // Advance well past TTL (30m) + quarantine (24h)
        _timeProvider.Advance(TimeSpan.FromDays(7));
        await RefreshTelemetryFreshnessAsync();

        // Act: Evaluate ambiguous writer expiration & attempt cleanup purge/refund
        var evalResult = await leaseService.EvaluateExpiredUnfinalizedAsync(lease.ReservationId, CancellationToken.None);
        await leaseService.ClaimExpiredForCleanupAsync(taskId, Guid.NewGuid(), CancellationToken.None);
        var purgeAttempt = await leaseService.ExecuteCleanupPurgeAndRefundAsync(lease.ReservationId, Guid.NewGuid(), CancellationToken.None);

        // Verify staging count STILL counts this ambiguous reservation (saturate remaining 14 -> 15th succeeds, 16th fails!)
        for (var i = 0; i < 14; i++)
        {
            var extra = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None);
            Assert.That(extra.IsSuccess, Is.True);
        }

        var blockedSixteenth = await leaseService.AcquireLeaseAsync(taskId, ownerId, Guid.NewGuid(), null, TenMiB, CancellationToken.None);

        // Assert
        using var verifyScope = _testFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var res = await verifyDb.Set<TaskPhotoUploadReservation>().AsNoTracking().SingleAsync(r => r.Id == lease.ReservationId);
        var accounting = await verifyDb.Set<StorageVolumeAccounting>().AsNoTracking().SingleAsync(x => x.Id == 1);

        Assert.Multiple(() =>
        {
            Assert.That(evalResult.IsSuccess, Is.True);
            Assert.That(purgeAttempt.IsFailure || !purgeAttempt.Value, Is.True,
                "Ambiguous termination must refuse automatic purge or refund.");
            Assert.That(res.Status, Is.Not.EqualTo(UploadReservationStatus.Purged));
            Assert.That(res.ChargeState, Is.EqualTo(ChargeAccountingState.Outstanding));
            Assert.That(res.RequiresManualReconciliation, Is.True);
            Assert.That(res.PurgeCompletedAt, Is.Null);
            Assert.That(ambiguousStorage.DeletedKeys, Is.Empty,
                "Blob must NEVER be physically deleted under TerminationAmbiguous.");
            Assert.That(accounting.OutstandingWriterLiabilityBytes, Is.EqualTo(15L * TenMiB));
            Assert.That(blockedSixteenth.IsFailure, Is.True);
            Assert.That(blockedSixteenth.Error.Code, Is.EqualTo(CareTaskErrors.PhotoAttachment.StagingQuotaExceeded.Code));
        });
    }

    #endregion

    #region Test Interceptors & Doubles

    private sealed class LeaseSqlTestInterceptor : DbCommandInterceptor, IDbTransactionInterceptor
    {
        private readonly object _lock = new();
        private int _activeTransactionCount;

        public List<string> AppLockResources { get; } = [];
        public string? LastAppLockMode { get; private set; }
        public string? LastAppLockOwner { get; private set; }
        public int? LastAppLockTimeoutMs { get; private set; }
        public int? OverrideNextAppLockReturnValue { get; set; }
        public bool ThrowBeforeCommitOnce { get; set; }
        public bool ThrowAfterCommitOnce { get; set; }

        public bool HasOpenTransaction
        {
            get
            {
                lock (_lock)
                {
                    return _activeTransactionCount > 0;
                }
            }
        }

        public void Reset()
        {
            lock (_lock)
            {
                AppLockResources.Clear();
                LastAppLockMode = null;
                LastAppLockOwner = null;
                LastAppLockTimeoutMs = null;
                OverrideNextAppLockReturnValue = null;
                ThrowBeforeCommitOnce = false;
                ThrowAfterCommitOnce = false;
                _activeTransactionCount = 0;
            }
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            if (TryInterceptAppLock(command, out var intercepted))
            {
                return InterceptionResult<int>.SuppressWithResult(intercepted);
            }

            return base.NonQueryExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (TryInterceptAppLock(command, out var intercepted))
            {
                return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(intercepted));
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public InterceptionResult TransactionCommitting(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result)
        {
            ConsumeBeforeCommitFault();
            return result;
        }

        public ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            ConsumeBeforeCommitFault();
            return ValueTask.FromResult(result);
        }

        public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
        {
            DecrementTx();
            ConsumeAfterCommitFault();
        }

        public Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            DecrementTx();
            ConsumeAfterCommitFault();
            return Task.CompletedTask;
        }

        public DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
        {
            IncrementTx();
            return result;
        }

        public ValueTask<DbTransaction> TransactionStartedAsync(
            DbConnection connection,
            TransactionEndEventData eventData,
            DbTransaction result,
            CancellationToken cancellationToken = default)
        {
            IncrementTx();
            return ValueTask.FromResult(result);
        }

        public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => DecrementTx();

        public Task TransactionRolledBackAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            DecrementTx();
            return Task.CompletedTask;
        }

        public void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) => DecrementTx();

        public Task TransactionFailedAsync(
            DbTransaction transaction,
            TransactionErrorEventData eventData,
            CancellationToken cancellationToken = default)
        {
            DecrementTx();
            return Task.CompletedTask;
        }

        private void IncrementTx()
        {
            lock (_lock)
            {
                _activeTransactionCount++;
            }
        }

        private void DecrementTx()
        {
            lock (_lock)
            {
                if (_activeTransactionCount > 0)
                {
                    _activeTransactionCount--;
                }
            }
        }

        private void ConsumeBeforeCommitFault()
        {
            lock (_lock)
            {
                if (ThrowBeforeCommitOnce)
                {
                    ThrowBeforeCommitOnce = false;
                    throw new TimeoutException("Simulated SQL commit-unknown failure BEFORE commit.");
                }
            }
        }

        private void ConsumeAfterCommitFault()
        {
            lock (_lock)
            {
                if (ThrowAfterCommitOnce)
                {
                    ThrowAfterCommitOnce = false;
                    throw new TimeoutException("Simulated SQL commit-unknown failure AFTER commit.");
                }
            }
        }

        private bool TryInterceptAppLock(DbCommand command, out int rowsAffected)
        {
            rowsAffected = 0;
            if (!string.Equals(command.CommandText, "sp_getapplock", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            lock (_lock)
            {
                if (command.Parameters.Contains("@Resource"))
                {
                    AppLockResources.Add(command.Parameters["@Resource"].Value?.ToString() ?? string.Empty);
                }
                if (command.Parameters.Contains("@LockMode"))
                {
                    LastAppLockMode = command.Parameters["@LockMode"].Value?.ToString();
                }
                if (command.Parameters.Contains("@LockOwner"))
                {
                    LastAppLockOwner = command.Parameters["@LockOwner"].Value?.ToString();
                }
                if (command.Parameters.Contains("@LockTimeout") &&
                    command.Parameters["@LockTimeout"].Value is int timeoutVal)
                {
                    LastAppLockTimeoutMs = timeoutVal;
                }

                if (OverrideNextAppLockReturnValue.HasValue && command.Parameters.Contains("@ReturnValue"))
                {
                    command.Parameters["@ReturnValue"].Value = OverrideNextAppLockReturnValue.Value;
                    OverrideNextAppLockReturnValue = null;
                    return true;
                }
            }

            return false;
        }
    }

    private sealed class ControlledFileStorage(
        StorageTerminationResult terminationResult,
        LeaseSqlTestInterceptor? sqlInterceptor = null) : IFileStorage
    {
        public List<string> DeletedKeys { get; } = [];
        public bool WasTransactionOpenDuringDelete { get; private set; }

        public Task<string> UploadAsync(Stream content, string storageKey, string contentType, CancellationToken ct = default) =>
            Task.FromResult(storageKey);

        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default) =>
            throw new FileNotFoundException("Not implemented in lease test double.", storageKey);

        public Task<bool> ExistsAsync(string storageKey, CancellationToken ct = default) =>
            Task.FromResult(true);

        public Task<bool> DeleteIfExistsAsync(string storageKey, CancellationToken ct = default)
        {
            if (sqlInterceptor?.HasOpenTransaction == true)
            {
                WasTransactionOpenDuringDelete = true;
            }

            DeletedKeys.Add(storageKey);
            return Task.FromResult(true);
        }

        public Task<StorageTerminationResult> TerminateAndFenceWriterAsync(string storageKey, Guid attemptKey, CancellationToken ct = default) =>
            Task.FromResult(terminationResult);
    }

    private sealed class FailingDbContextFactory(string connectionString) : IDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer(connectionString, sql => sql.UseNetTopologySuite())
                .AddInterceptors(new FailOpenDbConnectionInterceptor())
                .Options;
            return new ApplicationDbContext(options);
        }

        private sealed class FailOpenDbConnectionInterceptor : DbConnectionInterceptor
        {
            public override InterceptionResult ConnectionOpening(
                DbConnection connection,
                ConnectionEventData eventData,
                InterceptionResult result) =>
                throw new InvalidOperationException("Simulated SQL Server unavailability.");

            public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
                DbConnection connection,
                ConnectionEventData eventData,
                InterceptionResult result,
                CancellationToken cancellationToken = default) =>
                throw new InvalidOperationException("Simulated SQL Server unavailability.");
        }
    }

    #endregion
}
