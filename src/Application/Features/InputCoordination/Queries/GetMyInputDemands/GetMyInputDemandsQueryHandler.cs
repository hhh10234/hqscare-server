using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetMyInputDemands;

internal sealed class GetMyInputDemandsQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetMyInputDemandsQuery, Result<PaginatedList<InputDemandDto>>>
{
    public async Task<Result<PaginatedList<InputDemandDto>>> Handle(GetMyInputDemandsQuery request, CancellationToken ct) =>
        await queries.GetMyDemandsAsync(request.CampaignId, request.Page, ct);
}
