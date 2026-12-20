using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputAllocations;

internal sealed class GetInputAllocationsQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputAllocationsQuery, Result<PaginatedList<InputDemandResponse>>>
{
    public async Task<Result<PaginatedList<InputDemandResponse>>> Handle(GetInputAllocationsQuery request, CancellationToken ct) =>
        await queries.GetAllocationsAsync(request.CampaignId, request.PageNumber, request.PageSize, request.CampaignItemId, request.TargetOrchardId, ct);
}
