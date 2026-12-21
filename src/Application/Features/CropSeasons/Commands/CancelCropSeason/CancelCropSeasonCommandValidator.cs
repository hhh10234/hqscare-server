using FluentValidation;
using HQSCare.Application.Features.CropSeasons.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.CancelCropSeason;

public sealed class CancelCropSeasonCommandValidator : AbstractValidator<CancelCropSeasonCommand>
{
    public CancelCropSeasonCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(CropSeasonValidationCodes.IdRequired);
        RuleFor(x => x.RowVersion).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode(CropSeasonValidationCodes.RowVersionInvalidFormat)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(CropSeasonValidationCodes.RowVersionInvalidFormat);
        RuleFor(x => x.Reason).Cascade(CascadeMode.Stop).NotEmpty().WithErrorCode(CropSeasonValidationCodes.CancelReasonInvalid)
            .Must(reason => reason?.Trim().Length is > 0 and <= 500)
            .WithErrorCode(CropSeasonValidationCodes.CancelReasonInvalid);
    }
}
