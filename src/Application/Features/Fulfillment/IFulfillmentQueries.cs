using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Fulfillment.DTOs;

namespace HQSCare.Application.Features.Fulfillment;

public interface IFulfillmentQueries
{
    Task<PaginatedList<OrchardSupplyContributionDto>?> GetOrchardContributionAsync(
        Guid orchardId, Guid actorId, Guid? itemId, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<FulfillmentSummaryDto?> GetSummaryAsync(Guid contractId, Guid? itemId, DateOnly currentDateVietnam, CancellationToken ct = default);

    Task<PaginatedList<ContractFulfillmentContributionDto>?> GetContributionsAsync(
        Guid contractId, Guid? itemId, Guid? orchardId, int pageNumber, int pageSize, CancellationToken ct = default);
}
