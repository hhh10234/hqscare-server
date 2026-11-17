using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputAllocations;

internal sealed class GetInputAllocationsQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputAllocationsQuery, Result<PaginatedList<InputDemandDto>>>
{
    public async Task<Result<PaginatedList<InputDemandDto>>> Handle(GetInputAllocationsQuery request, CancellationToken ct) =>
        await queries.GetAllocationsAsync(request.CampaignId, request.Page, ct);
}
