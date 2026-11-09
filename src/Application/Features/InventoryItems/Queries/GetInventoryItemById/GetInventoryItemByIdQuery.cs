using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItemById;

public sealed record GetInventoryItemByIdQuery(
    Guid OrchardId,
    Guid ItemId) : IQuery<Result<InventoryItemDto>>;
