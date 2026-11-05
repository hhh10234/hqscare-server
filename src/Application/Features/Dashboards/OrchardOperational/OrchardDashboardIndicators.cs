namespace HQSCare.Application.Features.Dashboards.OrchardOperational;

public static class OrchardDashboardIndicators
{
    public const string TodayWork = "TodayWork";
    public const string UpcomingWork = "UpcomingWork";
    public const string OverdueWork = "OverdueWork";
    public const string DueCare = "DueCare";
    public const string OverdueCare = "OverdueCare";
    public const string PendingVerification = "PendingVerification";
    public const string UnresolvedFindings = "UnresolvedFindings";
    public const string InventoryShortages = "InventoryShortages";
    public const string ActiveSeasons = "ActiveSeasons";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        TodayWork,
        UpcomingWork,
        OverdueWork,
        DueCare,
        OverdueCare,
        PendingVerification,
        UnresolvedFindings,
        InventoryShortages,
        ActiveSeasons
    };

    public static bool IsAllowed(string? indicator) =>
        !string.IsNullOrWhiteSpace(indicator) && Allowed.Contains(indicator);
}
