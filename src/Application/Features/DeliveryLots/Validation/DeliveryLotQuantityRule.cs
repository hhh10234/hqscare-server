using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.DeliveryLots.Validation;

// GBR-163: a lot takes as many decimals as the unit of its contract item allows.
internal static class DeliveryLotQuantityRule
{
    public static Error? Check(decimal quantity, string unitCode) => SupplyQuantity.HasValidScale(quantity, unitCode) ? null
        : ValidationError.FromItems([new ValidationErrorItem("deliveredQuantity", DeliveryLotValidationCodes.FieldInvalidValue,
            "Use at most two decimals for kg and quintal, three for tonne.")]);
}
