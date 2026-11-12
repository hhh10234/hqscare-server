using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDeliveryLines;

internal sealed class GetSupplierDeliveryLinesQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetSupplierDeliveryLinesQuery, Result<PaginatedList<SupplierDeliveryLineDto>>>
{
    public async Task<Result<PaginatedList<SupplierDeliveryLineDto>>> Handle(GetSupplierDeliveryLinesQuery request, CancellationToken ct) =>
        await queries.GetDeliveryLinesAsync(request.CampaignId, request.Id, request.Page, ct);
}
