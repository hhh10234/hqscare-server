using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Fulfillment.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Fulfillment.Queries.GetOrchardContribution;

public sealed record GetOrchardContributionQuery(Guid OrchardId, Guid? ItemId = null, int PageNumber = 1, int PageSize = 20)
    : IQuery<Result<PaginatedList<OrchardSupplyContributionResponse>>>, IPaginatedQuery;
