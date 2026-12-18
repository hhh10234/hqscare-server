using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Fulfillment.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Fulfillment.Queries.GetOrchardContribution;

internal sealed class GetOrchardContributionQueryHandler(IFulfillmentQueries queries, ICurrentUser currentUser)
    : IRequestHandler<GetOrchardContributionQuery, Result<PaginatedList<OrchardSupplyContributionResponse>>>
{
    public async Task<Result<PaginatedList<OrchardSupplyContributionResponse>>> Handle(
        GetOrchardContributionQuery request, CancellationToken cancellationToken)
    {
        var page = await queries.GetOrchardContributionAsync(request.OrchardId, currentUser.Id, request.ItemId,
            request.PageNumber, request.PageSize, cancellationToken);
        return page is null
            ? Result.Failure<PaginatedList<OrchardSupplyContributionResponse>>(MemberOrchardErrors.NotFound(request.OrchardId))
            : Result.Success(page);
    }
}
