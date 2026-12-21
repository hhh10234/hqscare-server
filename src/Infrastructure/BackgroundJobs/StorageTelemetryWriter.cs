using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.BackgroundJobs;

internal sealed class StorageTelemetryWriter(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<StorageTelemetryWriterOptions> options,
    ILogger<StorageTelemetryWriter> logger) : BackgroundService
{
    private const string _writerLock = "HQSCare:StorageTelemetryWriter";
    private const string _ownerUploadLock = "Global_StorageVolume_Accounting";
    private const string _workerUploadLock = "HQSCare:GlobalStorageVolumeAccounting";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var writerOptions = options.Value;
        if (CareDueReminderJob.IsDocumentGenerationRun(null) || !writerOptions.Enabled)
        {
            return;
        }

        if (!writerOptions.ExclusiveWriterConfirmed || writerOptions.PollInterval < TimeSpan.FromMilliseconds(1)
            || writerOptions.PollInterval > TimeSpan.FromHours(1))
        {
            logger.LogWarning("Storage telemetry writer requires exclusive ownership confirmation and a valid polling interval.");
            return;
        }

        using var timer = new PeriodicTimer(writerOptions.PollInterval, timeProvider);
        do
        {
            using var pollBudget = new CancellationTokenSource(TimeSpan.FromSeconds(30), timeProvider);
            using var pollCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, pollBudget.Token);
            try
            {
                await WriteObservationAsync(pollCancellation.Token);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Storage telemetry observation failed. The last accepted observation is retained.");
            }
        }
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken));
    }

    private static async Task<bool> IsEmptyAsync(ApplicationDbContext db, CancellationToken ct) =>
        !await db.Attachments.IgnoreQueryFilters().AnyAsync(ct)
        && !await db.TaskPhotoUploadReservations.IgnoreQueryFilters().AnyAsync(ct)
        && !await db.WorkerPhotoBindings.IgnoreQueryFilters().AnyAsync(ct)
        && !await db.DailyStorageIngestionLedgers.IgnoreQueryFilters().AnyAsync(ct);

    internal async Task WriteObservationAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Hold a writer-only lock across polling so admissions can still update their own quota columns.
        if ((await SqlServerAppLockHelper.AcquireAsync(db, transaction, _writerLock, 0, timeProvider, logger, ct)).IsFailure)
        {
            return;
        }

        var accounting = db.StorageVolumeAccountings.Where(row => row.Id == StorageVolumeAccounting.SingletonId);
        var missing = !await accounting.AnyAsync(ct);
        if (missing && (!options.Value.InitializeEmptyLedger || !options.Value.Enabled || !options.Value.ExclusiveWriterConfirmed))
        {
            logger.LogWarning("Storage telemetry writer could not find the accounting singleton.");
            return;
        }

        var source = scope.ServiceProvider.GetRequiredService<IStorageTelemetrySource>();
        if (missing && source is LocalStorageTelemetry local && await IsEmptyAsync(db, ct))
        {
            local.PrepareEmptyRoot();
        }

        var reading = await source.PollUsedCapacityAsync(ct);
        if (reading.IsFailure || reading.Value.ObservedBytes is not >= 0
            || reading.Value.ObservedTimestamp is not { } observedAt || observedAt > reading.Value.PolledAt)
        {
            logger.LogWarning("Storage telemetry unavailable or invalid. Last accepted timestamp retained.");
            return;
        }

        var polledAt = reading.Value.PolledAt;
        var bytes = reading.Value.ObservedBytes;
        // Rotating the shared row version must not race an owner, finding, or worker upload transaction.
        if ((await SqlServerAppLockHelper.AcquireAsync(db, transaction, _ownerUploadLock, 0, timeProvider, logger, ct)).IsFailure
            || (await SqlServerAppLockHelper.AcquireAsync(db, transaction, _workerUploadLock, 0, timeProvider, logger, ct)).IsFailure)
        {
            return;
        }

        if (missing)
        {
            var limits = scope.ServiceProvider.GetRequiredService<IOptions<PhotoStorageOptions>>().Value;
            if (bytes != 0 || observedAt > timeProvider.GetUtcNow()
                || timeProvider.GetUtcNow() - observedAt > limits.TelemetryStalenessTolerance
                || await accounting.AnyAsync(ct) || !await IsEmptyAsync(db, ct))
            {
                logger.LogWarning("Storage ledger missing. Empty storage could not be confirmed. Reconcile before accepting uploads.");
                return;
            }

            db.StorageVolumeAccountings.Add(StorageVolumeAccounting.CreateSingleton(
                limits.MaxLogicalVolumeBytes, lastPhysicalBytesObserved: bytes,
                lastObservedMetricTimestamp: observedAt, lastTelemetryPolledAt: polledAt));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            logger.LogInformation("Initialized empty photo storage ledger from verified capacity.");
            return;
        }

        var changed = await accounting
            .Where(row => (row.LastObservedMetricTimestamp == null || row.LastObservedMetricTimestamp < observedAt)
                && (row.LastTelemetryPolledAt == null || row.LastTelemetryPolledAt <= polledAt))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.LastPhysicalBytesObserved, bytes)
                .SetProperty(row => row.LastObservedMetricTimestamp, observedAt)
                .SetProperty(row => row.LastTelemetryPolledAt, polledAt), ct);
        await transaction.CommitAsync(ct);
        if (changed == 1 && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Recorded storage telemetry. ObservedBytes={ObservedBytes} ObservedAt={ObservedAt} PolledAt={PolledAt}",
                bytes, observedAt, polledAt);
        }
    }
}
