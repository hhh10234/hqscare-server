using FluentValidation;
using HQSCare.Application.Features.DeliveryLots.Validation;

namespace HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryLot;

public sealed class GetDeliveryLotQueryValidator : AbstractValidator<GetDeliveryLotQuery>
{
    public GetDeliveryLotQueryValidator() => RuleFor(x => x.Id).NotEmpty().WithErrorCode(DeliveryLotValidationCodes.FieldRequired);
}
