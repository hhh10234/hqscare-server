using HQSCare.Application.Common.Models;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal static class CorrectionHistoryQueries
{
    internal static async Task<IReadOnlyList<CorrectionHistoryEntryResponse>> GetRecentCorrectionsAsync(
        this ApplicationDbContext context, string entityType, Guid entityId, string changedFields, CancellationToken ct)
    {
        return await context.ChangeHistories.AsNoTracking()
            .Where(row => row.EntityType == entityType && row.EntityId == entityId
                && row.Action == "Update" && row.ChangedFields == changedFields && row.Reason != null)
            .OrderByDescending(row => row.ChangedAt)
            .ThenByDescending(row => row.Id)
            .Take(20)
            .Select(row => new CorrectionHistoryEntryResponse(row.Id, row.ChangedAt,
                row.Changer != null ? row.Changer.FullName : null, row.Reason!))
            .ToListAsync(ct);
    }
}
