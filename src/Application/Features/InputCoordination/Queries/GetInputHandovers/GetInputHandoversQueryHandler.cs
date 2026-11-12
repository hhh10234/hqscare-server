using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandovers;

internal sealed class GetInputHandoversQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputHandoversQuery, Result<PaginatedList<InputHandoverDto>>>
{
    public async Task<Result<PaginatedList<InputHandoverDto>>> Handle(GetInputHandoversQuery request, CancellationToken ct) =>
        await queries.GetHandoversAsync(request.Page, ct);
}
