using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

// UC-088, GBR-122: append-only record of an amendment to an open output contract.
public sealed class ContractAmendment : BaseEntity
{
    public const int MaxReasonLength = 500;

    private ContractAmendment()
    {
    }

    private ContractAmendment(Guid id, Guid outputContractId, Guid actorId, DateTimeOffset occurredAt, string reason,
        string previousValues, string newValues, Guid? appendixAttachmentId)
        : base(id)
    {
        OutputContractId = outputContractId;
        ActorId = actorId;
        OccurredAt = occurredAt;
        Reason = reason;
        PreviousValues = previousValues;
        NewValues = newValues;
        AppendixAttachmentId = appendixAttachmentId;
    }

    public Guid OutputContractId { get; private set; }

    public Guid ActorId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    // JSON snapshots of the contract header and items before and after the amendment.
    public string PreviousValues { get; private set; } = string.Empty;

    public string NewValues { get; private set; } = string.Empty;

    public Guid? AppendixAttachmentId { get; private set; }

    public static ContractAmendment Create(Guid outputContractId, Guid actorId, DateTimeOffset occurredAt, string reason,
        string previousValues, string newValues, Guid? appendixAttachmentId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentException.ThrowIfNullOrWhiteSpace(previousValues);
        ArgumentException.ThrowIfNullOrWhiteSpace(newValues);
        if (outputContractId == Guid.Empty)
        {
            throw new ArgumentException("Output contract identifier is required.", nameof(outputContractId));
        }

        var trimmed = reason.Trim();
        if (trimmed.Length > MaxReasonLength)
        {
            throw new ArgumentException($"Reason cannot exceed {MaxReasonLength} characters.", nameof(reason));
        }

        return new ContractAmendment(Guid.NewGuid(), outputContractId, actorId, occurredAt, trimmed, previousValues, newValues,
            appendixAttachmentId);
    }
}
