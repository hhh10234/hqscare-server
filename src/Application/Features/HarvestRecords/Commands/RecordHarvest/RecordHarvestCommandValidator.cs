using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.HarvestRecords.Commands.RecordHarvest;

internal sealed class RecordHarvestCommandValidator : AbstractValidator<RecordHarvestCommand>
{
    public RecordHarvestCommandValidator()
        : this(TimeProvider.System)
    {
    }

    public RecordHarvestCommandValidator(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(HarvestRecordValidationCodes.CropSeasonIdRequired)
            .WithMessage("Crop season identifier is required.");

        RuleFor(x => x.HarvestDate)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithErrorCode(HarvestRecordValidationCodes.HarvestDateRequired)
            .WithMessage("Harvest date is required.")
            .Must(d => !d.HasValue || d.Value <= timeProvider.GetVietnamToday())
            .WithErrorCode(HarvestRecordValidationCodes.HarvestDateInFuture)
            .WithMessage("Harvest date cannot be in the future.");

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
    }
}
