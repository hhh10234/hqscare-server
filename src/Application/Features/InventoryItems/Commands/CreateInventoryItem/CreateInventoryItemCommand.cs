using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InventoryItems.Commands.CreateInventoryItem;

public sealed record CreateInventoryItemCommand(
    Guid OrchardId,
    InventoryItemType? ItemType,
    string ItemName,
    Guid StockUnitId,
    Guid? InputProductId,
    Guid? PurchasePackageUnitId,
    decimal? ConversionFactor) : ICommand<Result<CreateInventoryItemResponse>>;
