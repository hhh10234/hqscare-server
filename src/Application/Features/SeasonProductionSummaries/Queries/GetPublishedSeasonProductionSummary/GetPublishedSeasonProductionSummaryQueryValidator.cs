using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.SeasonProductionSummaries.Queries.GetPublishedSeasonProductionSummary;

public sealed class GetPublishedSeasonProductionSummaryQueryValidator : AbstractValidator<GetPublishedSeasonProductionSummaryQuery>
{
    public GetPublishedSeasonProductionSummaryQueryValidator()
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
                .WithErrorCode(SeasonProductionSummaryValidationCodes.CropSeasonIdRequired)
                .WithMessage("Crop season identifier cannot be empty.");
    }
}
