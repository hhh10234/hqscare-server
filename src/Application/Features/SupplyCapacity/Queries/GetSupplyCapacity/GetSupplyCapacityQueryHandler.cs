using HQSCare.Application.Features.SupplyCapacity.Common;
using HQSCare.Application.Features.SupplyCapacity.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.SupplyCapacity.Queries.GetSupplyCapacity;

internal sealed class GetSupplyCapacityQueryHandler(ISupplyCapacityQueries queries)
    : IRequestHandler<GetSupplyCapacityQuery, Result<SupplyCapacityResponse>>
{
    public async Task<Result<SupplyCapacityResponse>> Handle(GetSupplyCapacityQuery query, CancellationToken ct) =>
        Result.Success(SupplyCapacityCalculator.ByMonth(await queries.GetFactsAsync(query.FruitTypeId, query.VarietyId, null, ct),
            query.From!.Value, query.To!.Value));
}
