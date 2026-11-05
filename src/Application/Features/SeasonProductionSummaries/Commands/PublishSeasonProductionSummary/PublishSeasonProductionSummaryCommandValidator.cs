using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.SeasonProductionSummaries.Commands.PublishSeasonProductionSummary;

public sealed class PublishSeasonProductionSummaryCommandValidator : AbstractValidator<PublishSeasonProductionSummaryCommand>
{
    public PublishSeasonProductionSummaryCommandValidator()
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
                .WithErrorCode(SeasonProductionSummaryValidationCodes.CropSeasonIdRequired)
                .WithMessage("Crop season identifier cannot be empty.");
    }
}
