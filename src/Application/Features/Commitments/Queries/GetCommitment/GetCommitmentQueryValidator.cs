using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitment;

public sealed class GetCommitmentQueryValidator : AbstractValidator<GetCommitmentQuery>
{
    public GetCommitmentQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(CommitmentValidationCodes.IdRequired);
    }
}
