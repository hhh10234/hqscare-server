using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitmentSummary;

public sealed class GetCommitmentSummaryQueryValidator : AbstractValidator<GetCommitmentSummaryQuery>
{
    public GetCommitmentSummaryQueryValidator()
    {
        RuleFor(x => x.ContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.ItemId).Must(id => id is null || id != Guid.Empty).WithErrorCode(FulfillmentValidationCodes.ItemIdRequired);
    }
}
