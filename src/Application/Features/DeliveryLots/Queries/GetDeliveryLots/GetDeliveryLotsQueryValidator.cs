using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryLots;

public sealed class GetDeliveryLotsQueryValidator : AbstractValidator<GetDeliveryLotsQuery>
{
    public GetDeliveryLotsQueryValidator()
    {
        RuleFor(x => x.Status).IsInEnum().WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.ItemId).Must(id => id is null || id != Guid.Empty).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.OrchardId).Must(id => id is null || id != Guid.Empty).WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);
        RuleFor(x => x.PageNumber).GreaterThan(0).WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }
}
