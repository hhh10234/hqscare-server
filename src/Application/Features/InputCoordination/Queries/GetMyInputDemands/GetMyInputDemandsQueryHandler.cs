using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetMyInputDemands;

internal sealed class GetMyInputDemandsQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetMyInputDemandsQuery, Result<PaginatedList<InputDemandResponse>>>
{
    public async Task<Result<PaginatedList<InputDemandResponse>>> Handle(GetMyInputDemandsQuery request, CancellationToken ct) =>
        await queries.GetMyDemandsAsync(request.CampaignId, request.PageNumber, request.PageSize, request.CampaignItemId, request.TargetOrchardId, ct);
}
