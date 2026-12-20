namespace HQSCare.Domain.Entities;

/// <summary>
/// Singleton accounting ledger tracking logical allocations, active writer liability,
/// configured volume limits, and latest physical storage telemetry (SPEC §5.2–5.3).
/// </summary>
public sealed class StorageVolumeAccounting
{
    public const int SingletonId = 1;

    private StorageVolumeAccounting()
    {
    }

    private StorageVolumeAccounting(
        int id,
        long maxVolumeBytes,
        long totalAllocatedBytes,
        long outstandingWriterLiabilityBytes,
        long? lastPhysicalBytesObserved,
        DateTimeOffset? lastObservedMetricTimestamp,
        DateTimeOffset? lastTelemetryPolledAt)
    {
        Id = id;
        MaxVolumeBytes = maxVolumeBytes;
        TotalAllocatedBytes = totalAllocatedBytes;
        OutstandingWriterLiabilityBytes = outstandingWriterLiabilityBytes;
        LastPhysicalBytesObserved = lastPhysicalBytesObserved;
        LastObservedMetricTimestamp = lastObservedMetricTimestamp;
        LastTelemetryPolledAt = lastTelemetryPolledAt;
    }

    public int Id { get; private set; } = SingletonId;

    public long TotalAllocatedBytes { get; private set; }

    public long OutstandingWriterLiabilityBytes { get; private set; }

    public long MaxVolumeBytes { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public long? LastPhysicalBytesObserved { get; private set; }

    public DateTimeOffset? LastObservedMetricTimestamp { get; private set; }

    public DateTimeOffset? LastTelemetryPolledAt { get; private set; }

    public static StorageVolumeAccounting CreateSingleton(
        long maxVolumeBytes,
        long totalAllocatedBytes = 0,
        long outstandingWriterLiabilityBytes = 0,
        long? lastPhysicalBytesObserved = null,
        DateTimeOffset? lastObservedMetricTimestamp = null,
        DateTimeOffset? lastTelemetryPolledAt = null)
    {
        if (maxVolumeBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxVolumeBytes), "MaxVolumeBytes must be greater than zero.");
        }

        if (totalAllocatedBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(totalAllocatedBytes), "TotalAllocatedBytes cannot be negative.");
        }

        if (outstandingWriterLiabilityBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(outstandingWriterLiabilityBytes), "OutstandingWriterLiabilityBytes cannot be negative.");
        }

        if (lastPhysicalBytesObserved < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lastPhysicalBytesObserved), "LastPhysicalBytesObserved cannot be negative.");
        }

        return new StorageVolumeAccounting(
            SingletonId,
            maxVolumeBytes,
            totalAllocatedBytes,
            outstandingWriterLiabilityBytes,
            lastPhysicalBytesObserved,
            lastObservedMetricTimestamp,
            lastTelemetryPolledAt);
    }

    /// <summary>
    /// Reserves worst-case writer liability upon admitting a new upload lease.
    /// </summary>
    public void ReserveWriterLiability(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytes);
        OutstandingWriterLiabilityBytes = checked(OutstandingWriterLiabilityBytes + bytes);
    }

    /// <summary>
    /// Converts reserved writer liability into durable allocated byte storage on finalization.
    /// </summary>
    public void ReconcileToAllocated(long reservedBytes, long actualAllocatedBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(reservedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(actualAllocatedBytes);
        OutstandingWriterLiabilityBytes = Math.Max(0L, OutstandingWriterLiabilityBytes - reservedBytes);
        TotalAllocatedBytes = checked(TotalAllocatedBytes + actualAllocatedBytes);
    }

    /// <summary>
    /// Releases reserved writer liability after confirmed writer termination/purge.
    /// </summary>
    public void ReleaseWriterLiability(long reservedBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(reservedBytes);
        OutstandingWriterLiabilityBytes = Math.Max(0L, OutstandingWriterLiabilityBytes - reservedBytes);
    }

    /// <summary>
    /// Records the latest telemetry datapoint timestamp separately from when the poll executed (OPS-02).
    /// </summary>
    public void RecordTelemetryObservation(
        long? observedBytes,
        DateTimeOffset? observedMetricTimestamp,
        DateTimeOffset polledAt)
    {
        if (observedBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(observedBytes), "ObservedBytes cannot be negative.");
        }

        LastPhysicalBytesObserved = observedBytes;
        LastObservedMetricTimestamp = observedMetricTimestamp;
        LastTelemetryPolledAt = polledAt;
    }
}
