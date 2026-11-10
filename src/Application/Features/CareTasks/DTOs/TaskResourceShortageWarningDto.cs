namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record TaskResourceShortageWarningDto
{
    public Guid InventoryItemId { get; init; }
    public decimal ShortageQuantity { get; init; }
}
