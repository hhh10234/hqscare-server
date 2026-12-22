using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDeliveries;

internal sealed class GetSupplierDeliveriesQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetSupplierDeliveriesQuery, Result<PaginatedList<SupplierDeliveryResponse>>>
{
    public async Task<Result<PaginatedList<SupplierDeliveryResponse>>> Handle(GetSupplierDeliveriesQuery request, CancellationToken ct) =>
        await queries.GetDeliveriesAsync(request.CampaignId, request.PageNumber, request.PageSize, ct);
}
