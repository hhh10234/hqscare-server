using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IInspectionResultRepository
{
    Task<InspectionResult?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(InspectionResult inspectionResult, CancellationToken ct = default);
}
