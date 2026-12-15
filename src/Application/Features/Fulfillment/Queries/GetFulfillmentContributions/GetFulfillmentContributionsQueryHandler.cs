using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Fulfillment.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Fulfillment.Queries.GetFulfillmentContributions;

internal sealed class GetFulfillmentContributionsQueryHandler(IFulfillmentQueries queries)
    : IRequestHandler<GetFulfillmentContributionsQuery, Result<PaginatedList<ContractFulfillmentContributionResponse>>>
{
    public async Task<Result<PaginatedList<ContractFulfillmentContributionResponse>>> Handle(
        GetFulfillmentContributionsQuery request, CancellationToken cancellationToken)
    {
        var page = await queries.GetContributionsAsync(request.ContractId, request.ItemId, request.OrchardId,
            request.PageNumber, request.PageSize, cancellationToken);
        return page is null
            ? Result.Failure<PaginatedList<ContractFulfillmentContributionResponse>>(OutputContractErrors.NotFound(request.ContractId))
            : Result.Success(page);
    }
}
