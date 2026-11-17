using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCampaignDemandSummary;

public sealed record GetCampaignDemandSummaryQuery(Guid CampaignId, InputCoordinationPage Page) : IQuery<Result<PaginatedList<CampaignItemBalanceDto>>>;
