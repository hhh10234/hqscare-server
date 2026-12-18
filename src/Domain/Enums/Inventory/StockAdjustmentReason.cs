namespace HQSCare.Domain.Enums;

/// <summary>
/// Supported reasons for adjusting consumable material inventory stock per GBR-95.
/// </summary>
public enum StockAdjustmentReason
{
    CountDifference,
    Spoilage,
    Damaged,
    Lost,
    UnrecordedPriorUsage,
    DataEntryCorrection,
    Other
}
