using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandover;

internal sealed class GetInputHandoverQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputHandoverQuery, Result<InputHandoverDto>>
{
    public async Task<Result<InputHandoverDto>> Handle(GetInputHandoverQuery request, CancellationToken ct) =>
        await queries.GetHandoverAsync(request.Id, ct);
}
