using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Notifications.Commands.OpenNotification;

public sealed class OpenNotificationCommandValidator : AbstractValidator<OpenNotificationCommand>
{
    public OpenNotificationCommandValidator()
    {
        RuleFor(x => x.NotificationId)
            .NotEmpty()
                .WithErrorCode(NotificationValidationCodes.IdRequired)
                .WithMessage("Notification identifier cannot be empty.");
    }
}
