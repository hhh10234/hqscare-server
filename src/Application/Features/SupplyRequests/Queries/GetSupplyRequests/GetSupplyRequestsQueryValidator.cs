using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.SupplyRequests.Queries.GetSupplyRequests;

public sealed class GetSupplyRequestsQueryValidator : AbstractValidator<GetSupplyRequestsQuery>
{
    public GetSupplyRequestsQueryValidator()
    {
        RuleFor(x => x.Status).IsInEnum().WithErrorCode(SupplyRequestValidationCodes.StatusInvalidValue);
        RuleFor(x => x.PageNumber).GreaterThan(0).WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }
}
