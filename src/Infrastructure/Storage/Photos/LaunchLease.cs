namespace HQSCare.Infrastructure.Services;

/// <summary>
/// State tracking for in-flight launch leases supporting timeout and shutdown aborts.
/// </summary>
internal enum LaunchLeaseState
{
    Active,
    AbortedByTimeout,
    AbortedByShutdown
}

/// <summary>
/// Lease representing an active launch attempt.
/// </summary>
internal sealed class LaunchLease
{
    public LaunchLeaseState State = LaunchLeaseState.Active;
}
