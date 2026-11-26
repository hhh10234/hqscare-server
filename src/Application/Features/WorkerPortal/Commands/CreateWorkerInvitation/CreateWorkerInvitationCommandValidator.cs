using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.CreateWorkerInvitation;

public sealed class CreateWorkerInvitationCommandValidator : AbstractValidator<CreateWorkerInvitationCommand>
{
    public CreateWorkerInvitationCommandValidator()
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
