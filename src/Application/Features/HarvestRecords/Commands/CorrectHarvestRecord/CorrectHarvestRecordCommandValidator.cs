using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.HarvestRecords.Validation;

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

        HarvestRecordRules.AddQuantityRules(this, x => x.MeasurementUnitId, x => x.EnteredQuantity, x => x.GradeQuantities);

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
