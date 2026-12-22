using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.OfferResponses.Queries.GetOrchardAllocations;

internal sealed class GetOrchardAllocationsQueryHandler(IOfferResponseContext context, ICurrentUser actor)
    : IRequestHandler<GetOrchardAllocationsQuery, Result<IReadOnlyList<OrchardAllocationResponse>>>
{
    public async Task<Result<IReadOnlyList<OrchardAllocationResponse>>> Handle(GetOrchardAllocationsQuery query, CancellationToken ct)
    {
        var list = await context.ListOrchardAllocationsAsync(query.OrchardId, actor.Id, query.ResponseStatus, ct);
        return list is null
            ? Result.Failure<IReadOnlyList<OrchardAllocationResponse>>(MemberOrchardErrors.NotFound(query.OrchardId))
            : Result.Success(list);
    }
}
