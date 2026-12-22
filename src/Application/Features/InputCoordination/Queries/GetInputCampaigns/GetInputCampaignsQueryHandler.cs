using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputCampaigns;

internal sealed class GetInputCampaignsQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputCampaignsQuery, Result<PaginatedList<CampaignSummaryResponse>>>
{
    public async Task<Result<PaginatedList<CampaignSummaryResponse>>> Handle(GetInputCampaignsQuery request, CancellationToken ct) =>
        await queries.GetCampaignsAsync(request.PageNumber, request.PageSize, request.SearchTerm, request.Status, request.Mode, ct);
}
