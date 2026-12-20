using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryLots;

internal sealed class GetDeliveryLotsQueryHandler(IDeliveryLotQueries queries, ICurrentUser actor)
    : IRequestHandler<GetDeliveryLotsQuery, Result<PaginatedList<DeliveryLotDetailResponse>>>
{
    public async Task<Result<PaginatedList<DeliveryLotDetailResponse>>> Handle(GetDeliveryLotsQuery request, CancellationToken ct) =>
        Result.Success(await queries.GetPagedAsync(actor.Id, actor.IsInRole(Roles.CooperativeRepresentative), request.Status,
            request.ItemId, request.OrchardId, request.PageNumber, request.PageSize, ct));
}
