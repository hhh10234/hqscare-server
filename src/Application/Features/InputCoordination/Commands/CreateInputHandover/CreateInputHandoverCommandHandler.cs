using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateInputHandover;

internal sealed class CreateInputHandoverCommandHandler(InputCoordinationCommandService service) : IRequestHandler<CreateInputHandoverCommand, Result<CoordinationResourceDto>>
{
    public async Task<Result<CoordinationResourceDto>> Handle(CreateInputHandoverCommand request, CancellationToken ct) =>
        await service.CreateHandoverAsync(request.CampaignId, request.Body, ct);
}
