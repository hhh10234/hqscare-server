using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.SupplyCapacity.Validation;

namespace HQSCare.Application.Features.SupplyCapacity.Queries.GetSupplyCapacity;

public sealed class GetSupplyCapacityQueryValidator : AbstractValidator<GetSupplyCapacityQuery>
{
    private const string Code = SupplyCapacityValidationCodes.FilterInvalidValue;

    public GetSupplyCapacityQueryValidator(TimeProvider clock)
    {
        RuleFor(x => x.FruitTypeId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.VarietyId).Must(id => id is null || id != Guid.Empty).WithErrorCode(Code);
        RuleFor(x => x.DeliverBy).Must(day => day is null || day >= clock.GetVietnamToday())
            .WithMessage("The delivery day must not be in the past.").WithErrorCode(Code);
    }
}
