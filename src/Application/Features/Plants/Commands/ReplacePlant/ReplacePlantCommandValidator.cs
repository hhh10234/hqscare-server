using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.Plants.Common;
using HQSCare.Application.Features.Plants.Validation;

namespace HQSCare.Application.Features.Plants.Commands.ReplacePlant;

public sealed class ReplacePlantCommandValidator : AbstractValidator<ReplacePlantCommand>
{
    public ReplacePlantCommandValidator()
    {
        RuleFor(x => x.PlantPositionId)
            .NotEmpty()
                .WithErrorCode(PlantValidationCodes.PlantPositionIdRequired)
                .WithMessage("Plant position ID is required.");

        When(x => x.CurrentPlantId is not null, () =>
        {
            RuleFor(x => x.RowVersion)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                    .WithErrorCode(PlantValidationCodes.RowVersionRequired)
                    .WithMessage("Plant row version is required.")
                .Must(RowVersionHelper.IsValidRowVersion)
                    .WithErrorCode(PlantValidationCodes.RowVersionInvalidFormat)
                    .WithMessage("Plant row version must be a base64-encoded eight-byte value.");
        });

        When(x => x.CurrentPlantId is null, () =>
        {
            RuleFor(x => x.RowVersion)
                .Null()
                    .WithErrorCode(PlantValidationCodes.RowVersionNotAllowed)
                    .WithMessage("Plant row version is not allowed without a current plant identifier.");
        });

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

        RuleFor(x => x.ConfirmedOpenTasksVersion)
            .MaximumLength(OpenTaskConfirmation.VersionLength)
                .WithErrorCode(PlantValidationCodes.ConfirmedOpenTasksVersionTooLong)
                .WithMessage("Confirmed open tasks version must not exceed 64 characters.");
    }
}
