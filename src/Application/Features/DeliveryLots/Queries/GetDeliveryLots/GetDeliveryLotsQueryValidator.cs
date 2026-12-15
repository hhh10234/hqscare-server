using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.DeliveryLots.Validation;

namespace HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryLots;

public sealed class GetDeliveryLotsQueryValidator : PaginatedQueryValidator<GetDeliveryLotsQuery>
{
    public GetDeliveryLotsQueryValidator()
    {
        RuleFor(x => x.Status).IsInEnum().WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.ItemId).Must(id => id is null || id != Guid.Empty).WithErrorCode(DeliveryLotValidationCodes.FieldInvalidValue);
        RuleFor(x => x.OrchardId).Must(id => id is null || id != Guid.Empty).WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);
    }
}
