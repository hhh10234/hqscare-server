using FluentValidation;
using HQSCare.Application.Features.CropSeasons.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.SetExpectedYield;

public sealed class SetExpectedYieldCommandValidator : AbstractValidator<SetExpectedYieldCommand>
{
    public SetExpectedYieldCommandValidator()
    {
        RuleFor(command => command.Id).NotEmpty().WithErrorCode(CropSeasonValidationCodes.IdRequired);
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
