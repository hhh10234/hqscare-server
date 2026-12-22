namespace HQSCare.Application.Features.ProtocolCompliance.Common;

internal static class ProtocolCompliancePeriod
{
    public static (DateOnly Start, DateOnly End) Resolve(DateOnly today, DateOnly? start, DateOnly? end)
    {
        var periodEnd = end ?? (start is { } requestedStart && requestedStart > today ? requestedStart : today);
        var periodStart = start ?? DateOnly.FromDayNumber(Math.Max(0, periodEnd.DayNumber - 29));
        return (periodStart, periodEnd);
    }
}
