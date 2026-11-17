using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateSupplierDelivery;

internal sealed class CreateSupplierDeliveryCommandHandler(InputCoordinationCommandService service) : IRequestHandler<CreateSupplierDeliveryCommand, Result<CoordinationResourceDto>>
{
    public async Task<Result<CoordinationResourceDto>> Handle(CreateSupplierDeliveryCommand request, CancellationToken ct) =>
        await service.CreateDeliveryAsync(request.CampaignId, request.Body, ct);
}
