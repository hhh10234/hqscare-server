using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandoverLines;

internal sealed class GetInputHandoverLinesQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputHandoverLinesQuery, Result<PaginatedList<InputHandoverLineDto>>>
{
    public async Task<Result<PaginatedList<InputHandoverLineDto>>> Handle(GetInputHandoverLinesQuery request, CancellationToken ct) =>
        await queries.GetHandoverLinesAsync(request.Id, request.Page, ct);
}
