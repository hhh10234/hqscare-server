using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDeliveryLines;

internal sealed class GetSupplierDeliveryLinesQueryHandler(IInputCoordinationQueries queries) : IRequestHandler<GetSupplierDeliveryLinesQuery, Result<PaginatedList<SupplierDeliveryLineResponse>>>
{
    public async Task<Result<PaginatedList<SupplierDeliveryLineResponse>>> Handle(GetSupplierDeliveryLinesQuery request, CancellationToken ct) =>
        await queries.GetDeliveryLinesAsync(request.CampaignId, request.Id, request.PageNumber, request.PageSize, ct);
}
