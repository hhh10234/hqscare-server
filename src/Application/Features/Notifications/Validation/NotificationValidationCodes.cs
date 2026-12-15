using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Notifications.Validation;

public static class NotificationValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Notification identifier cannot be empty.",
        Conditions = "NotificationId route parameter is empty Guid.",
        Distinctions = "Applied to notification commands.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdRequired = "Notification.Id.Required";
}
