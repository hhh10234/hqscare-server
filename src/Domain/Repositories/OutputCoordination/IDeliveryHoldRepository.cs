using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IDeliveryHoldRepository
{
    Task<DeliveryHold?> FindAsync(Guid cropSeasonId, Guid requestId, CancellationToken ct);
    void Add(DeliveryHold hold);
}
