using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.HarvestGrades.Validation;

namespace HQSCare.Application.Features.HarvestGrades.Commands.DeleteHarvestGrade;

internal sealed class DeleteHarvestGradeCommandValidator : AbstractValidator<DeleteHarvestGradeCommand>
{
    public DeleteHarvestGradeCommandValidator()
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
            .Must(v => !string.IsNullOrWhiteSpace(v))
            .WithErrorCode(HarvestGradeValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");

        RuleFor(x => x.RowVersion)
            .Must(v => RowVersionHelper.TryParse(v, out _))
            .When(x => !string.IsNullOrWhiteSpace(x.RowVersion))
            .WithErrorCode(HarvestGradeValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must be a base64 string of exactly eight bytes.");
    }
}
