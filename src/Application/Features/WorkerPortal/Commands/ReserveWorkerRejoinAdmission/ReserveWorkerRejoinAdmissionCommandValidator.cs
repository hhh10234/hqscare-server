using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Commands.ReserveWorkerRejoinAdmission;

public sealed class ReserveWorkerRejoinAdmissionCommandValidator : AbstractValidator<ReserveWorkerRejoinAdmissionCommand>
{
    public ReserveWorkerRejoinAdmissionCommandValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired);

        RuleFor(x => x.AdmissionReceiptId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.AdmissionReceiptIdRequired)
            .Must(id => string.IsNullOrWhiteSpace(id) || id.Trim().Length <= 128)
            .WithErrorCode(WorkerPortalValidationCodes.AdmissionReceiptIdTooLong);

        RuleFor(x => x.TaskRowVersion)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskRowVersionRequired)
            .Must(rv => string.IsNullOrWhiteSpace(rv) || RowVersionHelper.TryParse(rv, out _))
            .WithErrorCode(WorkerPortalValidationCodes.TaskRowVersionInvalidFormat);
    }
}
