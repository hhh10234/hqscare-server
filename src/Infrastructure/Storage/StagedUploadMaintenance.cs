using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace HQSCare.Infrastructure.Storage;

internal sealed class StagedUploadMaintenanceCursor
{
    public Guid? AfterId { get; set; }
    public string? InventoryToken { get; set; }
}

internal sealed class StagedUploadMaintenance(ApplicationDbContext db, IStagedContractUploadReconciliation recovery,
    IStagedContractUploadCleanup cleanup, StagedUploadMaintenanceCursor cursor, IConfiguration configuration,
    TimeProvider clock, IContractFileInventory inventory, Microsoft.Extensions.Logging.ILogger<StagedUploadMaintenance> logger) : IStagedUploadMaintenance
{
    public async Task<StagedUploadMaintenanceResult> RunCycleAsync(CancellationToken ct)
    {
        var options = configuration.GetSection("ContractStorage").Get<ContractStorageOptions>()
            ?? throw new InvalidOperationException("ContractStorage configuration is required.");
        options.Validate();
        var now = clock.GetUtcNow();
        var after = cursor.AfterId;
        var ids = await db.Set<StagedUpload>().AsNoTracking().Where(r => r.Status == StagedUploadStatus.Uploading &&
            r.ExpiresAt > now && r.CreatedAt <= now && r.BlobObjectKey.StartsWith(options.OwnedPrefix) &&
            (!after.HasValue || r.Id.CompareTo(after.Value) > 0))
            .OrderBy(r => r.Id).Take(100).Select(r => r.Id).ToListAsync(ct);
        // Advance even when exact objects remain missing; restart can safely rescan from the beginning.
        cursor.AfterId = ids.Count == 100 ? ids[^1] : null;
        var recovered = 0;
        foreach (var id in ids)
        {
            if (await recovery.ReconcileAsync(id, ct) == UploadReconciliationResult.Recovered) { recovered++; }
        }
        var deleted = await cleanup.CleanupExpiredAsync(ct);
        var page = await inventory.ReadOwnedPageAsync(cursor.InventoryToken, ct);
        cursor.InventoryToken = page.ContinuationToken;
        var keys = page.ObjectKeys.Where(k => StagedUploadRecoveryPolicy.OwnsKey(options.OwnedPrefix, k)).ToArray();
        var known = await db.Set<StagedUpload>().AsNoTracking().Where(r => keys.Contains(r.BlobObjectKey))
            .Select(r => r.BlobObjectKey).ToListAsync(ct);
        var linked = await db.Set<HQSCare.Domain.Entities.Attachment>().AsNoTracking().Where(a => keys.Contains(a.FileUrl))
            .Select(a => a.FileUrl).ToListAsync(ct);
        var unproven = keys.Except(known).Except(linked).Count();
        if (unproven > 0)
        {
            Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(logger,
                "Owned inventory contains {UnprovenCount} objects without a proven ledger link; objects preserved.", unproven);
        }
        return new StagedUploadMaintenanceResult(ids.Count, recovered, deleted);
    }
}
