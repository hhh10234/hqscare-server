using FluentValidation;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;

public sealed class CreateCropSeasonCommandValidator : AbstractValidator<CreateCropSeasonCommand>
{
    public CreateCropSeasonCommandValidator()
    {
        RuleFor(x => x.MemberOrchardId)
            .NotNull()
            .WithErrorCode(CropSeasonValidationCodes.MemberOrchardIdRequired)
            .WithMessage("Member orchard identifier is required.")
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(CropSeasonValidationCodes.MemberOrchardIdRequired)
            .WithMessage("Member orchard identifier cannot be empty.");

        RuleFor(x => x.ZoneId)
            .NotNull()
            .WithErrorCode(CropSeasonValidationCodes.ZoneIdRequired)
            .WithMessage("Zone identifier is required.")
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(CropSeasonValidationCodes.ZoneIdRequired)
            .WithMessage("Zone identifier cannot be empty.");

        RuleFor(x => x.VarietyId)
            .NotNull()
            .WithErrorCode(CropSeasonValidationCodes.VarietyIdRequired)
            .WithMessage("Variety identifier is required.")
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(CropSeasonValidationCodes.VarietyIdRequired)
            .WithMessage("Variety identifier cannot be empty.");

        RuleFor(x => x.CurrentLifecycleStageId)
            .NotNull()
            .WithErrorCode(CropSeasonValidationCodes.CurrentLifecycleStageIdRequired)
            .WithMessage("Current lifecycle stage identifier is required.")
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(CropSeasonValidationCodes.CurrentLifecycleStageIdRequired)
            .WithMessage("Current lifecycle stage identifier cannot be empty.");

        RuleFor(x => x.BaselineLifecycleId)
            .NotNull()
            .WithErrorCode(CropSeasonValidationCodes.BaselineLifecycleIdRequired)
            .WithMessage("Baseline lifecycle identifier is required.")
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(CropSeasonValidationCodes.BaselineLifecycleIdRequired)
            .WithMessage("Baseline lifecycle identifier cannot be empty.");

        RuleFor(x => x.InitialSeasonalStageId)
            .NotNull()
            .WithErrorCode(CropSeasonValidationCodes.InitialSeasonalStageIdRequired)
            .WithMessage("Initial seasonal stage identifier is required.")
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(CropSeasonValidationCodes.InitialSeasonalStageIdRequired)
            .WithMessage("Initial seasonal stage identifier cannot be empty.");

        RuleFor(x => x.SeasonName)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.SeasonNameRequired)
            .WithMessage("Season name is required.")
            .Must(name => !string.IsNullOrWhiteSpace(name))
            .WithErrorCode(CropSeasonValidationCodes.SeasonNameRequired)
            .WithMessage("Season name cannot consist only of whitespace.")
            .MaximumLength(150)
            .WithErrorCode(CropSeasonValidationCodes.SeasonNameTooLong)
            .WithMessage("Season name cannot exceed 150 characters.");

        RuleFor(x => x.StartDate)
            .NotNull()
            .WithErrorCode(CropSeasonValidationCodes.StartDateRequired)
            .WithMessage("Start date is required.");
    }
}
