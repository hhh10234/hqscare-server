using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IInputProductRepository
{
    Task<InputProduct?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<InputProduct?> GetTrackedByIdAsync(Guid id, CancellationToken ct = default) => GetByIdAsync(id, ct);

    Task<InputProduct?> GetByNameAndManufacturerAsync(
        string productName, string? manufacturer, Guid? excludedId = null, CancellationToken ct = default);

    Task<InputProduct?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);

    Task<bool> IsInUseAsync(Guid id, CancellationToken ct = default);

    Task AddAsync(InputProduct inputProduct, CancellationToken ct = default);

    void Remove(InputProduct inputProduct);
}
