using System.Globalization;
using Azure.Core;
using Azure.ResourceManager;
using Azure.ResourceManager.Monitor;
using Azure.ResourceManager.Monitor.Models;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Configuration options for <see cref="AzureStorageTelemetryService"/> polling Azure Monitor <c>UsedCapacity</c>.
/// </summary>
public sealed class AzureStorageTelemetryOptions
{
    public const string SectionName = "AzureStorageTelemetry";

    public string SubscriptionId { get; set; } = string.Empty;

    public string ResourceGroupName { get; set; } = string.Empty;

    public string StorageAccountName { get; set; } = string.Empty;

    public long MaxPhysicalThresholdBytes { get; set; } = 9L * 1024 * 1024 * 1024;

    public TimeSpan StalenessTolerance { get; set; } = TimeSpan.FromHours(2);
}

/// <summary>
/// Physical storage capacity telemetry reading separating the real Azure Monitor metric datapoint timestamp
/// from the time the polling request executed (SPEC §5.3 OPS-02).
/// </summary>
public sealed record PhysicalStorageTelemetryReading(
    long? ObservedBytes,
    DateTimeOffset? ObservedTimestamp,
    DateTimeOffset PolledAt);

internal interface IStorageTelemetrySource
{
    Task<Result<PhysicalStorageTelemetryReading>> PollUsedCapacityAsync(CancellationToken ct);
}

/// <summary>
/// Polls Azure Monitor <c>UsedCapacity</c> metrics for the backing Azure Storage Account and enforces
/// fail-closed physical capacity admission gates (ERR-24, OPS-02).
/// </summary>
public sealed class AzureStorageTelemetryService(
    ArmClient armClient,
    IOptions<AzureStorageTelemetryOptions> telemetryOptions,
    TimeProvider timeProvider,
    ILogger<AzureStorageTelemetryService> logger) : IStorageTelemetrySource
{
    private const string UsedCapacityMetricName = "UsedCapacity";
    private const string StorageAccountMetricNamespace = "Microsoft.Storage/storageAccounts";
    private const string BlobCapacityMetricName = "BlobCapacity";
    private const string BlobServiceMetricNamespace = "Microsoft.Storage/storageAccounts/blobServices";
    private const string AverageAggregation = "Average";

    public async Task<Result<PhysicalStorageTelemetryReading>> PollUsedCapacityAsync(CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(armClient);
        ArgumentNullException.ThrowIfNull(telemetryOptions);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        var opts = telemetryOptions.Value;
        if (opts is null ||
            string.IsNullOrWhiteSpace(opts.SubscriptionId) ||
            string.IsNullOrWhiteSpace(opts.ResourceGroupName) ||
            string.IsNullOrWhiteSpace(opts.StorageAccountName))
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning("AzureStorageTelemetryOptions is incomplete; failing closed with Storage.CapacityUnknownOrExceeded.");
            }

            return Result.Failure<PhysicalStorageTelemetryReading>(StorageErrors.CapacityUnknownOrExceeded);
        }

        var storageAccountId = new ResourceIdentifier(
            $"/subscriptions/{opts.SubscriptionId.Trim()}/resourceGroups/{opts.ResourceGroupName.Trim()}/providers/{StorageAccountMetricNamespace}/{opts.StorageAccountName.Trim()}");

        var polledAt = timeProvider.GetUtcNow();
        var lookback = opts.StalenessTolerance > TimeSpan.FromHours(6)
            ? opts.StalenessTolerance
            : TimeSpan.FromHours(6);
        var windowStart = polledAt - lookback;
        var timespan = $"{windowStart.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)}/{polledAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)}";

        try
        {
            var latestDatapoint = await QueryLatestDatapointAsync(
                storageAccountId,
                timespan,
                UsedCapacityMetricName,
                StorageAccountMetricNamespace,
                ct)
                ?? await QueryLatestDatapointAsync(
                    new ResourceIdentifier($"{storageAccountId}/blobServices/default"),
                    timespan,
                    BlobCapacityMetricName,
                    BlobServiceMetricNamespace,
                    ct);

            if (latestDatapoint is null)
            {
                return Result.Success(new PhysicalStorageTelemetryReading(null, null, polledAt));
            }

            var avgValue = latestDatapoint.Average!.Value;
            if (double.IsNaN(avgValue) || double.IsInfinity(avgValue) || avgValue < 0d)
            {
                if (logger.IsEnabled(LogLevel.Warning))
                {
                    logger.LogWarning("Azure Monitor returned an invalid UsedCapacity datapoint value.");
                }

                return Result.Failure<PhysicalStorageTelemetryReading>(StorageErrors.CapacityUnknownOrExceeded);
            }

            var observedBytes = checked((long)Math.Round(avgValue, MidpointRounding.AwayFromZero));
            return Result.Success(new PhysicalStorageTelemetryReading(observedBytes, latestDatapoint.TimeStamp, polledAt));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (logger.IsEnabled(LogLevel.Error))
            {
                logger.LogError(ex, "Failed to query Azure Monitor UsedCapacity metrics for storage telemetry.");
            }

            return Result.Failure<PhysicalStorageTelemetryReading>(StorageErrors.CapacityUnknownOrExceeded);
        }
    }

    private async Task<MonitorMetricValue?> QueryLatestDatapointAsync(
        ResourceIdentifier resourceId,
        string timespan,
        string metricName,
        string metricNamespace,
        CancellationToken ct)
    {
        var queryOptions = new ArmResourceGetMonitorMetricsOptions
        {
            Timespan = timespan,
            Interval = TimeSpan.FromHours(1),
            Metricnames = metricName,
            Metricnamespace = metricNamespace,
            Aggregation = AverageAggregation
        };

        MonitorMetricValue? latestDatapoint = null;

        await foreach (var metric in armClient.GetMonitorMetricsAsync(resourceId, queryOptions, ct))
        {
            if (metric.Timeseries is null)
            {
                continue;
            }

            foreach (var series in metric.Timeseries)
            {
                if (series.Data is null)
                {
                    continue;
                }

                foreach (var point in series.Data)
                {
                    if (!point.Average.HasValue)
                    {
                        continue;
                    }

                    if (latestDatapoint is null || point.TimeStamp > latestDatapoint.TimeStamp)
                    {
                        latestDatapoint = point;
                    }
                }
            }
        }

        return latestDatapoint;
    }

    public Result ValidateCapacityGate(StorageVolumeAccounting accounting)
    {
        ArgumentNullException.ThrowIfNull(accounting);
        ArgumentNullException.ThrowIfNull(telemetryOptions);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var opts = telemetryOptions.Value;
        if (opts is null)
        {
            return Result.Failure(StorageErrors.CapacityUnknownOrExceeded);
        }

        if (!accounting.LastObservedMetricTimestamp.HasValue || !accounting.LastPhysicalBytesObserved.HasValue)
        {
            return Result.Failure(StorageErrors.CapacityUnknownOrExceeded);
        }

        var now = timeProvider.GetUtcNow();
        var observationAge = now - accounting.LastObservedMetricTimestamp.Value;
        if (observationAge > opts.StalenessTolerance)
        {
            return Result.Failure(StorageErrors.CapacityUnknownOrExceeded);
        }

        if (accounting.LastPhysicalBytesObserved.Value >= opts.MaxPhysicalThresholdBytes)
        {
            return Result.Failure(StorageErrors.CapacityUnknownOrExceeded);
        }

        return Result.Success();
    }
}
