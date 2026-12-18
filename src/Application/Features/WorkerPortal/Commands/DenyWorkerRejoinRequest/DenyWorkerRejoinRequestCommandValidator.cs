using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Commands.DenyWorkerRejoinRequest;

public sealed class DenyWorkerRejoinRequestCommandValidator : AbstractValidator<DenyWorkerRejoinRequestCommand>
{
    public DenyWorkerRejoinRequestCommandValidator()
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
    }
}
