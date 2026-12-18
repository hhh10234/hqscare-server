using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Commitments.Validation;

namespace HQSCare.Application.Features.Commitments.Commands.WithdrawCommitment;

public sealed class WithdrawCommitmentCommandValidator : AbstractValidator<WithdrawCommitmentCommand>
{
    public WithdrawCommitmentCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);
        RuleFor(x => x.CommitmentId).NotEmpty().WithErrorCode(CommitmentValidationCodes.IdRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(CommitmentValidationCodes.RowVersionRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(CommitmentValidationCodes.UpdateInvalidValue);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(CommitmentValidationCodes.UpdateInvalidValue);
    }
}
