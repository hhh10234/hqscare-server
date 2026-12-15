using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryItem;

public sealed record GetInventoryItemQuery(Guid OrchardId, Guid ItemId) : IQuery<Result<InventoryItemResponse>>;
