using FluentValidation;
using HQSCare.Application.Features.SupplyCapacity.Validation;

namespace HQSCare.Application.Features.SupplyCapacity.Queries.GetSupplyCapacity;

public sealed class GetSupplyCapacityQueryValidator : AbstractValidator<GetSupplyCapacityQuery>
{
    private const string Code = SupplyCapacityValidationCodes.FilterInvalidValue;
    private const int MaxMonths = 24;

    public GetSupplyCapacityQueryValidator()
    {
        RuleFor(x => x.FruitTypeId).NotEmpty().WithErrorCode(Code);
        RuleFor(x => x.VarietyId).Must(id => id is null || id != Guid.Empty).WithErrorCode(Code);
        RuleFor(x => x.From).NotNull().WithErrorCode(Code);
        RuleFor(x => x.To).NotNull().WithErrorCode(Code);
        RuleFor(x => x.To).Must((x, to) => to is null || x.From is null || to >= x.From &&
                (to.Value.Year - x.From.Value.Year) * 12 + to.Value.Month - x.From.Value.Month < MaxMonths)
            .WithMessage("The period must not end before it starts or cover more than 24 months.").WithErrorCode(Code);
    }
}
