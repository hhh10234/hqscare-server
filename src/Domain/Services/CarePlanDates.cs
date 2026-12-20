namespace HQSCare.Domain.Services;

internal static class CarePlanDates
{
    internal static DateOnly? AddDays(DateOnly date, int days)
        => days >= -date.DayNumber && days <= DateOnly.MaxValue.DayNumber - date.DayNumber
            ? date.AddDays(days)
            : null;

    internal static bool CanSetDueWindow(DateOnly start, int tolerance)
        => AddDays(start, Math.Max(0, tolerance)).HasValue;
}
