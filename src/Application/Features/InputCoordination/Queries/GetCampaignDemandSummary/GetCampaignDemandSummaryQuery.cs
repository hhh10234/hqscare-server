using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCampaignDemandSummary;

public sealed record GetCampaignDemandSummaryQuery(Guid CampaignId, int PageNumber = 1, int PageSize = 20, Guid? CampaignItemId = null)
    : IQuery<Result<PaginatedList<CampaignItemBalanceResponse>>>, IPaginatedQuery;
