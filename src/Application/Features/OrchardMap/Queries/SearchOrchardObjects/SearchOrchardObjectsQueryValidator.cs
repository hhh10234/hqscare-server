using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OrchardMap.Validation;

namespace HQSCare.Application.Features.OrchardMap.Queries.SearchOrchardObjects;

public sealed class SearchOrchardObjectsQueryValidator : AbstractValidator<SearchOrchardObjectsQuery>
{
    public SearchOrchardObjectsQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEqual(Guid.Empty)
                .WithErrorCode(OrchardMapValidationCodes.OrchardIdInvalidValue)
                .WithMessage("Orchard ID must not be empty when provided.");

        RuleFor(x => x.SearchTerm)
            .Must((query, _) => HasAnyCriterion(query))
                .WithErrorCode(OrchardMapValidationCodes.SearchTermRequired)
                .WithMessage("Provide a search term or at least one search criterion.");

        RuleFor(x => x.SearchTerm)
            .MaximumLength(100)
                .WithErrorCode(CommonValidationCodes.SearchTermTooLong)
                .WithMessage("Search term must not exceed 100 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.SearchTerm));

        RuleForEach(x => x.LifecycleStatuses)
            .IsInEnum()
                .WithErrorCode(OrchardMapValidationCodes.LifecycleStatusesInvalidValue)
                .WithMessage("Lifecycle status must be one of Active, Dead, Removed, Ended.");

        RuleForEach(x => x.ObjectTypes)
            .IsInEnum()
                .WithErrorCode(OrchardMapValidationCodes.ObjectTypesInvalidValue)
                .WithMessage("Object type must be one of Zone, Row, Position, Plant.");
    }

    // Object types only narrow the result kinds, so they do not count as a criterion (Issues #9).
    private static bool HasAnyCriterion(SearchOrchardObjectsQuery query) =>
        !string.IsNullOrWhiteSpace(query.SearchTerm) ||
        query.ZoneId.HasValue ||
        query.RowId.HasValue ||
        query.VarietyId.HasValue ||
        query.LifecycleStatuses is { Count: > 0 } ||
        query.IsEmptyPosition.HasValue ||
        query.FruitTypeId.HasValue ||
        query.HasObsoleteFruitTypeQuery;
}

