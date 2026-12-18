using FluentValidation;
using HQSCare.Application.Features.HarvestGrades.Commands.CreateHarvestGrade;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.HarvestGrades.Validation;

namespace HQSCare.Application.Features.HarvestGrades.Commands.UpdateHarvestGrade;

internal sealed class UpdateHarvestGradeCommandValidator : AbstractValidator<UpdateHarvestGradeCommand>
{
    public UpdateHarvestGradeCommandValidator()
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

        RuleFor(x => x.GradeName)
            .Must(v => !string.IsNullOrWhiteSpace(v))
            .WithErrorCode(HarvestGradeValidationCodes.GradeNameRequired)
            .WithMessage("Grade name is required.");

        RuleFor(x => x.GradeName)
            .Must(v => v is null || v.Trim().Length <= HarvestGrade.MaxGradeNameLength)
            .When(x => !string.IsNullOrWhiteSpace(x.GradeName))
            .WithErrorCode(HarvestGradeValidationCodes.GradeNameTooLong)
            .WithMessage($"Grade name must not exceed {HarvestGrade.MaxGradeNameLength} characters.");

        RuleFor(x => x.GradeOrder)
            .NotNull()
            .WithErrorCode(HarvestGradeValidationCodes.GradeOrderRequired)
            .WithMessage("Grade order is required.");

        RuleFor(x => x.GradeOrder)
            .Must(v => !v.HasValue || (v.Value >= CreateHarvestGradeCommandValidator.MinGradeOrder && v.Value <= CreateHarvestGradeCommandValidator.MaxGradeOrder))
            .WithErrorCode(HarvestGradeValidationCodes.GradeOrderOutOfRange)
            .WithMessage($"Grade order must be between {CreateHarvestGradeCommandValidator.MinGradeOrder} and {CreateHarvestGradeCommandValidator.MaxGradeOrder}.");

        RuleFor(x => x.Description)
            .Must(v => v is null || v.Trim().Length <= HarvestGrade.MaxDescriptionLength)
            .WithErrorCode(HarvestGradeValidationCodes.DescriptionTooLong)
            .WithMessage($"Grade description must not exceed {HarvestGrade.MaxDescriptionLength} characters.");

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
