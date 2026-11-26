using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Commitments.Queries.GetContractCommitments;

public sealed class GetContractCommitmentsQueryValidator : AbstractValidator<GetContractCommitmentsQuery>
{
    public GetContractCommitmentsQueryValidator()
    {
        RuleFor(x => x.ContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.ItemId).Must(id => id is null || id != Guid.Empty).WithErrorCode(FulfillmentValidationCodes.ItemIdRequired);
        RuleFor(x => x.OrchardId).Must(id => id is null || id != Guid.Empty).WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);
        RuleFor(x => x.PageNumber).GreaterThan(0).WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }
}
