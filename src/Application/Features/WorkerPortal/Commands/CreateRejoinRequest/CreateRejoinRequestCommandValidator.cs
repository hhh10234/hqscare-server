using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Commands.CreateRejoinRequest;

public sealed class CreateRejoinRequestCommandValidator : AbstractValidator<CreateRejoinRequestCommand>
{
    public CreateRejoinRequestCommandValidator()
    {
        RuleFor(x => x.TaskId)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.TaskIdRequired);

        RuleFor(x => x.Name)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.NameRequired)
            .Must(name => string.IsNullOrWhiteSpace(name) || name.Trim().Length <= Worker.MaxNameLength)
            .WithErrorCode(WorkerPortalValidationCodes.NameMaxLength);

        RuleFor(x => x.PhoneNumber)
            .NotEmpty()
            .WithErrorCode(WorkerPortalValidationCodes.PhoneNumberRequired)
            .Must(phone => string.IsNullOrWhiteSpace(phone) || phone.Trim().Length <= Worker.MaxPhoneNumberLength)
            .WithErrorCode(WorkerPortalValidationCodes.PhoneNumberMaxLength);
    }
}
