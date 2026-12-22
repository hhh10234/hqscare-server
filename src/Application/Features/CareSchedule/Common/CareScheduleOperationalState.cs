namespace HQSCare.Application.Features.CareSchedule.Common;

public static class CareScheduleOperationalState
{
    public const string WaitingVerification = "WaitingVerification";
    public const string Overdue = "Overdue";
    public const string Due = "Due";
    public const string Normal = "Normal";

    public static bool ComputeIsWaitingVerification(string itemKind, string status) =>
        string.Equals(itemKind, "ActualTask", StringComparison.Ordinal) &&
        string.Equals(status, "Completed", StringComparison.Ordinal);

    public static bool ComputeIsOverdue(string status, DateOnly scheduledDate, DateOnly asOfDate) =>
        scheduledDate < asOfDate &&
        IsOpenStatus(status);

    public static bool ComputeIsDue(string status, DateOnly scheduledDate, DateOnly asOfDate) =>
        scheduledDate == asOfDate &&
        IsOpenStatus(status);

    public static string ComputeState(string itemKind, string status, DateOnly scheduledDate, DateOnly asOfDate)
    {
        if (ComputeIsWaitingVerification(itemKind, status))
        {
            return WaitingVerification;
        }

        if (ComputeIsOverdue(status, scheduledDate, asOfDate))
        {
            return Overdue;
        }

        if (ComputeIsDue(status, scheduledDate, asOfDate))
        {
            return Due;
        }

        return Normal;
    }

    private static bool IsOpenStatus(string status) =>
        string.Equals(status, "Scheduled", StringComparison.Ordinal) ||
        string.Equals(status, "InProgress", StringComparison.Ordinal) ||
        string.Equals(status, "Planned", StringComparison.Ordinal);
}
