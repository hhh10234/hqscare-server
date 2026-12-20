using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandovers;

internal sealed class GetInputHandoversQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputHandoversQuery, Result<PaginatedList<InputHandoverResponse>>>
{
    public async Task<Result<PaginatedList<InputHandoverResponse>>> Handle(GetInputHandoversQuery request, CancellationToken ct) =>
        await queries.GetHandoversAsync(request.PageNumber, request.PageSize, request.CampaignId, request.TargetOrchardId, request.HandoverStatus, ct);
}
