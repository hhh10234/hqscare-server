using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Fulfillment.Contracts;

namespace HQSCare.Application.Features.Fulfillment;

public interface IFulfillmentQueries
{
    Task<PaginatedList<OrchardSupplyContributionResponse>?> GetOrchardContributionAsync(
        Guid orchardId, Guid actorId, Guid? itemId, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<FulfillmentSummaryResponse?> GetSummaryAsync(Guid contractId, Guid? itemId, DateOnly currentDateVietnam, CancellationToken ct = default);

    Task<PaginatedList<ContractFulfillmentContributionResponse>?> GetContributionsAsync(
        Guid contractId, Guid? itemId, Guid? orchardId, int pageNumber, int pageSize, CancellationToken ct = default);
}
