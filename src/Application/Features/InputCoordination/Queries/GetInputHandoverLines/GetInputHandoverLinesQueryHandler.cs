using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandoverLines;

internal sealed class GetInputHandoverLinesQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputHandoverLinesQuery, Result<PaginatedList<InputHandoverLineResponse>>>
{
    public async Task<Result<PaginatedList<InputHandoverLineResponse>>> Handle(GetInputHandoverLinesQuery request, CancellationToken ct) =>
        await queries.GetHandoverLinesAsync(request.Id, request.PageNumber, request.PageSize, ct);
}
