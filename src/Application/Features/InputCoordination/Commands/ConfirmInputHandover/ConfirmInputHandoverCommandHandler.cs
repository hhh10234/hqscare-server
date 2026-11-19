using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.ConfirmInputHandover;

internal sealed class ConfirmInputHandoverCommandHandler(InputCoordinationCommandService service) : IRequestHandler<ConfirmInputHandoverCommand, Result>
{
    public async Task<Result> Handle(ConfirmInputHandoverCommand request, CancellationToken ct) =>
        await service.ConfirmHandoverAsync(request.Id, request.Body, ct);
}
