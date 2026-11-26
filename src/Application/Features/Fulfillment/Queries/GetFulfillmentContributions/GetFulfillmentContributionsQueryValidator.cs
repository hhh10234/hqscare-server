using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Fulfillment.Queries.GetFulfillmentContributions;

internal sealed class GetFulfillmentContributionsQueryValidator : AbstractValidator<GetFulfillmentContributionsQuery>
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
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page number must be greater than or equal to one.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange)
            .WithMessage("Page size must be between one and one hundred.");
        RuleFor(x => x.PageNumber).Must((query, page) => ((long)page - 1) * query.PageSize <= int.MaxValue)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange)
            .WithMessage("Page offset exceeds the supported range.")
            .When(x => x.PageNumber >= 1 && x.PageSize >= 1);
    }
}
