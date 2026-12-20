using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

public sealed partial class InputDemand
{
    public Result RestoreDemand(decimal quantity, InputCampaign campaign, DateOnly today)
    {
        var result = UpdateQuantity(quantity, campaign, today);
        if (result.IsFailure)
        {
            return result;
        }
        AllocatedQuantity = null;
        return Result.Success();
    }
}
