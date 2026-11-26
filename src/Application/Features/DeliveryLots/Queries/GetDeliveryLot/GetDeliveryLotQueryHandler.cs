using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.DeliveryLots.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryLot;

internal sealed class GetDeliveryLotQueryHandler(IDeliveryLotQueries queries, ICurrentUser actor)
    : IRequestHandler<GetDeliveryLotQuery, Result<DeliveryLotDetailDto>>
{
    public async Task<Result<DeliveryLotDetailDto>> Handle(GetDeliveryLotQuery request, CancellationToken ct)
    {
        var detail = await queries.GetDetailAsync(request.Id, actor.Id, actor.IsInRole(Roles.CooperativeRepresentative), ct);
        return detail is null ? Result.Failure<DeliveryLotDetailDto>(DeliveryLotErrors.NotFound(request.Id)) : Result.Success(detail);
    }
}
