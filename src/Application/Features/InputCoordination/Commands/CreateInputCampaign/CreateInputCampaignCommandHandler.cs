using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateInputCampaign;

internal sealed class CreateInputCampaignCommandHandler(InputCoordinationCommandService service) : IRequestHandler<CreateInputCampaignCommand, Result<CoordinationResourceDto>>
{
    public async Task<Result<CoordinationResourceDto>> Handle(CreateInputCampaignCommand request, CancellationToken ct) =>
        await service.CreateCampaignAsync(request.Body, ct);
}
