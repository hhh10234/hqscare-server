using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCampaignDemandSummary;

internal sealed class GetCampaignDemandSummaryQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetCampaignDemandSummaryQuery, Result<PaginatedList<CampaignItemBalanceResponse>>>
{
    public async Task<Result<PaginatedList<CampaignItemBalanceResponse>>> Handle(GetCampaignDemandSummaryQuery request, CancellationToken ct) =>
        await queries.GetSummaryAsync(request.CampaignId, request.PageNumber, request.PageSize, request.CampaignItemId, ct);
}
