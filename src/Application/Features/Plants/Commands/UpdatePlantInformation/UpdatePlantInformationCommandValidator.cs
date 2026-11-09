using FluentValidation;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Plants.Commands.RegisterPlants;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Plants.Commands.UpdatePlantInformation;

internal sealed class UpdatePlantInformationCommandValidator : AbstractValidator<UpdatePlantInformationCommand>
{
    public UpdatePlantInformationCommandValidator()
        : this(TimeProvider.System)
    {
    }

    public UpdatePlantInformationCommandValidator(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(PlantValidationCodes.IdRequired).WithMessage("Plant identifier is required.");
        RuleFor(x => x.VarietyId).Must(id => id.HasValue && id.Value != Guid.Empty)
            .WithErrorCode(PlantValidationCodes.VarietyIdRequired).WithMessage("Variety identifier is required.");
        RuleFor(x => x.PlantingDate).Cascade(CascadeMode.Stop).NotNull()
            .WithErrorCode(PlantValidationCodes.PlantingDateRequired).WithMessage("Planting date is required.")
            .Must(date => !date.HasValue || date.Value <= timeProvider.GetVietnamToday())
            .WithErrorCode(RegisterPlantsValidationCodes.PlantingDateInFuture).WithMessage("Planting date cannot be in the future.");
        RuleFor(x => x.Notes).Must(notes => notes is null || notes.Trim().Length <= Plant.MaxNotesLength)
            .WithErrorCode(RegisterPlantsValidationCodes.NotesTooLong).WithMessage("Notes cannot exceed 500 characters.");
        RuleFor(x => x.RowVersion).Cascade(CascadeMode.Stop).NotEmpty()
            .WithErrorCode(PlantValidationCodes.RowVersionRequired).WithMessage("Plant row version is required.")
            .Must(version => RowVersionHelper.TryParse(version, out _))
            .WithErrorCode(PlantValidationCodes.RowVersionInvalidFormat).WithMessage("Plant row version must contain eight base64-encoded bytes.");
    }
}
