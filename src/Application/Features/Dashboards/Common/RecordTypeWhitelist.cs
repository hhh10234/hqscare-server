namespace HQSCare.Application.Features.Dashboards.Common;

public static class RecordTypeWhitelist
{
    public const string OrchardSupplyRequest = "OrchardSupplyRequest";
    public const string DeliveryLot = "DeliveryLot";
    public const string ContractAllocation = "ContractAllocation";
    public const string CareTask = "CareTask";
    public const string CropSeason = "CropSeason";
    public const string Finding = "Finding";
    public const string InventoryItem = "InventoryItem";
    public const string ExpectedCare = "ExpectedCare";
    public const string InputCampaign = "InputCampaign";
    public const string OutputContract = "OutputContract";
    public const string OutputCommitment = "OutputCommitment";
    public const string SupplementaryRequest = "SupplementaryRequest";
    public const string SeasonProductionSummary = "SeasonProductionSummary";
    public const string VarietyLifecycle = "VarietyLifecycle";
    public const string ProtocolException = "ProtocolException";
    public const string ProtocolCareObligation = "ProtocolCareObligation";

    private static readonly HashSet<string> _allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        OrchardSupplyRequest,
        DeliveryLot,
        ContractAllocation,
        CareTask,
        CropSeason,
        Finding,
        InventoryItem,
        ExpectedCare,
        InputCampaign,
        OutputContract,
        OutputCommitment,
        SupplementaryRequest,
        SeasonProductionSummary,
        VarietyLifecycle,
        ProtocolException,
        ProtocolCareObligation
    };

    public static bool IsAllowed(string? recordType) =>
        !string.IsNullOrWhiteSpace(recordType) && _allowed.Contains(recordType.Trim());

    public static string? Normalize(string? recordType)
    {
        if (string.IsNullOrWhiteSpace(recordType))
        {
            return null;
        }

        foreach (var allowed in _allowed)
        {
            if (string.Equals(allowed, recordType.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return allowed;
            }
        }

        return null;
    }
}
