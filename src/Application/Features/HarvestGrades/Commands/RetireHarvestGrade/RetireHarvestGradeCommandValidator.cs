using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.HarvestGrades.Validation;

namespace HQSCare.Application.Features.HarvestGrades.Commands.RetireHarvestGrade;

internal sealed class RetireHarvestGradeCommandValidator : AbstractValidator<RetireHarvestGradeCommand>
{
    public RetireHarvestGradeCommandValidator()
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

        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithErrorCode(HarvestGradeValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");

        RuleFor(x => x.RowVersion)
            .Must(v => v is null || v.Length == 0 || v.Length == RowVersionHelper.RowVersionByteLength)
            .WithErrorCode(HarvestGradeValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must contain exactly eight bytes.");
    }
}
