using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.PublishInputCampaign;

internal sealed class PublishInputCampaignCommandHandler(InputCoordinationCommandService service) : IRequestHandler<PublishInputCampaignCommand, Result>
{
    public async Task<Result> Handle(PublishInputCampaignCommand request, CancellationToken ct) =>
        await service.PublishAsync(request.CampaignId, request.Body, ct);
}
