using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Units.Queries.GetUnitById;

internal sealed class GetUnitByIdQueryValidator : AbstractValidator<GetUnitByIdQuery>
{
    public GetUnitByIdQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(UnitValidationCodes.IdRequired)
            .WithMessage("Unit identifier is required.");
    }
}
