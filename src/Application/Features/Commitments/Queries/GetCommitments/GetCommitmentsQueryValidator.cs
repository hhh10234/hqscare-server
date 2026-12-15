using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Commitments.Validation;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitments;

public sealed class GetCommitmentsQueryValidator : PaginatedQueryValidator<GetCommitmentsQuery>
{
    public GetCommitmentsQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);
        RuleFor(x => x.SupplyRequestItemId).Must(id => id is null || id != Guid.Empty).WithErrorCode(CommitmentValidationCodes.SupplyRequestItemIdRequired);
    }
}
