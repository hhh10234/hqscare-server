using FluentValidation;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetYieldHistory;

public sealed class GetYieldHistoryQueryValidator : AbstractValidator<GetYieldHistoryQuery>
{
    public GetYieldHistoryQueryValidator() => RuleFor(query => query.Id).NotEmpty().WithErrorCode(CropSeasonValidationCodes.IdRequired);
}
