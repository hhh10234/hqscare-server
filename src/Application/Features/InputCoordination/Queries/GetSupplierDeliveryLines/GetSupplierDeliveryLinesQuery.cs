using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDeliveryLines;

public sealed record GetSupplierDeliveryLinesQuery(Guid CampaignId, Guid Id, InputCoordinationPage Page) : IQuery<Result<PaginatedList<SupplierDeliveryLineDto>>>;
