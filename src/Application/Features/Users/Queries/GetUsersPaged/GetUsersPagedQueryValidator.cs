using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Users.Queries.GetUsersPaged;

public sealed class GetUsersPagedQueryValidator : PaginatedQueryValidator<GetUsersPagedQuery>
{
    public GetUsersPagedQueryValidator()
    {

        RuleFor(x => x.SearchTerm)
            .MaximumLength(100)
                .WithErrorCode(CommonValidationCodes.SearchTermTooLong)
                .WithMessage("Search term must not exceed 100 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.SearchTerm));
    }
}
