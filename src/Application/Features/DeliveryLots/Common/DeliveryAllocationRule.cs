using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.DeliveryLots.Common;

// GBR-128 / MSG-88: delivering above the allocation is allowed only after the owner confirms it.
internal static class DeliveryAllocationRule
{
    public static Result Check(ContractAllocation? allocation, decimal deliveredByOthers, decimal quantity, bool confirmed) =>
        !confirmed && deliveredByOthers + quantity > (allocation?.AllocatedQuantity ?? 0m)
            ? Result.Failure(DeliveryLotErrors.AllocationExceededConfirmationRequired)
            : Result.Success();
}
