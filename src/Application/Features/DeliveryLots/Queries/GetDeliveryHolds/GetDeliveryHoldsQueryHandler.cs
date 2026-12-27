using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryHolds;

internal sealed class GetDeliveryHoldsQueryHandler(IDeliveryHoldQueries queries, ICurrentUser actor)
    : IRequestHandler<GetDeliveryHoldsQuery, Result<IReadOnlyList<DeliveryHoldResponse>>>
{
    public async Task<Result<IReadOnlyList<DeliveryHoldResponse>>> Handle(GetDeliveryHoldsQuery request, CancellationToken ct)
    {
        var rows = await queries.GetAsync(request.CropSeasonId, actor.Id, actor.IsInRole(Roles.CooperativeRepresentative), ct);
        return rows is null ? Result.Failure<IReadOnlyList<DeliveryHoldResponse>>(DeliveryHoldErrors.NotFound) : Result.Success(rows);
    }
}
