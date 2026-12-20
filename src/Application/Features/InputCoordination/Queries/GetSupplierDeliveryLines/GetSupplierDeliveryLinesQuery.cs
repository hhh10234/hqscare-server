using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDeliveryLines;

public sealed record GetSupplierDeliveryLinesQuery(Guid CampaignId, Guid Id, int PageNumber = 1, int PageSize = 20)
    : IQuery<Result<PaginatedList<SupplierDeliveryLineResponse>>>, IPaginatedQuery;
