using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandover;

internal sealed class GetInputHandoverQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetInputHandoverQuery, Result<InputHandoverResponse>>
{
    public async Task<Result<InputHandoverResponse>> Handle(GetInputHandoverQuery request, CancellationToken ct) =>
        await queries.GetHandoverAsync(request.Id, ct);
}
