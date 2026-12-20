using FluentValidation;
using HQSCare.Application.Features.FruitTypes.Validation;

namespace HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypeById;

internal sealed class GetFruitTypeByIdQueryValidator : AbstractValidator<GetFruitTypeByIdQuery>
{
    public GetFruitTypeByIdQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(FruitTypeValidationCodes.IdRequired)
            .WithMessage("Fruit type identifier is required.");
    }
}
