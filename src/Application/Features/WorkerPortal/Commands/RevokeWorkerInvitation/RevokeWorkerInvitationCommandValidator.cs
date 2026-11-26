using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.RevokeWorkerInvitation;

public sealed class RevokeWorkerInvitationCommandValidator : AbstractValidator<RevokeWorkerInvitationCommand>
{
    public RevokeWorkerInvitationCommandValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.IdRequired);

        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithErrorCode(CareTaskValidationCodes.RowVersionRequired)
            .Must(rv => string.IsNullOrWhiteSpace(rv) || RowVersionHelper.TryParse(rv, out _))
            .WithErrorCode(CareTaskValidationCodes.RowVersionInvalidFormat);
    }
}
