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

internal sealed class StagedContractUploads(ApplicationDbContext db, IContractFileStorage storage, ICurrentUser actor,
    IClientIpProvider ip, TimeProvider clock, IConfiguration configuration) : IStagedContractUploads
{
    public async Task<Result<StagedContractUploadReceipt>> StageAsync(StageContractDocumentInput input, CancellationToken ct)
    {
        if (!actor.IsInRole(Roles.CooperativeRepresentative)) { throw new InvalidOperationException("Staging requires an authorized cooperative representative."); }
        if (!Enum.IsDefined(input.Purpose) || input.Purpose == ContractDocumentPurpose.Commercial && input.TargetContractId.HasValue ||
            input.Purpose != ContractDocumentPurpose.Commercial && !input.TargetContractId.HasValue)
        { return Result.Failure<StagedContractUploadReceipt>(AttachmentErrors.InvalidUploadPurpose); }
        if (input.TargetContractId.HasValue)
        {
            var contract = await db.OutputContracts.AsNoTracking().SingleOrDefaultAsync(c => c.Id == input.TargetContractId, ct);
            if (contract is null) { return Result.Failure<StagedContractUploadReceipt>(AttachmentErrors.UploadNotFound); }
            // A settlement is paid after the contract ended (UC-099); every other document belongs to an open contract.
            if (contract.Status != OutputContractStatus.Open && input.Purpose != ContractDocumentPurpose.SettlementPayment)
            { return Result.Failure<StagedContractUploadReceipt>(OutputContract.NotOpenError(contract.Status)); }
        }
        var validation = await ContractFileContentValidator.ValidateAsync(input.Content, input.OriginalFileName, input.ContentType, ct);
        if (!validation.IsValid)
        {
            return Result.Failure<StagedContractUploadReceipt>(validation.ErrorCode == AttachmentErrors.UnsupportedFileTypeCode
                ? AttachmentErrors.UnsupportedFileType : AttachmentErrors.InvalidFileContent);
        }
        var options = configuration.GetSection("ContractStorage").Get<ContractStorageOptions>()
            ?? throw new InvalidOperationException("ContractStorage configuration is required.");
        options.Validate();
        var now = clock.GetUtcNow();
        var row = new StagedUpload
        {
            Id = Guid.NewGuid(), BlobObjectKey = options.OwnedPrefix + Guid.NewGuid().ToString("N"), OriginalFileName = validation.FileName,
            ContentType = validation.ContentType, FileSize = input.Content.Length, UploadedBy = actor.Id,
            Purpose = ToLedger(input.Purpose),
            TargetContractId = input.TargetContractId, Status = StagedUploadStatus.Uploading, CreatedAt = now, ExpiresAt = now.AddHours(24)
        };
        db.Set<StagedUpload>().Add(row);
        db.ChangeHistories.Add(History(row, "Create", now));
        await db.SaveChangesAsync(ct);
        await using var content = new MemoryStream(input.Content, false);
        var uploaded = await storage.UploadAsync(row.BlobObjectKey, content, row.ContentType, ct);
        // A late upload cannot publish a staged receipt after a cleanup process wins the state transition.
        await using var stagingTransaction = await db.Database.BeginTransactionAsync(ct);
        var transitioned = await db.Set<StagedUpload>().Where(r => r.Id == row.Id && r.RowVersion == row.RowVersion && r.Status == StagedUploadStatus.Uploading &&
                r.AttachmentId == null && r.ClaimedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, StagedUploadStatus.Staged).SetProperty(r => r.BlobETag, uploaded.ETag), ct);
        if (transitioned != 1)
        {
            await stagingTransaction.RollbackAsync(CancellationToken.None);
            // Losing this CAS does not grant deletion ownership: another operation may have claimed the object.
            // Preserve the exact attempt for ledger reconciliation instead of deleting a potentially linked file.
            return Result.Failure<StagedContractUploadReceipt>(AttachmentErrors.UploadConflict);
        }
        db.ChangeTracker.Clear();
        var staged = await db.Set<StagedUpload>().SingleAsync(r => r.Id == row.Id, ct);
        db.ChangeHistories.Add(History(staged, "Update", clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);
        await stagingTransaction.CommitAsync(ct);
        return Result.Success(Receipt(staged));
    }

    public async Task<Result<StagedContractUploadReceipt>> GetReceiptAsync(Guid id, CancellationToken ct)
    {
        var row = await db.Set<StagedUpload>().AsNoTracking().SingleOrDefaultAsync(r => r.Id == id && r.UploadedBy == actor.Id, ct);
        return row is null ? Result.Failure<StagedContractUploadReceipt>(AttachmentErrors.UploadNotFound) : Result.Success(Receipt(row));
    }

    private ChangeHistory History(StagedUpload row, string action, DateTimeOffset now) => ChangeHistory.Create("StagedUpload", row.Id,
        action, "Status,Purpose,TargetContractId", null, JsonSerializer.Serialize(new { row.Status, row.Purpose, row.TargetContractId }), null,
        actor.Id, ActorType.User, now, clientIp: ip.ClientIp);
    internal static ContractUploadPurpose ToLedger(ContractDocumentPurpose purpose) => purpose switch
    {
        ContractDocumentPurpose.Commercial => ContractUploadPurpose.Commercial,
        ContractDocumentPurpose.FinalDeliveryReceipt => ContractUploadPurpose.FinalDeliveryReceipt,
        ContractDocumentPurpose.BuyerShipment => ContractUploadPurpose.BuyerShipment,
        ContractDocumentPurpose.SettlementPayment => ContractUploadPurpose.SettlementPayment,
        _ => ContractUploadPurpose.Amendment
    };

    private static ContractDocumentPurpose FromLedger(ContractUploadPurpose purpose) => purpose switch
    {
        ContractUploadPurpose.Commercial => ContractDocumentPurpose.Commercial,
        ContractUploadPurpose.FinalDeliveryReceipt => ContractDocumentPurpose.FinalDeliveryReceipt,
        ContractUploadPurpose.BuyerShipment => ContractDocumentPurpose.BuyerShipment,
        ContractUploadPurpose.SettlementPayment => ContractDocumentPurpose.SettlementPayment,
        _ => ContractDocumentPurpose.Amendment
    };

    private static StagedContractUploadReceipt Receipt(StagedUpload row) => new(row.Id, FromLedger(row.Purpose),
        row.TargetContractId, row.OriginalFileName, row.ContentType, row.FileSize, row.ExpiresAt, row.Status.ToString(), row.RowVersion);
}
