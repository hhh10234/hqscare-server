using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IInspectionResultRepository
{
    Task<bool> HasFindingsAsync(Guid id, CancellationToken ct = default) => Task.FromResult(true);
    void TrackFindingLink(InspectionResult inspection) { }
    Task<InspectionResult?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(InspectionResult inspectionResult, CancellationToken ct = default);
}
