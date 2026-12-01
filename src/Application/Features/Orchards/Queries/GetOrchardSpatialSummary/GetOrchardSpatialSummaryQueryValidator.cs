using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardSpatialSummary;

public sealed class GetOrchardSpatialSummaryQueryValidator : AbstractValidator<GetOrchardSpatialSummaryQuery>
{
    public GetOrchardSpatialSummaryQueryValidator()
    {
        RuleFor(x => x.FruitType)
            .Must(ft => ft!.Trim().Length <= 50)
                .WithErrorCode(OrchardValidationCodes.FruitTypeTooLong)
                .WithMessage("Fruit type code must not exceed 50 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.FruitType));
    }
}
