using FluentValidation;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Commands.RedeemWorkerRecovery;

public sealed class RedeemWorkerRecoveryCommandValidator : AbstractValidator<RedeemWorkerRecoveryCommand>
{
    public RedeemWorkerRecoveryCommandValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);

        RuleFor(x => x.RequestId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.RequestIdRequired);

        RuleFor(x => x.HasNonEmptyBody)
            .Equal(false)
            .WithErrorCode(WorkerPortalValidationCodes.BodyNotAllowed);
    }
}
