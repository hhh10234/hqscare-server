using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface ISupplierDeliveryRepository
{
    Task<SupplierDelivery?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<SupplierDelivery?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(SupplierDelivery delivery, CancellationToken ct = default);
}
