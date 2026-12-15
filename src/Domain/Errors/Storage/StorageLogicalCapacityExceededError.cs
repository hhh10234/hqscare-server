using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

/// <summary>
/// Diagnostic error returned when logical storage accounting (allocated + outstanding + worst-case admission)
/// would exceed the configured global maximum storage volume (SPEC §3.3 ERR-23, HTTP 507).
/// Shares canonical public error code <see cref="StorageErrors.CapacityUnknownOrExceeded"/>.
/// </summary>
public sealed record StorageLogicalCapacityExceededError(
    long LogicalAllocatedBytes,
    long OutstandingWriterLiabilityBytes,
    long WorstCaseAdmissionBytes,
    long MaxVolumeBytes)
    : Error(
        StorageErrors.CapacityUnknownOrExceeded.Code,
        "Logical storage volume ceiling exceeded.",
        ErrorType.Failure);
