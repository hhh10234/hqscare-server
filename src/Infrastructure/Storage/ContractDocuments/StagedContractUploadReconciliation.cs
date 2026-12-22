using System.Text.Json;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace HQSCare.Infrastructure.Storage;

internal sealed class StagedContractUploadReconciliation(ApplicationDbContext db, IContractFileStorage storage,
    IContractFileMetadataReader metadataReader, TimeProvider clock, IConfiguration configuration) : IStagedContractUploadReconciliation
{
    public async Task<UploadReconciliationResult> ReconcileAsync(Guid uploadId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("Upload reconciliation cannot run inside a business transaction.");
        }
        var options = configuration.GetSection("ContractStorage").Get<ContractStorageOptions>()
            ?? throw new InvalidOperationException("ContractStorage configuration is required.");
        options.Validate();
        var row = await db.Set<StagedUpload>().AsNoTracking().SingleOrDefaultAsync(r => r.Id == uploadId, ct);
        var now = clock.GetUtcNow();
        if (row is null || row.Status != StagedUploadStatus.Uploading || row.UploadedBy == Guid.Empty ||
            row.AttachmentId.HasValue || row.ClaimedAt.HasValue || row.CreatedAt > now || row.ExpiresAt <= now ||
            !StagedUploadRecoveryPolicy.OwnsKey(options.OwnedPrefix, row.BlobObjectKey) ||
            await db.Set<Attachment>().AnyAsync(a => a.FileUrl == row.BlobObjectKey, ct))
        {
            return UploadReconciliationResult.Unchanged;
        }
        var first = await metadataReader.GetMetadataAsync(row.BlobObjectKey, ct);
        if (!StagedUploadRecoveryPolicy.Matches(first, row.BlobObjectKey, row.FileSize, row.ContentType, row.BlobETag))
        {
            return UploadReconciliationResult.Unchanged;
        }
        await using var content = await storage.OpenReadAsync(row.BlobObjectKey, ct);
        if (content is null || content.Length != row.FileSize || !string.Equals(content.ContentType, row.ContentType, StringComparison.OrdinalIgnoreCase))
        {
            return UploadReconciliationResult.Unchanged;
        }
        using var bytes = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await content.Content.ReadAsync(buffer, ct)) != 0)
        {
            if (bytes.Length + read > row.FileSize) { return UploadReconciliationResult.Unchanged; }
            await bytes.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        if (bytes.Length != row.FileSize || !(await ContractFileContentValidator.ValidateAsync(bytes.ToArray(), row.OriginalFileName, row.ContentType, ct)).IsValid)
        {
            return UploadReconciliationResult.Unchanged;
        }
        var verified = await metadataReader.GetMetadataAsync(row.BlobObjectKey, ct);
        if (!StagedUploadRecoveryPolicy.Matches(verified, row.BlobObjectKey, row.FileSize, row.ContentType, first!.ETag))
        {
            return UploadReconciliationResult.Unchanged;
        }
        // All network reads precede the short ledger transaction. Original version fences late/stale attempts.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        now = clock.GetUtcNow();
        var updated = await db.Set<StagedUpload>().Where(r => r.Id == row.Id && r.RowVersion == row.RowVersion &&
            r.Status == StagedUploadStatus.Uploading && r.AttachmentId == null && r.ClaimedAt == null && r.ExpiresAt > now &&
            !db.Set<Attachment>().Any(a => a.FileUrl == r.BlobObjectKey))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, StagedUploadStatus.Staged)
                .SetProperty(r => r.BlobETag, verified!.ETag), ct);
        if (updated != 1) { return UploadReconciliationResult.Unchanged; }
        db.ChangeHistories.Add(ChangeHistory.Create("StagedUpload", row.Id, "Update", "Status",
            JsonSerializer.Serialize(new { Status = "Uploading" }), JsonSerializer.Serialize(new { Status = "Staged" }),
            null, null, ActorType.BackgroundJob, now, clientIp: null));
        await db.SaveChangesAsync(ct);
        // An acknowledgement exception is propagated; a fresh retry must inspect durable state, not assume rollback.
        await transaction.CommitAsync(ct);
        return UploadReconciliationResult.Recovered;
    }
}
