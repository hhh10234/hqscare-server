using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Commands.ReviewCropSeasonStage;

internal sealed class ReviewCropSeasonStageCommandValidator : AbstractValidator<ReviewCropSeasonStageCommand>
{
    public ReviewCropSeasonStageCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.IdRequired)
            .WithMessage("Crop season identifier is required.");

        RuleFor(x => x.StageId)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.StageIdRequired)
            .WithMessage("Crop season stage identifier is required.");

        RuleFor(x => x.ReviewDate)
            .NotNull()
            .WithErrorCode(CropSeasonValidationCodes.ReviewDateRequired)
            .WithMessage("Review date is required.");

        RuleFor(x => x.FieldObservations)
            .Must(v => !string.IsNullOrWhiteSpace(v))
            .WithErrorCode(CropSeasonValidationCodes.ObservationsRequired)
            .WithMessage("Field observations are required.");

        RuleFor(x => x.FieldObservations)
            .Must(v => v!.Trim().Length <= StageReview.MaxObservationsLength)
            .When(x => !string.IsNullOrWhiteSpace(x.FieldObservations))
            .WithErrorCode(CropSeasonValidationCodes.ObservationsTooLong)
            .WithMessage($"Field observations must not exceed {StageReview.MaxObservationsLength} characters.");

        RuleFor(x => x.Decision)
            .Must(d => !string.IsNullOrEmpty(d))
            .WithErrorCode(CropSeasonValidationCodes.DecisionRequired)
            .WithMessage("Review decision is required.");

        RuleFor(x => x.Decision)
            .Must(d => d is "Keep" or "Transition")
            .When(x => !string.IsNullOrEmpty(x.Decision))
            .WithErrorCode(CropSeasonValidationCodes.DecisionInvalid)
            .WithMessage("Review decision must be 'Keep' or 'Transition'.");

        RuleFor(x => x.Reason)
            .Must(r => !string.IsNullOrWhiteSpace(r))
            .When(x => x.Decision == "Keep")
            .WithErrorCode(CropSeasonValidationCodes.ReasonRequired)
            .WithMessage("Reason is required when keeping the current stage.");

        RuleFor(x => x.Reason)
            .Must(r => r!.Trim().Length <= StageReview.MaxReasonLength)
            .When(x => !string.IsNullOrWhiteSpace(x.Reason))
            .WithErrorCode(CropSeasonValidationCodes.ReasonTooLong)
            .WithMessage($"Reason must not exceed {StageReview.MaxReasonLength} characters.");

        RuleFor(x => x.NextReviewDate)
            .NotNull()
            .When(x => x.Decision == "Keep")
            .WithErrorCode(CropSeasonValidationCodes.NextReviewDateRequired)
            .WithMessage("Next review date is required when keeping the current stage.");

        RuleFor(x => x.NextReviewDate)
            .Must((command, nextReviewDate) => !command.ReviewDate.HasValue || nextReviewDate!.Value > command.ReviewDate.Value)
            .When(x => x.Decision == "Keep" && x.NextReviewDate.HasValue)
            .WithErrorCode(CropSeasonValidationCodes.NextReviewDateInvalid)
            .WithMessage("Next review date must be after review date.");

        RuleFor(x => x.RowVersion)
            .Must(rv => !string.IsNullOrWhiteSpace(rv))
            .WithErrorCode(CropSeasonValidationCodes.RowVersionRequired)
            .WithMessage("Row version concurrency token is required.");

        RuleFor(x => x.RowVersion)
            .Must(RowVersionHelper.IsValidRowVersion)
            .When(x => !string.IsNullOrWhiteSpace(x.RowVersion))
            .WithErrorCode(CropSeasonValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must be a valid base64 string decoding to 8 bytes.");
    }
}
