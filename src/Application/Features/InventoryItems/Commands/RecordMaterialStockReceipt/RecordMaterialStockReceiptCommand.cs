using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordMaterialStockReceipt;

public sealed record RecordMaterialStockReceiptCommand(
    Guid OrchardId,
    Guid ItemId,
    DateTimeOffset? ReceivedAt,
    decimal? PackageQuantity,
    decimal? PackagePrice,
    MovementSourceType? SourceType,
    string? Note,
    Guid? PackageUnitId,
    decimal? QuantityPerPackage,
    byte[] RowVersion) : ICommand;
