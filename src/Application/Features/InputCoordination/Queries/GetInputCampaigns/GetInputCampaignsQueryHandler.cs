using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputCampaigns;

internal sealed class GetInputCampaignsQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputCampaignsQuery, Result<PaginatedList<CampaignSummaryDto>>>
{
    public async Task<Result<PaginatedList<CampaignSummaryDto>>> Handle(GetInputCampaignsQuery request, CancellationToken ct) =>
        await queries.GetCampaignsAsync(request.Page, ct);
}
