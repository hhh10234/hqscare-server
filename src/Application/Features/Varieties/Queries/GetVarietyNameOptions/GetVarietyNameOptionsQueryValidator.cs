using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Varieties.Validation;

namespace HQSCare.Application.Features.Varieties.Queries.GetVarietyNameOptions;

internal sealed class GetVarietyNameOptionsQueryValidator : PaginatedQueryValidator<GetVarietyNameOptionsQuery>
{
    public GetVarietyNameOptionsQueryValidator()
    {
        RuleFor(x => x.FruitTypeId)
            .Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(VarietyValidationCodes.FruitTypeIdRequired)
            .WithMessage("Fruit type identifier cannot be empty.");
        RuleFor(x => x.SearchTerm).MaximumLength(100)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong)
            .WithMessage("Search term must not exceed 100 characters.");
        RuleFor(x => x.Status).IsInEnum()
            .WithErrorCode(VarietyValidationCodes.StatusInvalidValue)
            .WithMessage("Status must be Active or Inactive.")
            .When(x => x.Status.HasValue);
    }
}
