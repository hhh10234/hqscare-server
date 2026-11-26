using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Fulfillment.Queries.GetFulfillmentSummary;

internal sealed class GetFulfillmentSummaryQueryValidator : AbstractValidator<GetFulfillmentSummaryQuery>
{
    public GetFulfillmentSummaryQueryValidator()
    {
        RuleFor(x => x.ContractId).NotEmpty()
            .WithErrorCode(FulfillmentValidationCodes.ContractIdRequired)
            .WithMessage("Output contract identifier is required.");
        RuleFor(x => x.ItemId).Must(id => !id.HasValue || id.Value != Guid.Empty)
            .WithErrorCode(FulfillmentValidationCodes.ItemIdRequired)
            .WithMessage("Contract item identifier cannot be empty.");
    }
}
