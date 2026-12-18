using System.Data;
using System.Text.Json;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace HQSCare.Infrastructure.Storage;

internal sealed class StagedContractUploadCleanup(ApplicationDbContext db, IContractFileStorage storage,
    TimeProvider clock, IConfiguration configuration) : IStagedContractUploadCleanup
{
    public async Task<int> CleanupExpiredAsync(CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null) { throw new InvalidOperationException("Cleanup cannot run inside a business transaction."); }
        var options = configuration.GetSection("ContractStorage").Get<ContractStorageOptions>()
            ?? throw new InvalidOperationException("ContractStorage configuration is required.");
        options.Validate();
        var cutoff = clock.GetUtcNow().AddHours(-1);
        var candidates = await db.Set<StagedUpload>().AsNoTracking()
            .Where(r => r.ExpiresAt < cutoff && r.AttachmentId == null && r.ClaimedAt == null && r.BlobETag != null &&
                r.BlobObjectKey.StartsWith(options.OwnedPrefix) && r.BlobObjectKey.Length == options.OwnedPrefix.Length + 32 &&
                !EF.Functions.Like(r.BlobObjectKey.Substring(options.OwnedPrefix.Length), "%[^0-9a-f]%") &&
                r.BlobObjectKey.Substring(options.OwnedPrefix.Length) != "00000000000000000000000000000000" &&
                !db.Set<Attachment>().Any(a => a.FileUrl == r.BlobObjectKey) &&
                (r.Status == StagedUploadStatus.Staged || r.Status == StagedUploadStatus.Deleting))
            .OrderBy(r => r.ExpiresAt).ThenBy(r => r.Id).Take(100).ToListAsync(ct);
        var completed = 0;
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            foreach (var candidate in candidates)
            {
                ct.ThrowIfCancellationRequested();
                if (!StagedUploadRecoveryPolicy.OwnsKey(options.OwnedPrefix, candidate.BlobObjectKey)) { continue; }
                if (!await AcquireAsync(candidate.Id, ct)) { continue; }
                try
                {
                    var row = await db.Set<StagedUpload>().AsNoTracking().SingleAsync(r => r.Id == candidate.Id, ct);
                    if (row.ExpiresAt >= cutoff || row.AttachmentId.HasValue || row.ClaimedAt.HasValue ||
                        row.Status is not (StagedUploadStatus.Staged or StagedUploadStatus.Deleting) ||
                        await db.Set<Attachment>().AnyAsync(a => a.FileUrl == row.BlobObjectKey, ct)) { continue; }
                    if (row.Status == StagedUploadStatus.Staged && !await TransitionAsync(row, StagedUploadStatus.Deleting, ct)) { continue; }
                    // Session lock spans network IO, but no SQL transaction does. A crash releases the session lock.
                    await storage.DeleteAsync(row.BlobObjectKey, row.BlobETag!, ct);
                    row = await db.Set<StagedUpload>().AsNoTracking().SingleAsync(r => r.Id == row.Id, ct);
                    if (row.Status == StagedUploadStatus.Deleting && await TransitionAsync(row, StagedUploadStatus.Deleted, ct)) { completed++; }
                }
                finally { await ReleaseAsync(candidate.Id); }
            }
        }
        finally { await db.Database.CloseConnectionAsync(); }
        return completed;
    }

    private async Task<bool> TransitionAsync(StagedUpload row, StagedUploadStatus target, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var changed = await db.Set<StagedUpload>().Where(r => r.Id == row.Id && r.RowVersion == row.RowVersion &&
            r.Status == row.Status && r.AttachmentId == null && r.ClaimedAt == null &&
            !db.Set<Attachment>().Any(a => a.FileUrl == r.BlobObjectKey))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, target), ct);
        if (changed != 1) { return false; }
        db.ChangeHistories.Add(ChangeHistory.Create("StagedUpload", row.Id, "Update", "Status",
            JsonSerializer.Serialize(new { Status = row.Status.ToString() }), JsonSerializer.Serialize(new { Status = target.ToString() }),
            null, null, ActorType.BackgroundJob, clock.GetUtcNow(), clientIp: null));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    private async Task<bool> AcquireAsync(Guid id, CancellationToken ct)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=@key,@LockMode='Exclusive',@LockOwner='Session',@LockTimeout=0; SELECT @r;";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@key"; parameter.DbType = DbType.String; parameter.Value = $"StagedUploadCleanup:{id:D}";
        command.Parameters.Add(parameter);
        var result = await command.ExecuteScalarAsync(ct);
        if (result is not int code) { throw new InvalidOperationException("Cleanup lock returned no status."); }
        if (code >= 0) { return true; }
        if (code is -1 or -3) { return false; }
        ct.ThrowIfCancellationRequested();
        throw new InvalidOperationException("Cleanup lock failed unexpectedly.");
    }

    private async Task ReleaseAsync(Guid id)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "EXEC sys.sp_releaseapplock @Resource=@key,@LockOwner='Session';";
        var parameter = command.CreateParameter(); parameter.ParameterName = "@key";
        parameter.Value = $"StagedUploadCleanup:{id:D}"; command.Parameters.Add(parameter);
        await command.ExecuteNonQueryAsync(CancellationToken.None);
    }
}
