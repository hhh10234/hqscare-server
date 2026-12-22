using FluentValidation;
using HQSCare.Application.Features.Allocations.Validation;

namespace HQSCare.Application.Features.OfferResponses.Commands.DecideCommitmentAdjustment;

public sealed class DecideCommitmentAdjustmentCommandValidator : AbstractValidator<DecideCommitmentAdjustmentCommand>
{
    public DecideCommitmentAdjustmentCommandValidator()
    {
        RuleFor(x => x.AdjustmentId).NotEmpty().WithErrorCode(AllocationValidationCodes.AdjustmentInvalidValue);
        RuleFor(x => x.Decision).Must(d => d is DecideCommitmentAdjustmentCommand.ApproveDecision or DecideCommitmentAdjustmentCommand.RejectDecision)
            .WithErrorCode(AllocationValidationCodes.AdjustmentInvalidValue);
        RuleFor(x => x.Note).MaximumLength(500).WithErrorCode(AllocationValidationCodes.AdjustmentInvalidValue);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(AllocationValidationCodes.AdjustmentInvalidValue);
        RuleFor(x => x.RowVersion).Must(v => v is null || v.Length == 8).WithErrorCode(AllocationValidationCodes.AdjustmentInvalidValue);
    }
}
