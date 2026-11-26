using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class NotificationRepository(ApplicationDbContext context) : INotificationRepository
{
    public async Task<Notification?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Notifications.FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public Task AddRangeAsync(IReadOnlyList<Notification> notifications, CancellationToken ct) => context.Notifications.AddRangeAsync(notifications, ct);

    public async Task AddAsync(Notification notification, CancellationToken ct = default)
    {
        await context.Notifications.AddAsync(notification, ct);
    }
}
