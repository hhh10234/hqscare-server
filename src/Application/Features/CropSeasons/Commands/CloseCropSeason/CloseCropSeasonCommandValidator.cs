using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Commands.CloseCropSeason;

internal sealed class CloseCropSeasonCommandValidator : AbstractValidator<CloseCropSeasonCommand>
{
    public CloseCropSeasonCommandValidator()
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.IdRequired)
            .WithMessage("Crop season identifier is required.");

        RuleFor(x => x.EndDate)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.ReviewDateRequired)
            .WithMessage("End date is required.");

        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");

        RuleFor(x => x.RowVersion)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(CropSeasonValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must be a valid 8-byte base64 string.")
            .When(x => !string.IsNullOrWhiteSpace(x.RowVersion));
    }
}
