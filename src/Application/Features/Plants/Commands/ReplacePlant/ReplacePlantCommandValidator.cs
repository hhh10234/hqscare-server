using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Plants.Commands.ReplacePlant;

public sealed class ReplacePlantCommandValidator : AbstractValidator<ReplacePlantCommand>
{
    public ReplacePlantCommandValidator()
    {
        RuleFor(x => x.PlantPositionId)
            .NotEmpty()
                .WithErrorCode(PlantValidationCodes.PlantPositionIdRequired)
                .WithMessage("Plant position ID is required.");

        RuleFor(x => x.VarietyId)
            .NotEmpty()
                .WithErrorCode(PlantValidationCodes.VarietyIdRequired)
                .WithMessage("Variety ID is required.");

        RuleFor(x => x.PlantingDate)
            .NotNull()
                .WithErrorCode(PlantValidationCodes.PlantingDateRequired)
                .WithMessage("Planting date is required.");

        // The reason is required only when the position still has an active plant, which only the domain can see.
        RuleFor(x => x.Reason)
            .MaximumLength(Plant.MaxStatusReasonLength)
                .WithErrorCode(PlantValidationCodes.ReasonTooLong)
                .WithMessage("Reason must not exceed 500 characters.");

        RuleFor(x => x.ConfirmedOpenTaskIds)
            .Must(ids => ids is null || ids.Count <= OpenTaskConfirmation.MaxConfirmedOpenTaskIds)
                .WithErrorCode(PlantValidationCodes.ConfirmedOpenTaskIdsTooLong)
                .WithMessage("Confirmed open task IDs must not exceed 500 items.");
    }
}

