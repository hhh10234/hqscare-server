using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCampaignItems;

internal sealed class GetCampaignItemsQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetCampaignItemsQuery, Result<PaginatedList<CampaignItemResponse>>>
{
    public async Task<Result<PaginatedList<CampaignItemResponse>>> Handle(GetCampaignItemsQuery request, CancellationToken ct) =>
        await queries.GetItemsAsync(request.CampaignId, request.PageNumber, request.PageSize, ct);
}
