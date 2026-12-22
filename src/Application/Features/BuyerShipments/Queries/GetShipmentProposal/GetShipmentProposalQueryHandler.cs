using HQSCare.Application.Features.BuyerShipments.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.BuyerShipments.Queries.GetShipmentProposal;

internal sealed class GetShipmentProposalQueryHandler(IBuyerShipmentContext context) : IRequestHandler<GetShipmentProposalQuery, Result<ShipmentProposalResponse>>
{
    public async Task<Result<ShipmentProposalResponse>> Handle(GetShipmentProposalQuery query, CancellationToken ct)
    {
        var found = await context.ProposeAsync(query.OutputContractId, ct);
        return found is null
            ? Result.Failure<ShipmentProposalResponse>(OutputContractErrors.NotFound(query.OutputContractId))
            : Result.Success(found);
    }
}
