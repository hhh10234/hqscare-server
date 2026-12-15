using FluentValidation;
using HQSCare.Application.Features.HarvestGrades.Validation;

namespace HQSCare.Application.Features.HarvestGrades.Queries.GetHarvestGrades;

internal sealed class GetHarvestGradesQueryValidator : AbstractValidator<GetHarvestGradesQuery>
{
    public GetHarvestGradesQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(HarvestGradeValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.VarietyId)
            .NotEmpty()
            .WithErrorCode(HarvestGradeValidationCodes.VarietyIdRequired)
            .WithMessage("Variety identifier is required.");

        RuleFor(x => x.Status)
            .Must(v => !v.HasValue || Enum.IsDefined(v.Value))
            .WithErrorCode(HarvestGradeValidationCodes.StatusInvalidValue)
            .WithMessage("Harvest grade status is not a supported value.");
    }
}
