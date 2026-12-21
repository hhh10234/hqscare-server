using FluentValidation;
using HQSCare.Application.Features.CropSeasons.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.UpdateCropSeason;

public sealed class UpdateCropSeasonCommandValidator : AbstractValidator<UpdateCropSeasonCommand>
{
    public UpdateCropSeasonCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(CropSeasonValidationCodes.IdRequired);
        RuleFor(x => x.Request).NotNull().WithErrorCode(CropSeasonValidationCodes.RowVersionRequired);
        When(x => x.Request is not null, () =>
        {
            RuleFor(x => x.Request.RowVersion).Must(RowVersionHelper.IsValidRowVersion)
                .WithErrorCode(CropSeasonValidationCodes.RowVersionInvalidFormat);
            RuleFor(x => x.Request.ZoneId).NotEmpty().WithErrorCode(CropSeasonValidationCodes.ZoneIdRequired);
            RuleFor(x => x.Request.VarietyId).NotEmpty().WithErrorCode(CropSeasonValidationCodes.VarietyIdRequired);
            RuleFor(x => x.Request.CurrentLifecycleStageId).NotEmpty().WithErrorCode(CropSeasonValidationCodes.CurrentLifecycleStageIdRequired);
            RuleFor(x => x.Request.BaselineLifecycleId).NotEmpty().WithErrorCode(CropSeasonValidationCodes.BaselineLifecycleIdRequired);
            RuleFor(x => x.Request.InitialSeasonalStageId).NotEmpty().WithErrorCode(CropSeasonValidationCodes.InitialSeasonalStageIdRequired);
            RuleFor(x => x.Request.StartDate).NotEmpty().WithErrorCode(CropSeasonValidationCodes.StartDateRequired);
        });
    }
}
