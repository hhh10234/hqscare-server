using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;

public sealed class ChangePlantStatusCommandValidator : AbstractValidator<ChangePlantStatusCommand>
{
    public ChangePlantStatusCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
                .WithErrorCode(PlantValidationCodes.IdRequired)
                .WithMessage("Plant ID is required.");

        RuleFor(x => x.NewStatus)
            .NotNull()
                .WithErrorCode(PlantValidationCodes.NewStatusRequired)
                .WithMessage("New status is required.");

        RuleFor(x => x.NewStatus)
            .Must(s => s is PlantLifecycleStatus.Dead or PlantLifecycleStatus.Removed)
            .When(x => x.NewStatus is not null)
                .WithErrorCode(PlantValidationCodes.NewStatusInvalidValue)
                .WithMessage("New status must be Dead or Removed.");

        RuleFor(x => x.EffectiveDate)
            .NotNull()
                .WithErrorCode(PlantValidationCodes.EffectiveDateRequired)
                .WithMessage("Effective date is required.");

        RuleFor(x => x.Reason)
            .NotEmpty()
                .WithErrorCode(PlantValidationCodes.ReasonRequired)
                .WithMessage("Reason is required.")
            .MaximumLength(Plant.MaxStatusReasonLength)
                .WithErrorCode(PlantValidationCodes.ReasonTooLong)
                .WithMessage("Reason must not exceed 500 characters.");

        RuleFor(x => x.ConfirmedOpenTaskIds)
            .Must(ids => ids is null || ids.Count <= OpenTaskConfirmation.MaxConfirmedOpenTaskIds)
                .WithErrorCode(PlantValidationCodes.ConfirmedOpenTaskIdsTooLong)
                .WithMessage("Confirmed open task IDs must not exceed 500 items.");
    }
}

