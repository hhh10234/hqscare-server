namespace HQSCare.Infrastructure.Persistence.Models;

internal enum StagedUploadStatus { Uploading, Staged, Claimed, Deleting, Deleted }
internal enum ContractUploadPurpose { Commercial, FinalDeliveryReceipt, Amendment, BuyerShipment, SettlementPayment }

// Infrastructure ledger, not a business attachment or a public upload receipt.
internal sealed class StagedUpload
{
    public Guid Id { get; set; }
    public string BlobObjectKey { get; set; } = string.Empty;
    public string? BlobETag { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public Guid UploadedBy { get; set; }
    public ContractUploadPurpose Purpose { get; set; }
    public Guid? TargetContractId { get; set; }
    public StagedUploadStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ClaimedAt { get; set; }
    public Guid? AttachmentId { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
