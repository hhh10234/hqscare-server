using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.HarvestRecords.Commands.CorrectHarvestRecord;

internal sealed class CorrectHarvestRecordCommandValidator : AbstractValidator<CorrectHarvestRecordCommand>
{
    public CorrectHarvestRecordCommandValidator()
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(HarvestRecordValidationCodes.CropSeasonIdRequired)
            .WithMessage("Crop season identifier is required.");

        RuleFor(x => x.HarvestRecordId)
            .NotEmpty()
            .WithErrorCode(HarvestRecordValidationCodes.IdRequired)
            .WithMessage("Harvest record identifier is required.");

        RuleFor(x => x.MeasurementUnitId)
            .Must(id => id.HasValue && id.Value != Guid.Empty)
            .WithErrorCode(HarvestRecordValidationCodes.MeasurementUnitIdRequired)
            .WithMessage("Measurement unit identifier is required.");

        RuleFor(x => x.EnteredQuantity)
            .NotNull()
            .WithErrorCode(HarvestRecordValidationCodes.EnteredQuantityRequired)
            .WithMessage("Entered quantity is required.");

        RuleFor(x => x.GradeQuantities)
            .Must(l => l is null || l.Count <= HarvestGrade.MaxGradesPerVariety)
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesTooMany)
            .WithMessage($"No more than {HarvestGrade.MaxGradesPerVariety} grade lines are allowed.");

        RuleForEach(x => x.GradeQuantities)
            .NotNull()
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired)
            .WithMessage("Harvest grade identifier is required.");

        RuleForEach(x => x.GradeQuantities)
            .Must((command, line) => line?.HarvestGradeId is not { } id || id == Guid.Empty || command.GradeQuantities!.Count(other => other?.HarvestGradeId == id) == 1)
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdDuplicate)
            .WithMessage("Each harvest grade can appear in only one grade line.");

        RuleForEach(x => x.GradeQuantities)
            .Where(line => line is not null)
            .ChildRules(line =>
            {
                line.RuleFor(l => l!.HarvestGradeId)
                    .Must(id => id.HasValue && id.Value != Guid.Empty)
                    .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired)
                    .WithMessage("Harvest grade identifier is required.");

                line.RuleFor(l => l!.QuantityKg)
                    .NotNull()
                    .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesQuantityKgRequired)
                    .WithMessage("Grade quantity in kilograms is required.");
            })
            .WithErrorCode(HarvestRecordValidationCodes.GradeQuantitiesHarvestGradeIdRequired);

        RuleFor(x => x.CorrectionReason)
            .Must(v => !string.IsNullOrWhiteSpace(v))
            .WithErrorCode(HarvestRecordValidationCodes.CorrectionReasonRequired)
            .WithMessage("Correction reason is required.");

        RuleFor(x => x.CorrectionReason)
            .Must(v => v is null || v.Trim().Length <= HarvestRecord.MaxCorrectionReasonLength)
            .When(x => !string.IsNullOrWhiteSpace(x.CorrectionReason))
            .WithErrorCode(HarvestRecordValidationCodes.CorrectionReasonTooLong)
            .WithMessage($"Correction reason must not exceed {HarvestRecord.MaxCorrectionReasonLength} characters.");

        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithErrorCode(HarvestRecordValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");

        RuleFor(x => x.RowVersion)
            .Must(v => v is null || v.Length == 0 || v.Length == RowVersionHelper.RowVersionByteLength)
            .WithErrorCode(HarvestRecordValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must contain exactly eight bytes.");
    }
}
