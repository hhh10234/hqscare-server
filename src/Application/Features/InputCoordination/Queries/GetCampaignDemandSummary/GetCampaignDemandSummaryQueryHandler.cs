using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCampaignDemandSummary;

internal sealed class GetCampaignDemandSummaryQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetCampaignDemandSummaryQuery, Result<PaginatedList<CampaignItemBalanceDto>>>
{
    public async Task<Result<PaginatedList<CampaignItemBalanceDto>>> Handle(GetCampaignDemandSummaryQuery request, CancellationToken ct) =>
        await queries.GetSummaryAsync(request.CampaignId, request.Page, ct);
}
