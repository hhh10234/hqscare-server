using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordStockAdjustment;

public sealed record RecordStockAdjustmentCommand(
    Guid OrchardId,
    Guid ItemId,
    decimal? PhysicalQuantity,
    StockAdjustmentReason? Reason,
    string? Note,
    byte[] RowVersion) : ICommand;
