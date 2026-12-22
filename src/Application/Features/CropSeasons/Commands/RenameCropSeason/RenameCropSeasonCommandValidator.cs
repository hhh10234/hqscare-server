using FluentValidation;
using HQSCare.Application.Features.CropSeasons.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.CropSeasons.Commands.RenameCropSeason;

public sealed class RenameCropSeasonCommandValidator : AbstractValidator<RenameCropSeasonCommand>
{
    public RenameCropSeasonCommandValidator()
    {
        RuleFor(command => command.Id)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.IdRequired);

        RuleFor(command => command.SeasonName)
            .Cascade(CascadeMode.Stop)
            .Must(name => !string.IsNullOrWhiteSpace(name))
            .WithErrorCode(CropSeasonValidationCodes.SeasonNameRequired)
            .WithMessage("Season name is required.")
            .Must(name => name!.Trim().Length <= CropSeason.MaxSeasonNameLength)
            .WithErrorCode(CropSeasonValidationCodes.SeasonNameTooLong)
            .WithMessage("Season name cannot exceed 150 characters.");

        RuleFor(command => command.RowVersion)
            .Cascade(CascadeMode.Stop)
            .Must(version => !string.IsNullOrWhiteSpace(version))
            .WithErrorCode(CropSeasonValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.")
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(CropSeasonValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must be a valid base64 string decoding to 8 bytes.");
    }
}
