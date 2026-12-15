using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputCampaigns;

public sealed record GetInputCampaignsQuery(
    int PageNumber = 1,
    int PageSize = 20,
    string? SearchTerm = null,
    InputCampaignStatus? Status = null,
    InputCampaignMode? Mode = null) : IQuery<Result<PaginatedList<CampaignSummaryResponse>>>, IPaginatedQuery;
