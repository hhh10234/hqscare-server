using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputDemands;

internal sealed class GetInputDemandsQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputDemandsQuery, Result<PaginatedList<InputDemandResponse>>>
{
    public async Task<Result<PaginatedList<InputDemandResponse>>> Handle(GetInputDemandsQuery request, CancellationToken ct) =>
        await queries.GetDemandsAsync(request.CampaignId, request.PageNumber, request.PageSize, request.CampaignItemId, request.TargetOrchardId, ct);
}
