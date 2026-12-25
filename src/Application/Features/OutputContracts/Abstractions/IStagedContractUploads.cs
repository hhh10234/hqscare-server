using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OutputContracts;

public enum ContractDocumentPurpose { Commercial, FinalDeliveryReceipt, Amendment, BuyerShipment, SettlementPayment }
public sealed record StagedContractUploadReceipt(Guid Id, ContractDocumentPurpose Purpose, Guid? TargetContractId,
    string OriginalFileName, string ContentType, long FileSize, DateTimeOffset ExpiresAt, string Status, byte[] RowVersion);
public sealed record StageContractDocumentInput(byte[] Content, string OriginalFileName, string ContentType,
    ContractDocumentPurpose Purpose, Guid? TargetContractId);

public interface IStagedContractUploads
{
    Task<Result<StagedContractUploadReceipt>> StageAsync(StageContractDocumentInput input, CancellationToken ct);
    Task<Result<StagedContractUploadReceipt>> GetReceiptAsync(Guid id, CancellationToken ct);
}
