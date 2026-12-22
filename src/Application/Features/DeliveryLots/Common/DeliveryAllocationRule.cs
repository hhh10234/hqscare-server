using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.DeliveryLots.Common;

// GBR-128 / MSG-88: delivering above the allocation is allowed only after the owner confirms it.
// AMENDMENT-v0.8 B2 (F4): only the part the orchard has accepted counts.
internal static class DeliveryAllocationRule
{
    public static Result Check(ContractAllocation? allocation, decimal deliveredByOthers, decimal quantity, bool confirmed) =>
        !confirmed && deliveredByOthers + quantity > (allocation?.AcceptedQuantity ?? 0m)
            ? Result.Failure(DeliveryLotErrors.AllocationExceededConfirmationRequired)
            : Result.Success();
}
