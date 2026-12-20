using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.HarvestGrades.Queries.GetGradeSuggestions;

public sealed class GetGradeSuggestionsQueryValidator : AbstractValidator<GetGradeSuggestionsQuery>
{
    public GetGradeSuggestionsQueryValidator()
    {
        RuleFor(x => x.VarietyId).NotEmpty().WithErrorCode(HarvestGradeValidationCodes.VarietyIdRequired);
    }
}
