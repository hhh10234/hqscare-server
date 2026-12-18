using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputCampaign;

internal sealed class GetInputCampaignQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputCampaignQuery, Result<CampaignDetailResponse>>
{
    public async Task<Result<CampaignDetailResponse>> Handle(GetInputCampaignQuery request, CancellationToken ct) =>
        await queries.GetCampaignAsync(request.Id, ct);
}
