using HQSCare.Application.Features.DeliveryLots.Contracts;

namespace HQSCare.Application.Features.DeliveryLots;

public interface IDeliveryHoldQueries
{
    Task<IReadOnlyList<DeliveryHoldResponse>?> GetAsync(Guid seasonId, Guid actorId, bool cooperative, CancellationToken ct);
}
