using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class NotificationErrors
{
    public const string NotFoundCode = "Notification.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The notification was not found.",
        Conditions = "The requested notification ID does not exist in the database or does not belong to the current user.",
        Distinctions = "Enforces private resource ownership per Constitution Article 1 (returns 404 for missing or foreign notifications).",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Notification with identifier '{id}' was not found.");
}
