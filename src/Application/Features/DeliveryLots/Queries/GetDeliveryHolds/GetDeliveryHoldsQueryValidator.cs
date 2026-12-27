using FluentValidation;
using HQSCare.Application.Features.DeliveryLots.Validation;

namespace HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryHolds;

public sealed class GetDeliveryHoldsQueryValidator : AbstractValidator<GetDeliveryHoldsQuery>
{
    public GetDeliveryHoldsQueryValidator()
    {
        RuleFor(q => q.CropSeasonId).NotEmpty().WithErrorCode(DeliveryHoldValidationCodes.FieldRequired);
    }
}
