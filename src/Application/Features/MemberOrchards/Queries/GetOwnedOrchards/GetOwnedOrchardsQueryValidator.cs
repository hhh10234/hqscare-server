using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetOwnedOrchards;

internal sealed class GetOwnedOrchardsQueryValidator : PaginatedQueryValidator<GetOwnedOrchardsQuery>
{
    public GetOwnedOrchardsQueryValidator()
    {
        RuleFor(x => x.SearchTerm).MaximumLength(100)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong)
            .WithMessage("Search term must not exceed 100 characters.");
    }
}
