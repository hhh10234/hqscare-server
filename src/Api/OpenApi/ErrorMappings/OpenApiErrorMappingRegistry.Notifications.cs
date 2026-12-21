using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.Notifications.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterNotifications()
    {
        ForAction<NotificationsController>(
            nameof(NotificationsController.DeleteNotificationAsync),
            expectedOperationId: "Notifications_DeleteNotification",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    NotificationValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    NotificationErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The notification is unavailable to the current recipient.");
            });

        // Notifications_GetNotifications
        ForAction<NotificationsController>(
            nameof(NotificationsController.GetNotificationsAsync),
            expectedOperationId: "Notifications_GetNotifications",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange);
            });

        // Notifications_OpenNotification
        ForAction<NotificationsController>(
            nameof(NotificationsController.OpenNotificationAsync),
            expectedOperationId: "Notifications_OpenNotification",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    NotificationValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    NotificationErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The notification was not found.");
            });
    }
}
