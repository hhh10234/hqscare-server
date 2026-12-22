using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDelivery;

public sealed record GetSupplierDeliveryQuery(Guid CampaignId, Guid Id) : IQuery<Result<SupplierDeliveryResponse>>;
