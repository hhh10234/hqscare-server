using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

// UC-088 step 4.1, GBR-156: append-only record of a contract document taken out because the wrong file was uploaded. The attachment and
// its stored file stay, so the history can still name what was removed; only reading the file stops.
public sealed class ContractDocumentRemoval : BaseEntity
{
    public const int MaxReasonLength = 500;

    private ContractDocumentRemoval()
    {
    }

    private ContractDocumentRemoval(Guid outputContractId, Guid attachmentId, Guid removedBy, DateTimeOffset removedAt, string reason)
        : base(Guid.NewGuid())
    {
        OutputContractId = outputContractId;
        AttachmentId = attachmentId;
        RemovedBy = removedBy;
        RemovedAt = removedAt;
        Reason = reason;
    }

    public Guid OutputContractId { get; private set; }

    public Guid AttachmentId { get; private set; }

    public Guid RemovedBy { get; private set; }

    public DateTimeOffset RemovedAt { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    // The right file uploaded in the same step; null when the wrong one had no business here at all.
    public Guid? ReplacementAttachmentId { get; private set; }

    public static bool IsRemovable(DocumentKind kind) =>
        kind is DocumentKind.ContractDocument or DocumentKind.ContractAmendment or DocumentKind.BuyerShipmentDocument;

    public static Result<ContractDocumentRemoval> Create(OutputContract contract, Attachment document, Guid removedBy, DateTimeOffset removedAt,
        string reason)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<ContractDocumentRemoval>(OutputContract.NotOpenError(contract.Status));
        }
        // Handover records and payment receipts prove that a contract or a statement ended the way it did.
        return IsRemovable(document.DocumentKind)
            ? Result.Success(new ContractDocumentRemoval(contract.Id, document.Id, removedBy, removedAt, reason.Trim()))
            : Result.Failure<ContractDocumentRemoval>(AttachmentErrors.RemovalNotAllowed);
    }

    public void ReplaceWith(Guid attachmentId)
    {
        if (attachmentId == Guid.Empty || attachmentId == AttachmentId)
        {
            throw new ArgumentException("The replacement must be another attachment.", nameof(attachmentId));
        }
        ReplacementAttachmentId = attachmentId;
    }
}
