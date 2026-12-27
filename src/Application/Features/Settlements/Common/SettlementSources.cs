using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;

namespace HQSCare.Application.Features.Settlements.Common;

// Shared by prepare and issue, so a statement is always issued from the same calculation the cooperative reviewed.
internal static class SettlementSources
{
    public static Error? Blocked(SettlementContractFacts facts)
    {
        if (facts.Status is not (OutputContractStatus.Completed or OutputContractStatus.ClosedShort))
        {
            return SettlementStatementErrors.ContractNotEnded;
        }
        if (facts.HasPendingLots)
        {
            return SettlementStatementErrors.LotsPending;
        }
        return facts.HasLegacyBuyerQuantity ? SettlementStatementErrors.ShipmentsMissing : null;
    }

    public static Result<SettlementSource> Calculate(SettlementStatementKind kind, SettlementOrchardFacts orchard) =>
        kind == SettlementStatementKind.Original
            ? SettlementCalculator.CalculateOriginal(orchard.Lots, orchard.PaidQuota, orchard.InputAdvances)
            : SettlementCalculator.CalculateAdjustment(orchard.Lots);
}
