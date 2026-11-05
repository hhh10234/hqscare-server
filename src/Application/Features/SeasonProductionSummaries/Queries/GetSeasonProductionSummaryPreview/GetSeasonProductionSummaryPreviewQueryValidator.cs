using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetSeasonProductionSummaryPreview;

public sealed class GetSeasonProductionSummaryPreviewQueryValidator : AbstractValidator<GetSeasonProductionSummaryPreviewQuery>
{
    public GetSeasonProductionSummaryPreviewQueryValidator()
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
                .WithErrorCode(SeasonProductionSummaryValidationCodes.CropSeasonIdRequired)
                .WithMessage("Crop season identifier cannot be empty.");
    }
}
