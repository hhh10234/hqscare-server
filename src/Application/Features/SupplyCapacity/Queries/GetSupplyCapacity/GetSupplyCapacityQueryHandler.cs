using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.SupplyCapacity.Common;
using HQSCare.Application.Features.SupplyCapacity.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.SupplyCapacity.Queries.GetSupplyCapacity;

internal sealed class GetSupplyCapacityQueryHandler(ISupplyCapacityQueries queries, TimeProvider clock)
    : IRequestHandler<GetSupplyCapacityQuery, Result<SupplyCapacityResponse>>
{
    public async Task<Result<SupplyCapacityResponse>> Handle(GetSupplyCapacityQuery query, CancellationToken ct) =>
        Result.Success(SupplyCapacityCalculator.Outlook(await queries.GetOutlookFactsAsync(query.FruitTypeId, query.VarietyId, ct),
            clock.GetVietnamToday(), query.DeliverBy));
}
