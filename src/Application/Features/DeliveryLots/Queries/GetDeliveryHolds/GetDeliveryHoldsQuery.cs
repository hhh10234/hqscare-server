using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryHolds;

public sealed record GetDeliveryHoldsQuery(Guid CropSeasonId) : IQuery<Result<IReadOnlyList<DeliveryHoldResponse>>>;
