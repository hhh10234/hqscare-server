using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface INotificationRepository
{
    Task<Notification?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(Notification notification, CancellationToken ct = default);
    Task AddRangeAsync(IReadOnlyList<Notification> notifications, CancellationToken ct);
}
