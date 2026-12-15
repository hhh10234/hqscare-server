using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Commitments.Queries.GetContractCommitments;

public sealed class GetContractCommitmentsQueryValidator : PaginatedQueryValidator<GetContractCommitmentsQuery>
{
    public GetContractCommitmentsQueryValidator()
    {
        RuleFor(x => x.ContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.ItemId).Must(id => id is null || id != Guid.Empty).WithErrorCode(FulfillmentValidationCodes.ItemIdRequired);
        RuleFor(x => x.OrchardId).Must(id => id is null || id != Guid.Empty).WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);
    }
}
