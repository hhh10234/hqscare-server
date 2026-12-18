using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Commands.ApproveWorkerRejoinRequest;

public sealed class ApproveWorkerRejoinRequestCommandValidator : AbstractValidator<ApproveWorkerRejoinRequestCommand>
{
    public ApproveWorkerRejoinRequestCommandValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired);

        RuleFor(x => x.RequestId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.RequestIdRequired);

        RuleFor(x => x.RequestRowVersion)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.RequestRowVersionRequired)
            .Must(rv => string.IsNullOrWhiteSpace(rv) || RowVersionHelper.TryParse(rv, out _))
            .WithErrorCode(WorkerPortalValidationCodes.RequestRowVersionInvalidFormat);

        RuleFor(x => x.TaskRowVersion)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskRowVersionRequired)
            .Must(rv => string.IsNullOrWhiteSpace(rv) || RowVersionHelper.TryParse(rv, out _))
            .WithErrorCode(WorkerPortalValidationCodes.TaskRowVersionInvalidFormat);

        RuleFor(x => x.SelectedWorkerId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.SelectedWorkerIdRequired);
    }
}
