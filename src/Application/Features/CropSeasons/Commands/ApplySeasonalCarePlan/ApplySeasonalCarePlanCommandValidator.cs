using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Commands.ApplySeasonalCarePlan;

public sealed class ApplySeasonalCarePlanCommandValidator : AbstractValidator<ApplySeasonalCarePlanCommand>
{
    public ApplySeasonalCarePlanCommandValidator()
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.IdRequired)
            .WithMessage("Crop season identifier is required.");

        RuleFor(x => x.RowVersion)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.")
            .Must(rv => RowVersionHelper.TryParse(rv, out _))
            .WithErrorCode(CropSeasonValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must be a valid base64 string decoding to 8 bytes.");
    }
}
