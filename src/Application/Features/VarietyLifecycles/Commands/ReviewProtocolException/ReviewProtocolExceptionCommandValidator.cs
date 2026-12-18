using FluentValidation;
using HQSCare.Application.Features.VarietyLifecycles.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.ReviewProtocolException;

public sealed class ReviewProtocolExceptionCommandValidator : AbstractValidator<ReviewProtocolExceptionCommand>
{
    public ReviewProtocolExceptionCommandValidator()
    {
        RuleFor(x => x.AdjustmentId)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);

        RuleFor(x => x.Decision)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ExceptionDecisionRequired)
            .Must(d => d is "Approve" or "Reject")
            .WithErrorCode(VarietyLifecycleValidationCodes.ExceptionDecisionInvalid);

        RuleFor(x => x.ReviewDecisionNote)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ReviewDecisionNoteRequired)
            .Must(v => v!.Trim().Length <= CarePlanAdjustment.MaxReviewDecisionNoteLength)
            .WithErrorCode(VarietyLifecycleValidationCodes.ReviewDecisionNoteTooLong);

        RuleFor(x => x.ReviewerCredentialRef)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ReviewerCredentialRefRequired)
            .Must(v => v!.Trim().Length <= CarePlanAdjustment.MaxReviewerCredentialRefLength)
            .WithErrorCode(VarietyLifecycleValidationCodes.ReviewerCredentialRefTooLong);
    }
}
