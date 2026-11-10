using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InventoryItems.Commands.RecordToolStatusChange;

public sealed record RecordToolStatusChangeCommand(
    Guid OrchardId,
    Guid ItemId,
    int? Quantity,
    ToolStatusTransitionPool? FromStatus,
    ToolStatusTransitionPool? ToStatus,
    string? Note,
    byte[] RowVersion) : ICommand;
