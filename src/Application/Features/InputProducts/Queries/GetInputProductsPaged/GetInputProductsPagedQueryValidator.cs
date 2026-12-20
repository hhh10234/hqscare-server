using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.InputProducts.Validation;

namespace HQSCare.Application.Features.InputProducts.Queries.GetInputProductsPaged;

internal sealed class GetInputProductsPagedQueryValidator : PaginatedQueryValidator<GetInputProductsPagedQuery>
{
    public GetInputProductsPagedQueryValidator()
    {
        RuleFor(x => x.SearchTerm).MaximumLength(100)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong)
            .WithMessage("Search term must not exceed 100 characters.");
        RuleFor(x => x.Category)
            .Must(value => value is null || value.Trim().Length <= InputProduct.MaxCategoryLength)
            .WithErrorCode(InputProductValidationCodes.CategoryTooLong)
            .WithMessage($"Category must not exceed {InputProduct.MaxCategoryLength} characters.");
        RuleFor(x => x.Status).IsInEnum()
            .WithErrorCode(InputProductValidationCodes.StatusInvalidValue)
            .WithMessage("Status must be Active or Inactive.")
            .When(x => x.Status.HasValue);
    }
}
