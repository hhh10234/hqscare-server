using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.OfferResponses;

internal sealed class OfferNotifier(IUserRepository users, INotificationRepository notifications)
{
    public async Task ToCooperativeAsync(string eventType, string message, string entityType, Guid entityId, DateTimeOffset now, CancellationToken ct)
    {
        var recipients = await users.GetActiveCooperativeRepresentativeIdsAsync(ct);
        await notifications.AddRangeAsync(recipients.Select(id => Notification.Create(id, eventType, message, now, entityType, entityId)).ToArray(), ct);
    }

    public Task ToOwnerAsync(Guid? ownerId, string eventType, string message, string entityType, Guid entityId, DateTimeOffset now,
        CancellationToken ct) =>
        ownerId is { } id ? notifications.AddAsync(Notification.Create(id, eventType, message, now, entityType, entityId), ct) : Task.CompletedTask;
}
