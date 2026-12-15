using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InventoryItems.Queries.GetInventoryMovements;

public sealed record GetInventoryMovementsQuery(
    Guid OrchardId,
    Guid ItemId,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<Result<PaginatedList<InventoryMovementResponse>>>, IPaginatedQuery;
