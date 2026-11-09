using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record ResourceDto
{
    public required Guid InventoryItemId { get; init; }
    public required string InventoryItemName { get; init; }
    public required InventoryItemType ItemType { get; init; }
    public required string UnitName { get; init; }
    public required decimal PlannedQuantity { get; init; }
    public required decimal ReservedQuantity { get; init; }
    public required bool IsShortage { get; init; }
    public required decimal ShortageQuantity { get; init; }
}
