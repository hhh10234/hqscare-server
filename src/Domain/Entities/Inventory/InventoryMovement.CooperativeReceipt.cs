using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed partial class InventoryMovement
{
    internal static InventoryMovement CreateCooperativeReceipt(Guid itemId, DateTimeOffset now,
        decimal stockQuantity, decimal unitPrice, decimal amount, Guid handoverLineId, decimal? packageQuantity) =>
        new(Guid.NewGuid(), itemId, MovementType.Receipt, now, stockQuantity, packageQuantity,
            unitPrice, amount, MovementSourceType.CooperativeHandover, handoverLineId,
            fromToolStatus: null, toToolStatus: null, reason: null, note: null);
}
