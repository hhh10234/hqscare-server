using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Notifications;
using HQSCare.Application.Features.Notifications.DTOs;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class NotificationQueries(ApplicationDbContext context) : INotificationQueries
{
    public async Task<PaginatedList<NotificationDto>> GetPagedByUserIdAsync(
        Guid userId,
        bool? isRead,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = context.Notifications.AsNoTracking()
            .Where(x => x.UserId == userId);

        if (isRead.HasValue)
        {
            query = query.Where(x => x.IsRead == isRead.Value);
        }

        var totalCount = await query.CountAsync(ct);
        var skip = (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue);

        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(x => new NotificationDto(
                x.Id,
                x.EventType,
                x.Content,
                x.IsRead,
                x.CreatedAt,
                x.ReferenceRecordType,
                x.ReferenceRecordId))
            .ToListAsync(ct);

        return new PaginatedList<NotificationDto>(items, totalCount, pageNumber, pageSize);
    }
}
