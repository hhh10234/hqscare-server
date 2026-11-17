using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.RegisterInputDemand;

internal sealed class RegisterInputDemandCommandHandler(InputCoordinationCommandService service) : IRequestHandler<RegisterInputDemandCommand, Result<CoordinationResourceDto>>
{
    public async Task<Result<CoordinationResourceDto>> Handle(RegisterInputDemandCommand request, CancellationToken ct) =>
        await service.RegisterDemandAsync(request.CampaignId, request.Body, ct);
}
