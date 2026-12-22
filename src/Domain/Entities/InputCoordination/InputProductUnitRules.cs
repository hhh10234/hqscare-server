using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public static class InputProductUnitRules
{
    public static Result Validate(IReadOnlyCollection<InputProductUnit> links)
    {
        if (links.Select(x => x.InputProductId).Distinct().Skip(1).Any()
            || links.Select(x => x.UnitId).Distinct().Count() != links.Count
            || links.Count(x => x.IsDefaultPurchase) > 1
            || (links.Any(x => x.IsPurchaseUnit || x.IsStockUnit) && links.Count(x => x.IsStockUnit) != 1))
        {
            return Result.Failure(ProductUnitErrors.InvalidConfiguration);
        }

        return Result.Success();
    }
}
