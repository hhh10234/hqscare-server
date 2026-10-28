using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IDeliveryLotRepository
{
    Task<DeliveryLot?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<DeliveryLot?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(DeliveryLot lot, CancellationToken ct = default);
}
