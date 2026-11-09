using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordToolPurchase;

public sealed record RecordToolPurchaseCommand(
    Guid OrchardId,
    Guid ItemId,
    DateTimeOffset? PurchasedAt,
    int? Quantity,
    decimal? Amount,
    string? Note,
    byte[] RowVersion) : ICommand;
