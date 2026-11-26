using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitments;

public sealed class GetCommitmentsQueryValidator : AbstractValidator<GetCommitmentsQuery>
{
    public GetCommitmentsQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);
        RuleFor(x => x.SupplyRequestItemId).Must(id => id is null || id != Guid.Empty).WithErrorCode(CommitmentValidationCodes.SupplyRequestItemIdRequired);
        RuleFor(x => x.PageNumber).GreaterThan(0).WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }
}
