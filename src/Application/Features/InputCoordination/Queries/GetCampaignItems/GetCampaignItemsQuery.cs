using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCampaignItems;

public sealed record GetCampaignItemsQuery(Guid CampaignId, int PageNumber = 1, int PageSize = 20)
    : IQuery<Result<PaginatedList<CampaignItemResponse>>>, IPaginatedQuery;
