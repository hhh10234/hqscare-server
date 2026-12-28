using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OutputContracts;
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

internal sealed class ContractUploadClaims(ApplicationDbContext db, ICurrentUser actor, IClientIpProvider ip,
    TimeProvider clock, IConfiguration configuration) : IContractUploadClaims
{
    public async Task<Result<IReadOnlyList<ClaimedContractUpload>>> StageClaimsAsync(Guid contractId, ContractDocumentPurpose purpose,
        IReadOnlyList<Guid> uploadIds, IReadOnlyDictionary<string, string> rowVersions, CancellationToken ct,
        AttachmentOwner? owner = null)
    {
        if (uploadIds.Count == 0) { return Result.Success<IReadOnlyList<ClaimedContractUpload>>([]); }
        if (!actor.IsInRole(Roles.CooperativeRepresentative)) { return Fail(AttachmentErrors.UploadNotFound); }
        var rows = await db.Set<StagedUpload>().Where(r => uploadIds.Contains(r.Id)).ToListAsync(ct);
        if (rows.Count != uploadIds.Count || rows.Any(r => r.UploadedBy != actor.Id))
        { return Fail(AttachmentErrors.UploadNotFound); }
        // Every document except a commercial one is staged for this contract; commercial uploads are unbound.
        var final = purpose != ContractDocumentPurpose.Commercial;
        var expected = StagedContractUploads.ToLedger(purpose);
        var options = configuration.GetSection("ContractStorage").Get<ContractStorageOptions>()
            ?? throw new InvalidOperationException("ContractStorage configuration is required.");
        options.Validate();
        var keys = rows.Select(r => r.BlobObjectKey).ToArray();
        if (await db.Set<Attachment>().AnyAsync(a => keys.Contains(a.FileUrl), ct))
        { return Fail(AttachmentErrors.UploadConflict); }
        var now = clock.GetUtcNow();
        foreach (var row in rows)
        {
            if (row.Purpose != expected) { return Fail(AttachmentErrors.InvalidUploadPurpose); }
            // Commercial uploads are unbound; a final receipt staged for another contract does not exist for this one.
            if (final ? row.TargetContractId != contractId : row.TargetContractId.HasValue && row.Status != StagedUploadStatus.Claimed)
            { return Fail(AttachmentErrors.UploadNotFound); }
            if (row.ExpiresAt <= now) { return Fail(AttachmentErrors.UploadExpired); }
            if (row.Status != StagedUploadStatus.Staged || row.AttachmentId.HasValue || row.ClaimedAt.HasValue ||
                !rowVersions.TryGetValue(row.Id.ToString("D"), out var token) ||
                !Convert.TryFromBase64String(token, new byte[8], out var count) || count != 8 ||
                !row.RowVersion.SequenceEqual(Convert.FromBase64String(token)))
            { return Fail(AttachmentErrors.UploadConflict); }
            if (!StagedUploadRecoveryPolicy.OwnsKey(options.OwnedPrefix, row.BlobObjectKey) || string.IsNullOrWhiteSpace(row.BlobETag))
            { return Fail(AttachmentErrors.InvalidFileContent); }
        }
        // Only stage tracked mutations. The command UoW saves these rows, attachments, contract and audits atomically.
        var claimed = new List<ClaimedContractUpload>(rows.Count);
        foreach (var row in rows.OrderBy(r => IndexOf(uploadIds, r.Id)))
        {
            var attachment = Attachment.Create(owner?.EntityType ?? "OutputContract", owner?.EntityId ?? contractId, FileType.Document,
                purpose switch
                {
                    ContractDocumentPurpose.FinalDeliveryReceipt => DocumentKind.FinalDeliveryReceipt,
                    ContractDocumentPurpose.Amendment => DocumentKind.ContractAmendment,
                    ContractDocumentPurpose.BuyerShipment => DocumentKind.BuyerShipmentDocument,
                    ContractDocumentPurpose.SettlementPayment => DocumentKind.SettlementPaymentReceipt,
                    _ => DocumentKind.ContractDocument
                },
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
            claimed.Add(new ClaimedContractUpload(row.Id, attachment.Id));
        }
        return Result.Success<IReadOnlyList<ClaimedContractUpload>>(claimed);
    }

    private static Result<IReadOnlyList<ClaimedContractUpload>> Fail(Error error) => Result.Failure<IReadOnlyList<ClaimedContractUpload>>(error);

    private static int IndexOf(IReadOnlyList<Guid> ids, Guid id)
    {
        for (var i = 0; i < ids.Count; i++)
        {
            if (ids[i] == id) { return i; }
        }
        return ids.Count;
    }
}
