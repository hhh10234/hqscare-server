using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InventoryItems.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItem;

public sealed record GetInventoryItemQuery(Guid OrchardId, Guid ItemId) : IQuery<Result<InventoryItemDto>>;
