using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InventoryItems.Commands.UpdateInventoryItemStatus;

public sealed record UpdateInventoryItemStatusCommand(Guid OrchardId, Guid ItemId, bool? IsActive, byte[] RowVersion) : ICommand;
