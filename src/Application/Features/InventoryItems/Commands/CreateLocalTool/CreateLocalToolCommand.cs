using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InventoryItems.Commands.CreateLocalTool;

public sealed record CreateLocalToolCommand(
    Guid OrchardId,
    string ItemName,
    Guid StockUnitId) : ICommand<Result<LocalInventoryItemDto>>;
