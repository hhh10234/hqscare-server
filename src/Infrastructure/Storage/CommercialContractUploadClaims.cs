using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace HQSCare.Infrastructure.Storage;

internal sealed class CommercialContractUploadClaims(ApplicationDbContext db, ICurrentUser actor, IClientIpProvider ip,
    TimeProvider clock, IConfiguration configuration) : ICommercialContractUploadClaims
{
    public async Task<Result> StageClaimsAsync(Guid contractId, IReadOnlyList<Guid> uploadIds,
        IReadOnlyDictionary<string, string> rowVersions, CancellationToken ct)
    {
        if (uploadIds.Count == 0) { return Result.Success(); }
        if (!actor.IsInRole(Roles.CooperativeRepresentative)) { return Result.Failure(AttachmentErrors.UploadNotFound); }
        var rows = await db.Set<StagedUpload>().Where(r => uploadIds.Contains(r.Id)).ToListAsync(ct);
        if (rows.Count != uploadIds.Count || rows.Any(r => r.UploadedBy != actor.Id))
        { return Result.Failure(AttachmentErrors.UploadNotFound); }
        var options = configuration.GetSection("ContractStorage").Get<ContractStorageOptions>()
            ?? throw new InvalidOperationException("ContractStorage configuration is required.");
        options.Validate();
        var keys = rows.Select(r => r.BlobObjectKey).ToArray();
        if (await db.Set<Attachment>().AnyAsync(a => keys.Contains(a.FileUrl), ct))
        { return Result.Failure(AttachmentErrors.UploadConflict); }
        var now = clock.GetUtcNow();
        foreach (var row in rows)
        {
            if (row.Purpose != ContractUploadPurpose.Commercial) { return Result.Failure(AttachmentErrors.InvalidUploadPurpose); }
            if (row.TargetContractId.HasValue && row.Status != StagedUploadStatus.Claimed) { return Result.Failure(AttachmentErrors.UploadNotFound); }
            if (row.ExpiresAt <= now) { return Result.Failure(AttachmentErrors.UploadExpired); }
            if (row.Status != StagedUploadStatus.Staged || row.AttachmentId.HasValue || row.ClaimedAt.HasValue ||
                !rowVersions.TryGetValue(row.Id.ToString("D"), out var token) ||
                !Convert.TryFromBase64String(token, new byte[8], out var count) || count != 8 ||
                !row.RowVersion.SequenceEqual(Convert.FromBase64String(token)))
            { return Result.Failure(AttachmentErrors.UploadConflict); }
            if (!StagedUploadRecoveryPolicy.OwnsKey(options.OwnedPrefix, row.BlobObjectKey) || string.IsNullOrWhiteSpace(row.BlobETag))
            { return Result.Failure(AttachmentErrors.InvalidFileContent); }
        }
        // Only stage tracked mutations. The command UoW saves these rows, attachments, contract and audits atomically.
        foreach (var row in rows)
        {
            var attachment = Attachment.Create("OutputContract", contractId, FileType.Document, DocumentKind.ContractDocument,
                row.BlobObjectKey, row.OriginalFileName, row.ContentType, row.FileSize, actor.Id, ActorType.User, now);
            db.Set<Attachment>().Add(attachment);
            db.Entry(row).Property(r => r.RowVersion).OriginalValue = Convert.FromBase64String(rowVersions[row.Id.ToString("D")]);
            row.Status = StagedUploadStatus.Claimed;
            row.TargetContractId = contractId;
            row.AttachmentId = attachment.Id;
            row.ClaimedAt = now;
            db.ChangeHistories.Add(ChangeHistory.Create("StagedUpload", row.Id, "Update", "Status,TargetContractId,AttachmentId",
                JsonSerializer.Serialize(new { Status = "Staged" }),
                JsonSerializer.Serialize(new { Status = "Claimed", TargetContractId = contractId, AttachmentId = attachment.Id }),
                null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp));
        }
        return Result.Success();
    }
}
