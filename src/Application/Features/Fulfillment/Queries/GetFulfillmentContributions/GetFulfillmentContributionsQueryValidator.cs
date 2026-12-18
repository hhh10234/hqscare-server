using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Fulfillment.Queries.GetFulfillmentContributions;

internal sealed class GetFulfillmentContributionsQueryValidator : PaginatedQueryValidator<GetFulfillmentContributionsQuery>
{
    public GetFulfillmentContributionsQueryValidator()
    {
        RuleFor(x => x.ContractId).NotEmpty()
            .WithErrorCode(FulfillmentValidationCodes.ContractIdRequired)
            .WithMessage("Output contract identifier is required.");
        RuleFor(x => x.ItemId).Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(FulfillmentValidationCodes.ItemIdRequired)
            .WithMessage("Contract item identifier cannot be empty.");
        RuleFor(x => x.OrchardId).Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier cannot be empty.");
    }
}
