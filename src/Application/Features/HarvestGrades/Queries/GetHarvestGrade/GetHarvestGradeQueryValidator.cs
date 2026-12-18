using FluentValidation;
using HQSCare.Application.Features.HarvestGrades.Validation;

namespace HQSCare.Application.Features.HarvestGrades.Queries.GetHarvestGrade;

internal sealed class GetHarvestGradeQueryValidator : AbstractValidator<GetHarvestGradeQuery>
{
    public GetHarvestGradeQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(HarvestGradeValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.VarietyId)
            .NotEmpty()
            .WithErrorCode(HarvestGradeValidationCodes.VarietyIdRequired)
            .WithMessage("Variety identifier is required.");

        RuleFor(x => x.GradeId)
            .NotEmpty()
            .WithErrorCode(HarvestGradeValidationCodes.IdRequired)
            .WithMessage("Harvest grade identifier is required.");
    }
}
