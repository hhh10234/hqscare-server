namespace HQSCare.Application.Features.Dashboards.CooperativeCoordination;

public static class CooperativeDashboardIndicators
{
    public const string ActiveCampaigns = "ActiveCampaigns";
    public const string OutputContracts = "OutputContracts";
    public const string ContractFulfillment = "ContractFulfillment"; // Alias for OutputContracts
    public const string OpenSupplementaryRequests = "OpenSupplementaryRequests";
    public const string PublishedSummaries = "PublishedSummaries";
    public const string UnpublishedOrchards = "UnpublishedOrchards";
    public const string ItemDemands = "ItemDemands";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ActiveCampaigns,
        OutputContracts,
        ContractFulfillment,
        OpenSupplementaryRequests,
        PublishedSummaries,
        UnpublishedOrchards,
        ItemDemands
    };

    public static bool IsAllowed(string? indicator) =>
        !string.IsNullOrWhiteSpace(indicator) && Allowed.Contains(indicator);
}
