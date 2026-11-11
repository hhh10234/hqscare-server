using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.CareTasks.Commands.RecordTaskLaborCost;

internal sealed class RecordTaskLaborCostCommandValidator : AbstractValidator<RecordTaskLaborCostCommand>
{
    public RecordTaskLaborCostCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.TaskId).NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired)
            .WithMessage("Care task identifier is required.");

        RuleFor(x => x.RowVersion).NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");
        RuleFor(x => x.RowVersion)
            .Must(value => value is null || value.Length == 0 || value.Length == 8)
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must contain exactly eight bytes.");

        RuleFor(x => x.TotalLaborCost).NotNull()
            .WithErrorCode(CareTaskValidationCodes.TotalLaborCostRequired)
            .WithMessage("Total labor cost is required.");
        RuleFor(x => x.TotalLaborCost)
            .Must(value => !value.HasValue || (value.Value >= 0m && value.Value <= CareTask.MaxTotalLaborCost && decimal.Round(value.Value, 2, MidpointRounding.ToEven) == value.Value))
            .WithErrorCode(CareTaskValidationCodes.TotalLaborCostOutOfRange)
            .WithMessage("Total labor cost must be non-negative, at most 9999999999999999.99, with at most two decimal places.");

        RuleFor(x => x.LaborCostNote)
            .Must(value => value is null || value.Trim().Length <= CareTask.MaxLaborCostNoteLength)
            .WithErrorCode(CareTaskValidationCodes.LaborCostNoteTooLong)
            .WithMessage($"Labor cost note must not exceed {CareTask.MaxLaborCostNoteLength} characters.");

        RuleFor(x => x.CorrectionReason)
            .Must(value => value is null || value.Trim().Length <= CareTask.MaxLaborCostCorrectionReasonLength)
            .WithErrorCode(CareTaskValidationCodes.CorrectionReasonTooLong)
            .WithMessage($"Correction reason must not exceed {CareTask.MaxLaborCostCorrectionReasonLength} characters.");
    }
}
