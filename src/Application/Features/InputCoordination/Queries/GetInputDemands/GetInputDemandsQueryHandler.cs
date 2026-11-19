using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputDemands;

internal sealed class GetInputDemandsQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputDemandsQuery, Result<PaginatedList<InputDemandDto>>>
{
    public async Task<Result<PaginatedList<InputDemandDto>>> Handle(GetInputDemandsQuery request, CancellationToken ct) =>
        await queries.GetDemandsAsync(request.CampaignId, request.Page, ct);
}
