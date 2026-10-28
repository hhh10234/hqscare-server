using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IInputHandoverRepository
{
    Task<InputHandover?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<InputHandover?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(InputHandover handover, CancellationToken ct = default);
}
