namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record PlannedResourceInputDto
{
    public Guid InventoryItemId { get; init; }
    public decimal PlannedQuantity { get; init; }
}
