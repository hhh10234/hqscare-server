using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

public sealed record DeliveryTrancheInput(decimal Quantity, DateOnly Deadline);

// AMENDMENT-v0.9 §7 (UC-101): one part of a contract item with its own quantity and deadline. Changed only through ContractItem.
public sealed class ContractDeliveryTranche : BaseEntity
{
    private ContractDeliveryTranche()
    {
    }

    internal ContractDeliveryTranche(Guid contractItemId, int sequence, DeliveryTrancheInput input)
        : base(Guid.NewGuid())
    {
        ContractItemId = contractItemId;
        Sequence = sequence;
        Quantity = input.Quantity;
        Deadline = input.Deadline;
    }

    public Guid ContractItemId { get; private set; }

    public int Sequence { get; private set; }

    public decimal Quantity { get; private set; }

    public DateOnly Deadline { get; private set; }

    internal void Change(DeliveryTrancheInput input)
    {
        Quantity = input.Quantity;
        Deadline = input.Deadline;
    }
}
