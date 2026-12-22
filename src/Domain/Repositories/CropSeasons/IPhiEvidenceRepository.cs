using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IPhiEvidenceRepository
{
    Task<PhiEvidenceDocument?> GetTrackedAsync(Guid cropSeasonId, Guid evidenceId, CancellationToken ct);
    Task<PhiEvidenceRevision?> GetRevisionForReviewAsync(Guid evidenceId, int version, CancellationToken ct);
    Task AddDocumentAsync(PhiEvidenceDocument document, CancellationToken ct);
    Task AddRevisionAsync(PhiEvidenceRevision revision, CancellationToken ct);
}
