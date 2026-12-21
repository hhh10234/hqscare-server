using FluentValidation;
using HQSCare.Application.Features.Notifications.Validation;

namespace HQSCare.Application.Features.Notifications.Commands.DeleteNotification;

public sealed class DeleteNotificationCommandValidator : AbstractValidator<DeleteNotificationCommand>
{
    public DeleteNotificationCommandValidator()
    {
        RuleFor(x => x.NotificationId)
            .NotEmpty()
            .WithErrorCode(NotificationValidationCodes.IdRequired)
            .WithMessage("Notification identifier cannot be empty.");
    }
}
