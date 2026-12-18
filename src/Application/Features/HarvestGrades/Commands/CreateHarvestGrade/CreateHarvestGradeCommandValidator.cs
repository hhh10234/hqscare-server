using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.HarvestGrades.Validation;

namespace HQSCare.Application.Features.HarvestGrades.Commands.CreateHarvestGrade;

internal sealed class CreateHarvestGradeCommandValidator : AbstractValidator<CreateHarvestGradeCommand>
{
    public const int MinGradeOrder = 1;
    public const int MaxGradeOrder = 1000;

    public CreateHarvestGradeCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(HarvestGradeValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.VarietyId)
            .NotEmpty()
            .WithErrorCode(HarvestGradeValidationCodes.VarietyIdRequired)
            .WithMessage("Variety identifier is required.");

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
            .Must(v => !v.HasValue || (v.Value >= MinGradeOrder && v.Value <= MaxGradeOrder))
            .WithErrorCode(HarvestGradeValidationCodes.GradeOrderOutOfRange)
            .WithMessage($"Grade order must be between {MinGradeOrder} and {MaxGradeOrder}.");

        RuleFor(x => x.Description)
            .Must(v => v is null || v.Trim().Length <= HarvestGrade.MaxDescriptionLength)
            .WithErrorCode(HarvestGradeValidationCodes.DescriptionTooLong)
            .WithMessage($"Grade description must not exceed {HarvestGrade.MaxDescriptionLength} characters.");
    }
}
