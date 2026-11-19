using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputCampaign;

internal sealed class GetInputCampaignQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputCampaignQuery, Result<CampaignDetailDto>>
{
    public async Task<Result<CampaignDetailDto>> Handle(GetInputCampaignQuery request, CancellationToken ct) =>
        await queries.GetCampaignAsync(request.Id, ct);
}
