using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.WithdrawInputDemand;

internal sealed class WithdrawInputDemandCommandHandler(InputCoordinationCommandService service) : IRequestHandler<WithdrawInputDemandCommand, Result>
{
    public async Task<Result> Handle(WithdrawInputDemandCommand request, CancellationToken ct) =>
        await service.WithdrawDemandAsync(request.CampaignId, request.Id, request.Body, ct);
}
