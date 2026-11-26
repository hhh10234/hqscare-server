using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Fulfillment.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Fulfillment.Queries.GetOrchardContribution;

internal sealed class GetOrchardContributionQueryHandler(IFulfillmentQueries queries, ICurrentUser currentUser)
    : IRequestHandler<GetOrchardContributionQuery, Result<PaginatedList<OrchardSupplyContributionDto>>>
{
    public async Task<Result<PaginatedList<OrchardSupplyContributionDto>>> Handle(
        GetOrchardContributionQuery request, CancellationToken cancellationToken)
    {
        var page = await queries.GetOrchardContributionAsync(request.OrchardId, currentUser.Id, request.ItemId,
            request.PageNumber, request.PageSize, cancellationToken);
        return page is null
            ? Result.Failure<PaginatedList<OrchardSupplyContributionDto>>(MemberOrchardErrors.NotFound(request.OrchardId))
            : Result.Success(page);
    }
}
