using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Commitments.Validation;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Application.Features.Commitments.Commands.ReviseCommitment;

public sealed class ReviseCommitmentCommandValidator : AbstractValidator<ReviseCommitmentCommand>
{
    public ReviseCommitmentCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty().WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);
        RuleFor(x => x.CommitmentId).NotEmpty().WithErrorCode(CommitmentValidationCodes.IdRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(CommitmentValidationCodes.RowVersionRequired);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(CommitmentValidationCodes.UpdateInvalidValue);
        RuleFor(x => x.Quantity).Must(q => q.HasValue && q > 0 && q <= 99_999_999_999_999.9999m && SupplyQuantity.HasValidScale(q.Value))
            .WithErrorCode(CommitmentValidationCodes.UpdateInvalidValue);
        RuleFor(x => x.Notes).MaximumLength(500).WithErrorCode(CommitmentValidationCodes.UpdateInvalidValue);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(CommitmentValidationCodes.UpdateInvalidValue);
        RuleFor(x => x.TermsVersion).Must(v => v is null or >= 1).WithErrorCode(CommitmentValidationCodes.UpdateInvalidValue);
    }
}
