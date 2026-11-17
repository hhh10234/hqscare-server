using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDelivery;

internal sealed class GetSupplierDeliveryQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetSupplierDeliveryQuery, Result<SupplierDeliveryDto>>
{
    public async Task<Result<SupplierDeliveryDto>> Handle(GetSupplierDeliveryQuery request, CancellationToken ct) =>
        await queries.GetDeliveryAsync(request.CampaignId, request.Id, ct);
}
