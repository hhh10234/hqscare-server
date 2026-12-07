namespace HQSCare.Application.Common.Time;

public static class VietnamTime
{
    public const string TimeZoneId = "Asia/Ho_Chi_Minh";

    private static readonly TimeZoneInfo _timeZone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);

    public static DateOnly GetVietnamToday(this TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        var local = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), _timeZone);
        return DateOnly.FromDateTime(local.DateTime);
    }

    public static DateOnly ToVietnamDate(this DateTimeOffset utcInstant)
    {
        var local = TimeZoneInfo.ConvertTime(utcInstant, _timeZone);
        return DateOnly.FromDateTime(local.DateTime);
    }

    /// <summary>Returns the UTC instant at which the given Vietnam calendar day starts (00:00 Asia/Ho_Chi_Minh).</summary>
    public static DateTimeOffset GetStartOfVietnamDay(DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, _timeZone.GetUtcOffset(local)).ToUniversalTime();
    }
}

