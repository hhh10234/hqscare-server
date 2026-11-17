using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed partial class InventoryMovement
{
    internal static InventoryMovement CreateCooperativeReceipt(Guid itemId, DateTimeOffset now,
        decimal stockQuantity, decimal unitPrice, decimal amount, Guid handoverLineId) =>
        new(Guid.NewGuid(), itemId, MovementType.Receipt, now, stockQuantity, packageQuantity: null,
            unitPrice, amount, MovementSourceType.CooperativeHandover, handoverLineId,
            fromToolStatus: null, toToolStatus: null, reason: null, note: null);
}
