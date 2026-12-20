using FluentValidation;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonResults;

internal sealed class GetCropSeasonResultsQueryValidator : AbstractValidator<GetCropSeasonResultsQuery>
{
    public GetCropSeasonResultsQueryValidator()
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.IdRequired)
            .WithMessage("Crop season identifier is required.");
    }
}
