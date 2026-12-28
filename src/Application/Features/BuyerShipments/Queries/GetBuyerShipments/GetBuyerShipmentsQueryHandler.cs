using HQSCare.Application.Features.BuyerShipments.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.BuyerShipments.Queries.GetBuyerShipments;

internal sealed class GetBuyerShipmentsQueryHandler(IBuyerShipmentContext context) : IRequestHandler<GetBuyerShipmentsQuery, Result<IReadOnlyList<BuyerShipmentResponse>>>
{
    public async Task<Result<IReadOnlyList<BuyerShipmentResponse>>> Handle(GetBuyerShipmentsQuery query, CancellationToken ct)
    {
        var found = await context.ListAsync(query.OutputContractId, ct);
        return found is null
            ? Result.Failure<IReadOnlyList<BuyerShipmentResponse>>(OutputContractErrors.NotFound(query.OutputContractId))
            : Result.Success(found);
    }
}
