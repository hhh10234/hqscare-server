namespace HQSCare.Application.Features.CareSchedule.Common;

public sealed class SnapshotIsolationUnavailableException : Exception
{
    public SnapshotIsolationUnavailableException()
        : base("Consistent read snapshot isolation is unavailable.")
    {
    }

    public SnapshotIsolationUnavailableException(string message)
        : base(message)
    {
    }

    public SnapshotIsolationUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
