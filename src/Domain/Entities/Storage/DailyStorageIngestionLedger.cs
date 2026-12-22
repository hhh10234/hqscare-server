namespace HQSCare.Domain.Entities;

/// <summary>
/// Per-UTC-day ingestion accumulator enforcing the 2 GiB/UTC day admission ceiling without refunding on
/// cancellation or purge (SPEC §3.3 ERR-22, §5.2 DATA-03).
/// </summary>
public sealed class DailyStorageIngestionLedger
{
    private DailyStorageIngestionLedger()
    {
    }

    private DailyStorageIngestionLedger(DateOnly dateUtc, long ingestedBytes, long maxDailyIngestionBytes)
    {
        DateUtc = dateUtc;
        IngestedBytes = ingestedBytes;
        MaxDailyIngestionBytes = maxDailyIngestionBytes;
    }

    public DateOnly DateUtc { get; private set; }

    public long IngestedBytes { get; private set; }

    public long MaxDailyIngestionBytes { get; private set; }

    public static DailyStorageIngestionLedger Create(
        DateOnly dateUtc,
        long ingestedBytes,
        long maxDailyIngestionBytes)
    {
        if (ingestedBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ingestedBytes), "IngestedBytes cannot be negative.");
        }

        if (maxDailyIngestionBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDailyIngestionBytes), "MaxDailyIngestionBytes must be greater than zero.");
        }

        return new DailyStorageIngestionLedger(dateUtc, ingestedBytes, maxDailyIngestionBytes);
    }

    /// <summary>
    /// Charges worst-case daily ingestion bytes without refunding upon later cancellation or cleanup.
    /// </summary>
    public void RecordIngestion(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytes);
        IngestedBytes = checked(IngestedBytes + bytes);
    }
}
