namespace HQSCare.Domain.ValueObjects;

public sealed record TaskResourceShortageWarning
{
    internal TaskResourceShortageWarning(Guid inventoryItemId, decimal shortageQuantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(shortageQuantity);
        InventoryItemId = inventoryItemId;
        ShortageQuantity = shortageQuantity;
    }

    public Guid InventoryItemId { get; }

    public decimal ShortageQuantity { get; }
}
