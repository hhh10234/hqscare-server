using HQSCare.Application.Common.Time;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.OfferResponses.Queries.GetContractAllocations;

internal sealed class GetContractAllocationsQueryHandler(IOfferResponseContext context, TimeProvider clock)
    : IRequestHandler<GetContractAllocationsQuery, Result<IReadOnlyList<ContractAllocationResponse>>>
{
    public async Task<Result<IReadOnlyList<ContractAllocationResponse>>> Handle(GetContractAllocationsQuery query, CancellationToken ct)
    {
        var list = await context.ListContractAllocationsAsync(query.OutputContractId, clock.GetVietnamToday(), ct);
        return list is null
            ? Result.Failure<IReadOnlyList<ContractAllocationResponse>>(OutputContractErrors.NotFound(query.OutputContractId))
            : Result.Success(list);
    }
}
