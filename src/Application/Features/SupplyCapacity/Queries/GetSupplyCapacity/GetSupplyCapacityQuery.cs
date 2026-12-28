using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.SupplyCapacity.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SupplyCapacity.Queries.GetSupplyCapacity;

// UC-100: expected, committed, delivered and available quantity per month and orchard.
public sealed record GetSupplyCapacityQuery(Guid FruitTypeId, Guid? VarietyId, DateOnly? From, DateOnly? To) : IQuery<Result<SupplyCapacityResponse>>;
