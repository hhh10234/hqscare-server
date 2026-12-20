using System.Diagnostics.CodeAnalysis;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Options;

namespace HQSCare.Infrastructure.Services;

internal static class PhotoUploadCapacity
{
    public static bool HasUsablePhysicalTelemetry(
        [NotNullWhen(true)] StorageVolumeAccounting? accounting,
        DateTimeOffset now,
        PhotoStorageOptions options)
    {
        return accounting is
        {
            LastObservedMetricTimestamp: { } observedAt,
            LastPhysicalBytesObserved: { } physicalBytes
        }
            && now - observedAt <= options.TelemetryStalenessTolerance
            && physicalBytes < options.MaxPhysicalThresholdBytes;
    }

    public static StorageLogicalCapacityExceededError? GetLogicalCapacityError(
        StorageVolumeAccounting accounting,
        long reservedBytes,
        PhotoStorageOptions options)
    {
        var limit = Math.Min(accounting.MaxVolumeBytes, options.MaxLogicalVolumeBytes);
        return accounting.TotalAllocatedBytes + accounting.OutstandingWriterLiabilityBytes + reservedBytes > limit
            ? new StorageLogicalCapacityExceededError(
                accounting.TotalAllocatedBytes,
                accounting.OutstandingWriterLiabilityBytes,
                reservedBytes,
                limit)
            : null;
    }

    public static bool CanChargeDailyIngestion(
        DailyStorageIngestionLedger? ledger,
        long reservedBytes,
        PhotoStorageOptions options)
    {
        var used = ledger?.IngestedBytes ?? 0L;
        var limit = ledger?.MaxDailyIngestionBytes ?? options.MaxDailyIngestionBytes;
        return used + reservedBytes <= limit;
    }
}
