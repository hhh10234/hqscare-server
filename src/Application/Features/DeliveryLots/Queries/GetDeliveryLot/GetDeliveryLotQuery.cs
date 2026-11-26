using HQSCare.Application.Features.DeliveryLots.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryLot;

public sealed record GetDeliveryLotQuery(Guid Id) : IRequest<Result<DeliveryLotDetailDto>>;
