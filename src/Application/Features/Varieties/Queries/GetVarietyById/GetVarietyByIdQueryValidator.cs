using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Varieties.Queries.GetVarietyById;

internal sealed class GetVarietyByIdQueryValidator : AbstractValidator<GetVarietyByIdQuery>
{
    public GetVarietyByIdQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(VarietyValidationCodes.IdRequired)
            .WithMessage("Variety identifier is required.");
    }
}
