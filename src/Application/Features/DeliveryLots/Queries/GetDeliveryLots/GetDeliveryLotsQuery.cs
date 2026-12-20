using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryLots;

public sealed record GetDeliveryLotsQuery(DeliveryLotStatus? Status = null, Guid? ItemId = null, Guid? OrchardId = null,
    int PageNumber = 1, int PageSize = 20) : IRequest<Result<PaginatedList<DeliveryLotDetailResponse>>>, IPaginatedQuery;
