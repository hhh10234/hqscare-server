using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.SupplyCapacity.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplyCapacity.Queries.GetSupplyCapacity;

// UC-100: what the cooperative can still promise, by month and, when a delivery day is given, for an order due that day.
public sealed record GetSupplyCapacityQuery(Guid FruitTypeId, Guid? VarietyId, DateOnly? DeliverBy) : IQuery<Result<SupplyCapacityResponse>>;
