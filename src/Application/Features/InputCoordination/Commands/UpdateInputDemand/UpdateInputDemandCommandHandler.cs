using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.UpdateInputDemand;

internal sealed class UpdateInputDemandCommandHandler(InputCoordinationCommandService service) : IRequestHandler<UpdateInputDemandCommand, Result>
{
    public async Task<Result> Handle(UpdateInputDemandCommand request, CancellationToken ct) =>
        await service.UpdateDemandAsync(request.CampaignId, request.Id, request.Body, ct);
}
