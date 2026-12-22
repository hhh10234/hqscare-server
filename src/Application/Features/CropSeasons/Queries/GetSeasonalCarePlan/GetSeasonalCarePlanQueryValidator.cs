using FluentValidation;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetSeasonalCarePlan;

internal sealed class GetSeasonalCarePlanQueryValidator : AbstractValidator<GetSeasonalCarePlanQuery>
{
    public GetSeasonalCarePlanQueryValidator()
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.IdRequired)
            .WithMessage("Crop season identifier is required.");
    }
}
