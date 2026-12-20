using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InventoryItems.Commands.CreateLocalMaterial;

public sealed record CreateLocalMaterialCommand(
    Guid OrchardId,
    string ItemName,
    Guid StockUnitId,
    decimal? ConversionFactor,
    Guid? PurchasePackageUnitId) : ICommand<Result<LocalInventoryItemResponse>>;
