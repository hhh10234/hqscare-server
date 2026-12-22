using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Application.Features.Plants.Common;
using HQSCare.Application.Features.Plants.Validation;

namespace HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;

public sealed class ChangePlantStatusCommandValidator : AbstractValidator<ChangePlantStatusCommand>
{
    public ChangePlantStatusCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
                .WithErrorCode(PlantValidationCodes.IdRequired)
                .WithMessage("Plant ID is required.");

        RuleFor(x => x.RowVersion)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
                .WithErrorCode(PlantValidationCodes.RowVersionRequired)
                .WithMessage("Plant row version is required.")
            .Must(RowVersionHelper.IsValidRowVersion)
                .WithErrorCode(PlantValidationCodes.RowVersionInvalidFormat)
                .WithMessage("Plant row version must be a base64-encoded eight-byte value.");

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

        RuleFor(x => x.ConfirmedOpenTasksVersion)
            .MaximumLength(OpenTaskConfirmation.VersionLength)
                .WithErrorCode(PlantValidationCodes.ConfirmedOpenTasksVersionTooLong)
                .WithMessage("Confirmed open tasks version must not exceed 64 characters.");
    }
}
