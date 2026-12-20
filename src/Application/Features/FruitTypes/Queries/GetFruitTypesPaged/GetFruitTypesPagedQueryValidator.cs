using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.FruitTypes.Validation;

namespace HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypesPaged;

internal sealed class GetFruitTypesPagedQueryValidator : PaginatedQueryValidator<GetFruitTypesPagedQuery>
{
    public GetFruitTypesPagedQueryValidator()
    {
        RuleFor(x => x.SearchTerm).MaximumLength(100)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong)
            .WithMessage("Search term must not exceed 100 characters.");
        RuleFor(x => x.Status).IsInEnum()
            .WithErrorCode(FruitTypeValidationCodes.StatusInvalidValue)
            .WithMessage("Status must be Active or Inactive.")
            .When(x => x.Status.HasValue);
    }
}
