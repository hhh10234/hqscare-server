using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InventoryItems.Commands.UpdateInventoryItem;

public sealed record UpdateInventoryItemCommand(
    Guid OrchardId,
    Guid ItemId,
    string ItemName,
    Guid StockUnitId,
    Guid? InputProductId,
    string? PurchasePackage,
    decimal? ConversionFactor,
    byte[] RowVersion) : ICommand;
