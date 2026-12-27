using HQSCare.Application.Common.Time;

namespace HQSCare.Infrastructure.BackgroundJobs;

public static class ReminderScheduleHelper
{
    private static readonly TimeZoneInfo _vietnamTimeZone = TimeZoneInfo.FindSystemTimeZoneById(VietnamTime.TimeZoneId);

    public static readonly TimeOnly DailyDispatchTimeVietnam = new(5, 0);

    public static DateOnly ResolveEffectiveRunDate(DateTimeOffset utcNow)
    {
        var vnNow = TimeZoneInfo.ConvertTime(utcNow, _vietnamTimeZone);
        var todayVn = DateOnly.FromDateTime(vnNow.DateTime);
        return TimeOnly.FromDateTime(vnNow.DateTime) >= DailyDispatchTimeVietnam
            ? todayVn
            : todayVn.AddDays(-1);
    }

    public static (DateOnly WindowStart, DateOnly WindowEnd) GetCareDueWindow(DateOnly effectiveRunDate, int maxCatchUpDays)
    {
        if (maxCatchUpDays < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCatchUpDays), "MaxCatchUpDays cannot be negative.");
        }

        return (effectiveRunDate.AddDays(-maxCatchUpDays), effectiveRunDate.AddDays(1));
    }

    public static (DateOnly WindowStart, DateOnly WindowEnd) GetStageReviewWindow(DateOnly effectiveRunDate, int maxCatchUpDays)
    {
        if (maxCatchUpDays < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCatchUpDays), "MaxCatchUpDays cannot be negative.");
        }

        return (effectiveRunDate.AddDays(-maxCatchUpDays), effectiveRunDate);
    }

    public static bool IsDueOrWithinCatchUp(DateOnly targetDate, DateOnly windowStart, DateOnly windowEnd)
    {
        return targetDate >= windowStart && targetDate <= windowEnd;
    }

    public static TimeSpan ComputeNextWakeDelay(
        DateTimeOffset utcNow,
        bool continuationPending = false,
        TimeSpan? continuationDelay = null) =>
        ComputeNextWakeDelay(utcNow, DailyDispatchTimeVietnam, continuationPending, continuationDelay);

    // JOB-06 runs at its own time of day (07:00 Vietnam).
    public static TimeSpan ComputeNextWakeDelay(
        DateTimeOffset utcNow,
        TimeOnly dispatchTimeVietnam,
        bool continuationPending = false,
        TimeSpan? continuationDelay = null)
    {
        if (continuationPending)
        {
            var delay = continuationDelay ?? TimeSpan.FromSeconds(30);
            return delay > TimeSpan.Zero ? delay : TimeSpan.FromMilliseconds(1);
        }

        var vnNow = TimeZoneInfo.ConvertTime(utcNow, _vietnamTimeZone);
        var todayVn = DateOnly.FromDateTime(vnNow.DateTime);
        var targetLocalDate = TimeOnly.FromDateTime(vnNow.DateTime) < dispatchTimeVietnam
            ? todayVn
            : todayVn.AddDays(1);

        var targetLocalDateTime = targetLocalDate.ToDateTime(dispatchTimeVietnam, DateTimeKind.Unspecified);
        var nextDispatchUtc = new DateTimeOffset(targetLocalDateTime, _vietnamTimeZone.GetUtcOffset(targetLocalDateTime))
            .ToUniversalTime();

        var remaining = nextDispatchUtc - utcNow;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.FromMilliseconds(1);
    }
}
