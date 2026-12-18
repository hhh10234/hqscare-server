using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Notifications.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Notifications.Commands.OpenNotification;

public sealed record OpenNotificationCommand(Guid NotificationId) : ICommand<Result<OpenNotificationResultResponse>>;
