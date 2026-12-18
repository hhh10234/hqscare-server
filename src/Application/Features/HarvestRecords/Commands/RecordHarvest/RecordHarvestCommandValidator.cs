using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.HarvestRecords.Validation;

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

        HarvestRecordRules.AddQuantityRules(this, x => x.MeasurementUnitId, x => x.EnteredQuantity, x => x.GradeQuantities);
    }
}
