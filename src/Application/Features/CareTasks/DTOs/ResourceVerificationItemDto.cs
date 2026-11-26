namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record ResourceVerificationItemDto(
    Guid InventoryItemId,
    decimal? ActualQuantityUsed = null,
    decimal? ReturnedQuantity = null,
    decimal? DamagedQuantity = null,
    decimal? LostQuantity = null);
