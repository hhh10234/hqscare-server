using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.SetInputAllocations;

internal sealed class SetInputAllocationsCommandHandler(InputCoordinationCommandService service) : IRequestHandler<SetInputAllocationsCommand, Result>
{
    public async Task<Result> Handle(SetInputAllocationsCommand request, CancellationToken ct) =>
        await service.SetAllocationsAsync(request.CampaignId, request.Body, ct);
}
