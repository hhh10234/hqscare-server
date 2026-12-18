using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Fulfillment.Queries.GetOrchardContribution;

internal sealed class GetOrchardContributionQueryValidator : PaginatedQueryValidator<GetOrchardContributionQuery>
{
    public GetOrchardContributionQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");
        RuleFor(x => x.ItemId).Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(FulfillmentValidationCodes.ItemIdRequired)
            .WithMessage("Contract item identifier cannot be empty.");
    }
}
