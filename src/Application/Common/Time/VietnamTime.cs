namespace HQSCare.Application.Common.Time;

// Users are in Vietnam, so "today" for business dates is the Vietnam calendar day, not the UTC day (ADR-010).
public static class VietnamTime
{
    public const string TimeZoneId = "Asia/Ho_Chi_Minh";

    private static readonly TimeZoneInfo TimeZone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);

    public static DateOnly GetToday(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        var vietnamNow = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), TimeZone);
        return DateOnly.FromDateTime(vietnamNow.DateTime);
    }
}
