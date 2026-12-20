using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Fulfillment.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Fulfillment.Queries.GetFulfillmentContributions;

public sealed record GetFulfillmentContributionsQuery(
    Guid ContractId,
    Guid? ItemId = null,
    Guid? OrchardId = null,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<Result<PaginatedList<ContractFulfillmentContributionResponse>>>, IPaginatedQuery;
