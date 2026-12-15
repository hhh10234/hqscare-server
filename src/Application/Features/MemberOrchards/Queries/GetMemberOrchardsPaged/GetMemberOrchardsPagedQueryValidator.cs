using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardsPaged;

internal sealed class GetMemberOrchardsPagedQueryValidator : PaginatedQueryValidator<GetMemberOrchardsPagedQuery>
{
    public GetMemberOrchardsPagedQueryValidator()
    {
        RuleFor(x => x.SearchTerm).MaximumLength(100)
            .WithErrorCode(CommonValidationCodes.SearchTermTooLong)
            .WithMessage("Search term must not exceed 100 characters.");
        RuleFor(x => x.Status).IsInEnum()
            .WithErrorCode(MemberOrchardValidationCodes.StatusInvalidValue)
            .WithMessage("Status must be Active or Inactive.")
            .When(x => x.Status.HasValue);
    }
}
