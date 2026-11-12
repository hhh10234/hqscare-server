using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCampaignItems;

internal sealed class GetCampaignItemsQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetCampaignItemsQuery, Result<PaginatedList<CampaignItemDto>>>
{
    public async Task<Result<PaginatedList<CampaignItemDto>>> Handle(GetCampaignItemsQuery request, CancellationToken ct) =>
        await queries.GetItemsAsync(request.CampaignId, request.Page, ct);
}
