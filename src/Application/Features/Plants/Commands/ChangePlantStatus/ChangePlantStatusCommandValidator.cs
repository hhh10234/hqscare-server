using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;

public sealed class ChangePlantStatusCommandValidator : AbstractValidator<ChangePlantStatusCommand>
{
    // Rule scans create validators by reflection; DI resolves the TimeProvider overload.
    public ChangePlantStatusCommandValidator()
        : this(TimeProvider.System)
    {
    }

    public ChangePlantStatusCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.PlantId)
            .NotEmpty()
                .WithErrorCode(PlantValidationCodes.PlantIdRequired)
                .WithMessage("Plant ID is required.");

        RuleFor(x => x.Status)
            .NotNull()
                .WithErrorCode(PlantValidationCodes.StatusRequired)
                .WithMessage("New plant status is required.")
            .Must(status => status is PlantLifecycleStatus.Dead or PlantLifecycleStatus.Removed or PlantLifecycleStatus.Ended)
                .When(x => x.Status is not null, ApplyConditionTo.CurrentValidator)
                .WithErrorCode(PlantValidationCodes.StatusInvalidValue)
                .WithMessage("New plant status must be Dead, Removed or Ended.");

        RuleFor(x => x.EffectiveDate)
            .NotNull()
                .WithErrorCode(PlantValidationCodes.EffectiveDateRequired)
                .WithMessage("Status effective date is required.")
            .Must(date => date <= VietnamTime.GetToday(timeProvider))
                .When(x => x.EffectiveDate is not null, ApplyConditionTo.CurrentValidator)
                .WithErrorCode(PlantValidationCodes.EffectiveDateOutOfRange)
                .WithMessage("Status effective date cannot be in the future.");

        RuleFor(x => x.Reason)
            .NotEmpty()
                .WithErrorCode(PlantValidationCodes.ReasonRequired)
                .WithMessage("Reason for the status change is required.")
            .MaximumLength(Plant.MaxStatusReasonLength)
                .WithErrorCode(PlantValidationCodes.ReasonTooLong)
                .WithMessage($"Reason for the status change must not exceed {Plant.MaxStatusReasonLength} characters.");
    }
}
