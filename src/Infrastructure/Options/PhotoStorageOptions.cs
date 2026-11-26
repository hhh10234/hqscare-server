namespace HQSCare.Infrastructure.Options;

/// <summary>
/// Capacity, quota, lease TTL, and app-lock configuration for photo upload storage governance (SPEC §5.2–5.3).
/// </summary>
public sealed class PhotoStorageOptions
{
    public const string SectionName = "PhotoStorage";

    public const long DefaultWorstCaseReservationBytes = 10L * 1024 * 1024;
    public const int DefaultMaxStagingSlotsPerTask = 15;
    public const long DefaultMaxStagingBytesPerTask = 150L * 1024 * 1024;
    public const long DefaultMaxDailyIngestionBytes = 2L * 1024 * 1024 * 1024;
    public const long DefaultMaxLogicalVolumeBytes = 10L * 1024 * 1024 * 1024;
    public const long DefaultMaxPhysicalThresholdBytes = 9L * 1024 * 1024 * 1024;

    public long MaxLogicalVolumeBytes { get; set; } = DefaultMaxLogicalVolumeBytes;

    public long MaxPhysicalThresholdBytes { get; set; } = DefaultMaxPhysicalThresholdBytes;

    public long MaxDailyIngestionBytes { get; set; } = DefaultMaxDailyIngestionBytes;

    public int MaxStagingSlotsPerTask { get; set; } = DefaultMaxStagingSlotsPerTask;

    public long MaxStagingBytesPerTask { get; set; } = DefaultMaxStagingBytesPerTask;

    public long WorstCaseReservationBytes { get; set; } = DefaultWorstCaseReservationBytes;

    public TimeSpan LeaseTtl { get; set; } = TimeSpan.FromMinutes(30);

    public TimeSpan OrphanQuarantineWindow { get; set; } = TimeSpan.FromHours(24);

    public TimeSpan CleanupClaimTakeoverTimeout { get; set; } = TimeSpan.FromHours(1);

    public TimeSpan TelemetryStalenessTolerance { get; set; } = TimeSpan.FromHours(2);

    public int AppLockTimeoutMs { get; set; } = 5000;
}
