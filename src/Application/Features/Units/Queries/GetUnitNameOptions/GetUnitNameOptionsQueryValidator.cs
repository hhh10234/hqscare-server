using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Units.Validation;

namespace HQSCare.Application.Features.Units.Queries.GetUnitNameOptions;

internal sealed class GetUnitNameOptionsQueryValidator : PaginatedQueryValidator<GetUnitNameOptionsQuery>
{
    public GetUnitNameOptionsQueryValidator()
    {
        RuleFor(x => x.InputProductId).NotEqual(Guid.Empty)
            .WithErrorCode(UnitValidationCodes.InputProductIdInvalid)
            .WithMessage("Input product identifier must not be empty.");
        RuleFor(x => x.SearchTerm).MaximumLength(100)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong)
            .WithMessage("Search term must not exceed 100 characters.");
        RuleFor(x => x.Status).IsInEnum()
            .WithErrorCode(UnitValidationCodes.StatusInvalidValue)
            .WithMessage("Status must be Active or Inactive.")
            .When(x => x.Status.HasValue);
    }
}
