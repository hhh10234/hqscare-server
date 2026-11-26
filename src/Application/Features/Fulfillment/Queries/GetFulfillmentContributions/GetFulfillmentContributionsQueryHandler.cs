using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Fulfillment.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Fulfillment.Queries.GetFulfillmentContributions;

internal sealed class GetFulfillmentContributionsQueryHandler(IFulfillmentQueries queries)
    : IRequestHandler<GetFulfillmentContributionsQuery, Result<PaginatedList<ContractFulfillmentContributionDto>>>
{
    public async Task<Result<PaginatedList<ContractFulfillmentContributionDto>>> Handle(
        GetFulfillmentContributionsQuery request, CancellationToken cancellationToken)
    {
        var page = await queries.GetContributionsAsync(request.ContractId, request.ItemId, request.OrchardId,
            request.PageNumber, request.PageSize, cancellationToken);
        return page is null
            ? Result.Failure<PaginatedList<ContractFulfillmentContributionDto>>(OutputContractErrors.NotFound(request.ContractId))
            : Result.Success(page);
    }
}
