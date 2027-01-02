using FluentValidation;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Queries.CompareCropSeasons;

public sealed class CompareCropSeasonsQueryValidator : AbstractValidator<CompareCropSeasonsQuery>
{
    public CompareCropSeasonsQueryValidator()
    {
        RuleFor(x => x.ZoneId)
            .NotEmpty()
                .WithErrorCode(CropSeasonComparisonValidationCodes.ZoneIdRequired)
                .WithMessage("Zone identifier cannot be empty.");

        RuleFor(x => x.SeasonIds)
            .NotNull()
                .WithErrorCode(CropSeasonComparisonValidationCodes.SeasonIdsRequired)
                .WithMessage("Season identifiers list cannot be null.")
            .NotEmpty()
                .WithErrorCode(CropSeasonComparisonValidationCodes.SeasonIdsRequired)
                .WithMessage("Season identifiers list cannot be empty.")
            .Must(list => list is not null && list.Count >= 2)
                .WithErrorCode(CropSeasonComparisonValidationCodes.MinimumSeasonsRequired)
                .WithMessage("At least two crop seasons are required for comparison.")
            .Must(list => list is not null && list.Count <= 20)
                .WithErrorCode(CropSeasonComparisonValidationCodes.MaximumSeasonsExceeded)
                .WithMessage("Cannot compare more than 20 crop seasons at once.")
            .Must(list => list is not null && list.Distinct().Count() == list.Count)
                .WithErrorCode(CropSeasonComparisonValidationCodes.DuplicateSeasonsNotAllowed)
                .WithMessage("Duplicate crop season identifiers are not allowed in comparison request.");

        RuleForEach(x => x.SeasonIds)
            .NotEmpty()
                .WithErrorCode(CropSeasonComparisonValidationCodes.SeasonIdRequired)
                .WithMessage("Each crop season identifier must be non-empty.");
    }
}
