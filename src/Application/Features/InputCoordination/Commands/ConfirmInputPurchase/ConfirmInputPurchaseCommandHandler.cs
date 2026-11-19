using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.ConfirmInputPurchase;

internal sealed class ConfirmInputPurchaseCommandHandler(InputCoordinationCommandService service) : IRequestHandler<ConfirmInputPurchaseCommand, Result>
{
    public async Task<Result> Handle(ConfirmInputPurchaseCommand request, CancellationToken ct) =>
        await service.ConfirmPurchaseAsync(request.CampaignId, request.Body, ct);
}
