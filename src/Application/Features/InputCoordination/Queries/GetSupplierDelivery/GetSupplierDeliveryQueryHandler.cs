using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDelivery;

internal sealed class GetSupplierDeliveryQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetSupplierDeliveryQuery, Result<SupplierDeliveryResponse>>
{
    public async Task<Result<SupplierDeliveryResponse>> Handle(GetSupplierDeliveryQuery request, CancellationToken ct) =>
        await queries.GetDeliveryAsync(request.CampaignId, request.Id, ct);
}
